"""Tiga rangkaian per kelas. Pergelangan diberi jitter sintetis."""
from collections import Counter
import numpy as np
from test_detection import rows, run, bundle

rng = np.random.default_rng(43)
for label, data in rows("gestures.csv").items():
    result = Counter()
    for k in [0, len(data)//2, len(data)-40]:
        seq = []
        for v in data[k:k+40]:
            pts = [rng.normal(0, .003, 2) if flag else None for flag in v[-2:]]
            seq.append((v, *pts, .1, .1))
        labels = tuple(l for l, i in run(seq))
        assert not set(labels).intersection(bundle["classes"]), (label, labels)
        result[labels] += 1
    expected = () if label == "NETRAL" else (label,)
    if result[expected] != 3:
        print(label, result)
print("Tidak ada label gerak dari 84 rangkaian statis dengan jitter.")
