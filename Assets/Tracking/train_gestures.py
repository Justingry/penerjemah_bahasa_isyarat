"""Latih klasifikasi gestur statis (gesture_model.joblib) dan gerakan (motion_model.joblib)
dengan evaluasi kronologis per label sebelum augmentasi."""
import csv
import os

import joblib
import numpy as np
from sklearn.metrics import classification_report, confusion_matrix
from sklearn.svm import SVC

from gesture_utils import (
    MOTION_BG_LABEL,
    MOTION_N_FEATURES,
    MOTION_SEQ_LEN,
    MOTION_TRAJ_POINTS,
    N_FEATURES,
    mirror_motion_features,
    mirror_pose_features,
)

BASE = os.path.dirname(os.path.abspath(__file__))
DATA = os.path.join(BASE, "data", "gestures.csv")
MOTION_DATA = os.path.join(BASE, "data", "motion_gestures.csv")
OUT = os.path.join(BASE, "model", "gesture_model.joblib")
MOTION_OUT = os.path.join(BASE, "model", "motion_model.joblib")

FLIP_ONLY_CLASSES = set()


def is_two_hand_class(vecs):
    arr = np.asarray(vecs, dtype=np.float32)
    return float(((arr[:, 129] == 1.0) & (arr[:, 130] == 1.0)).mean()) > 0.70


def filter_static_dropouts_and_dups(vecs, two_hand):
    arr = np.asarray(vecs, dtype=np.float32)
    arr[:, 128] = 0.0
    if two_hand:
        mask = (arr[:, 129] == 1.0) & (arr[:, 130] == 1.0)
    else:
        mask = (arr[:, 129] + arr[:, 130]) == 1.0
    clean = arr[mask]
    if len(clean) == 0:
        return clean
    # Hapus baris duplikat persis dengan tetap mempertahankan urutan kronologis
    _, first_idx = np.unique(clean, axis=0, return_index=True)
    return clean[np.sort(first_idx)]


def repair_and_filter_motion(vecs, min_clip_energy=0.30):
    """Perbaiki flip Left<->Right pada klip 1 tangan, buang klip bocor 2 tangan / terlalu diam / dropout."""
    arr = np.asarray(vecs, dtype=np.float32)
    dom_two = float(((arr[:, -3] > 0.5) & (arr[:, -2] > 0.5)).mean()) > 0.5

    p = 3 * N_FEATURES
    nt = MOTION_TRAJ_POINTS * 2
    nv = (MOTION_TRAJ_POINTS - 1) * 2
    pv = p + 2 * nt
    ps = pv + 2 * nv

    kept = []
    repaired_cnt = 0
    dropped_cnt = 0

    for row in arr:
        r = row.copy()
        l_rat, r_rat = float(r[ps + 6]), float(r[ps + 7])

        if dom_two:
            en = max(float(r[ps + 0]), float(r[ps + 3])) + 0.4 * float(r[ps + 8])
            if l_rat < 0.75 or r_rat < 0.75 or en < min_clip_energy:
                dropped_cnt += 1
                continue
            kept.append(r)
            continue

        # Kelas 1 tangan: buang klip yang benar-benar berisi 2 tangan bersamaan
        has_both_snap = any(
            (r[k * N_FEATURES + 129] > 0.5 and r[k * N_FEATURES + 130] > 0.5)
            for k in range(3)
        )
        if has_both_snap or (l_rat >= 0.45 and r_rat >= 0.45):
            dropped_cnt += 1
            continue

        dom_left = l_rat >= r_rat
        was_flipped = (dom_left and r_rat > 0.0) or ((not dom_left) and l_rat > 0.0)

        if was_flipped:
            for k in range(3):
                s = k * N_FEATURES
                if dom_left and r[s + 129] < 0.5 and r[s + 130] > 0.5:
                    r[s:s + 63] = r[s + 63:s + 126]
                    r[s + 63:s + 129] = 0.0
                    r[s + 129] = 1.0
                    r[s + 130] = 0.0
                elif (not dom_left) and r[s + 129] > 0.5 and r[s + 130] < 0.5:
                    r[s + 63:s + 126] = r[s:s + 63]
                    r[s:s + 63] = 0.0
                    r[s + 126:s + 129] = 0.0
                    r[s + 129] = 0.0
                    r[s + 130] = 1.0

            if dom_left:
                r[p + nt:p + 2 * nt] = 0.0
                r[pv + nv:pv + 2 * nv] = 0.0
                r[ps + 3:ps + 6] = 0.0
                r[ps + 6] = 1.0
                r[ps + 7] = 0.0
            else:
                r[p:p + nt] = 0.0
                r[pv:pv + nv] = 0.0
                r[ps + 0:ps + 3] = 0.0
                r[ps + 6] = 0.0
                r[ps + 7] = 1.0

            r[ps + 8] = float(
                np.linalg.norm(r[2 * N_FEATURES:2 * N_FEATURES + 126] - r[0:126]) / np.sqrt(126.0)
            )
            repaired_cnt += 1

        en = max(float(r[ps + 0]), float(r[ps + 3])) + 0.4 * float(r[ps + 8])
        if en < min_clip_energy:
            dropped_cnt += 1
            continue
        kept.append(r)

    return np.asarray(kept, dtype=np.float32), repaired_cnt, dropped_cnt


def prepare_augmented(arr, label):
    if label in FLIP_ONLY_CLASSES:
        return mirror_pose_features(arr)
    return np.vstack([arr, mirror_pose_features(arr)])


def build_static_classifier():
    return SVC(C=5.0, gamma="scale", probability=True, random_state=42)


def build_motion_classifier():
    # Fitur sudah dinormalisasi dengan skala telapak. Hindari memperbesar
    # noise kolom yang hampir selalu nol (slot tangan kosong).
    return SVC(C=10.0, gamma=0.01, probability=True, random_state=42)


def synthesize_motion_negatives(static_vecs, n_samples=100, seed=42):
    """Buat sampel _BUKAN_GERAKAN dari data statis (tangan diam + transisi acak)."""
    if len(static_vecs) == 0:
        return np.zeros((0, MOTION_N_FEATURES), dtype=np.float32)

    rng = np.random.default_rng(seed)
    n = len(static_vecs)
    nt = MOTION_TRAJ_POINTS
    nv = nt - 1
    out = []

    for i in range(n_samples):
        if i % 2 == 0:
            base = static_vecs[rng.integers(0, n)].copy()
            p_start = base + rng.normal(0, 0.015, size=N_FEATURES).astype(np.float32)
            p_mid = base + rng.normal(0, 0.015, size=N_FEATURES).astype(np.float32)
            p_end = base + rng.normal(0, 0.015, size=N_FEATURES).astype(np.float32)
            for pt in (p_start, p_mid, p_end):
                pt[128] = 0.0
                pt[129:131] = base[129:131]
            pose_delta = float(np.linalg.norm(p_end[:126] - p_start[:126]) / np.sqrt(126.0))
            traj = rng.normal(0, 0.03, size=(nt, 2)).astype(np.float32)
            traj[0] = 0.0
            has_l, has_r = base[129] > 0.5, base[130] > 0.5
        else:
            p_start = static_vecs[rng.integers(0, n)].copy()
            p_end = static_vecs[rng.integers(0, n)].copy()
            p_mid = 0.5 * (p_start + p_end)
            p_mid[128] = 0.0
            p_mid[129:131] = np.maximum(p_start[129:131], p_end[129:131])
            pose_delta = float(np.linalg.norm(p_end[:126] - p_start[:126]) / np.sqrt(126.0))
            t = np.linspace(0.0, 1.0, nt)[:, None]
            traj = (t * rng.uniform(-1.3, 1.3, size=(1, 2))).astype(np.float32)
            has_l, has_r = p_mid[129] > 0.5, p_mid[130] > 0.5

        vel = np.diff(traj, axis=0)
        path_len = float(np.sum(np.linalg.norm(vel, axis=1)))
        l_rel = traj if has_l else np.zeros((nt, 2), dtype=np.float32)
        r_rel = traj if has_r else np.zeros((nt, 2), dtype=np.float32)
        l_vel = vel if has_l else np.zeros((nv, 2), dtype=np.float32)
        r_vel = vel if has_r else np.zeros((nv, 2), dtype=np.float32)
        stats = np.array(
            [
                path_len if has_l else 0.0, float(l_rel[-1, 0]), float(l_rel[-1, 1]),
                path_len if has_r else 0.0, float(r_rel[-1, 0]), float(r_rel[-1, 1]),
                1.0 if has_l else 0.0, 1.0 if has_r else 0.0, pose_delta,
            ],
            dtype=np.float32,
        )
        out.append(np.concatenate([
            p_start, p_mid, p_end,
            l_rel.flatten(), r_rel.flatten(),
            l_vel.flatten(), r_vel.flatten(),
            stats,
        ]))
    return np.asarray(out, dtype=np.float32)


def augment_motion(arr, seed=42):
    """Augmentasi cermin horizontal + variasi skala lintasan (+/-15%) & noise ringan."""
    rng = np.random.default_rng(seed)
    mir = mirror_motion_features(arr)
    base = np.vstack([arr, mir])

    scaled = base.copy()
    traj_start = 3 * N_FEATURES
    traj_end = MOTION_N_FEATURES - 3
    factors = rng.uniform(0.85, 1.15, size=(len(scaled), 1)).astype(np.float32)
    scaled[:, traj_start:traj_end] *= factors
    scaled[:, :traj_start] += rng.normal(0.0, 0.015, size=scaled[:, :traj_start].shape).astype(np.float32)
    return np.vstack([base, scaled])


def print_confidence_summary(clf, Xte, yte, ignore_labels=()):
    proba = clf.predict_proba(Xte)
    pred = clf.classes_[np.argmax(proba, axis=1)]
    max_p = np.max(proba, axis=1)
    sp = np.sort(proba, axis=1)
    margins = sp[:, -1] - sp[:, -2]
    threshold = 0.66 if ignore_labels else 0.70
    print("Skor mentah sebelum pemeriksaan gerak, cahaya, dan stabilitas")
    mask = (max_p >= threshold) & (margins >= 0.25)
    fg = ~np.isin(yte, ignore_labels)
    print("Benar dan lolos:", ((pred == yte) & mask & fg).sum(), "/", fg.sum(),
          "Salah dan lolos:", ((pred != yte) & mask & ~np.isin(pred, ignore_labels)).sum())
    for lbl in sorted(np.unique(yte)):
        if lbl in ignore_labels:
            continue
        m = yte == lbl
        ok = pred[m] == lbl
        passed = ok & mask[m]
        print(f"  {lbl:14s}: acc={ok.mean():.3f} | mean_conf={max_p[m].mean():.3f} | pass_{threshold}={passed.mean():.3f}")


def train_static_model(skip_labels):
    with open(DATA, encoding="utf-8") as f:
        rows = list(csv.reader(f))[1:]

    by = {}
    for r in rows:
        if len(r) == N_FEATURES + 1:
            if r[0] in skip_labels:
                continue
            try:
                by.setdefault(r[0], []).append([float(v) for v in r[1:]])
            except ValueError:
                continue

    print("=== [1/2] LATIH MODEL STATIS ===")
    print("Jumlah sampel mentah per kelas:", {k: len(v) for k, v in sorted(by.items())})

    clean_by_label = {}
    dropped = 0
    for label, vecs in sorted(by.items()):
        two_hand = is_two_hand_class(vecs)
        cleaned = filter_static_dropouts_and_dups(vecs, two_hand)
        dropped += len(vecs) - len(cleaned)
        if len(cleaned) > 0:
            clean_by_label[label] = cleaned
    print(f"[Auto-Clean] Dropout & duplikat statis dibuang: {dropped}")



    Xtr_list, ytr_list, Xte_list, yte_list = [], [], [], []
    Xall_list, yall_list = [], []
    raw_clean_pool = []
    train_pool, test_pool = [], []

    for label, arr in sorted(clean_by_label.items()):
        k = int(len(arr) * 0.8)
        tr, te = arr[:k], arr[k:]
        if len(tr) > 0:
            tr_aug = prepare_augmented(tr, label)
            Xtr_list.append(tr_aug)
            ytr_list.extend([label] * len(tr_aug))
        if len(te) > 0:
            te_eval = mirror_pose_features(te) if label in FLIP_ONLY_CLASSES else te
            Xte_list.append(te_eval)
            yte_list.extend([label] * len(te_eval))
        train_pool.append(tr)
        test_pool.append(te)
        raw_clean_pool.append(arr)
        all_aug = prepare_augmented(arr, label)
        Xall_list.append(all_aug)
        yall_list.extend([label] * len(all_aug))

    Xtr = np.vstack(Xtr_list)
    Xte = np.vstack(Xte_list)
    ytr = np.array(ytr_list)
    yte = np.array(yte_list)

    model = build_static_classifier().fit(Xtr, ytr)
    pred = model.classes_[model.predict_proba(Xte).argmax(1)]
    print(classification_report(yte, pred, digits=3, zero_division=0))
    print_confidence_summary(model, Xte, yte)

    X_all = np.vstack(Xall_list)
    y_all = np.array(yall_list)
    final = build_static_classifier().fit(X_all, y_all)
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    joblib.dump(final, OUT)
    print(f"Model statis tersimpan: {OUT} ({len(X_all)} total sampel latih)\n")

    return np.vstack(train_pool), np.vstack(test_pool), np.vstack(raw_clean_pool)


def negatives(pool, n, seed):
    # Sertakan pose tetap yang bergeser supaya gerak biasa tidak menjadi kata.
    neg = synthesize_motion_negatives(pool, n_samples=n, seed=seed)
    rng = np.random.default_rng(seed)
    extra = []
    for pose in pool[rng.integers(len(pool), size=n // 2)]:
        path = np.linspace([0., 0.], rng.uniform(-1., 1., 2), MOTION_TRAJ_POINTS)
        path += rng.normal(0., .018, path.shape)
        path -= path[0].copy()
        left, right = (path * flag for flag in pose[-2:])
        vl, vr = np.diff(left, axis=0), np.diff(right, axis=0)
        stats = [np.linalg.norm(vl, axis=1).sum(), *left[-1],
                 np.linalg.norm(vr, axis=1).sum(), *right[-1], *pose[-2:], 0.]
        extra.append(np.concatenate([pose, pose, pose, left.ravel(), right.ravel(),
                                     vl.ravel(), vr.ravel(), stats]))
    return np.vstack([neg, extra]).astype(np.float32)


def train_motion_model(pools):
    if not os.path.exists(MOTION_DATA):
        print("=== [2/2] MODEL GERAKAN DILEWATI ===")
        return

    with open(MOTION_DATA, encoding="utf-8") as f:
        rows = list(csv.reader(f))[1:]

    by = {}
    for r in rows:
        if len(r) == MOTION_N_FEATURES + 1:
            try:
                by.setdefault(r[0], []).append([float(v) for v in r[1:]])
            except ValueError:
                continue

    if not by:
        print("motion_gestures.csv kosong, model gerakan dilewati.")
        return

    print("=== [2/2] LATIH MODEL GERAKAN ===")
    Xtr_list, ytr_list, Xte_list, yte_list = [], [], [], []
    Xall_list, yall_list = [], []

    clean_counts = {}

    for label, vecs in sorted(by.items()):
        arr, repaired_cnt, dropped_cnt = repair_and_filter_motion(vecs, min_clip_energy=0.30)
        print(
            f"  {label:12s}: mentah={len(vecs):2d} -> bersih={len(arr):2d} "
            f"(diperbaiki flip={repaired_cnt}, dibuang diam/bocor={dropped_cnt})"
        )
        if len(arr) < 3:
            continue
        clean_counts[label] = len(arr)

        k = max(1, int(len(arr) * 0.8))
        tr = arr[:k]
        te = arr[k:] if k < len(arr) else arr[-1:]

        tr_aug = augment_motion(tr, seed=42)
        Xtr_list.append(tr_aug)
        ytr_list.extend([label] * len(tr_aug))

        Xte_list.append(te)
        yte_list.extend([label] * len(te))

        all_aug = augment_motion(arr, seed=100)
        Xall_list.append(all_aug)
        yall_list.extend([label] * len(all_aug))

    if not clean_counts:
        print("Tidak ada kelas gerakan yang cukup setelah pembersihan.")
        return

    for pool, xs, ys, count, seed in (
        (pools[0], Xtr_list, ytr_list, 400, 42),
        (pools[1], Xte_list, yte_list, 200, 99),
        (pools[2], Xall_list, yall_list, 500, 42),
    ):
        neg = negatives(pool, count, seed)
        xs.append(neg)
        ys.extend([MOTION_BG_LABEL] * len(neg))

    Xtr = np.vstack(Xtr_list)
    Xte = np.vstack(Xte_list)
    ytr = np.array(ytr_list)
    yte = np.array(yte_list)

    eval_model = build_motion_classifier().fit(Xtr, ytr)
    pred = eval_model.classes_[eval_model.predict_proba(Xte).argmax(1)]
    print(classification_report(yte, pred, digits=3, zero_division=0))
    print("Urutan kelas gerakan:", list(eval_model.classes_))
    print(confusion_matrix(yte, pred, labels=eval_model.classes_))
    print_confidence_summary(eval_model, Xte, yte, ignore_labels=(MOTION_BG_LABEL,))

    X_all = np.vstack(Xall_list)
    y_all = np.array(yall_list)
    final_motion = build_motion_classifier().fit(X_all, y_all)

    min_energy = 0.30
    bundle = {
        "model": final_motion,
        "seq_len": MOTION_SEQ_LEN,
        "n_features": MOTION_N_FEATURES,
        "classes": [c for c in final_motion.classes_ if c != MOTION_BG_LABEL],
        "min_energy": round(min_energy, 3),
    }
    os.makedirs(os.path.dirname(MOTION_OUT), exist_ok=True)
    joblib.dump(bundle, MOTION_OUT)
    print(
        f"Model gerakan tersimpan: {MOTION_OUT} "
        f"({len(X_all)} sampel latih | ambang energi={bundle['min_energy']})"
    )


def main():
    recorded_motion_labels = set()
    if os.path.exists(MOTION_DATA):
        with open(MOTION_DATA, encoding="utf-8") as f:
            for r in list(csv.reader(f))[1:]:
                if len(r) == MOTION_N_FEATURES + 1:
                    recorded_motion_labels.add(r[0])

    static_pool = train_static_model(skip_labels=recorded_motion_labels)
    train_motion_model(static_pool)


if __name__ == "__main__":
    main()