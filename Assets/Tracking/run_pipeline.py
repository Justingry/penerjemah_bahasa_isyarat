"""Kamera -> MediaPipe -> klasifikasi -> GestureAgent -> UDP ke Unity.
Tombol: x = batalkan label, q = keluar. Unity juga bisa kirim "CANCEL" ke port 5053."""
import json
import os
import socket

import cv2
import joblib
import mediapipe as mp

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
    cap = cv2.VideoCapture(0)
    if not cap.isOpened():
        raise RuntimeError("Webcam tidak bisa dibuka.")

    tx = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    rx = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    rx.bind(LISTEN_ADDR)
    rx.setblocking(False)

    agent, light_agent = GestureAgent(), LightingAgent()
    mp_hands, mp_draw = mp.solutions.hands, mp.solutions.drawing_utils

    with mp_hands.Hands(max_num_hands=2, min_detection_confidence=0.6,
                        min_tracking_confidence=0.6) as hands:
        try:
            while True:
                ok, frame = cap.read()
                if not ok:
                    continue
                frame = cv2.flip(frame, 1)
                light = light_agent.update(frame)
                res = hands.process(cv2.cvtColor(frame, cv2.COLOR_BGR2RGB))

                vec, hand_score = build_features(res.multi_hand_landmarks, res.multi_handedness)
                scores = None
                if vec is not None:
                    proba = model.predict_proba([vec])[0]
                    scores = {c: float(p) for c, p in zip(model.classes_, proba)}
                    for hlm in res.multi_hand_landmarks:
                        mp_draw.draw_landmarks(frame, hlm, mp_hands.HAND_CONNECTIONS)

                try:                                   # pesan CANCEL dari Unity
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

                lines = [f"Status: {out['status']}  Label: {out['label']}",
                         f"Conf: {out['confidence']}  Margin: {out['margin']}",
                         out["message"] or " ",
                         "Saran: pakai input manual" if out["suggest_fallback"] else " "]
                for i, t in enumerate(lines):
                    cv2.putText(frame, t, (10, 30 + 28 * i), cv2.FONT_HERSHEY_SIMPLEX,
                                0.65, (0, 255, 0), 2)
                cv2.imshow("Penerjemah Bahasa Isyarat", frame)
        finally:
            cap.release()
            tx.close()
            rx.close()
            cv2.destroyAllWindows()


if __name__ == "__main__":
    main()