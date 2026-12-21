#!/usr/bin/env python3
"""Draw the kicker face art (ramps.mjs paint(): a 256x512 canvas) into a PNG the game loads.

The web game paints it on a 2D canvas at load time; here it is drawn once with PIL at 4x and scaled down, and the
PNG is committed. Run again only if ramps.mjs paint() changes.
"""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

S = 4
W, H = 256, 512
OUT = Path(__file__).resolve().parents[2] / "unity/Assets/Ski/Game/Resources/Textures/RampPaint.png"

# The bull, as the canvas path: M, Q and L commands, in the art's own frame (centred at 128, 246).
BULL = ("M-73 -21 Q-68 -9 -57 -13 Q-46 -19 -37 -13 Q-24 -20 -17 -8 L-13 -3 L-6 -8 L-9 0 L-2 9 L-6 14 L-17 9 L-21 6 "
        "L-24 10 L-14 18 L-8 18 L-9 22 L-19 21 L-33 13 L-32 6 L-46 4 L-54 10 L-70 10 L-77 15 L-79 12 L-72 6 L-61 4 "
        "L-60 -8 Q-73 -5 -73 -21Z")


def bull_points():
    tokens = BULL.replace("Z", "").split()
    pts, i, cur = [], 0, None
    while i < len(tokens):
        t = tokens[i]
        if t[0] in "ML":
            cur = (float(t[1:]), float(tokens[i + 1]))
            pts.append(cur)
            i += 2
        elif t[0] == "Q":
            c = (float(t[1:]), float(tokens[i + 1]))
            e = (float(tokens[i + 2]), float(tokens[i + 3]))
            for k in range(1, 13):
                u = k / 12
                pts.append(((1 - u) ** 2 * cur[0] + 2 * (1 - u) * u * c[0] + u * u * e[0],
                            (1 - u) ** 2 * cur[1] + 2 * (1 - u) * u * c[1] + u * u * e[1]))
            cur = e
            i += 4
        else:
            raise ValueError(t)
    return pts


def main():
    img = Image.new("RGB", (W * S, H * S), "#ffffff")
    d = ImageDraw.Draw(img)
    d.rectangle([43 * S, 330 * S, (43 + 170) * S - 1, (330 + 5) * S - 1], fill="#8abddd")
    for x in (43, 209):
        d.rectangle([x * S, 134 * S, (x + 4) * S - 1, (134 + 196) * S - 1], fill="#8abddd")
    cx, cy = 128, 246
    d.ellipse([(cx - 29) * S, (cy - 29) * S, (cx + 29) * S, (cy + 29) * S], fill="#ffbd27")
    pts = bull_points()
    for side in (-1, 1):
        poly = [((cx + side * x) * S, (cy + y) * S) for x, y in pts]
        d.polygon(poly, fill="#d30e36", outline="#fff3bd", width=2 * S)
    font = None
    for path in ("/System/Library/Fonts/Supplemental/Arial Black.ttf", "/System/Library/Fonts/Helvetica.ttc"):
        try:
            font = ImageFont.truetype(path, 33 * S)
            break
        except OSError:
            pass
    text = "Red Bull"
    box = d.textbbox((0, 0), text, font=font, anchor="ls")
    width = box[2] - box[0]
    scale = min(1, 152 * S / width)
    if scale < 1:
        font = ImageFont.truetype(font.path, int(33 * S * scale))
    d.text((cx * S, (cy + 60) * S), text, fill="#d30e36", font=font, anchor="ms")
    img.resize((W, H), Image.LANCZOS).save(OUT)
    print(f"Wrote {OUT}")


if __name__ == "__main__":
    main()
