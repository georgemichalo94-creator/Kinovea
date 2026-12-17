"""The trained model as an ONNX file for Kinovea Swim (its DNN of OpenCV, on the processor).

    python export_onnx.py --ckpt runs\\v1\\best.pt --out swim_pose_v1.onnx

The file takes one picture of 384 × 192 (the box of the swimmer, RGB 0..255, 1 × 3 × 192 × 384) and gives 18 heatmaps of 96 × 48;
the point of each is its maximum (× 4 in the box). It is checked with OpenCV when OpenCV is there (the same heatmaps as PyTorch).
"""
import argparse
import json
import os

import numpy as np
import torch

from swimpose.data import INPUT_H, INPUT_W, KEYPOINTS
from swimpose.model import SwimPose


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--ckpt", required=True)
    ap.add_argument("--out", required=True)
    a = ap.parse_args()

    state = torch.load(a.ckpt, map_location="cpu")
    model = SwimPose(state.get("depth", 50), pretrained=False)
    model.load_state_dict(state["model"])
    model.eval()
    x = torch.rand(1, 3, INPUT_H, INPUT_W) * 255
    try:
        # The exporter of TorchScript (newer PyTorch would take the one of TorchDynamo, which wants onnxscript).
        torch.onnx.export(model, x, a.out, input_names=["input"], output_names=["heatmaps"], opset_version=13, do_constant_folding=True,
                          dynamo=False)
    except TypeError:
        torch.onnx.export(model, x, a.out, input_names=["input"], output_names=["heatmaps"], opset_version=13, do_constant_folding=True)
    with torch.no_grad():
        ref = model(x).numpy()
    info = {"input": [1, 3, INPUT_H, INPUT_W], "output": list(ref.shape), "keypoints": KEYPOINTS, "epoch": state.get("epoch"),
            "check": state.get("check")}
    try:
        import onnx
        onnx.checker.check_model(onnx.load(a.out))
        info["onnx_checker"] = "ok"
    except ImportError:
        info["onnx_checker"] = "not installed"
    try:
        import cv2
        net = cv2.dnn.readNetFromONNX(a.out)
        blob = cv2.dnn.blobFromImage(np.ascontiguousarray(x[0].numpy().transpose(1, 2, 0)), 1.0, (INPUT_W, INPUT_H), (0, 0, 0), False, False)
        net.setInput(blob)
        out = net.forward()
        info["opencv"] = {"shape": list(out.shape), "max_difference": float(np.abs(out - ref).max())}
    except ImportError:
        info["opencv"] = "not installed"
    with open(os.path.splitext(a.out)[0] + ".json", "w", encoding="utf-8") as f:
        json.dump(info, f, indent=1, ensure_ascii=False)
    print(json.dumps({k: v for k, v in info.items() if k != "check"}, ensure_ascii=False))


if __name__ == "__main__":
    main()
