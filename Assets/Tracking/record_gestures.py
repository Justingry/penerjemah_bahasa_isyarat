"""
Merekam data landmark statis (gestures.csv) dan gerakan (motion_gestures.csv).
n / b       : pindah kelas berikutnya / sebelumnya
Spasi       : simpan 1 sampel statis / mulai rekam 1 klip gerakan (24 frame)
c           : mulai/stop rekam otomatis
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

from gesture_utils import (
    MOTION_CLASSES,
    MOTION_N_FEATURES,
    MOTION_SEQ_LEN,
    N_FEATURES,
    build_frame_state,
    build_motion_features,
)

CLASSES = [
    "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M",
    "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z",
    "OK", "MANTAP", "KURANG MANTAP", "NETRAL",
    "HALO", "PERKENALKAN", "NAMA", "AKU",
]
BASE_DIR = os.path.dirname(os.path.abspath(__file__))
OUT_FILE = os.path.join(BASE_DIR, "data", "gestures.csv")
MOTION_OUT_FILE = os.path.join(BASE_DIR, "data", "motion_gestures.csv")
MODEL_PATH = os.path.join(BASE_DIR, "hand_landmarker.task")

CAM_WIDTH = 640
CAM_HEIGHT = 480
MOTION_PREP_S = 0.6
MOTION_REPEAT_S = 1.2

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
    def __init__(self, label, score):
        self.classification = [_ClassificationItem(label, float(score))]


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


def draw_landmarks(frame, lm):
    """Gaya tracker klasik: kedua tangan hijau, titik merah, tanpa tulisan kiri/kanan."""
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


def _count_csv_labels(path, valid_classes):
    counts = {c: 0 for c in valid_classes}
    if os.path.exists(path):
        with open(path, newline="", encoding="utf-8") as rf:
            for row in list(csv.reader(rf))[1:]:
                if row and row[0] in counts:
                    counts[row[0]] += 1
    return counts


def main():
    if not os.path.exists(MODEL_PATH):
        raise FileNotFoundError(f"File model tidak ditemukan: {MODEL_PATH}")

    os.makedirs(os.path.dirname(OUT_FILE), exist_ok=True)
    static_counts = _count_csv_labels(OUT_FILE, CLASSES)
    motion_counts = _count_csv_labels(MOTION_OUT_FILE, CLASSES)

    new_static = not os.path.exists(OUT_FILE)
    f_static = open(OUT_FILE, "a", newline="", encoding="utf-8")
    w_static = csv.writer(f_static)
    if new_static:
        w_static.writerow(["label"] + [f"f{i}" for i in range(N_FEATURES)])
        f_static.flush()

    f_motion = None
    w_motion = None

    def save_motion_row(label, vec):
        nonlocal f_motion, w_motion
        if f_motion is None:
            new_motion = not os.path.exists(MOTION_OUT_FILE)
            f_motion = open(MOTION_OUT_FILE, "a", newline="", encoding="utf-8")
            w_motion = csv.writer(f_motion)
            if new_motion:
                w_motion.writerow(["label"] + [f"m{i}" for i in range(MOTION_N_FEATURES)])
                f_motion.flush()
        w_motion.writerow([label] + [round(float(v), 5) for v in vec])
        f_motion.flush()
        motion_counts[label] += 1

    cap = open_camera(0)

    current, auto, last_auto = 0, False, 0.0
    last_ts_ms = 0
    last_two_hands = None

    motion_state = "IDLE"
    motion_timer = 0.0
    motion_clip = []
    status_toast = ""
    toast_until = 0.0

    def reset_motion_rec():
        nonlocal motion_state, motion_clip
        motion_state = "IDLE"
        motion_clip = []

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
                n_hands = 0

                if res.hand_landmarks and res.handedness:
                    resolved = resolve_handedness(res.hand_landmarks, res.handedness)
                    compat_landmarks = []
                    compat_handedness = []
                    for raw_lm, (lbl, sc) in zip(res.hand_landmarks, resolved):
                        draw_landmarks(frame, raw_lm)
                        compat_landmarks.append(_LandmarkListAdapter(raw_lm))
                        compat_handedness.append(_HandednessAdapter(lbl, sc))

                    if len(compat_landmarks) == 2:
                        last_two_hands = (compat_landmarks, compat_handedness, now)
                    elif len(compat_landmarks) == 1 and last_two_hands is not None:
                        if now - last_two_hands[2] <= 0.18:
                            compat_landmarks, compat_handedness = (
                                last_two_hands[0],
                                last_two_hands[1],
                            )
                    n_hands = len(compat_landmarks)
                else:
                    last_two_hands = None

                vec, hand_score, frame_state = build_frame_state(
                    compat_landmarks, compat_handedness
                )

                cur_label = CLASSES[current]
                is_motion = cur_label in MOTION_CLASSES

                key = cv2.waitKey(1) & 0xFF
                if key == ord("q"):
                    break
                if key == ord("n"):
                    current = (current + 1) % len(CLASSES)
                    auto = False
                    reset_motion_rec()
                elif key == ord("b"):
                    current = (current - 1) % len(CLASSES)
                    auto = False
                    reset_motion_rec()
                elif key == ord("c"):
                    auto = not auto
                    if not auto:
                        reset_motion_rec()
                    elif is_motion and motion_state == "IDLE":
                        motion_state = "PREP"
                        motion_timer = now
                        motion_clip = []
                elif key == ord(" "):
                    if is_motion and motion_state in ("IDLE", "COOLDOWN"):
                        motion_state = "PREP"
                        motion_timer = now
                        motion_clip = []

                cur_label = CLASSES[current]
                is_motion = cur_label in MOTION_CLASSES

                if not is_motion:
                    want_save = (key == ord(" ")) or (auto and now - last_auto >= 0.10)
                    if want_save and vec is not None:
                        w_static.writerow([cur_label] + [round(float(v), 5) for v in vec])
                        f_static.flush()
                        static_counts[cur_label] += 1
                        last_auto = now
                else:
                    if motion_state == "PREP":
                        if now - motion_timer >= MOTION_PREP_S:
                            motion_state = "CAPTURING"
                            motion_clip = []
                    elif motion_state == "CAPTURING":
                        motion_clip.append(frame_state)
                        if len(motion_clip) >= MOTION_SEQ_LEN:
                            m_vec, m_energy, valid_ratio = build_motion_features(motion_clip)
                            if m_vec is not None and valid_ratio >= 0.55:
                                save_motion_row(cur_label, m_vec)
                                status_toast = (
                                    f"Tersimpan klip #{motion_counts[cur_label]} "
                                    f"(energi={m_energy:.2f})"
                                )
                            else:
                                status_toast = "Klip gagal: tangan terlalu sering hilang!"
                            toast_until = now + 1.4
                            motion_clip = []
                            if auto:
                                motion_state = "COOLDOWN"
                                motion_timer = now
                            else:
                                motion_state = "IDLE"
                    elif motion_state == "COOLDOWN":
                        if not auto:
                            motion_state = "IDLE"
                        elif now - motion_timer >= MOTION_REPEAT_S:
                            motion_state = "PREP"
                            motion_timer = now

                cv2.rectangle(frame, (0, 0), (frame.shape[1], 112), (20, 20, 20), -1)
                mode_tag = "[GERAKAN]" if is_motion else "[STATIS]"
                cur_count = motion_counts[cur_label] if is_motion else static_counts[cur_label]
                unit = "klip" if is_motion else "sampel"
                rec_active = (motion_state == "CAPTURING") or (not is_motion and auto)
                header_color = (0, 0, 255) if rec_active else ((0, 215, 255) if is_motion else (0, 255, 0))

                cv2.putText(
                    frame,
                    f"{mode_tag} {current + 1}/{len(CLASSES)}: {cur_label}  "
                    f"({cur_count} {unit})  {'[AUTO]' if auto else ''}",
                    (10, 28),
                    cv2.FONT_HERSHEY_SIMPLEX,
                    0.66,
                    header_color,
                    2,
                )
                hand_info = (
                    f"{n_hands} tangan (score={hand_score:.2f})"
                    if vec is not None
                    else "tidak terdeteksi"
                )
                cv2.putText(
                    frame,
                    f"Tangan: {hand_info}",
                    (10, 56),
                    cv2.FONT_HERSHEY_SIMPLEX,
                    0.54,
                    (255, 255, 255) if vec is not None else (0, 140, 255),
                    2,
                )

                if is_motion and motion_state == "PREP":
                    rem = max(0.0, MOTION_PREP_S - (now - motion_timer))
                    cv2.putText(
                        frame,
                        f"SIAPKAN POSISI AWAL... ({rem:.1f}s)",
                        (10, 82),
                        cv2.FONT_HERSHEY_SIMPLEX,
                        0.6,
                        (0, 255, 255),
                        2,
                    )
                elif is_motion and motion_state == "CAPTURING":
                    prog = len(motion_clip) / float(MOTION_SEQ_LEN)
                    cv2.putText(
                        frame,
                        f"PERAGAKAN GERAKAN! {len(motion_clip)}/{MOTION_SEQ_LEN}",
                        (10, 82),
                        cv2.FONT_HERSHEY_SIMPLEX,
                        0.6,
                        (0, 0, 255),
                        2,
                    )
                    bar_w = int((frame.shape[1] - 20) * prog)
                    cv2.rectangle(frame, (10, 88), (frame.shape[1] - 10, 96), (70, 70, 70), -1)
                    cv2.rectangle(frame, (10, 88), (10 + bar_w, 96), (0, 0, 255), -1)
                elif is_motion and motion_state == "COOLDOWN":
                    rem = max(0.0, MOTION_REPEAT_S - (now - motion_timer))
                    cv2.putText(
                        frame,
                        f"Jeda klip berikutnya... ({rem:.1f}s) | {status_toast}",
                        (10, 82),
                        cv2.FONT_HERSHEY_SIMPLEX,
                        0.52,
                        (0, 255, 160),
                        2,
                    )
                elif now < toast_until and status_toast:
                    cv2.putText(
                        frame,
                        status_toast,
                        (10, 82),
                        cv2.FONT_HERSHEY_SIMPLEX,
                        0.56,
                        (0, 255, 160),
                        2,
                    )

                cv2.putText(
                    frame,
                    "[n/b] Kelas   [Spasi] Rekam 1x   [c] Auto   [q] Keluar",
                    (10, 106),
                    cv2.FONT_HERSHEY_SIMPLEX,
                    0.48,
                    (185, 185, 185),
                    1,
                )
                cv2.imshow("Rekam Gestur", frame)
        finally:
            f_static.close()
            if f_motion is not None:
                f_motion.close()
            cap.release()
            cv2.destroyAllWindows()


if __name__ == "__main__":
    main()