"""Agen cerdas keputusan gestur (Issue #9). Logika murni, tanpa kamera."""
import time
from dataclasses import dataclass


@dataclass
class AgentConfig:
    conf_on: float = 0.70           # ambang naik: boleh mengunci label
    motion_conf: float = 0.66
    conf_off: float = 0.50          # ambang turun: label lama dilepas (histeresis)
    min_margin: float = 0.25        # selisih skor top-1 dan top-2
    confirm_frames: int = 5         # pengamatan berturut-turut
    min_hold_s: float = 0.32         # jeda minimum sebelum label boleh berganti
    hand_lost_s: float = 0.5        # tangan hilang selama ini -> HAND_LOST
    uncertain_s: float = 1.5        # ragu selama ini -> minta ulangi gestur
    light_penalty: float = 0.73      # pengali confidence saat cahaya buruk
    fallback_s: float = 5.0         # masalah berlangsung selama ini -> sarankan input manual
    neutral_label: str = "NETRAL"   # kelas pose netral (telapak terbuka / santai)
    neutral_conf: float = 0.55      # ambang probabilitas agar NETRAL langsung melepas kunci


MESSAGES = {
    "IDLE": "Tangan tidak terdeteksi, arahkan tangan ke kamera",
    "SEARCHING": "Membaca gestur...",
    "CONFIRMING": "Tahan gestur sebentar...",
    "CONFIRMED": "",
    "UNCERTAIN": "Gestur tidak jelas, ulangi dan perbaiki gestur",
    "CANCELLED": "Terjemahan dibatalkan",
}
LIGHT_MESSAGES = {
    "LIGHT_DARK": "Terlalu gelap, tambah cahaya",
    "LIGHT_BRIGHT": "Terlalu terang, kurangi cahaya",
}


class GestureAgent:
    def __init__(self, cfg=None):
        self.cfg = cfg or AgentConfig()
        self.locked, self.locked_at = None, 0.0
        self.cand, self.cand_n = None, 0
        self.last_seen = None
        self.low_since = None
        self.blocked = None
        self._cancel_flag = False
        self.problem_since = None
        self._now = 0.0

    def cancel(self):
        """Dipanggil saat pengguna membatalkan hasil terjemahan."""
        if self.locked:
            self.blocked = self.locked
        self.locked = None
        self.cand, self.cand_n, self.low_since = None, 0, None
        self._cancel_flag = True

    def release_lock(self):
        """Lepaskan kunci secara bersih setelah gestur gerakan (one-shot) selesai terkunci."""
        self.locked = None
        self.cand, self.cand_n = None, 0
        self.low_since = None
        self.blocked = None
        self.problem_since = None

    def _count(self, label):
        if label == self.cand:
            self.cand_n += 1
        else:
            self.cand, self.cand_n = label, 1

    def _out(self, status, label, conf, margin, new, warnings):
        if self._cancel_flag:
            status, self._cancel_flag = "CANCELLED", False
        light = [LIGHT_MESSAGES[w] for w in warnings if w in LIGHT_MESSAGES]
        msg = light[0] if light and status != "CONFIRMED" else MESSAGES[status]

        problem = status == "UNCERTAIN" or (bool(light) and status != "CONFIRMED")
        if problem:
            if self.problem_since is None:
                self.problem_since = self._now
        else:
            self.problem_since = None
        suggest = (self.problem_since is not None
                   and self._now - self.problem_since >= self.cfg.fallback_s)

        return {"status": status, "label": label, "new_label": new,
                "confidence": round(conf, 3), "margin": round(margin, 3),
                "warnings": warnings, "message": msg,
                "suggest_fallback": suggest}

    def step(self, scores, hand_score=1.0, light_state="CUKUP", now=None,
             motion=False, extra_frames=0):
        """scores: {label: probabilitas} dari klasifikasi, atau None/{} jika tangan tidak ada."""
        c = self.cfg
        now = time.time() if now is None else now
        self._now = now
        if self.last_seen is None:
            self.last_seen = now

        warnings = []
        if light_state == "GELAP":
            warnings.append("LIGHT_DARK")
        elif light_state == "TERLALU_TERANG":
            warnings.append("LIGHT_BRIGHT")
        lf = c.light_penalty if warnings else 1.0

        # (5) pelacakan terputus
        if self._cancel_flag:
            return self._out("CANCELLED", None, 0., 0., False, warnings)
        if not scores or hand_score <= 0:
            self.cand, self.cand_n = None, 0
            if now - self.last_seen >= c.hand_lost_s:
                self.locked = self.cand = self.blocked = None
                self.cand_n, self.low_since = 0, None
                return self._out("IDLE", None, 0.0, 0.0, False, warnings + ["HAND_LOST"])
            state = "CONFIRMED" if self.locked else "SEARCHING"
            return self._out(state, self.locked, 0.0, 0.0, False, warnings)
        self.last_seen = now

        ranked = sorted(scores.items(), key=lambda kv: kv[1], reverse=True)
        top, p1 = ranked[0]
        p2 = ranked[1][1] if len(ranked) > 1 else 0.0
        # hand_score adalah keyakinan sisi Left/Right, bukan mutu landmark.
        conf = p1 * lf
        margin = p1 - p2
        strong = conf >= (c.motion_conf if motion else c.conf_on) and margin >= c.min_margin
        required = c.confirm_frames + extra_frames

        # Pose netral: langsung lepaskan kunci lama tanpa menunggu uncertain_s (1,5 detik)
        if top == c.neutral_label and p1 >= c.neutral_conf:
            self.locked = self.cand = self.blocked = None
            self.cand_n, self.low_since, self.problem_since = 0, None, None
            return self._out("SEARCHING", None, conf, margin, False, warnings)
        if top == c.neutral_label:
            strong = False

        # (5) label yang baru dibatalkan tidak langsung dikunci lagi
        if self.blocked is not None:
            if top == self.blocked:
                return self._out("SEARCHING", None, conf, margin, False, warnings)
            self.blocked = None

        if motion and strong:
            # Dua jendela nyata berturut-turut. Jangan ulangi skor lama.
            self._count(top)
            if self.cand_n >= 2:
                self.release_lock()
                return self._out("CONFIRMED", top, conf, margin, True, warnings)
            return self._out("CONFIRMING", None, conf, margin, False, warnings)

        if self.locked:
            # (4) kestabilan: ganti label butuh ambang naik + N frame + jeda minimum
            if top != self.locked and strong and now - self.locked_at >= c.min_hold_s:
                self._count(top)
                if self.cand_n >= required:
                    self.locked, self.locked_at = top, now
                    self.cand, self.cand_n, self.low_since = None, 0, None
                    return self._out("CONFIRMED", self.locked, conf, margin, True, warnings)
            else:
                self.cand, self.cand_n = None, 0
            # label lama baru dilepas jika skornya turun di bawah ambang turun
            own = scores.get(self.locked, 0.0) * lf
            if own >= c.conf_off:
                self.low_since = None
            else:
                if self.low_since is None:
                    self.low_since = now
                if now - self.low_since >= c.uncertain_s:
                    self.locked, self.low_since = None, None
                    return self._out("UNCERTAIN", None, conf, margin, False,
                                     warnings + ["LOW_CONFIDENCE"])
            own_margin = own / lf - max((v for k, v in scores.items() if k != self.locked), default=0.)
            return self._out("CONFIRMED", self.locked, own, own_margin, False, warnings)

        # belum ada label terkunci
        if strong:
            self.low_since = None
            self._count(top)
            if self.cand_n >= required:
                self.locked, self.locked_at = top, now
                self.cand, self.cand_n = None, 0
                return self._out("CONFIRMED", self.locked, conf, margin, True, warnings)
            return self._out("CONFIRMING", None, conf, margin, False, warnings)

        self.cand, self.cand_n = None, 0
        if self.low_since is None:
            self.low_since = now
        if now - self.low_since >= c.uncertain_s:        # (5) gagal/ragu
            return self._out("UNCERTAIN", None, conf, margin, False,
                             warnings + ["LOW_CONFIDENCE"])
        return self._out("SEARCHING", None, conf, margin, False, warnings)