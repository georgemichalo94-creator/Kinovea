"""The marked pictures of Kinovea Swim («Σημάδεμα σκελετού», 2.57.0) as training samples.

The dataset folder holds dataset.json (the videos, the pictures and their 18 points) and the pictures in images/. A picture is used
when it is marked (Status "done") and its video is not left out (Underwater 0). The athletes kept for the check (Held) are never used
for the training: their pictures are the validation.

States of a point (S): 0 not placed, 1 hidden (an estimate), 2 seen, 3 not seen and not guessed.
"""
import json
import math
import os
import random
import unicodedata

import cv2
import numpy as np

KEYPOINTS = [
    "head_top", "chin",
    "r_shoulder", "r_elbow", "r_wrist", "r_fingertips", "r_hip", "r_knee", "r_ankle", "r_toe",
    "l_shoulder", "l_elbow", "l_wrist", "l_fingertips", "l_hip", "l_knee", "l_ankle", "l_toe",
]
K = len(KEYPOINTS)
# The same point on the other side (a picture flipped left-right exchanges the sides).
FLIP = [0, 1] + list(range(10, 18)) + list(range(2, 10))
HIDDEN, SEEN, OUT = 1, 2, 3

# The size of the input of the model (width × height: a swimmer lies along the water) and of its heatmaps (a quarter).
INPUT_W, INPUT_H = 384, 192
HEAT_W, HEAT_H = INPUT_W // 4, INPUT_H // 4
MEAN = np.array([0.485, 0.456, 0.406], np.float32) * 255
STD = np.array([0.229, 0.224, 0.225], np.float32) * 255


def plain(s):
    """As SwimPoseDataset.Plain: lower case without accents (and σ for ς)."""
    if not s:
        return ""
    d = unicodedata.normalize("NFD", s)
    d = "".join(c for c in d if unicodedata.category(c) != "Mn")
    return unicodedata.normalize("NFC", d).lower().replace("ς", "σ")


def read(root):
    """The marked pictures of a dataset folder, split into (train, check) by the athletes kept for the check."""
    with open(os.path.join(root, "dataset.json"), encoding="utf-8-sig") as f:
        d = json.load(f)
    held = set(d.get("Held") or [])
    clips = {c["Key"]: c for c in d.get("Clips") or []}
    train, check = [], []
    for fr in d.get("Frames") or []:
        if fr.get("Status") != "done":
            continue
        c = clips.get(fr.get("Clip"))
        if c is None or c.get("Underwater", -1) == 0 or c.get("Error"):
            continue
        path = os.path.join(root, fr["Image"].replace("/", os.sep))
        if not os.path.exists(path):
            continue
        x = np.array(fr["X"], np.float32)
        y = np.array(fr["Y"], np.float32)
        s = np.array(fr["S"], np.int32)
        if len(x) != K or ((s == SEEN) | (s == HIDDEN)).sum() < 4:
            continue
        athlete = plain(c.get("Athlete", "")).strip()
        sample = {
            "id": fr["Id"], "image": path, "x": x, "y": y, "s": s, "athlete": athlete,
            "style": c.get("Style", ""), "kind": c.get("Kind", ""), "view": c.get("View", ""),
        }
        (check if athlete and athlete in held else train).append(sample)
    return train, check


def box_of(x, y, s, margin=0.15):
    """The box of the swimmer (centre, width, height) around the points placed, at the shape of the input (2:1)."""
    m = (s == SEEN) | (s == HIDDEN)
    x0, x1 = float(x[m].min()), float(x[m].max())
    y0, y1 = float(y[m].min()), float(y[m].max())
    w, h = max(x1 - x0, 8.0), max(y1 - y0, 8.0)
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    w, h = w * (1 + 2 * margin), h * (1 + 2 * margin)
    aspect = INPUT_W / INPUT_H
    if w / h > aspect:
        h = w / aspect
    else:
        w = h * aspect
    return cx, cy, w, h


def crop_matrix(cx, cy, w, h, angle=0.0):
    """The affine transform from the picture to the input of the model (the box to INPUT_W × INPUT_H, turned by `angle` degrees)."""
    scale = INPUT_W / w
    a = math.radians(angle)
    cos, sin = math.cos(a) * scale, math.sin(a) * scale
    m = np.array([[cos, sin, 0.0], [-sin, cos, 0.0]], np.float32)
    m[0, 2] = INPUT_W / 2 - (m[0, 0] * cx + m[0, 1] * cy)
    m[1, 2] = INPUT_H / 2 - (m[1, 0] * cx + m[1, 1] * cy)
    return m


def heatmaps(px, py, weights, sigma=2.0):
    """Gaussian heatmaps (K × HEAT_H × HEAT_W) at the points (pixels of the input) with their weights (0: none)."""
    out = np.zeros((K, HEAT_H, HEAT_W), np.float32)
    w = weights.copy()
    gx = np.arange(HEAT_W, dtype=np.float32)
    gy = np.arange(HEAT_H, dtype=np.float32)[:, None]
    for k in range(K):
        if w[k] <= 0:
            continue
        hx, hy = px[k] / 4.0, py[k] / 4.0
        if hx < -2 or hy < -2 or hx > HEAT_W + 1 or hy > HEAT_H + 1:
            w[k] = 0
            continue
        out[k] = np.exp(-((gx - hx) ** 2 + (gy - hy) ** 2) / (2 * sigma * sigma))
    return out, w


def underwater_colours(img, rng):
    """Light, colour and sharpness of other pools and cameras (the pictures of one camera look alike)."""
    img = img.astype(np.float32)
    img = img * rng.uniform(0.7, 1.3) + rng.uniform(-25, 25)                       # light, contrast
    gains = np.array([rng.uniform(0.85, 1.15) for _ in range(3)], np.float32)     # the colour of the water
    img = img * gains
    grey = img.mean(axis=2, keepdims=True)
    img = grey + (img - grey) * rng.uniform(0.6, 1.4)                              # saturation
    if rng.random() < 0.3:
        k = rng.choice([3, 5])
        img = cv2.GaussianBlur(img, (k, k), 0)
    if rng.random() < 0.3:
        img = img + rng.normal(0, rng.uniform(2, 8), img.shape).astype(np.float32)
    return np.clip(img, 0, 255).astype(np.uint8)


def sample(item, train, rng=None):
    """The input of the model (3 × H × W, float 0..255 RGB), its heatmaps, their weights and the transform from the picture."""
    rng = rng or random.Random()
    img = cv2.imread(item["image"], cv2.IMREAD_COLOR)
    if img is None:
        raise IOError("cannot read " + item["image"])
    img = cv2.cvtColor(img, cv2.COLOR_BGR2RGB)
    x, y, s = item["x"].copy(), item["y"].copy(), item["s"].copy()
    cx, cy, w, h = box_of(x, y, s)
    angle = 0.0
    if train:
        scale = rng.uniform(0.8, 1.25)
        w, h = w * scale, h * scale
        cx += rng.uniform(-0.08, 0.08) * w
        cy += rng.uniform(-0.08, 0.08) * h
        if rng.random() < 0.6:
            angle = rng.uniform(-25, 25)
    m = crop_matrix(cx, cy, w, h, angle)
    crop = cv2.warpAffine(img, m, (INPUT_W, INPUT_H), flags=cv2.INTER_LINEAR, borderMode=cv2.BORDER_CONSTANT, borderValue=(20, 70, 100))
    px = m[0, 0] * x + m[0, 1] * y + m[0, 2]
    py = m[1, 0] * x + m[1, 1] * y + m[1, 2]
    weights = np.where(s == SEEN, 1.0, np.where(s == HIDDEN, 0.5, 0.0)).astype(np.float32)
    if train and rng.random() < 0.5:
        crop = crop[:, ::-1].copy()
        px = INPUT_W - 1 - px
        px, py, weights = px[FLIP], py[FLIP], weights[FLIP]
    if train:
        crop = underwater_colours(crop, rng_np(rng))
    target, weights = heatmaps(px, py, weights)
    tensor = crop.transpose(2, 0, 1).astype(np.float32)
    return tensor, target, weights, m


def rng_np(rng):
    return np.random.default_rng(rng.randrange(1 << 30))


def decode(heat, m):
    """The points (pixels of the picture) and their confidence from heatmaps (K × HEAT_H × HEAT_W) and the transform of the crop."""
    k, hh, ww = heat.shape
    flat = heat.reshape(k, -1)
    idx = flat.argmax(axis=1)
    conf = flat.max(axis=1)
    hx = (idx % ww).astype(np.float32)
    hy = (idx // ww).astype(np.float32)
    for j in range(k):
        ix, iy = int(hx[j]), int(hy[j])
        if 0 < ix < ww - 1:
            hx[j] += 0.25 * np.sign(heat[j, iy, ix + 1] - heat[j, iy, ix - 1])
        if 0 < iy < hh - 1:
            hy[j] += 0.25 * np.sign(heat[j, iy + 1, ix] - heat[j, iy - 1, ix])
    px, py = hx * 4.0, hy * 4.0
    inv = cv2.invertAffineTransform(m)
    x = inv[0, 0] * px + inv[0, 1] * py + inv[0, 2]
    y = inv[1, 0] * px + inv[1, 1] * py + inv[1, 2]
    return x, y, conf


def torso(x, y, s):
    """The length of the trunk (the middle of the shoulders to the middle of the hips), the unit of the errors."""
    ok = (s == SEEN) | (s == HIDDEN)
    sh = [k for k in (2, 10) if ok[k]]
    hp = [k for k in (6, 14) if ok[k]]
    if not sh or not hp:
        return float("nan")
    sx, sy = np.mean(x[sh]), np.mean(y[sh])
    hx, hy = np.mean(x[hp]), np.mean(y[hp])
    return float(math.hypot(sx - hx, sy - hy))
