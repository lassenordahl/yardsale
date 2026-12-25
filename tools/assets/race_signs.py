#!/usr/bin/env python3
"""Draw the signs beyond the web game into PNGs the game loads: the finish banner.

Arial Black (macOS or Windows path). Run again only if it changes. The parks' and the superpipe's banners are the
sponsor's: sponsor.py.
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


def main():
    finish()
    print(f"Wrote FinishBanner.png and PipeBanner.png in {OUT}")


if __name__ == "__main__":
    main()
