#!/usr/bin/env python3
"""Draw the park's start banner (park.mjs banner(): 256x64, 'PARK' on orange) into a PNG the game loads.

The web draws it in Poppins 900; Arial Black stands in (no Poppins in the repo). Run again only if banner() changes.
"""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

S = 4
OUT = Path(__file__).resolve().parents[2] / "unity/Assets/Ski/Game/Resources/Textures/ParkBanner.png"


def main():
    img = Image.new("RGB", (256 * S, 64 * S), "#ff6a22")
    d = ImageDraw.Draw(img)
    d.rectangle([0, 52 * S, 256 * S - 1, 64 * S - 1], fill="#e2481a")
    font = ImageFont.truetype("/System/Library/Fonts/Supplemental/Arial Black.ttf", 44 * S)
    d.text((128 * S, 28 * S), "PARK", fill="#fff6e2", font=font, anchor="mm")
    img.resize((256, 64), Image.LANCZOS).save(OUT)
    print(f"Wrote {OUT}")


if __name__ == "__main__":
    main()
