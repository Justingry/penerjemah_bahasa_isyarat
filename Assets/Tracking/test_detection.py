"""Uji tanpa kamera memakai data lokal dan model akhir. Bukan pengukuran akurasi."""
from collections import Counter
from pathlib import Path
import csv
import joblib
import numpy as np
from gesture_detection import Detector
from train_gestures import repair_and_filter_motion

base = Path(__file__).resolve().parent
static = joblib.load(base / "model/gesture_model.joblib")
bundle = joblib.load(base / "model/motion_model.joblib")


def rows(name):
    by = {}
    with open(base / "data" / name, encoding="utf-8") as f:
        for row in list(csv.reader(f))[1:]:
            by.setdefault(row[0], []).append(np.array(row[1:], np.float32))
    return by


def reconstruct(x):
    poses = x[:393].reshape(3, 131)
    paths = x[393:433].reshape(2, 10, 2)
    for i in range(24):
        j = int(i >= 12)
        t = (i - 12*j) / (12-j)
        v = poses[j]*(1-t) + poses[j+1]*t
        v[-2:] = np.round(v[-2:])
        pts = [np.array([np.interp(i, np.linspace(0,23,10), a) for a in p.T])*.1
               if present else None for p, present in zip(paths, v[-2:])]
        yield v, *pts, .1, .1


def run(frames):
    detector = Detector(static, bundle)
    events = []
    for i, frame in enumerate(frames):
        out = detector.step(frame, .58, "CUKUP", i/25)
        if out["new_label"]:
            events.append((str(out["label"]), i))
    return events


if __name__ == "__main__":
    for label, data in rows("motion_gestures.csv").items():
        clips = repair_and_filter_motion(data)[0]
        results = Counter()
        for x in clips:
            frames = list(reconstruct(x))
            events = run(frames + frames[-1:]*4)
            results[tuple(l for l,i in events)] += 1
        print(label, results)
        assert results[(label,)] > 0
    for label, data in rows("gestures.csv").items():
        v = data[len(data)//2]
        pts = [np.zeros(2) if flag else None for flag in v[-2:]]
        frame = (v, *pts, .1, .1)
        events = run([frame]*32)
        assert not any(l in bundle["classes"] for l,i in events)
        if label in ("I", "E", "MANTAP", "NETRAL", "A"):
            assert [l for l,i in events] == ([] if label=="NETRAL" else [label]), (label,events)
    print("Uji pose diam lulus.")
