#!/usr/bin/env python3
"""Draw the signs beyond the web game into PNGs the game loads: the finish banner and the superpipe's banners.

The superpipe's sponsor is made up (FIZZBOLT, an energy drink that does not exist): dark can-blue, a lime bolt.
Arial Black as in park_banner.py (macOS or Windows path). Run again only if a sign changes.
"""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

S = 4
OUT = Path(__file__).resolve().parents[2] / "unity/Assets/Ski/Game/Resources/Textures"
FONTS = ["/System/Library/Fonts/Supplemental/Arial Black.ttf", "C:/Windows/Fonts/ariblk.ttf"]


def font(size):
    for f in FONTS:
        if Path(f).exists():
            return ImageFont.truetype(f, size)
    raise SystemExit("Arial Black not found in " + ", ".join(FONTS))


def finish():
    """256x64: FINISH in white on race red, a checkered band under it."""
    w, h = 256, 64
    img = Image.new("RGB", (w * S, h * S), "#d8262f")
    d = ImageDraw.Draw(img)
    cell = 6
    for i in range(w // cell + 1):
        for j in range(2):
            if (i + j) % 2 == 0:
                d.rectangle([i * cell * S, (52 + j * cell) * S, ((i + 1) * cell) * S - 1, (52 + (j + 1) * cell) * S - 1], fill="#16161c")
            else:
                d.rectangle([i * cell * S, (52 + j * cell) * S, ((i + 1) * cell) * S - 1, (52 + (j + 1) * cell) * S - 1], fill="#f4f4f0")
    d.text((w / 2 * S, 27 * S), "FINISH", fill="#fff8ec", font=font(38 * S), anchor="mm")
    img.resize((w, h), Image.LANCZOS).save(OUT / "FinishBanner.png")


def bolt(d, x, y, s, fill):
    """A lightning bolt about s tall with its top left at (x, y)."""
    pts = [(.55, 0), (.12, .55), (.42, .55), (.25, 1), (.82, .38), (.52, .38), (.75, 0)]
    d.polygon([(x + px * s * .6, y + py * s) for px, py in pts], fill=fill)


def pipe():
    """512x128: FIZZBOLT ENERGY on can blue, lime bolts either side, a lime stripe."""
    w, h = 512, 128
    img = Image.new("RGB", (w * S, h * S), "#141c46")
    d = ImageDraw.Draw(img)
    d.rectangle([0, 104 * S, w * S - 1, 116 * S - 1], fill="#b6f22a")
    d.rectangle([0, 0, w * S - 1, 6 * S - 1], fill="#2a3a8c")
    bolt(d, 16 * S, 14 * S, 84 * S, "#b6f22a")
    bolt(d, (w - 70) * S, 14 * S, 84 * S, "#b6f22a")
    d.text((w / 2 * S, 50 * S), "FIZZBOLT", fill="#f6fff0", font=font(62 * S), anchor="mm")
    d.text((w / 2 * S, 92 * S), "ENERGY", fill="#b6f22a", font=font(20 * S), anchor="mm")
    img.resize((w, h), Image.LANCZOS).save(OUT / "PipeBanner.png")


def main():
    finish()
    pipe()
    print(f"Wrote FinishBanner.png and PipeBanner.png in {OUT}")


if __name__ == "__main__":
    main()
