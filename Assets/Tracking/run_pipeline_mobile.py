"""Jalankan di Assets/Tracking; tidak mengubah file pipeline desktop."""
import argparse
import ipaddress
import socket
import struct
import threading
import time

import cv2
import numpy as np

PORT = 5054
MAX_JPEG = 1024 * 1024
args = None


def recv_exact(conn, size):
    result = bytearray()
    while len(result) < size:
        chunk = conn.recv(size - len(result))
        if not chunk:
            raise EOFError("HP terputus")
        result.extend(chunk)
    return bytes(result)


def prepare_frame(jpeg, rotate=0, mirror=False, flip_vertical=False, aspect=16 / 9):
    frame = cv2.imdecode(np.frombuffer(jpeg, dtype=np.uint8), cv2.IMREAD_COLOR)
    if frame is None or not frame.size:
        return None
    if rotate:
        frame = cv2.rotate(frame, {90: cv2.ROTATE_90_CLOCKWISE,
                                   180: cv2.ROTATE_180,
                                   270: cv2.ROTATE_90_COUNTERCLOCKWISE}[rotate])
    if mirror:
        frame = cv2.flip(frame, 1)
    if flip_vertical:
        frame = cv2.flip(frame, 0)
    h, w = frame.shape[:2]
    if w / h > aspect:
        width = max(1, round(h * aspect))
        x = (w - width) // 2
        frame = frame[:, x:x + width]
    else:
        height = max(1, round(w / aspect))
        y = (h - height) // 2
        frame = frame[y:y + height, :]
    return cv2.resize(frame, (640, 360), interpolation=cv2.INTER_AREA)


class MobileCamera:
    def __init__(self):
        self.stop = threading.Event()
        self.lock = threading.Lock()
        self.latest = None
        self.server = None
        self.thread = None

    def open(self):
        self.server = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
        self.server.settimeout(0.5)
        self.server.bind((args.bind, args.port))
        self.server.listen(2)
        self.thread = threading.Thread(target=self._loop, daemon=True)
        self.thread.start()
        print(f"[AR LAN] Menunggu {args.phone} di {args.bind}:{args.port}", flush=True)
        return self

    def _loop(self):
        while not self.stop.is_set():
            try:
                conn, addr = self.server.accept()
            except socket.timeout:
                continue
            except OSError:
                break
            with conn:
                if addr[0] != args.phone:
                    continue
                print("[AR LAN] HP tersambung.", flush=True)
                conn.settimeout(2.0)
                try:
                    while not self.stop.is_set():
                        n = struct.unpack("!I", recv_exact(conn, 4))[0]
                        if not 0 < n <= MAX_JPEG:
                            break
                        jpeg = recv_exact(conn, n)
                        # Ambil JPEG terbaru saja; jangan menumpuk frame lama.
                        with self.lock:
                            self.latest = jpeg
                except (OSError, EOFError):
                    pass
                finally:
                    with self.lock:
                        self.latest = None
                    print("[AR LAN] HP terputus; menunggu sambungan baru.", flush=True)

    def read(self):
        with self.lock:
            jpeg, self.latest = self.latest, None
        if jpeg is None:
            time.sleep(0.01)
            return False, None
        frame = prepare_frame(jpeg, args.rotate, args.mirror, args.flip_vertical, args.aspect)
        return frame is not None, frame

    def release(self):
        self.stop.set()
        if self.server:
            self.server.close()
        if self.thread:
            self.thread.join(timeout=2.5)


def main():
    global args
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--bind", required=True, help="IPv4 Wi-Fi laptop")
    parser.add_argument("--phone", required=True, help="IPv4 Wi-Fi HP")
    parser.add_argument("--port", default=PORT, type=int)
    parser.add_argument("--rotate", type=int, choices=(0, 90, 180, 270), default=0)
    parser.add_argument("--mirror", action="store_true")
    parser.add_argument("--flip-vertical", action="store_true")
    parser.add_argument("--aspect", type=float, default=16 / 9, help="Lebar/tinggi viewport kamera")
    parser.add_argument("--preview", action="store_true")
    args = parser.parse_args()
    for ip in (args.bind, args.phone):
        try:
            address = ipaddress.IPv4Address(ip)
        except ipaddress.AddressValueError:
            parser.error("Gunakan IPv4 numerik yang valid.")
        if not address.is_private or address.is_loopback or address.is_unspecified or address.is_multicast:
            parser.error("Gunakan alamat IPv4 privat Wi-Fi, bukan alamat publik/loopback.")
    if args.bind == args.phone or not 1 <= args.port <= 65535 or not 0.5 <= args.aspect <= 3.5:
        parser.error("Periksa IP, port dan aspect.")

    import run_pipeline as pipeline
    from data_sender import DataSender

    class MobileSender(DataSender):
        def __init__(self, host, output_port, command_port):
            # Pertahankan format JSON/UDP dan kompatibilitas dengan Unity.
            self.output_address = (args.phone, output_port)
            self.command_address = (args.bind, command_port)
            self.tx = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
            self.rx = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
            self.packets_sent = 0
            try:
                self.rx.bind(self.command_address)
                self.rx.setblocking(False)
            except OSError:
                self.tx.close()
                self.rx.close()
                raise
            print(f"[AR LAN] JSON ke {args.phone}:{output_port}; CANCEL di {args.bind}:{command_port}")

        def receive_command(self):
            try:
                data, addr = self.rx.recvfrom(1024)
                if addr[0] == args.phone and data.strip().upper() == b"CANCEL":
                    return "CANCEL"
            except (BlockingIOError, ConnectionResetError):
                pass
            return None

    # Ganti adapter runtime saja; model, detector, format paket tetap asli.
    pipeline.CameraManager = MobileCamera
    pipeline.DataSender = MobileSender
    pipeline.UNITY_HOST = args.phone
    pipeline.SHOW_PREVIEW = args.preview
    pipeline.main()


if __name__ == "__main__":
    main()
