#!/usr/bin/env python3
"""The brush the rocks are painted with (unity/Assets/Ski/Game/Resources/Textures/RockStrokes.png): eight pulls of a flat
bristle brush, one a cell, each lying along x. Red is where the paint lands (the bristles skip over the paper's tooth as
the brush runs dry), green how thick it lies along each bristle. Rock paint (RockPaint.hlsl) lays them by the thousand,
each its own colour, so no two metres of rock are alike. Seeded."""
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

OUT = Path(__file__).resolve().parents[2] / "unity/Assets/Ski/Game/Resources/Textures/RockStrokes.png"
W, H, SS = 256, 128, 2


def noise(w, h, cx, cy, rng):
    small = rng.random((max(2, round(h / cy)) + 1, max(2, round(w / cx)) + 1)).astype(np.float32)
    return np.asarray(Image.fromarray(small, "F").resize((w, h), Image.BICUBIC), np.float32)


def step(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def pull(rng, dry):
    w, h = W * SS, H * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    t, v = x / w * 2 - 1, y / h * 2 - 1
    v = v - .10 * rng.uniform(-1, 1) * (1 - t * t)  # the arm's bow
    # Pressure: it lands narrow, spreads, and lifts off.
    taper = 1 - .30 * rng.random() * (t * rng.choice([-1, 1]) * .5 + .5)
    fat = .82 * taper * np.power(np.clip(1 - np.abs(t * 1.05) ** rng.uniform(7, 14), 0, 1), .5)
    ragged = .20 * (noise(w, h, 34, 20, rng) - .5) + .12 * (noise(w, h, 11, 9, rng) - .5)
    inside = fat - np.abs(v) + ragged
    bristle = .6 * noise(w, h, 330, 5, rng) + .4 * noise(w, h, 90, 3, rng)
    tooth = noise(w, h, 5, 4, rng)
    ends = (1.5 * np.clip(t + .1, 0, 1) + .5 * np.clip(-t - .6, 0, 1)) * dry  # it runs out toward the end of the pull
    lands = step(.0, .06, inside - ends * 1.1 * np.clip(bristle + .35 * tooth - .55, 0, 1))
    thick = np.clip(.5 + 1.1 * (bristle - .5) + .25 * (tooth - .5) + .25 * step(.12, .0, inside), 0, 1)
    pad = step(1, .94, np.abs(t)) * step(1, .90, np.abs(v))
    return lands * pad, thick


rng = np.random.default_rng(178)
sheet = np.zeros((2 * H, 4 * W, 3), np.uint8)
for k in range(8):
    a, b = pull(rng, .5 + .9 * rng.random())
    for c, img in enumerate((a, b)):
        small = Image.fromarray((img * 255).astype(np.uint8)).resize((W, H), Image.LANCZOS)
        sheet[k // 4 * H:(k // 4 + 1) * H, k % 4 * W:(k % 4 + 1) * W, c] = np.asarray(small)
Image.fromarray(sheet).save(OUT, optimize=True)
print(OUT.name, sheet.shape)
