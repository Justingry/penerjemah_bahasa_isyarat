"""
Merekam data landmark per gestur ke CSV.
<<<<<<< HEAD
n / b       : pindah kelas gestur berikutnya / sebelumnya (sesuai urutan CLASSES)
=======
Tombol 1-9  : pilih kelas gestur (sesuai urutan CLASSES)
>>>>>>> origin/main
Spasi       : simpan satu sampel
c           : mulai/stop rekam otomatis (~10 sampel per detik)
q           : keluar
"""
import csv
import os
import time

import cv2
import mediapipe as mp
<<<<<<< HEAD
from mediapipe.tasks import python
from mediapipe.tasks.python import vision

from gesture_utils import N_FEATURES, build_features

CLASSES = [
    "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M",
    "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z",
    "OK", "MANTAP", "KURANG MANTAP",
]
BASE_DIR = os.path.dirname(os.path.abspath(__file__))
OUT_FILE = os.path.join(BASE_DIR, "data", "gestures.csv")
MODEL_PATH = os.path.join(BASE_DIR, "hand_landmarker.task")

HAND_CONNECTIONS = [
    (0, 1), (1, 2), (2, 3), (3, 4),
    (0, 5), (5, 6), (6, 7), (7, 8),
    (5, 9), (9, 10), (10, 11), (11, 12),
    (9, 13), (13, 14), (14, 15), (15, 16),
    (13, 17), (17, 18), (18, 19), (19, 20),
    (0, 17),
]


class _LandmarkListAdapter:
    def __init__(self, landmarks):
        self.landmark = landmarks


class _ClassificationItem:
    def __init__(self, label, score):
        self.label = label
        self.score = score


class _HandednessAdapter:
    def __init__(self, categories):
        self.classification = [
            _ClassificationItem(c.category_name, float(c.score)) for c in categories
        ]


def draw_landmarks(frame, lm):
    """Pengganti mp_draw.draw_landmarks untuk MediaPipe Tasks API."""
    h, w, _ = frame.shape
    for a, b in HAND_CONNECTIONS:
        p1, p2 = lm[a], lm[b]
        cv2.line(
            frame,
            (int(p1.x * w), int(p1.y * h)),
            (int(p2.x * w), int(p2.y * h)),
            (0, 255, 0),
            2,
        )
    for p in lm:
        cv2.circle(frame, (int(p.x * w), int(p.y * h)), 4, (0, 0, 255), -1)


def main():
    if not os.path.exists(MODEL_PATH):
        raise FileNotFoundError(f"File model tidak ditemukan: {MODEL_PATH}")

=======

from gesture_utils import build_features, N_FEATURES

CLASSES = ["A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M", "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z", "OK", "MANTAP", "KURANG MANTAP"]
OUT_FILE = os.path.join(os.path.dirname(__file__), "data", "gestures.csv")


def main():
>>>>>>> origin/main
    os.makedirs(os.path.dirname(OUT_FILE), exist_ok=True)
    counts = {c: 0 for c in CLASSES}
    if os.path.exists(OUT_FILE):
        with open(OUT_FILE, newline="") as rf:
            for row in list(csv.reader(rf))[1:]:
                if row and row[0] in counts:
                    counts[row[0]] += 1
<<<<<<< HEAD

=======
>>>>>>> origin/main
    new_file = not os.path.exists(OUT_FILE)
    f = open(OUT_FILE, "a", newline="")
    writer = csv.writer(f)
    if new_file:
<<<<<<< HEAD
        writer.writerow(["label"] + [f"f{i}" for i in range(N_FEATURES)])
=======
          writer.writerow(["label"] + [f"f{i}" for i in range(N_FEATURES)])
>>>>>>> origin/main

    cap = cv2.VideoCapture(0)
    if not cap.isOpened():
        raise RuntimeError("Webcam tidak bisa dibuka.")

<<<<<<< HEAD
    current, auto, last_auto = 0, False, 0.0

    options = vision.HandLandmarkerOptions(
        base_options=python.BaseOptions(model_asset_path=MODEL_PATH),
        num_hands=2,
        min_hand_detection_confidence=0.6,
        min_hand_presence_confidence=0.6,
        min_tracking_confidence=0.6,
    )

    with vision.HandLandmarker.create_from_options(options) as hands:
=======
    counts = {c: 0 for c in CLASSES}
    current, auto, last_auto = 0, False, 0.0
    mp_hands, mp_draw = mp.solutions.hands, mp.solutions.drawing_utils

    with mp_hands.Hands(max_num_hands=2, min_detection_confidence=0.6,
                        min_tracking_confidence=0.6) as hands:
>>>>>>> origin/main
        try:
            while True:
                ok, frame = cap.read()
                if not ok:
                    continue
                frame = cv2.flip(frame, 1)
<<<<<<< HEAD

                mp_img = mp.Image(
                    image_format=mp.ImageFormat.SRGB,
                    data=cv2.cvtColor(frame, cv2.COLOR_BGR2RGB),
                )
                res = hands.detect(mp_img)

                compat_landmarks = (
                    [_LandmarkListAdapter(lm) for lm in res.hand_landmarks]
                    if res.hand_landmarks else None
                )
                compat_handedness = (
                    [_HandednessAdapter(hd) for hd in res.handedness]
                    if res.handedness else None
                )

                vec, _ = build_features(compat_landmarks, compat_handedness)
                if res.hand_landmarks:
                    for lm in res.hand_landmarks:
                        draw_landmarks(frame, lm)
=======
                res = hands.process(cv2.cvtColor(frame, cv2.COLOR_BGR2RGB))

                vec, _ = build_features(res.multi_hand_landmarks, res.multi_handedness)
                if res.multi_hand_landmarks:
                    for hlm in res.multi_hand_landmarks:
                        mp_draw.draw_landmarks(frame, hlm, mp_hands.HAND_CONNECTIONS)
>>>>>>> origin/main

                key = cv2.waitKey(1) & 0xFF
                if key == ord("q"):
                    break
                if key == ord("c"):
                    auto = not auto
                if key == ord("n"):
                    current = (current + 1) % len(CLASSES)
                if key == ord("b"):
                    current = (current - 1) % len(CLASSES)

                now = time.time()
                want_save = (key == ord(" ")) or (auto and now - last_auto > 0.1)
                if want_save and vec is not None:
                    writer.writerow([CLASSES[current]] + [round(float(v), 5) for v in vec])
                    counts[CLASSES[current]] += 1
                    last_auto = now

<<<<<<< HEAD
                cv2.putText(
                    frame,
                    f"Kelas {current + 1}/{len(CLASSES)}: {CLASSES[current]}  "
                    f"({counts[CLASSES[current]]} sampel)  {'REC' if auto else ''}",
                    (10, 30),
                    cv2.FONT_HERSHEY_SIMPLEX,
                    0.7,
                    (0, 255, 0),
                    2,
                )
                cv2.putText(
                    frame,
                    "Tangan: "
                    + ("OK" if vec is not None else "tidak terdeteksi")
                    + f"   total: {sum(counts.values())}",
                    (10, 60),
                    cv2.FONT_HERSHEY_SIMPLEX,
                    0.6,
                    (255, 255, 255),
                    2,
                )
=======
                cv2.putText(frame, f"Kelas {current + 1}/{len(CLASSES)}: {CLASSES[current]}  "
                            f"({counts[CLASSES[current]]} sampel)  {'REC' if auto else ''}",
                            (10, 30), cv2.FONT_HERSHEY_SIMPLEX, 0.7, (0, 255, 0), 2)
                cv2.putText(frame, "Tangan: " + ("OK" if vec is not None else "tidak terdeteksi")
                                   + f"   total: {sum(counts.values())}",
                            (10, 60), cv2.FONT_HERSHEY_SIMPLEX, 0.6, (255, 255, 255), 2)
>>>>>>> origin/main
                cv2.imshow("Rekam Gestur", frame)
        finally:
            f.close()
            cap.release()
            cv2.destroyAllWindows()


if __name__ == "__main__":
    main()