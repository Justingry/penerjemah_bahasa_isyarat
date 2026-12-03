"""
Merekam data landmark per gestur ke CSV.
Tombol 1-9  : pilih kelas gestur (sesuai urutan CLASSES)
Spasi       : simpan satu sampel
c           : mulai/stop rekam otomatis (~10 sampel per detik)
q           : keluar
"""
import csv
import os
import time

import cv2
import mediapipe as mp

from gesture_utils import normalize_landmarks

# GANTI dengan 4+ kelas gestur yang sudah kalian tentukan
CLASSES = ["kelas_1", "kelas_2", "kelas_3", "kelas_4"]
OUT_FILE = os.path.join(os.path.dirname(__file__), "data", "gestures.csv")


def main():
    os.makedirs(os.path.dirname(OUT_FILE), exist_ok=True)
    new_file = not os.path.exists(OUT_FILE)
    f = open(OUT_FILE, "a", newline="")
    writer = csv.writer(f)
    if new_file:
        writer.writerow(["label"] + [f"{a}{i}" for i in range(21) for a in "xyz"])

    cap = cv2.VideoCapture(0)
    if not cap.isOpened():
        raise RuntimeError("Webcam tidak bisa dibuka.")

    counts = {c: 0 for c in CLASSES}
    current, auto, last_auto = 0, False, 0.0
    mp_hands, mp_draw = mp.solutions.hands, mp.solutions.drawing_utils

    with mp_hands.Hands(max_num_hands=1, min_detection_confidence=0.6,
                        min_tracking_confidence=0.6) as hands:
        try:
            while True:
                ok, frame = cap.read()
                if not ok:
                    continue
                frame = cv2.flip(frame, 1)
                res = hands.process(cv2.cvtColor(frame, cv2.COLOR_BGR2RGB))

                vec = None
                if res.multi_hand_landmarks:
                    hlm = res.multi_hand_landmarks[0]
                    label = res.multi_handedness[0].classification[0].label
                    vec = normalize_landmarks(hlm.landmark, label)
                    mp_draw.draw_landmarks(frame, hlm, mp_hands.HAND_CONNECTIONS)

                key = cv2.waitKey(1) & 0xFF
                if key == ord("q"):
                    break
                if key == ord("c"):
                    auto = not auto
                if ord("1") <= key <= ord("9") and key - ord("1") < len(CLASSES):
                    current = key - ord("1")

                now = time.time()
                want_save = (key == ord(" ")) or (auto and now - last_auto > 0.1)
                if want_save and vec is not None:
                    writer.writerow([CLASSES[current]] + [round(float(v), 5) for v in vec])
                    counts[CLASSES[current]] += 1
                    last_auto = now

                cv2.putText(frame, f"Kelas: [{current + 1}] {CLASSES[current]}  {'REC' if auto else ''}",
                            (10, 30), cv2.FONT_HERSHEY_SIMPLEX, 0.7, (0, 255, 0), 2)
                cv2.putText(frame, "Tangan: " + ("OK" if vec is not None else "tidak terdeteksi"),
                            (10, 60), cv2.FONT_HERSHEY_SIMPLEX, 0.6, (255, 255, 255), 2)
                cv2.putText(frame, " | ".join(f"{c}:{n}" for c, n in counts.items()),
                            (10, 90), cv2.FONT_HERSHEY_SIMPLEX, 0.5, (255, 255, 0), 1)
                cv2.imshow("Rekam Gestur", frame)
        finally:
            f.close()
            cap.release()
            cv2.destroyAllWindows()


if __name__ == "__main__":
    main()