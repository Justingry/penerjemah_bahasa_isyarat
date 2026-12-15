"""Kamera -> MediaPipe (VIDEO mode real-time) -> Statis & Gerakan (Smoothed Motion Gate) -> GestureAgent -> UDP ke Unity.
Port 5052: JSON keputusan agen + hand_pos.
Port 5053: terima perintah "CANCEL" dari Unity.
Port 5054: stream video JPEG 16:9 (+ garis tracking tangan hijau) ke WebcamBackground Unity.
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

from gesture_detection import Detector
from gesture_utils import MOTION_N_FEATURES, N_FEATURES, build_frame_state
from hand_lightning import LightingAgent

BASE = os.path.dirname(os.path.abspath(__file__))
MODEL = os.path.join(BASE, "model", "gesture_model.joblib")
MOTION_MODEL = os.path.join(BASE, "model", "motion_model.joblib")
LANDMARKER = os.path.join(BASE, "hand_landmarker.task")
UNITY_ADDR = ("127.0.0.1", 5052)
LISTEN_ADDR = ("127.0.0.1", 5053)
VIDEO_ADDR = ("127.0.0.1", 5054)

CAM_WIDTH = 1280
CAM_HEIGHT = 720
PROC_WIDTH = 640
PROC_HEIGHT = 360
STREAM_WIDTH = 960
STREAM_HEIGHT = 540
# Data di gestures.csv direkam pada rasio 4:3; skalakan Y fitur dari 16:9 -> 4:3 agar tidak melar
FEATURE_Y_SCALE = (4.0 * PROC_HEIGHT) / (3.0 * PROC_WIDTH)  # 0.75 pada 16:9

STREAM_VIDEO_TO_UNITY = True
DRAW_LANDMARKS_ON_STREAM = True
SHOW_PREVIEW = True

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


def open_camera(index=0):
    """Buka webcam dengan latensi rendah (DSHOW + MJPG di Windows untuk mendukung 16:9)."""
    cap = cv2.VideoCapture(index, cv2.CAP_DSHOW)
    if not cap.isOpened():
        cap.release()
        cap = cv2.VideoCapture(index)
    if not cap.isOpened():
        raise RuntimeError("Webcam tidak bisa dibuka.")

    cap.set(cv2.CAP_PROP_FOURCC, cv2.VideoWriter_fourcc(*"MJPG"))
    cap.set(cv2.CAP_PROP_FRAME_WIDTH, CAM_WIDTH)
    cap.set(cv2.CAP_PROP_FRAME_HEIGHT, CAM_HEIGHT)
    cap.set(cv2.CAP_PROP_FPS, 30)
    cap.set(cv2.CAP_PROP_BUFFERSIZE, 1)

    actual_w = int(cap.get(cv2.CAP_PROP_FRAME_WIDTH))
    actual_h = int(cap.get(cv2.CAP_PROP_FRAME_HEIGHT))
    print(f"[Kamera] Resolusi aktif: {actual_w}x{actual_h}")
    return cap


def ensure_16_9(frame):
    """Potong tengah ke 16:9 jika kamera mengembalikan rasio 4:3 agar tampilan Unity tidak melar."""
    h, w = frame.shape[:2]
    target_ratio = 16.0 / 9.0
    cur_ratio = w / float(h)
    if abs(cur_ratio - target_ratio) < 0.02:
        return frame
    if cur_ratio < target_ratio:
        new_h = int(round(w / target_ratio))
        y0 = (h - new_h) // 2
        return frame[y0:y0 + new_h, :]
    new_w = int(round(h * target_ratio))
    x0 = (w - new_w) // 2
    return frame[:, x0:x0 + new_w]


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


def load_motion_bundle():
    if not os.path.exists(MOTION_MODEL):
        print("[Info] Model gerakan belum ditemukan, berjalan dengan mode statis saja.")
        return None
    bundle = joblib.load(MOTION_MODEL)
    if bundle.get("n_features") != MOTION_N_FEATURES:
        print("[PERINGATAN] Fitur motion_model.joblib tidak cocok, jalankan train_gestures.py ulang.")
        return None
    print(
        f"[Model Gerakan] Aktif untuk kelas: {bundle['classes']} "
        f"(seq={bundle['seq_len']}, min_energi={bundle['min_energy']})"
    )
    return bundle


def ar_hand_geometry(hand_landmarks):
    """Posisi telapak rata-rata dan batas seluruh tangan pada frame asli."""
    centers, points = [], []
    for hand in hand_landmarks or []:
        if len(hand) <= 9:
            continue
        palm = (float(hand[9].x), float(hand[9].y))
        if not np.isfinite(palm).all():
            continue
        centers.append(palm)
        for point in hand:
            xy = (float(point.x), float(point.y))
            if np.isfinite(xy).all():
                points.append(xy)
    if not centers:
        return None, None, 0
    center = np.clip(np.mean(centers, axis=0), 0., 1.)
    low = np.clip(np.min(points, axis=0), 0., 1.)
    high = np.clip(np.max(points, axis=0), 0., 1.)
    return (np.round(center, 4).tolist(),
            np.round(np.concatenate((low, high)), 4).tolist(), len(centers))


def main():
    print(f"[AR_CENTER_V2] Pipeline midpoint aktif: {__file__}", flush=True)
    last_ar_hand_count = -1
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

    motion_bundle = load_motion_bundle()
    detector = Detector(model, motion_bundle)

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

    light_agent = LightingAgent()

    options = vision.HandLandmarkerOptions(
        base_options=python.BaseOptions(model_asset_path=LANDMARKER),
        running_mode=vision.RunningMode.VIDEO,
        num_hands=2,
        min_hand_detection_confidence=0.35,
        min_hand_presence_confidence=0.35,
        min_tracking_confidence=0.35,
    )

    last_ts_ms = 0

    print(
        "Pipeline aktif. Kirim data ke Unity port 5052 & video 16:9 ke port 5054. "
        "Tekan 'q' (atau Ctrl+C) untuk keluar."
    )

    try:
        with vision.HandLandmarker.create_from_options(options) as hands:
            while True:
                ok, frame = cap.read()
                if not ok:
                    continue
                frame = ensure_16_9(cv2.flip(frame, 1))

                proc = cv2.resize(frame, (PROC_WIDTH, PROC_HEIGHT))
                light = light_agent.update(proc)

                rgb = np.ascontiguousarray(cv2.cvtColor(proc, cv2.COLOR_BGR2RGB))
                mp_img = mp.Image(image_format=mp.ImageFormat.SRGB, data=rgb)

                now = time.monotonic()
                ts_ms = max(last_ts_ms + 1, int(now * 1000))
                last_ts_ms = ts_ms
                res = hands.detect_for_video(mp_img, ts_ms)

                display = cv2.resize(frame, (STREAM_WIDTH, STREAM_HEIGHT))

                compat_landmarks = None
                compat_handedness = None
                hand_pos = None
                hand_bounds = None
                hand_count = 0

                if res.hand_landmarks and res.handedness:
                    resolved = resolve_handedness(res.hand_landmarks, res.handedness)
                    compat_landmarks = []
                    compat_handedness = []

                    hand_pos, hand_bounds, hand_count = ar_hand_geometry(res.hand_landmarks)

                    for raw_lm, (lbl, sc) in zip(res.hand_landmarks, resolved):
                        if SHOW_PREVIEW or DRAW_LANDMARKS_ON_STREAM:
                            draw_landmarks(display, raw_lm)
                        scaled_lm = [_Point(p.x, p.y * FEATURE_Y_SCALE, p.z) for p in raw_lm]
                        compat_landmarks.append(_LandmarkListAdapter(scaled_lm))
                        compat_handedness.append(_HandednessAdapter(lbl, sc))

                if STREAM_VIDEO_TO_UNITY:
                    for q in (70, 55, 40):
                        ok_jpg, buf = cv2.imencode(
                            ".jpg", display, [int(cv2.IMWRITE_JPEG_QUALITY), q]
                        )
                        if ok_jpg and len(buf) < 60000:
                            tx.sendto(buf.tobytes(), VIDEO_ADDR)
                            break

                vec, hand_score, frame_state = build_frame_state(
                    compat_landmarks, compat_handedness
                )
                if rx is not None:
                    try:
                        data, _ = rx.recvfrom(1024)
                        if data.decode().strip().upper() == "CANCEL":
                            detector.cancel()
                    except (BlockingIOError, ConnectionResetError):
                        pass

                out = detector.step(frame_state, hand_score, light["state"], now)
                active_mode, static_raw, motion_raw = detector.mode, detector.static_raw, detector.motion_raw
                disp, span, m_energy = detector.disp, detector.span, detector.energy
                out["lighting"] = light
                out["hand_pos"] = hand_pos
                out["hand_bounds"] = hand_bounds
                out["hand_count"] = hand_count
                if hand_count != last_ar_hand_count:
                    print(f"[AR_CENTER] Tangan={hand_count} Center={hand_pos}", flush=True)
                    last_ar_hand_count = hand_count
                tx.sendto(json.dumps(out).encode("utf-8"), UNITY_ADDR)

                if SHOW_PREVIEW:
                    n_hands = len(res.hand_landmarks) if res.hand_landmarks else 0
                    lines = [
                        f"[{active_mode}] Status: {out['status']}  Label: {out['label']}  |  Tangan: {n_hands}  Cahaya: {light['state']}",
                        f"Statis: {static_raw}  |  Gerak: {motion_raw} (Disp:{disp:.2f} Span:{span:.2f} E:{m_energy:.2f})",
                        f"Conf: {out['confidence']}  Margin: {out['margin']}  |  {out['message']}",
                        "Saran: pakai input manual" if out.get("suggest_fallback") else " ",
                    ]
                    for i, t in enumerate(lines):
                        cv2.putText(
                            display,
                            t,
                            (10, 30 + 28 * i),
                            cv2.FONT_HERSHEY_SIMPLEX,
                            0.54,
                            (0, 255, 0),
                            2,
                        )
                    cv2.imshow("Penerjemah Bahasa Isyarat", display)

                    key = cv2.waitKey(1) & 0xFF
                    if key == ord("q"):
                        break
                    if key == ord("x"):
                        detector.cancel()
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