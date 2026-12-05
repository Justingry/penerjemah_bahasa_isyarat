<<<<<<< HEAD
"""Kamera -> MediaPipe (Tasks API) -> klasifikasi -> GestureAgent -> UDP ke Unity.
=======
"""Kamera -> MediaPipe -> klasifikasi -> GestureAgent -> UDP ke Unity.
>>>>>>> origin/main
Tombol: x = batalkan label, q = keluar. Unity juga bisa kirim "CANCEL" ke port 5053."""
import json
import os
import socket

import cv2
import joblib
import mediapipe as mp
<<<<<<< HEAD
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

=======

from gesture_agent import GestureAgent
from gesture_utils import build_features
from hand_lightning import LightingAgent

BASE = os.path.dirname(__file__)
MODEL = os.path.join(BASE, "model", "gesture_model.joblib")
UNITY_ADDR = ("127.0.0.1", 5052)
LISTEN_ADDR = ("127.0.0.1", 5053)


def main():
    model = joblib.load(MODEL)
    from gesture_utils import N_FEATURES
    if model.n_features_in_ != N_FEATURES:
        raise RuntimeError(
            f"Model dilatih dengan {model.n_features_in_} fitur, kode sekarang {N_FEATURES}. "
            "Rekam ulang data dan jalankan train_gestures.py.")
>>>>>>> origin/main
    cap = cv2.VideoCapture(0)
    if not cap.isOpened():
        raise RuntimeError("Webcam tidak bisa dibuka.")

    tx = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    rx = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    rx.bind(LISTEN_ADDR)
    rx.setblocking(False)

    agent, light_agent = GestureAgent(), LightingAgent()
<<<<<<< HEAD

    options = vision.HandLandmarkerOptions(
        base_options=python.BaseOptions(model_asset_path=LANDMARKER),
        num_hands=2,
        min_hand_detection_confidence=0.6,
        min_hand_presence_confidence=0.6,
        min_tracking_confidence=0.6,
    )

    with vision.HandLandmarker.create_from_options(options) as hands:
=======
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
                light = light_agent.update(frame)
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

                vec, hand_score = build_features(compat_landmarks, compat_handedness)
=======
                res = hands.process(cv2.cvtColor(frame, cv2.COLOR_BGR2RGB))

                vec, hand_score = build_features(res.multi_hand_landmarks, res.multi_handedness)
>>>>>>> origin/main
                scores = None
                if vec is not None:
                    proba = model.predict_proba([vec])[0]
                    scores = {c: float(p) for c, p in zip(model.classes_, proba)}
<<<<<<< HEAD
                    for lm in res.hand_landmarks:
                        draw_landmarks(frame, lm)

                try:  # pesan CANCEL dari Unity
=======
                    for hlm in res.multi_hand_landmarks:
                        mp_draw.draw_landmarks(frame, hlm, mp_hands.HAND_CONNECTIONS)

                try:                                   # pesan CANCEL dari Unity
>>>>>>> origin/main
                    data, _ = rx.recvfrom(1024)
                    if data.decode().strip().upper() == "CANCEL":
                        agent.cancel()
                except (BlockingIOError, ConnectionResetError):
                    pass

                key = cv2.waitKey(1) & 0xFF
                if key == ord("q"):
                    break
                if key == ord("x"):
                    agent.cancel()

                out = agent.step(scores, hand_score, light["state"])
                out["lighting"] = light
                tx.sendto(json.dumps(out).encode("utf-8"), UNITY_ADDR)

<<<<<<< HEAD
                lines = [
                    f"Status: {out['status']}  Label: {out['label']}",
                    f"Conf: {out['confidence']}  Margin: {out['margin']}",
                    out["message"] or " ",
                    "Saran: pakai input manual" if out.get("suggest_fallback") else " ",
                ]
                for i, t in enumerate(lines):
                    cv2.putText(
                        frame,
                        t,
                        (10, 30 + 28 * i),
                        cv2.FONT_HERSHEY_SIMPLEX,
                        0.65,
                        (0, 255, 0),
                        2,
                    )
=======
                lines = [f"Status: {out['status']}  Label: {out['label']}",
                         f"Conf: {out['confidence']}  Margin: {out['margin']}",
                         out["message"] or " ",
                         "Saran: pakai input manual" if out["suggest_fallback"] else " "]
                for i, t in enumerate(lines):
                    cv2.putText(frame, t, (10, 30 + 28 * i), cv2.FONT_HERSHEY_SIMPLEX,
                                0.65, (0, 255, 0), 2)
>>>>>>> origin/main
                cv2.imshow("Penerjemah Bahasa Isyarat", frame)
        finally:
            cap.release()
            tx.close()
            rx.close()
            cv2.destroyAllWindows()


if __name__ == "__main__":
    main()