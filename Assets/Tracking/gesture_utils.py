import numpy as np

N_FEATURES = 2 * 63 + 3 + 2  # 131

# Kelas yang direkam & dikenali sebagai GERAKAN (urutan frame), bukan pose diam
MOTION_CLASSES = {"J", "HALO", "PERKENALKAN", "NAMA", "AKU"}
MOTION_BG_LABEL = "_BUKAN_GERAKAN"
MOTION_SEQ_LEN = 24          # ~0.8 - 1.0 detik per gerakan
MOTION_TRAJ_POINTS = 10      # titik sampel lintasan pergelangan
# 3 pose (awal, tengah, akhir) + lintasan L/R (10x2x2) + kecepatan L/R (9x2x2) + 9 statistik gerak
MOTION_N_FEATURES = (
    3 * N_FEATURES
    + 4 * MOTION_TRAJ_POINTS
    + 4 * (MOTION_TRAJ_POINTS - 1)
    + 9
)


def _hand_vec(landmark):
    pts = np.array([[p.x, p.y, p.z] for p in landmark], dtype=np.float32)
    wrist = pts[0].copy()
    pts -= wrist                                   # pergelangan jadi titik asal
    scale = float(np.linalg.norm(pts[9])) or 1.0   # jarak pergelangan ke pangkal jari tengah
    return pts / scale, wrist, scale


def build_frame_state(multi_landmarks, multi_handedness):
    """Kembalikan (vec_131, hand_score, frame_state) untuk model statis sekaligus buffer gerakan."""
    if not multi_landmarks:
        return None, 0.0, (None, None, None, 0.0, 0.0)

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

    l_xy = left[1][:2].copy() if left else None
    r_xy = right[1][:2].copy() if right else None
    l_sc = float(left[2]) if left else 0.0
    r_sc = float(right[2]) if right else 0.0
    return vec, hand_score, (vec, l_xy, r_xy, l_sc, r_sc)


def build_features(multi_landmarks, multi_handedness):
    """Fitur statis untuk satu atau dua tangan (kompatibel dengan kode lama)."""
    vec, hand_score, _ = build_frame_state(multi_landmarks, multi_handedness)
    return vec, hand_score


def _normalize_single_hand_sequence(valid_items):
    """Jika klip dominan 1 tangan, kunci semua frame ke slot tangan dominan agar flip Left<->Right MediaPipe tidak merusak fitur."""
    n_v = len(valid_items)
    both_n = sum(1 for _, lxy, rxy, _, _ in valid_items if lxy is not None and rxy is not None)
    if (both_n / float(n_v)) >= 0.35:
        return valid_items

    left_n = sum(1 for _, lxy, _, _, _ in valid_items if lxy is not None)
    right_n = sum(1 for _, _, rxy, _, _ in valid_items if rxy is not None)
    dom_left = left_n >= right_n

    fixed = []
    for vec, lxy, rxy, lsc, rsc in valid_items:
        new_vec = np.zeros(N_FEATURES, dtype=np.float32)
        if dom_left:
            if lxy is not None:
                new_vec[0:63] = vec[0:63]
                new_vec[129] = 1.0
                fixed.append((new_vec, lxy, None, lsc, 0.0))
            elif rxy is not None:
                # Tangan yang sama terbalik labelnya ke Right: pindahkan langsung ke slot Left
                new_vec[0:63] = vec[63:126]
                new_vec[129] = 1.0
                fixed.append((new_vec, rxy, None, rsc, 0.0))
        else:
            if rxy is not None:
                new_vec[63:126] = vec[63:126]
                new_vec[130] = 1.0
                fixed.append((new_vec, None, rxy, 0.0, rsc))
            elif lxy is not None:
                new_vec[63:126] = vec[0:63]
                new_vec[130] = 1.0
                fixed.append((new_vec, None, lxy, 0.0, lsc))
    return fixed


def _extract_hand_traj(coords, present, scales, n_pts):
    """Resampling lintasan pergelangan menjadi n_pts titik, relatif terhadap titik awal & skala telapak."""
    valid_idx = np.where(present > 0.5)[0]
    if len(valid_idx) < 2:
        return (
            np.zeros((n_pts, 2), dtype=np.float32),
            np.zeros((n_pts - 1, 2), dtype=np.float32),
            0.0, 0.0, 0.0, float(len(valid_idx)) / max(1, len(present)),
        )

    valid_pts = coords[valid_idx]
    valid_scales = scales[valid_idx]
    pos_scales = valid_scales[valid_scales > 1e-4]
    med_scale = max(float(np.median(pos_scales)) if len(pos_scales) > 0 else 0.15, 0.03)

    t_src = np.linspace(0.0, 1.0, len(valid_pts))
    t_dst = np.linspace(0.0, 1.0, n_pts)
    rx = np.interp(t_dst, t_src, valid_pts[:, 0])
    ry = np.interp(t_dst, t_src, valid_pts[:, 1])
    pts = np.stack([rx, ry], axis=1).astype(np.float32)

    rel = (pts - pts[0]) / med_scale
    vel = np.diff(rel, axis=0)
    path_len = float(np.sum(np.linalg.norm(vel, axis=1)))
    net_dx = float(rel[-1, 0])
    net_dy = float(rel[-1, 1])
    ratio = float(len(valid_idx)) / max(1, len(present))
    return rel, vel, path_len, net_dx, net_dy, ratio


def build_motion_features(frame_items):
    """Ekstrak vektor gerakan 478 fitur dari urutan frame_state.
    Return: (motion_vec, motion_energy, valid_ratio) atau (None, 0.0, valid_ratio)."""
    total = len(frame_items)
    if total < 4:
        return None, 0.0, 0.0

    valid_items = [it for it in frame_items if it[0] is not None]
    valid_ratio = len(valid_items) / float(total)
    if len(valid_items) < 4 or valid_ratio < 0.45:
        return None, 0.0, valid_ratio

    valid_items = _normalize_single_hand_sequence(valid_items)
    n_v = len(valid_items)
    if n_v < 4:
        return None, 0.0, valid_ratio

    p_start = valid_items[0][0]
    p_mid = valid_items[n_v // 2][0]
    p_end = valid_items[-1][0]
    pose_delta = float(np.linalg.norm(p_end[:126] - p_start[:126]) / np.sqrt(126.0))

    l_coords = np.zeros((n_v, 2), dtype=np.float32)
    r_coords = np.zeros((n_v, 2), dtype=np.float32)
    l_pres = np.zeros(n_v, dtype=np.float32)
    r_pres = np.zeros(n_v, dtype=np.float32)
    l_scales = np.zeros(n_v, dtype=np.float32)
    r_scales = np.zeros(n_v, dtype=np.float32)

    for i, (_, lxy, rxy, lsc, rsc) in enumerate(valid_items):
        if lxy is not None:
            l_coords[i] = lxy
            l_pres[i] = 1.0
            l_scales[i] = lsc
        if rxy is not None:
            r_coords[i] = rxy
            r_pres[i] = 1.0
            r_scales[i] = rsc

    l_rel, l_vel, l_len, l_dx, l_dy, l_ratio = _extract_hand_traj(
        l_coords, l_pres, l_scales, MOTION_TRAJ_POINTS
    )
    r_rel, r_vel, r_len, r_dx, r_dy, r_ratio = _extract_hand_traj(
        r_coords, r_pres, r_scales, MOTION_TRAJ_POINTS
    )

    stats = np.array(
        [l_len, l_dx, l_dy, r_len, r_dx, r_dy, l_ratio, r_ratio, pose_delta],
        dtype=np.float32,
    )
    motion_vec = np.concatenate([
        p_start, p_mid, p_end,
        l_rel.flatten(), r_rel.flatten(),
        l_vel.flatten(), r_vel.flatten(),
        stats,
    ]).astype(np.float32)

    motion_energy = max(l_len, r_len) + 0.4 * pose_delta
    return motion_vec, float(motion_energy), float(valid_ratio)


def mirror_pose_features(X):
    """Augmentasi cermin horizontal untuk fitur statis (N, 131)."""
    Xm = np.zeros_like(X, dtype=np.float32)
    left = X[:, 0:63].copy()
    right = X[:, 63:126].copy()
    left[:, 0::3] *= -1.0
    right[:, 0::3] *= -1.0
    Xm[:, 0:63] = right
    Xm[:, 63:126] = left
    Xm[:, 126] = X[:, 126]
    Xm[:, 127] = -X[:, 127]
    Xm[:, 128] = 0.0
    Xm[:, 129] = X[:, 130]
    Xm[:, 130] = X[:, 129]
    return Xm


def mirror_motion_features(X):
    """Augmentasi cermin horizontal untuk fitur gerakan (N, 478)."""
    Xm = np.zeros_like(X, dtype=np.float32)
    for k in range(3):
        s = k * N_FEATURES
        e = s + N_FEATURES
        Xm[:, s:e] = mirror_pose_features(X[:, s:e])

    p = 3 * N_FEATURES
    nt = MOTION_TRAJ_POINTS * 2
    nv = (MOTION_TRAJ_POINTS - 1) * 2

    l_rel = X[:, p:p + nt].copy()
    r_rel = X[:, p + nt:p + 2 * nt].copy()
    l_rel[:, 0::2] *= -1.0
    r_rel[:, 0::2] *= -1.0
    Xm[:, p:p + nt] = r_rel
    Xm[:, p + nt:p + 2 * nt] = l_rel

    pv = p + 2 * nt
    l_vel = X[:, pv:pv + nv].copy()
    r_vel = X[:, pv + nv:pv + 2 * nv].copy()
    l_vel[:, 0::2] *= -1.0
    r_vel[:, 0::2] *= -1.0
    Xm[:, pv:pv + nv] = r_vel
    Xm[:, pv + nv:pv + 2 * nv] = l_vel

    ps = pv + 2 * nv
    Xm[:, ps + 0] = X[:, ps + 3]
    Xm[:, ps + 1] = -X[:, ps + 4]
    Xm[:, ps + 2] = X[:, ps + 5]
    Xm[:, ps + 3] = X[:, ps + 0]
    Xm[:, ps + 4] = -X[:, ps + 1]
    Xm[:, ps + 5] = X[:, ps + 2]
    Xm[:, ps + 6] = X[:, ps + 7]
    Xm[:, ps + 7] = X[:, ps + 6]
    Xm[:, ps + 8] = X[:, ps + 8]
    return Xm