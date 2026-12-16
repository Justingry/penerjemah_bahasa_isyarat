"""Adapter sensor Windows. Tidak mengakses webcam fisik."""
import mmap
import os
import struct
import time
import cv2
import numpy as np

NAME = r"Local\BisindoSensor640_v1"
HEADER = struct.Struct("<4I")
W, H = 640, 360
SIZE = HEADER.size + W * H * 4

class CameraManager:
    def __init__(self):
        self.mem = None
        self.last = 0
        self.notice = 0.0

    def open(self):
        if os.name != "nt":
            raise RuntimeError("Adapter ini khusus Windows.")
        self.mem = mmap.mmap(-1, SIZE, tagname=NAME)
        self.last = 0
        print("[Sensor] Memori lokal siap. Tekan Play di Main Scene.", flush=True)
        return self

    def read(self):
        if self.mem is None:
            raise RuntimeError("Panggil open() lebih dahulu.")
        seq, w, h, magic = HEADER.unpack_from(self.mem)
        if (seq and not seq & 1 and seq != self.last
                and (w, h, magic) == (W, H, 0x42495331)):
            raw = self.mem[HEADER.size:SIZE]
            if struct.unpack_from("<I", self.mem)[0] == seq:
                if self.last == 0:
                    print("[Sensor] Frame Unity diterima: 640x360", flush=True)
                self.last = seq
                self.notice = time.monotonic() + 3
                rgba = np.frombuffer(raw, np.uint8).reshape(H, W, 4)
                return True, cv2.cvtColor(rgba, cv2.COLOR_RGBA2BGR)
        if time.monotonic() >= self.notice:
            print("[Sensor] Menunggu frame baru dari WebCamTexture...", flush=True)
            self.notice = time.monotonic() + 5
        time.sleep(0.003)
        return False, None

    def release(self):
        if self.mem is not None:
            self.mem.close()
            self.mem = None
