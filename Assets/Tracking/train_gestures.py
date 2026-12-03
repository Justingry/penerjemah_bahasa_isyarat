"""Latih klasifikasi gestur dari data rekaman. Hasil: model/gesture_model.joblib"""
import csv
import os

import joblib
from sklearn.ensemble import RandomForestClassifier
from sklearn.metrics import classification_report, confusion_matrix

BASE = os.path.dirname(__file__)
DATA = os.path.join(BASE, "data", "gestures.csv")
OUT = os.path.join(BASE, "model", "gesture_model.joblib")

with open(DATA) as f:
    rows = list(csv.reader(f))[1:]
by = {}
for r in rows:
    by.setdefault(r[0], []).append([float(v) for v in r[1:]])
print({k: len(v) for k, v in by.items()})

# Uji memakai 20% terakhir tiap kelas (urut rekam), bukan acak: frame berurutan
# itu mirip, jadi pemisahan acak akan membuat akurasi tampak terlalu bagus.
Xtr, ytr, Xte, yte = [], [], [], []
for label, vecs in by.items():
    k = int(len(vecs) * 0.8)
    Xtr += vecs[:k]; ytr += [label] * k
    Xte += vecs[k:]; yte += [label] * (len(vecs) - k)

model = RandomForestClassifier(n_estimators=300, random_state=42).fit(Xtr, ytr)
pred = model.predict(Xte)
print(classification_report(yte, pred, digits=3))
print("Urutan kelas:", list(model.classes_))
print(confusion_matrix(yte, pred, labels=model.classes_))

# model akhir dilatih dengan semua data
X = Xtr + Xte
y = ytr + yte
final = RandomForestClassifier(n_estimators=300, random_state=42).fit(X, y)
os.makedirs(os.path.dirname(OUT), exist_ok=True)
joblib.dump(final, OUT)
print("Model tersimpan:", OUT)