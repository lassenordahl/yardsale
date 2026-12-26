#!/usr/bin/env python3
"""Draw the terrain parks' made-up sponsor into the PNGs the game loads: BROWN BEAR, a parody of an energy drink.

Two bears going for each other in front of a low sun; "gives you claws". It is our own drawing, name, colours and
slogan, and copies no real drink's mark. Writes the emblem (on white: the game stains the snow with it), the lip flag,
the can's wrap, the park's arch and the superpipe's banner. Impact, from macOS or Windows; run again only if a sign changes.
"""
import math
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont, ImageOps

OUT = Path(__file__).resolve().parents[2] / "unity/Assets/Ski/Game/Resources/Textures"
FONT = next((f for f in ("/System/Library/Fonts/Supplemental/Impact.ttf", "C:/Windows/Fonts/impact.ttf") if Path(f).exists()), "Impact.ttf")
NAVY, TEAL, CREAM, ORANGE, GOLD, RED = "#152347", "#1f8a9a", "#fff4dc", "#ee5a24", "#ffc531", "#c3271b"
BROWN, UMBER, TAN, INK, MAW, TONGUE = "#8a4a22", "#55290f", "#b87238", "#1d1210", "#5c0f12", "#e0584a"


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


def bear(size):
    """A brown bear lunging to the right off its hind legs, jaws open, one paw swinging; transparent round it."""
    big = size * 2
    img = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    def shape(pts, fill, curve=True):
        d.polygon([(x * big, y * big) for x, y in (smooth(pts) if curve else pts)], fill=fill)

    def claws(tips, root, width):
        for tip in tips:
            dx, dy = tip[0] - root[0], tip[1] - root[1]
            n = math.hypot(dx, dy)
            px, py = -dy / n * width, dx / n * width
            mx, my = tip[0] - dx * .42, tip[1] - dy * .42
            shape([(mx + px, my + py), tip, (mx - px, my - py)], CREAM, False)

    # Far side, in shadow: the hind leg stepping through, the foreleg reaching low.
    shape([(.30, .62), (.44, .62), (.47, .74), (.44, .84), (.52, .90), (.51, .945), (.38, .945), (.35, .86), (.31, .76)], UMBER)
    claws([(.545, .955), (.525, .965)], (.42, .92), .010)
    shape([(.55, .42), (.68, .47), (.77, .58), (.87, .62), (.90, .67), (.86, .71), (.76, .69), (.66, .63), (.56, .58)], UMBER)
    claws([(.945, .665), (.935, .70), (.905, .73)], (.82, .66), .011)
    # The near hind leg, the body rising to the hump over the shoulders, a stub of a tail.
    shape([(.09, .60), (.05, .57), (.055, .53), (.10, .53), (.14, .57)], BROWN)
    shape([(.10, .60), (.15, .49), (.26, .40), (.37, .30), (.46, .20), (.55, .17), (.63, .20), (.68, .30), (.68, .44), (.62, .55), (.50, .63), (.40, .70), (.33, .76), (.20, .78), (.11, .71)], BROWN)
    shape([(.11, .62), (.24, .57), (.34, .66), (.31, .78), (.235, .86), (.30, .905), (.295, .955), (.13, .955), (.115, .88), (.15, .80), (.10, .71)], BROWN)
    claws([(.335, .958), (.318, .97), (.29, .975)], (.20, .92), .011)
    # Fur standing up along the back and hanging off the belly.
    for x, y, a, n in [(.20, .452, 205, .030), (.275, .385, 208, .034), (.345, .322, 210, .036), (.405, .252, 214, .038), (.465, .195, 220, .034),
                       (.47, .645, 140, .034), (.545, .60, 135, .034)]:
        t = math.radians(a)
        c, e = math.cos(t), math.sin(t)
        shape([(x - e * .034 - c * .012, y + c * .034 - e * .012), (x + c * n, y + e * n), (x + e * .034 - c * .012, y - c * .034 - e * .012)], BROWN, False)
    # The light on the shoulder and the haunch.
    shape([(.44, .27), (.53, .215), (.58, .25), (.55, .33), (.50, .42), (.44, .47), (.42, .37)], TAN)
    shape([(.16, .63), (.23, .605), (.28, .66), (.25, .74), (.19, .76), (.15, .70)], TAN)
    # The head: the lower jaw first, then the mouth, the skull and the muzzle over it.
    shape([(.68, .30), (.77, .335), (.86, .385), (.875, .41), (.83, .425), (.74, .41), (.66, .38)], BROWN)
    shape([(.72, .27), (.89, .275), (.855, .385), (.76, .345)], MAW, False)
    shape([(.76, .335), (.82, .335), (.85, .375), (.80, .365)], TONGUE)
    for x, y, tall in [(.845, .392, -.045), (.80, .372, -.022), (.77, .357, -.020)]:
        shape([(x - .012, y), (x, y + tall), (x + .012, y)], CREAM, False)
    shape([(.55, .22), (.60, .135), (.68, .10), (.755, .125), (.80, .175), (.88, .19), (.925, .215), (.925, .255), (.88, .275), (.79, .28), (.73, .31), (.66, .37), (.58, .34)], BROWN)
    for x, y, tall in [(.885, .262, .052), (.845, .272, .024), (.81, .275, .022)]:
        shape([(x - .013, y), (x, y + tall), (x + .013, y)], CREAM, False)
    shape([(.79, .195), (.87, .20), (.90, .225), (.885, .25), (.80, .26), (.76, .24)], TAN)
    shape([(.885, .182), (.93, .195), (.945, .222), (.915, .235), (.89, .215)], INK)
    # A round ear laid back, the brow down over the eye.
    shape([(.575, .165), (.555, .10), (.59, .065), (.64, .075), (.655, .125)], BROWN)
    shape([(.593, .145), (.583, .108), (.603, .09), (.628, .10), (.633, .13)], UMBER)
    shape([(.725, .175), (.785, .20), (.765, .218), (.735, .21)], CREAM, False)
    d.ellipse([.748 * big, .188 * big, .770 * big, .210 * big], fill=INK)
    shape([(.70, .148), (.80, .188), (.795, .203), (.71, .175)], INK, False)
    # The near foreleg thrown up and forward, claws out.
    shape([(.52, .36), (.62, .37), (.70, .44), (.79, .47), (.86, .445), (.92, .455), (.94, .50), (.91, .55), (.84, .565), (.74, .565), (.63, .54), (.53, .49)], BROWN)
    claws([(.985, .435), (1.0, .475), (.995, .52), (.965, .56)], (.84, .505), .013)
    shape([(.60, .42), (.68, .465), (.77, .50), (.74, .525), (.65, .51), (.585, .465)], TAN)
    return img.resize((size, size), Image.LANCZOS)


def bears(img, x, y, w):
    """The two bears going for each other at (x, y), the pair w wide, before a low sun with a ridge across its foot."""
    d = ImageDraw.Draw(img)
    r = w * .285
    d.ellipse([x - r, y - r * 1.02, x + r, y + r * .98], fill=GOLD)
    g = bear(int(w * .515))
    img.paste(g, (int(x - w * .515), int(y - g.height * .5)), g)
    m = ImageOps.mirror(g)
    img.paste(m, (int(x), int(y - g.height * .5)), m)


def text(d, x, y, s, size, fill, edge=None, width=0):
    d.text((x, y), s, font=ImageFont.truetype(FONT, int(size)), fill=fill, anchor="mm", stroke_fill=edge, stroke_width=int(width))


def save(img, name, size):
    img.convert("RGB").resize(size, Image.LANCZOS).save(OUT / f"{name}.png")


def emblem():
    img = Image.new("RGB", (2048, 2048), "white")
    bears(img, 1024, 760, 1960)
    d = ImageDraw.Draw(img)
    text(d, 1024, 1500, "BROWN BEAR", 384, RED)
    text(d, 1024, 1850, "GIVES YOU CLAWS", 210, NAVY)
    save(img, "BrownBear", (512, 512))


def banner(name, small):
    img = Image.new("RGB", (2048, 512), NAVY)
    d = ImageDraw.Draw(img)
    d.rectangle([0, 0, 2048, 26], fill=GOLD)
    d.rectangle([0, 486, 2048, 512], fill=ORANGE)
    bears(img, 400, 262, 720)
    text(d, 1408, 205, "BROWN BEAR", 226, CREAM)
    text(d, 1408, 412, small, 112, GOLD)
    save(img, name, (1024, 256))


def flag():
    img = Image.new("RGB", (768, 2048), NAVY)
    d = ImageDraw.Draw(img)
    d.polygon([(0, 1500), (768, 1250), (768, 2048), (0, 2048)], fill=ORANGE)
    d.polygon([(0, 1440), (768, 1190), (768, 1250), (0, 1500)], fill=GOLD)
    bears(img, 384, 360, 740)
    text(d, 384, 800, "BROWN", 236, CREAM)
    text(d, 384, 1700, "BEAR", 340, CREAM)
    save(img, "BrownBearFlag", (384, 1024))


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
        bears(img, x, 640, 940)
        text(d, x, 1150, "BROWN", 322, CREAM)
        text(d, x, 1530, "BEAR", 400, CREAM)
        text(d, x, 1800, "GIVES YOU CLAWS", 100, GOLD)
    save(img, "BrownBearCan", (1024, 512))


if __name__ == "__main__":
    emblem()
    banner("PipeBanner", "GIVES YOU CLAWS")
    banner("ParkBanner", "TERRAIN PARK")
    flag()
    can()
