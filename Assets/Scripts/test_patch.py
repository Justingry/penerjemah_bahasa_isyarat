"""Tes geometri dan pemasang untuk proyek versi lampiran."""
from pathlib import Path
from types import SimpleNamespace as P
import ast
import sys
import numpy as np
from patch_ar_layout import patch_pipeline, patch_receiver

def test_geometry(source):
    patched = patch_pipeline(source)
    assert patch_pipeline(patched) == patched
    func = next(x for x in ast.parse(patched).body if isinstance(x, ast.FunctionDef) and x.name == "ar_hand_geometry")
    ns = {"np": np}
    exec(compile(ast.Module(body=[func], type_ignores=[]), "<geometry>", "exec"), ns)
    geom = ns["ar_hand_geometry"]
    def hand(x,y):
        h = [P(x=x,y=y) for _ in range(21)]
        h[0] = P(x=x-.04,y=y+.08)
        h[8] = P(x=x+.03,y=y-.10)
        return h
    l, r = hand(.2,.5), hand(.8,.6)
    assert geom([]) == (None, None, 0)
    assert geom([l]) == ([.2,.5],[.16,.4,.23,.58],1)
    assert geom([l,r]) == ([.5,.55],[.16,.4,.83,.68],2)
    assert geom([r,l]) == geom([l,r])
    assert geom([l, [P(x=float('nan'),y=0)]*21]) == geom([l])
    print("PASS: 0/1/2 tangan, urutan tangan terbalik, batas landmark dan NaN.")

if __name__ == "__main__":
    root = Path(sys.argv[1]) if len(sys.argv) > 1 else Path.cwd()
    test_geometry((root / "Assets/Tracking/run_pipeline.py").read_text(encoding="utf-8-sig"))
    receiver = (root / "Assets/Scripts/Integration/UdpGestureReceiver.cs").read_text(encoding="utf-8-sig")
    assert patch_receiver(patch_receiver(receiver)) == patch_receiver(receiver)
    print("PASS: patch dapat dijalankan ulang tanpa menggandakan field.")
