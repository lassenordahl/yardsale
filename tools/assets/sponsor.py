#!/usr/bin/env python3
"""Draw the terrain parks' made-up sponsor into the PNGs the game loads: RAD GOAT, a parody of an energy drink.

Two goats butting heads in front of a starburst; "gives you whiplash". It is our own drawing, name, colours and
slogan, and copies no real drink's mark. Writes the emblem (on white: the game stains the snow with it), the lip flag,
the can's wrap, the park's arch and the superpipe's banner. macOS fonts; run again only if a sign changes.
"""
import math
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont, ImageOps

OUT = Path(__file__).resolve().parents[2] / "unity/Assets/Ski/Game/Resources/Textures"
FONT = "/System/Library/Fonts/Supplemental/Impact.ttf"
NAVY, TEAL, CREAM, ORANGE, RUST, GOLD = "#152347", "#1f8a9a", "#fff4dc", "#ee5a24", "#a93312", "#ffc531"


def smooth(pts, n=10):
    """A closed Catmull-Rom curve through the points."""
    out = []
    for i in range(len(pts)):
        p0, p1, p2, p3 = (pts[(i + k - 1) % len(pts)] for k in range(4))
        for j in range(n):
            t = j / n
            out.append(tuple(.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3)
                             for a, b, c, d in zip(p0, p1, p2, p3)))
    return out


def goat(size):
    """A goat charging to the right, head down, horns first; transparent round it."""
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    def shape(pts, fill, curve=True):
        d.polygon([(x * size, y * size) for x, y in (smooth(pts) if curve else pts)], fill=fill)

    # Far legs, then the body with a high rump, then near legs driving back.
    shape([(.27, .55), (.36, .60), (.27, .74), (.20, .90), (.13, .90), (.18, .72)], RUST)
    shape([(.60, .58), (.70, .58), (.80, .70), (.76, .84), (.71, .84), (.72, .72)], RUST)
    shape([(.08, .40), (.20, .28), (.38, .30), (.56, .27), (.72, .33), (.78, .46), (.70, .60), (.52, .60), (.36, .58), (.22, .62), (.10, .54)], ORANGE)
    shape([(.12, .48), (.26, .50), (.24, .66), (.12, .80), (.10, .94), (.03, .94), (.05, .76), (.10, .64)], ORANGE)
    shape([(.52, .52), (.66, .54), (.70, .68), (.62, .80), (.64, .92), (.57, .92), (.54, .79), (.60, .69)], ORANGE)
    shape([(.09, .42), (.02, .30), (.03, .22), (.10, .27), (.16, .35)], ORANGE)
    # The neck and the lowered head, a beard, an ear.
    shape([(.60, .30), (.76, .28), (.88, .38), (.95, .52), (.92, .64), (.86, .66), (.82, .56), (.72, .56)], ORANGE)
    shape([(.85, .60), (.92, .62), (.88, .80), (.84, .72)], CREAM)
    shape([(.74, .40), (.66, .46), (.70, .52), (.79, .47)], RUST)
    d.ellipse([.855 * size, .47 * size, .89 * size, .505 * size], fill=NAVY)
    # The horn: a ridged curl from the brow over the neck.
    curl = []
    for k in range(40):
        t = k / 39
        a = math.radians(-10 - 285 * t)
        r = .19 * (1 - .52 * t)
        curl.append((.78 + r * math.cos(a), .27 + r * math.sin(a), .052 * (1 - .8 * t)))
    for x, y, r in curl:
        d.ellipse([(x - r - .012) * size, (y - r - .012) * size, (x + r + .012) * size, (y + r + .012) * size], fill=NAVY)
    for x, y, r in curl:
        d.ellipse([(x - r) * size, (y - r) * size, (x + r) * size, (y + r) * size], fill=CREAM)
    for x, y, r in curl[3:32:4]:
        a = math.atan2(y - .27, x - .78)
        d.line([((x - r * math.cos(a)) * size, (y - r * math.sin(a)) * size), ((x + r * math.cos(a)) * size, (y + r * math.sin(a)) * size)], fill="#c9a86a", width=max(1, size // 110))
    return img


def burst(d, x, y, r, points=16, fill=GOLD):
    d.polygon([(x + (r if k % 2 == 0 else r * .68) * math.cos(math.pi * k / points - math.pi / 2),
                y + (r if k % 2 == 0 else r * .68) * math.sin(math.pi * k / points - math.pi / 2)) for k in range(2 * points)], fill=fill)


def goats(img, x, y, w):
    """The two goats meeting at (x, y), the pair w wide, before the burst."""
    d = ImageDraw.Draw(img)
    burst(d, x, y, w * .30)
    g = goat(int(w * .53))
    img.paste(g, (int(x - w * .515), int(y - g.height * .47)), g)
    m = ImageOps.mirror(g)
    img.paste(m, (int(x - w * .015), int(y - g.height * .47)), m)


def text(d, x, y, s, size, fill, edge=None, width=0):
    d.text((x, y), s, font=ImageFont.truetype(FONT, int(size)), fill=fill, anchor="mm", stroke_fill=edge, stroke_width=int(width))


def save(img, name, size):
    img.convert("RGB").resize(size, Image.LANCZOS).save(OUT / f"{name}.png")


def emblem():
    img = Image.new("RGB", (2048, 2048), "white")
    goats(img, 1024, 760, 1960)
    d = ImageDraw.Draw(img)
    text(d, 1024, 1500, "RAD GOAT", 520, NAVY)
    text(d, 1024, 1850, "GIVES YOU WHIPLASH", 200, ORANGE)
    save(img, "RadGoat", (512, 512))


def banner(name, small):
    img = Image.new("RGB", (2048, 512), NAVY)
    d = ImageDraw.Draw(img)
    d.rectangle([0, 0, 2048, 26], fill=GOLD)
    d.rectangle([0, 486, 2048, 512], fill=ORANGE)
    goats(img, 400, 262, 720)
    text(d, 1400, 205, "RAD GOAT", 290, CREAM)
    text(d, 1400, 412, small, 112, GOLD)
    save(img, name, (1024, 256))


def flag():
    img = Image.new("RGB", (768, 2048), NAVY)
    d = ImageDraw.Draw(img)
    d.polygon([(0, 1500), (768, 1250), (768, 2048), (0, 2048)], fill=ORANGE)
    d.polygon([(0, 1440), (768, 1190), (768, 1250), (0, 1500)], fill=GOLD)
    goats(img, 384, 360, 740)
    text(d, 384, 800, "RAD", 400, CREAM)
    text(d, 384, 1700, "GOAT", 340, CREAM)
    save(img, "RadGoatFlag", (384, 1024))


def can():
    """The wrap, the emblem twice round so one always faces the piste."""
    img = Image.new("RGB", (4096, 2048), "#cfd8e4")
    d = ImageDraw.Draw(img)
    for k in range(4):
        x = k * 1024
        d.polygon([(x, 0), (x + 1024, 0), (x + 1024, 2048), (x, 2048)], fill=NAVY if k % 2 == 0 else TEAL)
    d.rectangle([0, 0, 4096, 90], fill="#cfd8e4")
    d.rectangle([0, 1958, 4096, 2048], fill="#cfd8e4")
    d.rectangle([0, 90, 4096, 130], fill=GOLD)
    d.rectangle([0, 1918, 4096, 1958], fill=GOLD)
    for k in range(4):
        x = k * 1024 + 512
        goats(img, x, 640, 940)
        text(d, x, 1150, "RAD", 380, CREAM)
        text(d, x, 1530, "GOAT", 380, CREAM)
        text(d, x, 1800, "GIVES YOU WHIPLASH", 100, GOLD)
    save(img, "RadGoatCan", (1024, 512))


if __name__ == "__main__":
    emblem()
    banner("PipeBanner", "GIVES YOU WHIPLASH")
    banner("ParkBanner", "TERRAIN PARK")
    flag()
    can()
