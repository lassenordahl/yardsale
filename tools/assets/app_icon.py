#!/usr/bin/env python3
"""Draw the app icon (two skis left standing in the snow under a peak) at 1024 x 1024, no alpha.

Drawn at 2x and scaled down. The App Store rejects an icon with an alpha channel and rounds the corners itself.
"""
import math
import random
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter

N = 2048
OUT = Path(__file__).resolve().parents[2] / "unity/Assets/Ski/Settings/AppIcon.png"


def mix(a, b, t):
    return tuple(round(x + (y - x) * t) for x, y in zip(a, b))


def hexc(h):
    return tuple(int(h[i:i + 2], 16) for i in (1, 3, 5))


def poly(img, points, fill, texture=0, seed=0):
    """A flat shape with soft brush strokes of nearby tones inside it, like the game's painted models."""
    mask = Image.new("L", img.size, 0)
    ImageDraw.Draw(mask).polygon(points, fill=255)
    layer = Image.new("RGB", img.size, fill)
    if texture:
        d, r = ImageDraw.Draw(layer), random.Random(seed)
        xs, ys = [p[0] for p in points], [p[1] for p in points]
        for _ in range(260):
            x, y = r.uniform(min(xs), max(xs)), r.uniform(min(ys), max(ys))
            a, l = -0.5 + r.uniform(-0.2, 0.2), r.uniform(60, 240)
            tone = mix(fill, (255, 255, 255) if r.random() < 0.5 else (20, 24, 70), r.uniform(0, texture))
            d.line([x, y, x + l * math.cos(a), y + l * math.sin(a)], fill=tone, width=r.randint(10, 34))
    img.paste(layer, (0, 0), mask)


def ski(img, foot, angle, length, width, body, stripe, seed):
    """A ski standing in the snow: foot at the bottom, a rounded tip, a waist, a stripe and a binding."""
    def at(u, v):  # u up the ski, v across it
        s, c = math.sin(angle), math.cos(angle)
        return (foot[0] + u * s + v * c, foot[1] - u * c + v * s)

    left, right = [], []
    for i in range(61):
        t = i / 60
        w = width * (0.5 - 0.09 * math.sin(math.pi * min(1, t / 0.86)))
        if t > 0.86:
            w *= math.sqrt(max(0, 1 - ((t - 0.86) / 0.14) ** 2))
        left.append(at(t * length, -w))
        right.append(at(t * length, w))
    outline = left + right[::-1]
    shadow = Image.new("L", img.size, 0)
    ImageDraw.Draw(shadow).polygon([(x + 34, y + 26) for x, y in outline], fill=80)
    img.paste((26, 33, 72), (0, 0), shadow.filter(ImageFilter.GaussianBlur(16)))
    poly(img, outline, body, 0.16, seed)
    q = width * 0.5
    for a, b, colour in ((0.70, 0.745, stripe), (0.765, 0.785, stripe)):
        poly(img, [at(a * length, -q * .86), at((a + .035) * length, q * .86), at((b + .035) * length, q * .86), at(b * length, -q * .86)], colour)
    for a, b in ((0.36, 0.42), (0.47, 0.55)):
        poly(img, [at(a * length, -q * .62), at(a * length, q * .62), at(b * length, q * .62), at(b * length, -q * .62)], (28, 31, 44))


def main():
    img = Image.new("RGB", (N, N))
    d = ImageDraw.Draw(img)
    top, middle, low = hexc("#2f77b8"), hexc("#a8d3ee"), hexc("#fbd0a0")
    for y in range(N):
        d.line([0, y, N, y], fill=mix(top, middle, y / (N * 0.4)) if y < N * 0.4 else mix(middle, low, min(1, (y / N - 0.4) / 0.28)))
    # The mountain: a sunlit side and a blue-violet one.
    peak = (1130, 330)
    poly(img, [(-100, 1500), (420, 930), (640, 1010), peak, (1420, 720), (1600, 800), (2200, 1450), (2200, 1700), (-100, 1700)], hexc("#fff1dc"), 0.10, 1)
    poly(img, [peak, (1420, 720), (1600, 800), (2200, 1450), (2200, 1700), (1330, 1700), (1180, 1240), (1290, 960), (1110, 700)], hexc("#7d8fcb"), 0.16, 2)
    poly(img, [(420, 930), (640, 1010), (560, 1210), (690, 1420), (600, 1700), (330, 1700), (470, 1300)], hexc("#a9b6e2"), 0.14, 3)
    # The slope in front.
    front = [(-50, 1480)] + [(x, 1480 + 90 * math.sin(x / 430) - x * 0.03) for x in range(0, N + 60, 40)] + [(N + 50, N + 50), (-50, N + 50)]
    poly(img, front, hexc("#f4f8ff"), 0.07, 4)
    ski(img, (1290, 1780), -0.40, 1500, 235, hexc("#ffc928"), hexc("#1a2148"), 6)
    ski(img, (760, 1800), 0.36, 1540, 235, hexc("#ff5a1f"), hexc("#fff6e2"), 5)
    # Snow heaped where they went in.
    r = random.Random(9)
    for x0, y0, w in ((770, 1800, 330), (1290, 1785, 330)):
        for k in range(26):
            u = r.uniform(-1, 1)
            s = 60 + 70 * (1 - abs(u)) * r.random()
            x, y = x0 + u * w, y0 + 40 + 40 * abs(u) - r.random() * 40
            d.ellipse([x - s + 10, y - s + 26, x + s + 10, y + s + 26], fill=hexc("#cbd8f2"))
            d.ellipse([x - s, y - s, x + s, y + s], fill=hexc("#ffffff"))
    img = img.resize((N // 2, N // 2), Image.LANCZOS)
    img.save(OUT)
    print(f"Wrote {OUT}")


if __name__ == "__main__":
    main()
