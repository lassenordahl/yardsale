#!/usr/bin/env python3
"""Paint the app icon: the logo (logos.py) on nothing but the painted sky of the title (trail_map.py), 1024 x 1024.

The logo's tagline is left out: at the size of an icon it is a smudge. The App Store rejects an icon with an alpha
channel and rounds the corners itself.
"""
from pathlib import Path

import numpy as np
from PIL import Image

import logos
import trail_map
from trail_map import Canvas, blur, noise, step

N = 1024
trail_map.W = trail_map.H = N  # the canvas is this picture's size
OUT = Path(__file__).resolve().parents[2] / "unity/Assets/Ski/Settings/AppIcon.png"


def mix(a, b, t):
    return a + (b - a) * np.asarray(t, np.float32)[..., None]


def rgb(value):
    return np.array([(value >> 16 & 255) / 255, (value >> 8 & 255) / 255, (value & 255) / 255], np.float32)


# The Carson signs' colours (MenuTheme.cs).
TOP, LOW, CLOUD, INK, ART = map(rgb, (0x2B69AD, 0xC4DCEF, 0xFFFDF8, 0xFFFDF6, 0xC9431D))


def sky(rng):
    """The title's sky: deep up top, paler and with a bank of cloud low on the right, in long strokes from wide to fine."""
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float32) / N
    bank = blur(noise(N, N, 170, rng) * .6 + noise(N, N, 70, rng) * .4, 7)
    near, side = step(.30, 1.0, yy), step(.25, .95, xx)
    target = mix(TOP * .74, TOP * .86 + LOW * .14, near)
    target = mix(target, LOW, .55 * near * (.35 + .65 * side))
    target = mix(target, CLOUD, .85 * step(.46, .62, bank + .12 * near) * step(.62, .95, yy + .22 * (xx - .5)))
    target = target * (1 + .12 * (bank - .5))[..., None]
    canvas = Canvas(target.astype(np.float32)[..., None, :], rng)
    for long, wide, count in ((120, 26, 1500), (90, 15, 3200), (60, 8, 6000)):
        for x, y in zip(rng.random(count) * N, rng.random(count) * N):
            c = target[int(y), int(x)] * (1 + rng.normal(0, .045)) + np.array([1, 0, -1], np.float32) * rng.normal(0, .012)
            canvas.stroke(x, y, rng.normal(-.10, .15), long * rng.uniform(.7, 1.2), wide * rng.uniform(.8, 1.2), c[None].astype(np.float32), .92)
    return Image.fromarray((np.clip(canvas.c[..., 0, :], 0, 1) * 255).astype(np.uint8), "RGB")


def main():
    img = sky(np.random.default_rng(7))
    ink, art = logos.Hand(178, (N, N)), logos.Hand(12, (N, N))
    logos.mountain(art, (520, 150), (96, 650), (940, 650), 92)
    ink.word("YARDSALE", 626, 150, 46, .12, 890, 30)
    for hand, colour in ((art, ART), (ink, INK)):
        layer = hand.image()
        value = np.asarray(layer.split()[0], np.float32)[..., None] / 235
        img.paste(Image.fromarray((np.clip(value * colour, 0, 1) * 255).astype(np.uint8), "RGB"), (0, 0), layer.split()[3])
    img.save(OUT)
    print(f"Wrote {OUT}")


if __name__ == "__main__":
    main()
