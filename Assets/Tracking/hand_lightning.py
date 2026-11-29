"""
Hand tracking (MediaPipe) + Agen Cerdas Pencahayaan.
Output status dikirim via UDP (JSON) ke Unity di 127.0.0.1:5052.
Tekan 'q' untuk keluar.
"""
import json
import socket
import time

import cv2
import mediapipe as mp

UDP_ADDR = ("127.0.0.1", 5052)

# Ambang kecerahan (skala 0-255) dengan hysteresis agar status tidak berkedip
DARK_ON, DARK_OFF = 70, 85        # masuk GELAP jika < 70, keluar jika > 85
BRIGHT_ON, BRIGHT_OFF = 200, 185  # masuk TERLALU_TERANG jika > 200, keluar jika < 185
EMA_ALPHA = 0.2                   # penghalusan nilai kecerahan

TIPS, PIPS = [8, 12, 16, 20], [6, 10, 14, 18]  # telunjuk, tengah, manis, kelingking


class LightingAgent:
    """Agen reflex berbasis state: percept = kecerahan frame, action = status + saran."""

    ADVICE = {
        "GELAP": "Terlalu gelap, tambah cahaya",
        "CUKUP": "Pencahayaan baik",
        "TERLALU_TERANG": "Terlalu terang/silau, kurangi cahaya",
    }

    def __init__(self):
        self.state = "CUKUP"
        self.brightness = None

    def update(self, frame_bgr):
        gray = cv2.cvtColor(frame_bgr, cv2.COLOR_BGR2GRAY)
        raw = float(gray.mean())
        self.brightness = raw if self.brightness is None else (
            EMA_ALPHA * raw + (1 - EMA_ALPHA) * self.brightness)
        b = self.brightness

        if self.state == "GELAP":
            if b > DARK_OFF:
                self.state = "CUKUP"
        elif self.state == "TERLALU_TERANG":
            if b < BRIGHT_OFF:
                self.state = "CUKUP"
        else:
            if b < DARK_ON:
                self.state = "GELAP"
            elif b > BRIGHT_ON:
                self.state = "TERLALU_TERANG"

        return {"brightness": round(b, 1), "state": self.state,
                "advice": self.ADVICE[self.state]}


def count_fingers(lm, label):
    """Hitung jari terbuka (tangan menghadap kamera, posisi tegak)."""
    up = sum(1 for t, p in zip(TIPS, PIPS) if lm[t].y < lm[p].y)
    # Jempol: bandingkan sumbu x (frame sudah di-mirror)
    thumb_open = lm[4].x > lm[3].x if label == "Left" else lm[4].x < lm[3].x
    return up + int(thumb_open)


def main():
    cap = cv2.VideoCapture(0)
    if not cap.isOpened():
        raise RuntimeError("Webcam tidak bisa dibuka (cek index kamera / izin akses).")

    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    agent = LightingAgent()
    mp_hands, mp_draw = mp.solutions.hands, mp.solutions.drawing_utils
    prev_t = time.time()

    with mp_hands.Hands(max_num_hands=2, model_complexity=1,
                        min_detection_confidence=0.6,
                        min_tracking_confidence=0.6) as hands:
        try:
            while True:
                ok, frame = cap.read()
                if not ok:
                    print("Frame gagal dibaca, mencoba lagi...")
                    continue
                frame = cv2.flip(frame, 1)  # mirror/selfie view

                light = agent.update(frame)
                result = hands.process(cv2.cvtColor(frame, cv2.COLOR_BGR2RGB))

                hands_data = []
                if result.multi_hand_landmarks:
                    for hlm, hd in zip(result.multi_hand_landmarks, result.multi_handedness):
                        label = hd.classification[0].label
                        score = float(hd.classification[0].score)
                        lm = hlm.landmark
                        hands_data.append({
                            "handedness": label,
                            "score": round(score, 2),
                            "fingers_up": count_fingers(lm, label),
                            "landmarks": [[round(p.x, 4), round(p.y, 4), round(p.z, 4)]
                                          for p in lm],  # 21 titik, normalisasi 0-1
                        })
                        mp_draw.draw_landmarks(frame, hlm, mp_hands.HAND_CONNECTIONS)

                payload = {"hand_detected": bool(hands_data),
                           "hands": hands_data, "lighting": light}
                sock.sendto(json.dumps(payload).encode("utf-8"), UDP_ADDR)

                # Overlay status
                now = time.time()
                fps = 1 / max(now - prev_t, 1e-6)
                prev_t = now
                hand_txt = (f"Tangan: {len(hands_data)} terdeteksi" if hands_data
                            else "Tangan: tidak terdeteksi")
                color = {"GELAP": (0, 0, 255), "CUKUP": (0, 200, 0),
                         "TERLALU_TERANG": (0, 165, 255)}[light["state"]]
                cv2.putText(frame, hand_txt, (10, 30), cv2.FONT_HERSHEY_SIMPLEX, 0.7, (255, 255, 255), 2)
                cv2.putText(frame, f"Cahaya: {light['state']} ({light['brightness']})",
                            (10, 60), cv2.FONT_HERSHEY_SIMPLEX, 0.7, color, 2)
                cv2.putText(frame, light["advice"], (10, 90), cv2.FONT_HERSHEY_SIMPLEX, 0.6, color, 2)
                cv2.putText(frame, f"FPS: {fps:.0f}", (10, 120), cv2.FONT_HERSHEY_SIMPLEX, 0.6, (255, 255, 0), 2)

                cv2.imshow("Hand Tracking + Lighting Agent", frame)
                if cv2.waitKey(1) & 0xFF == ord("q"):
                    break
        finally:
            cap.release()
            sock.close()
            cv2.destroyAllWindows()


if __name__ == "__main__":
    main()