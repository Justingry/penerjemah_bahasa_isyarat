"""
BISINDO - Standalone Live Detection

Menjalankan seluruh sistem deteksi BISINDO
tanpa membutuhkan Unity atau Shared Memory.

Menggunakan model dan logika AI dari run_pipeline.py.
"""

import cv2
import time
import run_pipeline as pipeline

CAMERA_INDEX = 0
CAM_WIDTH = 1280
CAM_HEIGHT = 720
CAM_FPS = 30


class StandaloneCamera:

    def __init__(self):
        self.cap = None
        self.failed_frames = 0

    def open(self):

        self.cap = cv2.VideoCapture(
            CAMERA_INDEX,
            cv2.CAP_DSHOW
        )

        if not self.cap.isOpened():
            self.cap.release()

            self.cap = cv2.VideoCapture(
                CAMERA_INDEX
            )

        if not self.cap.isOpened():
            self.release()
            raise RuntimeError(
                "Kamera tidak dapat dibuka."
            )

        self.cap.set(
            cv2.CAP_PROP_FOURCC,
            cv2.VideoWriter_fourcc(*"MJPG")
        )

        self.cap.set(
            cv2.CAP_PROP_FRAME_WIDTH,
            CAM_WIDTH
        )

        self.cap.set(
            cv2.CAP_PROP_FRAME_HEIGHT,
            CAM_HEIGHT
        )

        self.cap.set(
            cv2.CAP_PROP_FPS,
            CAM_FPS
        )

        print("[CAMERA] Kamera standalone aktif.")
        print(
            "[CAMERA] Resolusi:",
            int(self.cap.get(cv2.CAP_PROP_FRAME_WIDTH)),
            "x",
            int(self.cap.get(cv2.CAP_PROP_FRAME_HEIGHT))
        )

        return self

    @staticmethod
    def ensure_16_9(frame):

        h, w = frame.shape[:2]

        target_ratio = 16.0 / 9.0
        current_ratio = w / float(h)

        if abs(current_ratio - target_ratio) < 0.02:
            return frame

        if current_ratio < target_ratio:

            new_h = int(round(w / target_ratio))
            y0 = (h - new_h) // 2

            return frame[y0:y0 + new_h, :]

        new_w = int(round(h * target_ratio))
        x0 = (w - new_w) // 2

        return frame[:, x0:x0 + new_w]

    def read(self):

        success, frame = self.cap.read()

        if not success or frame is None or frame.size == 0:
            self.failed_frames += 1

            if self.failed_frames >= 30:
                raise RuntimeError(
                    "Kamera tidak menghasilkan frame."
                )

            time.sleep(0.01)
            return False, None

        self.failed_frames = 0

        # Mirror kamera seperti pipeline lama
        frame = cv2.flip(frame, 1)

        # Pertahankan rasio input model
        frame = self.ensure_16_9(frame)

        return True, frame

    def release(self):

        if self.cap is not None:

            self.cap.release()
            self.cap = None

            print("[CAMERA] Kamera ditutup.")


class StandaloneDataSender:

    """
    Pengganti DataSender untuk pengujian lokal.

    Tidak mengirim UDP atau membuka port Unity.
    """

    def __init__(self, *args, **kwargs):
        self.packets_received = 0

    def send(self, packet):
        self.packets_received += 1
        return True

    def receive_command(self):
        return None

    def close(self):
        print(
            "[LOCAL] Total hasil deteksi:",
            self.packets_received
        )


def print_standalone_information():

    print("=" * 55)
    print("BISINDO - STANDALONE LIVE DETECTION")
    print("=" * 55)
    print("[MODE] Standalone Python")
    print("[CAMERA] Direct Webcam")
    print("[AI] Static & Dynamic Recognition")
    print("[TRACKING] Maximum 2 Hands")
    print("[UNITY] Tidak diperlukan")
    print("[UDP] Dinonaktifkan")
    print("[CONTROL] Q - Keluar")
    print("[CONTROL] X - Batalkan gestur")
    print("=" * 55)


def main():

    # Gunakan webcam langsung hanya untuk mode pengujian.
    pipeline.CameraManager = StandaloneCamera

    # Jangan mengirim hasil ke Unity.
    pipeline.DataSender = StandaloneDataSender

    # Aktifkan seluruh visualisasi Python.
    pipeline.SHOW_PREVIEW = True
    pipeline.DRAW_LANDMARKS_ON_PREVIEW = True
    pipeline.SHOW_DEBUG_INFORMATION = True

    pipeline.print_system_information = (
        print_standalone_information
    )

    # Jalankan logika AI yang sama dengan pipeline utama.
    pipeline.main()


if __name__ == "__main__":
    main()