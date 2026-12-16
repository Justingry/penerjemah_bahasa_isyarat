"""Pemilihan statis/gerak tanpa kamera. Waktu dalam detik monotonik."""
from collections import deque
import numpy as np
from gesture_agent import GestureAgent
from gesture_utils import MOTION_BG_LABEL, MOTION_SEQ_LEN, build_motion_features


def classify(model, vector):
    probs = model.predict_proba([vector])[0]
    scores = dict(zip(model.classes_, map(float, probs)))
    label = max(scores, key=scores.get)
    return scores, label, f"{label} ({scores[label]:.2f})"


def movement(vector):
    # Pakai lintasan yang sama dengan CSV, termasuk koreksi flip kiri/kanan.
    paths = vector[393:433].reshape(2, 10, 2)
    return float(np.linalg.norm(np.ptp(paths, axis=1), axis=1).max())


def smooth_span(frames):
    # Rata-rata empat frame asli sebelum resampling agar gelombang pendek
    # tidak hilang dan noise per-frame tidak dihitung sebagai lambaian.
    from gesture_utils import _normalize_single_hand_sequence
    valid = _normalize_single_hand_sequence(list(frames))
    span = 0.
    for side in (1, 2):
        pairs = [(v[side], v[side+2]) for v in valid if v[side] is not None]
        if len(pairs) < 6:
            continue
        xy, scale = zip(*pairs)
        pts = np.asarray(xy)
        avg = (pts[:-3]+pts[1:-2]+pts[2:-1]+pts[3:]) / 4
        span = max(span, float(np.linalg.norm(np.ptp(avg,axis=0))) / max(.03, float(np.median(scale))))
    return span


class Detector:
    def __init__(self, static, bundle=None):
        self.static = static
        self.motion = bundle["model"] if bundle else None
        self.energy_min = bundle["min_energy"] if bundle else .30
        self.frames = deque(maxlen=bundle["seq_len"] if bundle else MOTION_SEQ_LEN)
        self.agent = GestureAgent()
        self.pause_until = self.cooldown = self.last_time = -np.inf
        self.missing = 0

    def cancel(self):
        self.frames.clear()
        self.agent.cancel()

    def step(self, frame, hand_score, light, now):
        self.mode, self.static_raw, self.motion_raw = "STATIS", "-", "-"
        self.span = self.disp = self.energy = 0.
        if now - self.last_time > .45:
            self.frames.clear()
            self.agent.release_lock()
        self.last_time = now
        vec = frame[0]
        if vec is None or hand_score <= 0:
            self.missing += 1
            if self.missing >= 3:
                self.frames.clear()
            return self.agent.step(None, 0., light, now)
        self.missing = 0
        self.frames.append(frame)
        scores, label, self.static_raw = classify(self.static, vec)
        overlap = self.motion is not None and label in {"I", "E", "MANTAP", "C", "U", "O"}
        if self.motion is not None and len(self.frames) >= 6:
            recent, _, _ = build_motion_features(list(self.frames)[-8:])
            if recent is not None:
                tracks = recent[393:433].reshape(2, 10, 2)
                self.disp = float(np.linalg.norm(tracks[:, -3:].mean(1) - tracks[:, :3].mean(1), axis=1).max())
            if len(self.frames) >= 16 and now >= self.cooldown:
                clip, self.energy, _ = build_motion_features(list(self.frames))
                if clip is not None:
                    self.span = movement(clip)
                    if self.energy >= self.energy_min and self.span >= .115:
                        ms, best, self.motion_raw = classify(self.motion, clip)
                        # Jangan hilangkan probabilitas latar dari penyebut.
                        second = sorted(ms.values())[-2]
                        lf = self.agent.cfg.light_penalty if light in ("GELAP", "TERLALU_TERANG") else 1.
                        # Rentang setelah dirata-ratakan menyaring getaran kamera.
                        min_span = {"HALO": .105, "AKU": .085}.get(best, .14)
                        if (best != MOTION_BG_LABEL and smooth_span(self.frames) >= min_span
                                and ms[best] * lf >= self.agent.cfg.motion_conf
                                and ms[best] - second >= self.agent.cfg.min_margin):
                            self.mode = "GERAK"
                            out = self.agent.step(ms, hand_score, light, now, motion=True)
                            if out["new_label"]:
                                self.frames.clear()
                                self.cooldown = now + .90
                                self.pause_until = now + .32
                            return out
            if self.disp >= (.105 if overlap else .28):
                self.pause_until = max(self.pause_until, now + .10)
        if (self.motion is not None and now >= self.pause_until
                and label in {"E", "MANTAP"} and self.agent.cand_n >= 16 and self.energy >= .20
                and self.span >= .10 and len(self.frames) < self.frames.maxlen):
            # Beri kesempatan klip yang baru dimulai mencapai panjang penuh.
            return self.agent.step(scores, hand_score, light, now, extra_frames=19)
        if now < self.pause_until:
            self.mode = "TRANSISI"
            scores = {"_MOVING": 0.}
        return self.agent.step(scores, hand_score, light, now, extra_frames=12 if overlap else 1)
