"""Kamera -> MediaPipe (VIDEO mode + Adaptive Smoothing) -> klasifikasi -> GestureAgent -> UDP ke Unity.
Port 5052: JSON keputusan agen + hand_pos.
Port 5053: terima perintah "CANCEL" dari Unity.
Port 5054: stream video JPEG (+ garis tracking tangan) ke WebcamBackground Unity tanpa OBS.
Tombol (jika jendela OpenCV aktif): x = batalkan label, q = keluar."""
import json
import os
import socket
import time

import cv2
import joblib
import mediapipe as mp
import numpy as np
from mediapipe.tasks import python
from mediapipe.tasks.python import vision

from gesture_agent import GestureAgent
from gesture_utils import N_FEATURES, build_features
from hand_lightning import LightingAgent

BASE = os.path.dirname(os.path.abspath(__file__))
MODEL = os.path.join(BASE, "model", "gesture_model.joblib")
LANDMARKER = os.path.join(BASE, "hand_landmarker.task")
UNITY_ADDR = ("127.0.0.1", 5052)
LISTEN_ADDR = ("127.0.0.1", 5053)
VIDEO_ADDR = ("127.0.0.1", 5054)

CAM_WIDTH = 640
CAM_HEIGHT = 480
STREAM_VIDEO_TO_UNITY = True
DRAW_LANDMARKS_ON_STREAM = True  # Tampilkan garis tracking tangan pada kamera di Unity
SHOW_PREVIEW = True              # Ubah ke False jika ingin lebih ringan saat jalan bersama Unity

HAND_CONNECTIONS = [
    (0, 1), (1, 2), (2, 3), (3, 4),
    (0, 5), (5, 6), (6, 7), (7, 8),
    (5, 9), (9, 10), (10, 11), (11, 12),
    (9, 13), (13, 14), (14, 15), (15, 16),
    (13, 17), (17, 18), (18, 19), (19, 20),
    (0, 17),
]


class _Point:
    __slots__ = ("x", "y", "z")

    def __init__(self, x, y, z):
        self.x = float(x)
        self.y = float(y)
        self.z = float(z)


class _LandmarkListAdapter:
    def __init__(self, landmarks):
        self.landmark = landmarks


class _ClassificationItem:
    def __init__(self, label, score):
        self.label = label
        self.score = score


class _HandednessAdapter:
    def __init__(self, label, score):
        self.classification = [_ClassificationItem(label, float(score))]


class LandmarkSmoother:
    """Adaptive EMA per tangan: halus saat tangan diam, responsif saat tangan bergerak cepat."""

    def __init__(self, min_alpha=0.30, max_alpha=0.85, reset_after_s=0.25, snap_dist=0.14):
        self.min_alpha = min_alpha
        self.max_alpha = max_alpha
        self.reset_after_s = reset_after_s
        self.snap_dist = snap_dist
        self._prev = {}
        self._last_t = {}

    def smooth(self, label, raw_landmarks, now):
        pts = np.array([[p.x, p.y, p.z] for p in raw_landmarks], dtype=np.float32)
        prev = self._prev.get(label)
        last_t = self._last_t.get(label, 0.0)

        if prev is None or (now - last_t) > self.reset_after_s:
            smoothed = pts
        else:
            move = float(np.mean(np.linalg.norm(pts[:, :2] - prev[:, :2], axis=1)))
            if move >= self.snap_dist:
                smoothed = pts
            else:
                alpha = min(self.max_alpha, max(self.min_alpha, move * 12.0))
                smoothed = alpha * pts + (1.0 - alpha) * prev

        self._prev[label] = smoothed
        self._last_t[label] = now
        return [_Point(p[0], p[1], p[2]) for p in smoothed]


def open_camera(index=0):
    """Buka webcam dengan latensi rendah (DSHOW di Windows, fallback ke backend default)."""
    cap = cv2.VideoCapture(index, cv2.CAP_DSHOW)
    if not cap.isOpened():
        cap.release()
        cap = cv2.VideoCapture(index)
    if not cap.isOpened():
        raise RuntimeError("Webcam tidak bisa dibuka.")

    cap.set(cv2.CAP_PROP_FRAME_WIDTH, CAM_WIDTH)
    cap.set(cv2.CAP_PROP_FRAME_HEIGHT, CAM_HEIGHT)
    cap.set(cv2.CAP_PROP_FPS, 30)
    cap.set(cv2.CAP_PROP_BUFFERSIZE, 1)
    return cap


def resolve_handedness(hand_landmarks, handedness_list):
    """Perbaiki bentrok jika 2 tangan terdeteksi dengan label sama (keduanya Left / Right)."""
    resolved = [(hd[0].category_name, float(hd[0].score)) for hd in handedness_list]
    if len(resolved) == 2 and resolved[0][0] == resolved[1][0]:
        if hand_landmarks[0][0].x < hand_landmarks[1][0].x:
            resolved = [("Right", resolved[0][1]), ("Left", resolved[1][1])]
        else:
            resolved = [("Left", resolved[0][1]), ("Right", resolved[1][1])]
    return resolved


def draw_landmarks(frame, lm, label=""):
    h, w, _ = frame.shape
    color_line = (0, 255, 0) if label == "Left" else (255, 200, 0)
    for a, b in HAND_CONNECTIONS:
        p1, p2 = lm[a], lm[b]
        cv2.line(
            frame,
            (int(p1.x * w), int(p1.y * h)),
            (int(p2.x * w), int(p2.y * h)),
            color_line,
            2,
        )
    for p in lm:
        cv2.circle(frame, (int(p.x * w), int(p.y * h)), 4, (0, 0, 255), -1)
    if label:
        wx, wy = int(lm[0].x * w), int(lm[0].y * h)
        cv2.putText(
            frame,
            label[0],
            (wx - 10, wy + 20),
            cv2.FONT_HERSHEY_SIMPLEX,
            0.7,
            color_line,
            2,
        )


def main():
    if not os.path.exists(MODEL):
        raise FileNotFoundError(f"Model belum ada: {MODEL}. Jalankan train_gestures.py dulu.")
    if not os.path.exists(LANDMARKER):
        raise FileNotFoundError(f"File MediaPipe tidak ditemukan: {LANDMARKER}")

    model = joblib.load(MODEL)
    if model.n_features_in_ != N_FEATURES:
        raise RuntimeError(
            f"Model dilatih dengan {model.n_features_in_} fitur, kode sekarang {N_FEATURES}. "
            "Rekam ulang data dan jalankan train_gestures.py."
        )

    cap = open_camera(0)

    tx = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    rx = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    rx.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    try:
        rx.bind(LISTEN_ADDR)
        rx.setblocking(False)
    except OSError as e:
        print(
            f"[PERINGATAN] Port {LISTEN_ADDR[1]} sedang dipakai proses lain ({e}). "
            "Penerimaan CANCEL dari Unity dinonaktifkan sementara; tombol 'x' tetap aktif."
        )
        rx.close()
        rx = None

    agent, light_agent = GestureAgent(), LightingAgent()
    smoother = LandmarkSmoother()

    options = vision.HandLandmarkerOptions(
        base_options=python.BaseOptions(model_asset_path=LANDMARKER),
        running_mode=vision.RunningMode.VIDEO,
        num_hands=2,
        min_hand_detection_confidence=0.35,
        min_hand_presence_confidence=0.35,
        min_tracking_confidence=0.35,
    )

    last_ts_ms = 0
    last_two_hands = None

    print(
        "Pipeline aktif. Kirim data ke Unity port 5052 & video ke port 5054. "
        "Tekan 'q' (atau Ctrl+C) untuk keluar."
    )

    try:
        with vision.HandLandmarker.create_from_options(options) as hands:
            while True:
                ok, frame = cap.read()
                if not ok:
                    continue
                frame = cv2.flip(frame, 1)

                # Evaluasi cahaya dan deteksi tangan pada frame asli sebelum digambar skeleton
                light = light_agent.update(frame)

                rgb = np.ascontiguousarray(cv2.cvtColor(frame, cv2.COLOR_BGR2RGB))
                mp_img = mp.Image(image_format=mp.ImageFormat.SRGB, data=rgb)

                now = time.monotonic()
                ts_ms = max(last_ts_ms + 1, int(now * 1000))
                last_ts_ms = ts_ms
                res = hands.detect_for_video(mp_img, ts_ms)

                compat_landmarks = None
                compat_handedness = None
                hand_pos = None
<<<<<<< HEAD
=======
=======
<<<<<<< HEAD
                hand_pos = None
=======
>>>>>>> origin/main
>>>>>>> main
>>>>>>> main
                if res.hand_landmarks and res.handedness:
                    resolved = resolve_handedness(res.hand_landmarks, res.handedness)
                    compat_landmarks = []
                    compat_handedness = []
                    for raw_lm, (lbl, sc) in zip(res.hand_landmarks, resolved):
                        smooth_lm = smoother.smooth(lbl, raw_lm, now)
                        compat_landmarks.append(_LandmarkListAdapter(smooth_lm))
                        compat_handedness.append(_HandednessAdapter(lbl, sc))
                        if SHOW_PREVIEW or DRAW_LANDMARKS_ON_STREAM:
                            draw_landmarks(frame, smooth_lm, lbl)

                    if len(compat_landmarks) == 2:
                        last_two_hands = (compat_landmarks, compat_handedness, now)
                    elif len(compat_landmarks) == 1 and last_two_hands is not None:
                        if now - last_two_hands[2] <= 0.18:
                            compat_landmarks, compat_handedness = (
                                last_two_hands[0],
                                last_two_hands[1],
                            )

                    anchor = compat_landmarks[0].landmark[9]
                    hand_pos = [round(float(anchor.x), 4), round(float(anchor.y), 4)]

                    anchor = compat_landmarks[0].landmark[9] 
                    hand_pos = [round(float(anchor.x), 4), round(float(anchor.y), 4)]

                else:
                    last_two_hands = None

                # Kirim frame kamera + garis tracking tangan (tanpa teks OpenCV) ke Unity
                if STREAM_VIDEO_TO_UNITY:
                    small = cv2.resize(frame, (480, 360))
                    ok_jpg, buf = cv2.imencode(
                        ".jpg", small, [int(cv2.IMWRITE_JPEG_QUALITY), 60]
                    )
                    if ok_jpg and len(buf) < 60000:
                        tx.sendto(buf.tobytes(), VIDEO_ADDR)

                vec, hand_score = build_features(compat_landmarks, compat_handedness)
                scores = None
                raw_top = "-"
                if vec is not None:
                    proba = model.predict_proba([vec])[0]
                    scores = {c: float(p) for c, p in zip(model.classes_, proba)}
                    best_c = max(scores, key=scores.get)
                    raw_top = f"{best_c} ({scores[best_c]:.2f})"

                if rx is not None:
                    try:
                        data, _ = rx.recvfrom(1024)
                        if data.decode().strip().upper() == "CANCEL":
                            agent.cancel()
                    except (BlockingIOError, ConnectionResetError):
                        pass

                out = agent.step(scores, hand_score, light["state"])
                out["lighting"] = light
                out["hand_pos"] = hand_pos
                tx.sendto(json.dumps(out).encode("utf-8"), UNITY_ADDR)

                if SHOW_PREVIEW:
                    n_hands = len(res.hand_landmarks) if res.hand_landmarks else 0
                    lines = [
                        f"Status: {out['status']}  Label: {out['label']}  |  Tangan: {n_hands} (hScore: {hand_score:.2f})",
                        f"Raw: {raw_top}  |  Conf: {out['confidence']}  Margin: {out['margin']}",
                        out["message"] or " ",
                        "Saran: pakai input manual" if out.get("suggest_fallback") else " ",
                    ]
                    for i, t in enumerate(lines):
                        cv2.putText(
                            frame,
                            t,
                            (10, 30 + 28 * i),
                            cv2.FONT_HERSHEY_SIMPLEX,
                            0.6,
                            (0, 255, 0),
                            2,
                        )
                    cv2.imshow("Penerjemah Bahasa Isyarat", frame)

                    key = cv2.waitKey(1) & 0xFF
                    if key == ord("q"):
                        break
                    if key == ord("x"):
                        agent.cancel()
    except KeyboardInterrupt:
        pass
    finally:
        cap.release()
        tx.close()
        if rx is not None:
            rx.close()
        cv2.destroyAllWindows()


if __name__ == "__main__":
    main()