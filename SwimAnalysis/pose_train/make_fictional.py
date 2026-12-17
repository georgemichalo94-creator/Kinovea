"""A FICTIONAL dataset (drawn swimmers on a blue background, athletes by letters) in the shape Kinovea Swim writes, for the checks
of the build: the training and the export run on it in a few minutes. No real picture.

    python make_fictional.py --out /tmp/fictional --n 48
"""
import argparse
import json
import math
import os
import random

import cv2
import numpy as np

from swimpose.data import K

BONES = [(2, 3), (3, 4), (4, 5), (2, 6), (6, 7), (7, 8), (8, 9), (10, 11), (11, 12), (12, 13), (10, 14), (14, 15), (15, 16), (16, 17), (0, 1)]


def pose(rng, w, h):
    """The 18 points of a drawn swimmer lying along the water, its limbs at random angles."""
    cx, cy = rng.uniform(0.35, 0.65) * w, rng.uniform(0.4, 0.6) * h
    L = rng.uniform(0.11, 0.16) * w
    tilt = math.radians(rng.uniform(-15, 15))
    d = 1 if rng.random() < 0.5 else -1
    ux, uy = d * math.cos(tilt), math.sin(tilt)
    x, y = np.zeros(K, np.float32), np.zeros(K, np.float32)
    sh = (cx + ux * L * 0.5, cy + uy * L * 0.5)
    hp = (cx - ux * L * 0.5, cy - uy * L * 0.5)

    def limb(start, angle, length):
        a = math.atan2(uy, ux) + math.radians(angle)
        return start[0] + math.cos(a) * length, start[1] + math.sin(a) * length

    for side, off in ((2, 0), (10, -4)):
        s = (sh[0], sh[1] + off)
        e = limb(s, rng.uniform(-60, 60), L * 0.55)
        wr = limb(e, rng.uniform(-60, 60), L * 0.5)
        f = limb(wr, rng.uniform(-20, 20), L * 0.35)
        hip = (hp[0], hp[1] + off)
        kn = limb(hip, 180 + rng.uniform(-40, 40), L * 0.85)
        an = limb(kn, 180 + rng.uniform(-90, 30), L * 0.8)
        to = limb(an, 180 + rng.uniform(-30, 60), L * 0.3)
        for k, p in enumerate((s, e, wr, f, hip, kn, an, to)):
            x[side + k], y[side + k] = p
    head = limb(sh, 0, L * 0.45)
    x[0], y[0] = limb(head, -10, L * 0.15)
    x[1], y[1] = limb(head, 80, L * 0.15)
    return x, y


def draw(x, y, w, h, rng):
    img = np.zeros((h, w, 3), np.uint8)
    top, bottom = np.array([194, 156, 58]), np.array([87, 59, 10])
    for r in range(h):
        img[r] = (top + (bottom - top) * r / h).astype(np.uint8)
    for k in range(3):
        cv2.line(img, (int(rng.uniform(0, w)), 0), (int(rng.uniform(0, w)), h), (220, 230, 240), 6)
    for a, b in BONES:
        far = a >= 10
        colour = (120, 116, 122) if far else (141, 151, 181)
        cv2.line(img, (int(x[a]), int(y[a])), (int(x[b]), int(y[b])), colour, 14 if a in (2, 10) and b in (6, 14) else 8, cv2.LINE_AA)
    cv2.circle(img, (int((x[0] + x[1]) / 2), int((y[0] + y[1]) / 2)), 14, (46, 87, 228), -1, cv2.LINE_AA)
    return cv2.GaussianBlur(img, (3, 3), 0)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", required=True)
    ap.add_argument("--n", type=int, default=48)
    a = ap.parse_args()
    rng = random.Random(5)
    os.makedirs(os.path.join(a.out, "images"), exist_ok=True)
    w, h = 640, 360
    clips, frames = [], []
    athletes = ["Αθλητής " + c for c in "ΑΒΓΔΕΖΗΘ"]
    for i, name in enumerate(athletes):
        key = "fic%02d" % i
        clips.append({"Key": key, "Path": key + ".mp4", "Athlete": name, "Style": "fs", "Kind": "start", "View": "side", "Underwater": 1,
                      "Width": w, "Height": h})
    for n in range(a.n):
        clip = clips[n % len(clips)]
        x, y = pose(rng, w, h)
        s = [2] * K
        for k in range(10, 18):
            s[k] = 1
        fid = "%s_%07d" % (clip["Key"], n * 100)
        cv2.imwrite(os.path.join(a.out, "images", fid + ".jpg"), draw(x, y, w, h, rng))
        frames.append({"Id": fid, "Clip": clip["Key"], "Time": n * 0.1, "Width": w, "Height": h, "Image": "images/" + fid + ".jpg",
                       "Status": "done", "X": [float(v) for v in x], "Y": [float(v) for v in y], "S": s, "P": [False] * K})
    held = ["αθλητησ θ"]
    with open(os.path.join(a.out, "dataset.json"), "w", encoding="utf-8") as f:
        json.dump({"Version": 1, "Clips": clips, "Frames": frames, "Held": held}, f, ensure_ascii=False)
    print("fictional dataset:", len(frames), "pictures of", len(clips), "athletes")


if __name__ == "__main__":
    main()
