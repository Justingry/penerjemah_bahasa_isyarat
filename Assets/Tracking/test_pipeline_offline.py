"""Jalankan loop kamera dengan hasil landmark tiruan. Tidak mengirim UDP."""
import json
from types import SimpleNamespace
from unittest.mock import MagicMock, patch
import numpy as np
import run_pipeline as app
from test_detection import rows


def check():
    data = rows("gestures.csv")["A"]
    v = data[len(data)//2]
    hands = []
    for side in range(2):
        wrist = np.array([.44, .45, .0]) + side * .10 * v[126:129]
        xyz = wrist + .10 * v[side*63:(side+1)*63].reshape(21, 3)
        hands.append([app._Point(x,y/app.FEATURE_Y_SCALE,z) for x,y,z in xyz])
    result = SimpleNamespace(hand_landmarks=hands, handedness=[
        [SimpleNamespace(category_name=side, score=.56)] for side in ("Left","Right")])
    camera = MagicMock()
    camera.read.side_effect = [(True, np.full((360,640,3),128,np.uint8))]*10+[KeyboardInterrupt()]
    tx, rx = MagicMock(), MagicMock()
    rx.recvfrom.side_effect = BlockingIOError()
    with patch.object(app, "open_camera", return_value=camera), \
         patch.object(app, "LANDMARKER", __file__), patch.object(app,"SHOW_PREVIEW",False), \
         patch.object(app.socket,"socket",side_effect=[tx,rx]), \
         patch.object(app.vision.HandLandmarker,"create_from_options") as create:
        create.return_value.__enter__.return_value.detect_for_video.return_value = result
        app.main()
    packets = [json.loads(c.args[0]) for c in tx.sendto.call_args_list if c.args[1]==app.UNITY_ADDR]
    assert len(packets)==10
    assert [p["label"] for p in packets if p["new_label"]]==["A"]
    print("10 paket JSON, satu label A. Lulus.")


if __name__ == "__main__":
    check()
