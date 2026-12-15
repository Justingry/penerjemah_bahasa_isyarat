"""
Merekam data landmark per gestur ke CSV (stabil dengan MediaPipe VIDEO mode).
n / b       : pindah kelas gestur berikutnya / sebelumnya (otomatis matikan REC)
Spasi       : simpan satu sampel
c           : mulai/stop rekam otomatis (~10 sampel per detik)
q           : keluar
"""
import csv
import os
import time

import cv2
import mediapipe as mp
import numpy as np
from mediapipe.tasks import python
from mediapipe.tasks.python import vision

from gesture_utils import N_FEATURES, build_features

CLASSES = [
    "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M",
    "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z",
<<<<<<< HEAD
    "OK", "MANTAP", "KURANG MANTAP", "NETRAL",
=======
    "OK", "MANTAP", "KURANG MANTAP", "NETRAL"
>>>>>>> main
]
BASE_DIR = os.path.dirname(os.path.abspath(__file__))
OUT_FILE = os.path.join(BASE_DIR, "data", "gestures.csv")
MODEL_PATH = os.path.join(BASE_DIR, "hand_landmarker.task")

CAM_WIDTH = 640
CAM_HEIGHT = 480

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
    """Adaptive EMA per tangan: halus saat tangan diam, responsif saat bergerak."""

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
    """Buka webcam dengan latensi rendah (DSHOW di Windows, fallback ke default)."""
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
    """Gambar kerangka tangan dengan warna berbeda untuk kiri (hijau) & kanan (biru muda)."""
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
    if not os.path.exists(MODEL_PATH):
        raise FileNotFoundError(f"File model tidak ditemukan: {MODEL_PATH}")

    os.makedirs(os.path.dirname(OUT_FILE), exist_ok=True)
    counts = {c: 0 for c in CLASSES}
    if os.path.exists(OUT_FILE):
        with open(OUT_FILE, newline="", encoding="utf-8") as rf:
            for row in list(csv.reader(rf))[1:]:
                if row and row[0] in counts:
                    counts[row[0]] += 1

    new_file = not os.path.exists(OUT_FILE)
    f = open(OUT_FILE, "a", newline="", encoding="utf-8")
    writer = csv.writer(f)
    if new_file:
        writer.writerow(["label"] + [f"f{i}" for i in range(N_FEATURES)])
        f.flush()

    cap = open_camera(0)
    smoother = LandmarkSmoother()

    current, auto, last_auto = 0, False, 0.0
    last_ts_ms = 0
    last_two_hands = None

    options = vision.HandLandmarkerOptions(
        base_options=python.BaseOptions(model_asset_path=MODEL_PATH),
        running_mode=vision.RunningMode.VIDEO,
        num_hands=2,
        min_hand_detection_confidence=0.35,
        min_hand_presence_confidence=0.35,
        min_tracking_confidence=0.35,
    )

    with vision.HandLandmarker.create_from_options(options) as hands:
        try:
            while True:
                ok, frame = cap.read()
                if not ok:
                    continue
                frame = cv2.flip(frame, 1)

                rgb = np.ascontiguousarray(cv2.cvtColor(frame, cv2.COLOR_BGR2RGB))
                mp_img = mp.Image(image_format=mp.ImageFormat.SRGB, data=rgb)

                now = time.monotonic()
                ts_ms = max(last_ts_ms + 1, int(now * 1000))
                last_ts_ms = ts_ms
                res = hands.detect_for_video(mp_img, ts_ms)

                compat_landmarks = None
                compat_handedness = None
                detected_labels = []

                if res.hand_landmarks and res.handedness:
                    resolved = resolve_handedness(res.hand_landmarks, res.handedness)
                    compat_landmarks = []
                    compat_handedness = []
                    for raw_lm, (lbl, sc) in zip(res.hand_landmarks, resolved):
                        smooth_lm = smoother.smooth(lbl, raw_lm, now)
                        compat_landmarks.append(_LandmarkListAdapter(smooth_lm))
                        compat_handedness.append(_HandednessAdapter(lbl, sc))
                        detected_labels.append(lbl[0])
                        draw_landmarks(frame, smooth_lm, lbl)

                    if len(compat_landmarks) == 2:
                        last_two_hands = (compat_landmarks, compat_handedness, now)
                    elif len(compat_landmarks) == 1 and last_two_hands is not None:
                        if now - last_two_hands[2] <= 0.18:
                            compat_landmarks, compat_handedness = (
                                last_two_hands[0],
                                last_two_hands[1],
                            )
                            detected_labels = ["L", "R"]
                else:
                    last_two_hands = None

                vec, hand_score = build_features(compat_landmarks, compat_handedness)

                key = cv2.waitKey(1) & 0xFF
                if key == ord("q"):
                    break
                if key == ord("c"):
                    auto = not auto
                if key == ord("n"):
                    current = (current + 1) % len(CLASSES)
                    auto = False
                if key == ord("b"):
                    current = (current - 1) % len(CLASSES)
                    auto = False

                want_save = (key == ord(" ")) or (auto and now - last_auto >= 0.10)
                if want_save and vec is not None:
                    writer.writerow([CLASSES[current]] + [round(float(v), 5) for v in vec])
                    f.flush()
                    counts[CLASSES[current]] += 1
                    last_auto = now

                # Panel informasi di bagian atas agar tulisan jelas terbaca
                cv2.rectangle(frame, (0, 0), (frame.shape[1], 88), (20, 20, 20), -1)
                rec_color = (0, 0, 255) if auto else (0, 255, 0)
                cv2.putText(
                    frame,
                    f"Kelas {current + 1}/{len(CLASSES)}: {CLASSES[current]}  "
                    f"({counts[CLASSES[current]]} sampel)  {'[REC]' if auto else ''}",
                    (10, 30),
                    cv2.FONT_HERSHEY_SIMPLEX,
                    0.7,
                    rec_color,
                    2,
                )
                hand_info = (
                    f"{len(detected_labels)} tangan ({'+'.join(detected_labels)}, score={hand_score:.2f})"
                    if vec is not None
                    else "tidak terdeteksi"
                )
                cv2.putText(
                    frame,
                    f"Tangan: {hand_info}  |  Total: {sum(counts.values())}",
                    (10, 58),
                    cv2.FONT_HERSHEY_SIMPLEX,
                    0.55,
                    (255, 255, 255) if vec is not None else (0, 140, 255),
                    2,
                )
                cv2.putText(
                    frame,
                    "[n/b] Ganti kelas   [c] Auto-REC   [Spasi] 1 sampel   [q] Keluar",
                    (10, 80),
                    cv2.FONT_HERSHEY_SIMPLEX,
                    0.48,
                    (180, 180, 180),
                    1,
                )
                cv2.imshow("Rekam Gestur", frame)
        finally:
            f.close()
            cap.release()
            cv2.destroyAllWindows()


if __name__ == "__main__":
    main()