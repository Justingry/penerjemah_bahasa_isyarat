"""
CAMERA MANAGER
Mengelola sumber kamera secara independen.

Tanggung jawab:
- Membuka webcam.
- Mengatur resolusi.
- Mengatur mirror.
- Menyesuaikan rasio 16:9.
- Menyediakan frame.
- Melepaskan kamera.
"""

import cv2
import time


class CameraManager:

    def __init__(
        self,
        index=0,
        width=1280,
        height=720,
        fps=30,
        mirror=True
    ):

        self.index = index
        self.width = width
        self.height = height
        self.fps = fps
        self.mirror = mirror

        self.cap = None
        self.failed_frames = 0

    def open(self):

        if self.is_opened():
            return self

        print("[CameraManager] Membuka kamera...")

        self.cap = cv2.VideoCapture(
            self.index,
            cv2.CAP_DSHOW
        )

        if not self.cap.isOpened():

            self.cap.release()

            self.cap = cv2.VideoCapture(
                self.index
            )

        if not self.cap.isOpened():

            self.release()

            raise RuntimeError(
                "[CameraManager] Kamera tidak dapat dibuka."
            )

        self.cap.set(
            cv2.CAP_PROP_FOURCC,
            cv2.VideoWriter_fourcc(*"MJPG")
        )

        self.cap.set(
            cv2.CAP_PROP_FRAME_WIDTH,
            self.width
        )

        self.cap.set(
            cv2.CAP_PROP_FRAME_HEIGHT,
            self.height
        )

        self.cap.set(
            cv2.CAP_PROP_FPS,
            self.fps
        )

        self.cap.set(
            cv2.CAP_PROP_BUFFERSIZE,
            1
        )

        actual_width = int(
            self.cap.get(cv2.CAP_PROP_FRAME_WIDTH)
        )

        actual_height = int(
            self.cap.get(cv2.CAP_PROP_FRAME_HEIGHT)
        )

        print("[CameraManager] Kamera aktif")

        print(
            f"[CameraManager] Resolusi: "
            f"{actual_width}x{actual_height}"
        )

        print(
            f"[CameraManager] Backend: "
            f"{self.cap.getBackendName()}"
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

        if not self.is_opened():

            raise RuntimeError(
                "[CameraManager] Kamera belum aktif."
            )

        success, frame = self.cap.read()

        if not success or frame is None or frame.size == 0:

            self.failed_frames += 1

            if self.failed_frames == 30:

                print(
                    "[CameraManager] Peringatan: "
                    "kamera tidak menghasilkan gambar."
                )

            time.sleep(0.01)

            return False, None

        self.failed_frames = 0

        if self.mirror:

            frame = cv2.flip(frame, 1)

        frame = self.ensure_16_9(frame)

        return True, frame

    def is_opened(self):

        return (
            self.cap is not None
            and self.cap.isOpened()
        )

    def release(self):

        if self.cap is not None:

            self.cap.release()

            self.cap = None

            print(
                "[CameraManager] Kamera dilepaskan."
            )


# Pengujian kamera secara independen
if __name__ == "__main__":

    camera = CameraManager()

    try:

        camera.open()

        while True:

            success, frame = camera.read()

            if not success:
                continue

            cv2.imshow(
                "Camera Manager - Test",
                frame
            )

            if cv2.waitKey(1) & 0xFF == ord("q"):
                break

    except KeyboardInterrupt:
        pass

    finally:

        camera.release()

        cv2.destroyAllWindows()
        