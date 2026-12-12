import numpy as np

N_FEATURES = 2 * 63 + 3 + 2  # 131


def _hand_vec(landmark):
    pts = np.array([[p.x, p.y, p.z] for p in landmark], dtype=np.float32)
    wrist = pts[0].copy()
    pts -= wrist                                   # pergelangan jadi titik asal
    scale = float(np.linalg.norm(pts[9])) or 1.0   # jarak pergelangan ke pangkal jari tengah
    return pts / scale, wrist, scale


def build_features(multi_landmarks, multi_handedness):
    """Fitur untuk satu atau dua tangan.
    Return (vektor 131 angka, rata-rata skor tangan) atau (None, 0.0) jika tidak ada tangan."""
    if not multi_landmarks:
        return None, 0.0

    slots = {"Left": None, "Right": None}
    for lm, hd in zip(multi_landmarks, multi_handedness):
        c = hd.classification[0]
        old = slots[c.label]
        if old is not None and c.score <= old[3]:
            continue                               # dua deteksi berlabel sama: pakai skor tertinggi
        vec, wrist, scale = _hand_vec(lm.landmark)
        slots[c.label] = (vec, wrist, scale, float(c.score))

    left, right = slots["Left"], slots["Right"]
    zero = np.zeros((21, 3), dtype=np.float32)
    if left and right:
        rel = (right[1] - left[1]) / ((left[2] + right[2]) / 2)   # posisi relatif kedua tangan
        rel[2] = 0.0  # wrist.z MediaPipe relatif terhadap tangan masing-masing, jadi nolkan
    else:
        rel = np.zeros(3, dtype=np.float32)

    vec = np.concatenate([
        (left[0] if left else zero).flatten(),
        (right[0] if right else zero).flatten(),
        rel,
        np.array([1.0 if left else 0.0, 1.0 if right else 0.0], dtype=np.float32),
    ])
    active_scores = [s[3] for s in slots.values() if s]
    hand_score = sum(active_scores) / len(active_scores)
    return vec, hand_score