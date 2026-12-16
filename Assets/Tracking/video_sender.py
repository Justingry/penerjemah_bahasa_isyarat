"""
VIDEO SENDER

Mengelola pengiriman tampilan video secara terpisah
dari data hasil interpretasi kecerdasan.
"""

import socket
import cv2


class VideoSender:

    def __init__(
        self,
        host="127.0.0.1",
        port=5054,
        enabled=True
    ):

        self.address = (host, port)

        self.enabled = enabled

        self.max_packet_size = 60000

        self.quality_levels = (70, 55, 40)

        self.sock = socket.socket(
            socket.AF_INET,
            socket.SOCK_DGRAM
        )

        self.frames_sent = 0
        self.frames_dropped = 0

        print(
            f"[VideoSender] Tujuan: {host}:{port}"
        )

    def send(self, frame):

        if not self.enabled or frame is None:
            return False

        try:

            for quality in self.quality_levels:

                success, buffer = cv2.imencode(
                    ".jpg",
                    frame,
                    [
                        int(cv2.IMWRITE_JPEG_QUALITY),
                        quality
                    ]
                )

                if not success:
                    continue

                if len(buffer) < self.max_packet_size:

                    self.sock.sendto(
                        buffer.tobytes(),
                        self.address
                    )

                    self.frames_sent += 1

                    return True

            self.frames_dropped += 1

            return False

        except (OSError, cv2.error) as error:

            self.frames_dropped += 1

            if self.frames_dropped % 100 == 1:

                print(
                    f"[VideoSender] Peringatan: {error}"
                )

            return False

    def close(self):

        self.sock.close()

        print(
            "[VideoSender] Total frame terkirim:",
            self.frames_sent
        )

        print(
            "[VideoSender] Total frame gagal:",
            self.frames_dropped
        )