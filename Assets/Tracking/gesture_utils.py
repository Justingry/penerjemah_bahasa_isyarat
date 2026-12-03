import numpy as np


def normalize_landmarks(lm, handedness):
    """21 landmark MediaPipe -> vektor 63 angka yang tidak bergantung posisi,
    ukuran tangan, dan sisi tangan (kiri/kanan)."""
    pts = np.array([[p.x, p.y, p.z] for p in lm], dtype=np.float32)
    pts -= pts[0]                                  # pergelangan jadi titik asal
    scale = np.linalg.norm(pts[9]) or 1.0          # jarak pergelangan ke pangkal jari tengah
    pts /= scale
    if handedness == "Left":                       # samakan tangan kiri dengan kanan
        pts[:, 0] *= -1
    return pts.flatten()