"""Latih klasifikasi gestur dari data rekaman. Hasil: model/gesture_model.joblib"""
import csv
import os

import joblib
import numpy as np
from sklearn.metrics import classification_report, confusion_matrix
from sklearn.svm import SVC

from gesture_utils import N_FEATURES

BASE = os.path.dirname(os.path.abspath(__file__))
DATA = os.path.join(BASE, "data", "gestures.csv")
OUT = os.path.join(BASE, "model", "gesture_model.joblib")

# Default kosong = kedua orientasi (asli & cermin) diterima sebagai kelas yang sama (D normal & cermin = D).
# Jika ingin kelas tertentu HANYA menerima orientasi kebalikan dari data CSV, masukkan ke set ini, misal {"D"}.
FLIP_ONLY_CLASSES = set()


def is_two_hand_class(vecs):
    """Tentukan apakah kelas dominan 2 tangan (>70% sampel memiliki Left=1 dan Right=1)."""
    arr = np.asarray(vecs, dtype=np.float32)
    return float(((arr[:, 129] == 1.0) & (arr[:, 130] == 1.0)).mean()) > 0.70


def filter_dropouts(vecs, two_hand):
    """Buang frame dropout (misal 1 tangan hilang pada gestur 2 tangan) dan nolkan rel_z."""
    arr = np.asarray(vecs, dtype=np.float32)
    arr[:, 128] = 0.0
    if two_hand:
        mask = (arr[:, 129] == 1.0) & (arr[:, 130] == 1.0)
    else:
        mask = (arr[:, 129] + arr[:, 130]) == 1.0
    return arr[mask]


def mirror_features(X):
    """Augmentasi cermin horizontal: tukar Left <-> Right, balik tanda x dan rel_y."""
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


def prepare_augmented(arr, label):
    if label in FLIP_ONLY_CLASSES:
        return mirror_features(arr)
    return np.vstack([arr, mirror_features(arr)])


def build_classifier():
    # Tanpa StandardScaler karena fitur sudah dinormalisasi oleh skala telapak tangan
    return SVC(C=5.0, gamma="scale", probability=True, random_state=42)


def main():
    with open(DATA, encoding="utf-8") as f:
        rows = list(csv.reader(f))[1:]

    by = {}
    for r in rows:
        if len(r) == N_FEATURES + 1:
            by.setdefault(r[0], []).append([float(v) for v in r[1:]])

    print("Jumlah sampel mentah per kelas:", {k: len(v) for k, v in sorted(by.items())})

    # Uji memakai 20% terakhir tiap kelas (urut rekam)
    Xtr_list, ytr_list, Xte_list, yte_list = [], [], [], []
    Xall_list, yall_list = [], []
    dropped = 0

    for label, vecs in by.items():
        two_hand = is_two_hand_class(vecs)
        k = int(len(vecs) * 0.8)
        tr_clean = filter_dropouts(vecs[:k], two_hand)
        te_clean = filter_dropouts(vecs[k:], two_hand)
        dropped += len(vecs) - len(tr_clean) - len(te_clean)

        if len(tr_clean) > 0:
            tr_aug = prepare_augmented(tr_clean, label)
            Xtr_list.append(tr_aug)
            ytr_list.extend([label] * len(tr_aug))
        if len(te_clean) > 0:
            te_eval = mirror_features(te_clean) if label in FLIP_ONLY_CLASSES else te_clean
            Xte_list.append(te_eval)
            yte_list.extend([label] * len(te_eval))

        all_clean = np.vstack([a for a in (tr_clean, te_clean) if len(a) > 0])
        if len(all_clean) > 0:
            all_aug = prepare_augmented(all_clean, label)
            Xall_list.append(all_aug)
            yall_list.extend([label] * len(all_aug))

    Xtr = np.vstack(Xtr_list)
    Xte = np.vstack(Xte_list)
    ytr = np.array(ytr_list)
    yte = np.array(yte_list)

    print(f"Frame dropout dibuang: {dropped} | Latih (setelah augmentasi): {len(Xtr)} | Uji: {len(Xte)}")

    model = build_classifier().fit(Xtr, ytr)
    pred = model.predict(Xte)
    print(classification_report(yte, pred, digits=3))
    print("Urutan kelas:", list(model.classes_))
    print(confusion_matrix(yte, pred, labels=model.classes_))

    # Model akhir dilatih dengan seluruh data bersih
    X_all = np.vstack(Xall_list)
    y_all = np.array(yall_list)
    final = build_classifier().fit(X_all, y_all)
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    joblib.dump(final, OUT)
    print(f"Model tersimpan: {OUT} ({len(X_all)} total sampel latih)")


if __name__ == "__main__":
    main()