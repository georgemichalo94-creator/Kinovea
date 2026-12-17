"""The training of our own model of the swimmer under the water from the pictures marked in Kinovea Swim («Σημάδεμα σκελετού»).

    python train.py --data "C:\\Users\\...\\Documents\\KinoveaSwimPose" --out runs\\v1

The athletes kept for the check are never trained on: after every few epochs the model is measured on them (the error of each point
in parts of the length of the trunk, and how many points fall within a tenth of it). The best model is kept in <out>\\best.pt;
export_onnx.py makes the file for Kinovea from it.
"""
import argparse
import json
import math
import os
import random
import sys
import time

import numpy as np
import torch
from torch.utils.data import DataLoader, Dataset

from swimpose.data import KEYPOINTS, K, decode, read, sample, torso
from swimpose.model import SwimPose


class Pictures(Dataset):
    def __init__(self, items, train, seed=0):
        self.items, self.train, self.seed = items, train, seed
        self.epoch = 0

    def __len__(self):
        return len(self.items)

    def __getitem__(self, i):
        rng = random.Random((self.seed * 1000003 + self.epoch * 7919 + i) if self.train else i)
        x, target, weights, m = sample(self.items[i], self.train, rng)
        return torch.from_numpy(x), torch.from_numpy(target), torch.from_numpy(weights), torch.from_numpy(m), i


def loss_of(pred, target, weights):
    w = weights[:, :, None, None]
    return (((pred - target) ** 2) * w).mean() * 1000


def measure(model, items, device, batch=16):
    """The errors on the pictures of the check: per point and overall, in parts of the trunk; PCK at 0.1 of the trunk."""
    model.eval()
    loader = DataLoader(Pictures(items, False), batch_size=batch, shuffle=False, num_workers=0)
    errors = [[] for _ in range(K)]
    with torch.no_grad():
        for x, _, _, m, idx in loader:
            heat = model(x.to(device).float()).float().cpu().numpy()
            for b in range(heat.shape[0]):
                it = items[int(idx[b])]
                px, py, _ = decode(heat[b], m[b].numpy())
                t = torso(it["x"], it["y"], it["s"])
                if not (t > 0):
                    continue
                for k in range(K):
                    if it["s"][k] in (1, 2):
                        errors[k].append(math.hypot(px[k] - it["x"][k], py[k] - it["y"][k]) / t)
    every = [e for per in errors for e in per]
    result = {
        "pictures": len(items),
        "mean": float(np.mean(every)) if every else float("nan"),
        "pck10": float(np.mean([e <= 0.1 for e in every])) if every else float("nan"),
        "points": {KEYPOINTS[k]: (float(np.mean(errors[k])) if errors[k] else None) for k in range(K)},
    }
    model.train()
    return result


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--data", required=True, help="the folder of the dataset (dataset.json and images)")
    ap.add_argument("--out", default="runs/v1")
    ap.add_argument("--depth", type=int, default=50, choices=[18, 50])
    ap.add_argument("--epochs", type=int, default=140)
    ap.add_argument("--batch", type=int, default=32)
    ap.add_argument("--lr", type=float, default=5e-4)
    ap.add_argument("--workers", type=int, default=4)
    ap.add_argument("--every", type=int, default=5, help="measure on the athletes of the check every so many epochs")
    ap.add_argument("--resume", default="", help="start from a model of before (best.pt)")
    ap.add_argument("--no-pretrained", action="store_true", help="(the checks of the build) no weights of ImageNet")
    ap.add_argument("--cpu", action="store_true")
    a = ap.parse_args()

    os.makedirs(a.out, exist_ok=True)
    device = torch.device("cuda" if torch.cuda.is_available() and not a.cpu else "cpu")
    train_items, check_items = read(a.data)
    print(f"pictures: {len(train_items)} for the training, {len(check_items)} of the athletes kept for the check · {device}", flush=True)
    if len(train_items) < 8:
        sys.exit("Too few marked pictures for a training.")
    if not check_items:
        print("No athlete kept for the check yet: the model is measured on a part of the training pictures (not a fair check).", flush=True)
        random.Random(1).shuffle(train_items)
        n = max(1, len(train_items) // 10)
        check_items, train_items = train_items[:n], train_items[n:]

    model = SwimPose(a.depth, pretrained=not a.no_pretrained).to(device)
    if a.resume:
        state = torch.load(a.resume, map_location="cpu")
        model.load_state_dict(state["model"])
        print("from", a.resume, flush=True)
    data = Pictures(train_items, True)
    loader = DataLoader(data, batch_size=min(a.batch, len(train_items)), shuffle=True, num_workers=a.workers, drop_last=True,
                        persistent_workers=a.workers > 0)
    optimizer = torch.optim.AdamW(model.parameters(), lr=a.lr, weight_decay=1e-4)
    steps = a.epochs * max(1, len(loader))
    warm = max(1, min(500, steps // 10))
    schedule = torch.optim.lr_scheduler.LambdaLR(
        optimizer, lambda i: (i + 1) / warm if i < warm else 0.5 * (1 + math.cos(math.pi * (i - warm) / max(1, steps - warm))))
    scaler = torch.cuda.amp.GradScaler(enabled=device.type == "cuda")
    best = float("inf")
    log = open(os.path.join(a.out, "log.txt"), "a", encoding="utf-8")
    started = time.time()
    for epoch in range(1, a.epochs + 1):
        data.epoch = epoch
        total, n = 0.0, 0
        for x, target, weights, _, _ in loader:
            x, target, weights = x.to(device).float(), target.to(device), weights.to(device)
            with torch.autocast(device_type=device.type, enabled=device.type == "cuda"):
                pred = model(x)
            loss = loss_of(pred.float(), target, weights)
            optimizer.zero_grad(set_to_none=True)
            scaler.scale(loss).backward()
            scaler.step(optimizer)
            scaler.update()
            schedule.step()
            total += float(loss) * x.shape[0]
            n += x.shape[0]
        line = f"epoch {epoch}/{a.epochs} · loss {total / max(1, n):.4f} · {time.time() - started:.0f} s"
        if epoch % a.every == 0 or epoch == a.epochs:
            m = measure(model, check_items, device)
            line += f" · check: error {m['mean']:.3f} of the trunk, {100 * m['pck10']:.1f}% within a tenth"
            if m["mean"] < best:
                best = m["mean"]
                torch.save({"model": model.state_dict(), "depth": a.depth, "epoch": epoch, "check": m, "keypoints": KEYPOINTS},
                           os.path.join(a.out, "best.pt"))
                with open(os.path.join(a.out, "check.json"), "w", encoding="utf-8") as f:
                    json.dump(m, f, indent=1, ensure_ascii=False)
                line += " · best"
        print(line, flush=True)
        log.write(line + "\n")
        log.flush()
    torch.save({"model": model.state_dict(), "depth": a.depth, "epoch": a.epochs, "keypoints": KEYPOINTS}, os.path.join(a.out, "last.pt"))
    print(f"done: the best model in {os.path.join(a.out, 'best.pt')} (error {best:.3f} of the trunk)", flush=True)


if __name__ == "__main__":
    main()
