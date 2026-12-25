#!/usr/bin/env python3
"""Letter Yardsale with a brush (unity/Assets/Ski/Game/Resources/UI/Logos): no font, every letter is strokes.

The logo is two near-white pictures the sign style colours: summit-ink.png (the lettering) over summit-art.png (what is
behind it). Letters are skeletons in a box one unit tall; `pull` lays a flat brush of bristles along each. Seeded.
"""
import math
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

OUT = Path(__file__).resolve().parents[2] / "unity/Assets/Ski/Game/Resources/UI/Logos"
SIZE = (1024, 640)
SS = 2

# width, strokes; a stroke of two points is straight, of more is a curve through them.
LETTERS = {
    "A": (.86, [[(0, 1), (.42, 0)], [(.40, 0), (.86, 1)], [(.15, .66), (.70, .63)]]),
    "B": (.68, [[(.08, 0), (.07, 1)], [(.06, .03), (.46, .03), (.58, .24), (.42, .45), (.1, .48)], [(.1, .48), (.55, .52), (.68, .74), (.5, .96), (.05, .98)]]),
    "C": (.74, [[(.72, .17), (.46, .0), (.14, .18), (.04, .52), (.17, .86), (.46, 1), (.74, .84)]]),
    "D": (.76, [[(.08, 0), (.07, 1)], [(.02, .03), (.44, .06), (.74, .34), (.71, .69), (.42, .95), (.02, .98)]]),
    "E": (.64, [[(.08, 0), (.07, 1)], [(.06, .03), (.62, .01)], [(.08, .49), (.52, .47)], [(.06, .98), (.64, .96)]]),
    "G": (.80, [[(.74, .17), (.46, .0), (.14, .18), (.04, .52), (.17, .86), (.46, 1), (.72, .88), (.75, .56)], [(.48, .57), (.80, .56)]]),
    "I": (.16, [[(.09, 0), (.07, 1)]]),
    "K": (.70, [[(.08, 0), (.07, 1)], [(.64, 0), (.1, .57)], [(.22, .44), (.70, 1)]]),
    "L": (.60, [[(.08, 0), (.07, 1)], [(.05, .97), (.60, .95)]]),
    "N": (.72, [[(.07, 1), (.08, 0)], [(.08, 0), (.65, 1)], [(.65, 1), (.67, 0)]]),
    "O": (.80, [[(.42, .0), (.12, .16), (.03, .52), (.16, .87), (.42, 1), (.68, .85), (.77, .49), (.65, .14), (.38, .0)]]),
    "R": (.72, [[(.08, 0), (.07, 1)], [(.04, .03), (.50, .03), (.63, .26), (.47, .50), (.1, .54)], [(.30, .53), (.72, 1)]]),
    "S": (.64, [[(.62, .14), (.38, .0), (.11, .11), (.12, .34), (.36, .49), (.60, .65), (.56, .90), (.28, 1), (.0, .86)]]),
    "T": (.72, [[(0, .04), (.72, .01)], [(.37, .02), (.35, 1)]]),
    "U": (.70, [[(.06, 0), (.06, .64), (.2, .95), (.46, .96), (.62, .68), (.65, 0)]]),
    "F": (.62, [[(.08, 0), (.07, 1)], [(.06, .03), (.62, .01)], [(.08, .50), (.52, .48)]]),
    "H": (.74, [[(.07, 0), (.06, 1)], [(.68, 0), (.66, 1)], [(.06, .50), (.68, .48)]]),
    "J": (.54, [[(.50, 0), (.50, .66), (.38, .95), (.16, .97), (.0, .78)]]),
    "M": (.92, [[(.12, 0), (.04, 1)], [(.12, 0), (.46, .70)], [(.46, .70), (.82, 0)], [(.81, 0), (.89, 1)]]),
    "P": (.66, [[(.08, 0), (.07, 1)], [(.04, .03), (.50, .03), (.64, .28), (.47, .54), (.1, .58)]]),
    "Q": (.82, [[(.42, .0), (.12, .16), (.03, .52), (.16, .87), (.42, 1), (.68, .85), (.77, .49), (.65, .14), (.38, .0)], [(.50, .72), (.84, 1.03)]]),
    "V": (.76, [[(0, 0), (.37, 1)], [(.36, 1), (.76, 0)]]),
    "W": (1.0, [[(0, 0), (.23, 1)], [(.23, 1), (.49, .22)], [(.49, .22), (.75, 1)], [(.75, 1), (1.0, 0)]]),
    "X": (.72, [[(.03, 0), (.71, 1)], [(.69, 0), (0, 1)]]),
    "Z": (.70, [[(.02, .03), (.66, .02)], [(.65, .02), (.03, .97)], [(.02, .97), (.70, .95)]]),
    "0": (.66, [[(.34, .0), (.09, .16), (.03, .52), (.12, .87), (.33, 1), (.55, .85), (.62, .49), (.53, .14), (.30, .0)]]),
    "1": (.36, [[(.0, .22), (.26, .0)], [(.25, 0), (.24, 1)]]),
    "2": (.62, [[(.03, .22), (.28, .0), (.55, .20), (.40, .56), (.02, .97)], [(.02, .97), (.62, .95)]]),
    "3": (.62, [[(.04, .08), (.34, .0), (.54, .21), (.40, .43), (.18, .47)], [(.18, .47), (.48, .52), (.59, .75), (.36, 1), (.0, .88)]]),
    "4": (.68, [[(.44, 0), (.01, .66)], [(.0, .67), (.68, .65)], [(.48, .28), (.47, 1)]]),
    "5": (.62, [[(.58, .02), (.10, .03)], [(.11, .02), (.07, .47)], [(.07, .46), (.38, .39), (.60, .66), (.40, .96), (.0, .92)]]),
    "6": (.62, [[(.50, .02), (.18, .28), (.04, .66), (.22, .98), (.52, .87), (.55, .60), (.32, .47), (.08, .64)]]),
    "7": (.62, [[(.0, .03), (.61, .02)], [(.60, .02), (.36, .46), (.22, 1)]]),
    "8": (.62, [[(.50, .15), (.28, .0), (.07, .20), (.30, .46), (.56, .74), (.31, 1), (.05, .76), (.30, .47), (.52, .22), (.46, .08)]]),
    "9": (.62, [[(.55, .28), (.32, .52), (.07, .32), (.24, .02), (.52, .14), (.55, .46), (.26, 1)]]),
    ".": (.16, [[(.03, .94), (.13, .93)]]),
    ":": (.16, [[(.03, .34), (.13, .33)], [(.03, .84), (.13, .83)]]),
    "-": (.38, [[(.02, .53), (.38, .51)]]),
    "'": (.14, [[(.09, 0), (.06, .24)]]),
    "/": (.44, [[(.44, 0), (0, 1)]]),
    "!": (.18, [[(.10, 0), (.07, .68)], [(.02, .95), (.13, .94)]]),
    "+": (.52, [[(.02, .53), (.52, .51)], [(.27, .28), (.26, .78)]]),
    "Y": (.76, [[(0, 0), (.38, .52)], [(.76, 0), (.37, .54), (.31, 1)]]),
}


def curve(points, n=60):
    p = np.array(points, float)
    if len(p) == 2:
        t = np.linspace(0, 1, n)[:, None]
        mid = (p[0] + p[1]) / 2 + np.array([-(p[1] - p[0])[1], (p[1] - p[0])[0]]) * .018
        return (1 - t) ** 2 * p[0] + 2 * t * (1 - t) * mid + t ** 2 * p[1]
    q = np.vstack([2 * p[0] - p[1], p, 2 * p[-1] - p[-2]])
    out = []
    for i in range(1, len(q) - 2):
        t = np.linspace(0, 1, 16, endpoint=i == len(q) - 3)[:, None]
        a, b, c, d = q[i - 1:i + 3]
        out.append(.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t ** 2 + (3 * b - a - 3 * c + d) * t ** 3))
    return np.vstack(out)


class Sheet:
    def __init__(self, seed, size=SIZE):
        self.size = size
        self.w, self.h = size[0] * SS, size[1] * SS
        self.value = Image.new("L", (self.w, self.h), 235)
        self.alpha = Image.new("L", (self.w, self.h), 0)
        self.dv, self.da = ImageDraw.Draw(self.value), ImageDraw.Draw(self.alpha)
        self.rng = np.random.default_rng(seed)

    def pull(self, path, width, dry=.35, nib=-.6, tone=0.0):
        """Lay a flat brush along `path` (logo pixels). The nib leans, so strokes swell and thin as they turn."""
        rng = self.rng
        p = np.asarray(path, float) * SS
        t = np.gradient(p, axis=0)
        t /= np.maximum(np.hypot(t[:, 0], t[:, 1]), 1e-6)[:, None]
        normal = np.stack([-t[:, 1], t[:, 0]], 1)
        lean = np.array([math.cos(nib), math.sin(nib)])
        lean = lean * np.where((normal @ lean) < 0, -1, 1)[:, None]
        across = .72 * normal + .28 * lean
        across /= np.maximum(np.hypot(across[:, 0], across[:, 1]), .5)[:, None]
        n, wide = len(p), width * SS
        long = np.hypot(*np.diff(p, axis=0).T).sum()
        count = max(6, int(wide / 2.2))
        drift = np.cumsum(rng.normal(0, .16, count))
        order = rng.permutation(count)
        for b in order:
            u = (b + .5) / count - .5
            edge = abs(u) * 2
            a = int(n * min(.3, (rng.random() * .10 + .05 * edge ** 3) * wide / long * 1.6))
            z = n - int(n * min(.45, (rng.random() * .30 + .05 * edge ** 3) * dry * 2.4 * wide / long))
            if long < wide * 1.5:  # a dab: no room to run dry
                a, z = 0, n
            q = p[a:z] + across[a:z] * (u * wide)
            if len(q) < 2:
                continue
            shade = int(np.clip(232 + 9 * drift[b] + 14 * (edge > .86) + 255 * tone + rng.normal(0, 5), 150, 255))
            thick = int(wide / count) + 2
            pts = [tuple(v) for v in q]
            self.dv.line(pts, fill=shade, width=thick, joint="curve")
            self.da.line(pts, fill=255, width=thick, joint="curve")
            if rng.random() < dry * .5 and len(q) > 12:  # the bristle runs out before the end
                g = int(len(q) * rng.uniform(.62, .9))
                self.da.line(pts[g:g + int(rng.integers(3, 9))], fill=0, width=max(1, thick - 2))

    def word(self, text, x, y, height, width, gap=.16, rise=None, tilt=None, skew=-.10, dry=.35):
        """Letters from x, the top at y. rise(i, n) lifts one, tilt(i, n) turns it."""
        for i, ch in enumerate(text):
            if ch == " ":
                x += .42 * height
                continue
            w, strokes = LETTERS[ch]
            up, turn = (rise(i, len(text)) if rise else 0), (tilt(i, len(text)) if tilt else 0)
            cx, cy = x + w * height / 2, y - up + height / 2
            for s in strokes:
                q = curve(s) * height
                q[:, 0] += -skew * (height - q[:, 1]) * 1.0 - w * height / 2
                q[:, 1] -= height / 2
                c, k = math.cos(turn), math.sin(turn)
                self.pull(np.stack([cx + q[:, 0] * c - q[:, 1] * k, cy + q[:, 0] * k + q[:, 1] * c], 1), width, dry)
            x += (w + gap) * height
        return x

    def centred(self, text, y, height, width, gap=.16, span=None, **k):
        """In the middle of the picture; with `span`, sized to be that wide (the brush with it)."""
        across = sum((LETTERS[c][0] + gap) if c != " " else .42 for c in text) - gap
        if span:
            fit = span / across
            width, height = width * fit / height, fit
        self.word(text, (SIZE[0] - across * height) / 2, y, height, width, gap, **k)
        return height

    def image(self):
        return Image.merge("RGBA", [self.value] * 3 + [self.alpha.filter(ImageFilter.GaussianBlur(.6))]).resize(self.size, Image.LANCZOS)


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def grain(rng, n, cell):
    """Smooth noise 0..1 along n samples, a feature every `cell` of them."""
    k = max(4, int(n / max(cell, 1)) + 4)
    return np.interp(np.linspace(0, k - 1, n), np.arange(k), rng.random(k))


class Hand:
    """One loaded brush in a hand (playtest 14): pressed down, pulled, and lifted off. The width follows the pressure, the
    hand is not quite steady, and the paint is thick where the brush lands and runs out in streaks where it leaves."""

    def __init__(self, seed, size):
        self.size, self.rng = size, np.random.default_rng(seed)
        self.w, self.h = size[0] * SS, size[1] * SS
        self.paint = np.zeros((self.h, self.w), np.float32)
        self.tone = np.full((self.h, self.w), 235, np.float32)

    def stroke(self, points, width, press=(.75, 1, .8), dry=.5, wobble=1.0):
        """Pull along a curve through `points` (picture pixels). press: how hard at the start, the middle and the end;
        dry: how much of the end runs out of paint."""
        rng = self.rng
        p = curve(points, 90) * SS
        run = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(p, axis=0).T))])
        n = int(run[-1] / .45)
        at = np.linspace(0, run[-1], n)
        p = np.stack([np.interp(at, run, p[:, 0]), np.interp(at, run, p[:, 1])], 1)
        wide = width * SS
        t = np.gradient(p, axis=0)
        t /= np.maximum(np.hypot(t[:, 0], t[:, 1]), 1e-6)[:, None]
        side = np.stack([-t[:, 1], t[:, 0]], 1)
        # The hand: a slow drift and a little shake, never the same twice.
        p = p + side * ((grain(rng, n, 420 * SS) - .5) * .30 + (grain(rng, n, 90 * SS) - .5) * .035)[:, None] * wide * wobble
        u = np.linspace(0, 1, n)
        hard = np.interp(u, [0, .5, 1], press) * (1 + .20 * (grain(rng, n, 330 * SS) - .5))
        # Down and up: the brush lands round and leaves pointed on one side.
        ends = at / wide, (run[-1] - at) / wide
        m = int(wide * 2.2)
        v = np.linspace(-1, 1, m)
        slant = .28 * v * rng.choice([-1, 1])
        hairs = (grain(rng, m, 3.2 * SS) * .55 + grain(rng, m, 1.3 * SS) * .45)
        # Two edges that wander apart from one another.
        left, right = (1 + .10 * (grain(rng, n, c * SS) - .6) + .05 * (grain(rng, n, 7 * SS) - .5) for c in (150, 110))
        for i in range(0, n):
            half = wide / 2 * hard[i]
            edge = np.where(v < 0, left[i], right[i])
            land = np.sqrt(np.clip((ends[0][i] + .03 + slant * .4 + .10 * hairs) / .42, 0, 1))
            lift = np.clip((ends[1][i] + .02 + slant - .55 * (hairs - .35) * dry) / .30, 0, 1)
            inside = smooth(1.0, .90, np.abs(v) / np.maximum(edge * land, 1e-3))
            # Out of paint: hairs run dry one after another toward the end, and skip.
            left_ = u[i] ** 1.4 * dry - .30 + .30 * dry + .07 * self.skip(i)
            wet = smooth(left_ - .10, left_ + .10, hairs)
            a = inside * wet * smooth(0, .5, lift)
            q = p[i] + side[i] * (v * half)[:, None]
            x, y = np.round(q[:, 0]).astype(int), np.round(q[:, 1]).astype(int)
            ok = (x >= 0) & (x < self.w - 1) & (y >= 0) & (y < self.h - 1) & (a > .02)
            x, y, k = x[ok], y[ok], a[ok].astype(np.float32)
            # Thick at the edges and where it landed; the hairs' own lines in between.
            ridge = 226 + 26 * (hairs[ok] - .5) - 26 * smooth(.62, .95, np.abs(v[ok])) + 10 * np.exp(-ends[0][i] * 2.5)
            for dx, dy in ((0, 0), (1, 0), (0, 1)):
                np.maximum.at(self.paint, (y + dy, x + dx), k)
                self.tone[y + dy, x + dx] = self.tone[y + dy, x + dx] * (1 - k) + ridge * k

    def skip(self, i):
        return math.sin(i * .021) * .5 + math.sin(i * .006 + 2) * .5

    def word(self, text, y, height, width, gap, span, rise=0):
        """Letters painted one by one: each a little different in size, height and lean, the way a hand sets them down."""
        rng = self.rng
        across = sum(LETTERS[c][0] + gap for c in text) - gap
        height, width = span / across, width * span / across / height
        x = (self.size[0] - span) / 2
        for i, ch in enumerate(text):
            w, strokes = LETTERS[ch]
            c = (i - (len(text) - 1) / 2) / ((len(text) - 1) / 2)
            tall = height * (1 + rng.uniform(-.05, .07))
            turn, up = .05 * c + rng.normal(0, .028), rise * (1 - c * c) + rng.uniform(-.03, .03) * height
            for q in strokes:
                q = np.array(q, float) + rng.normal(0, .020, (len(q), 2))
                q = (q - [w / 2, .5]) * tall
                q[:, 0] -= q[:, 1] * .10
                q = q @ np.array([[math.cos(turn), math.sin(turn)], [-math.sin(turn), math.cos(turn)]])
                q += [x + w * height / 2, y + height / 2 - up]
                self.stroke([tuple(v) for v in q], width * rng.uniform(.94, 1.08), (.92, 1, rng.uniform(.75, .95)), rng.uniform(.10, .42), .45)
            x += (w + gap) * height
        return height

    def image(self):
        alpha = Image.fromarray((np.clip(self.paint, 0, 1) * 255).astype(np.uint8), "L").filter(ImageFilter.GaussianBlur(.7))
        tone = Image.fromarray(np.clip(self.tone, 0, 255).astype(np.uint8), "L")
        return Image.merge("RGBA", [tone] * 3 + [alpha]).resize(self.size, Image.LANCZOS)


def mountain(hand, top, left, right, width):
    """The mountain in three pulls of the brush: up the left side, then two falling away to the right, the long one from the
    summit and a shorter one under it from part way down."""
    (tx, ty), (lx, ly), (rx, ry) = top, left, right
    w, h = rx - lx, (ly + ry) / 2 - ty
    hand.stroke([(lx, ly), (lx + .24 * w, ly - .46 * h), (tx + .022 * w, ty - .05 * h)], width, (1.05, 1.0, .72), .62)
    hand.stroke([(tx - .050 * w, ty - .015 * h), (tx + .20 * w, ty + .43 * h), (rx, ry)], width * 1.12, (.80, 1.05, 1.0), 1.0)
    hand.stroke([(tx - .165 * w, ty + .33 * h), (tx + .015 * w, ty + .66 * h), (tx + .235 * w, ty + 1.03 * h)], width * 1.04, (.85, 1.05, .95), .92)


TAG = "BACKCOUNTRY SKIING"


def summit():
    ink, art = Hand(178, SIZE), Hand(12, SIZE)
    mountain(art, (520, 36), (150, 392), (906, 392), 66)
    ink.word("YARDSALE", 372, 140, 38, .13, 900, 26)
    # One pull of the art's colour under the tagline, so it reads over cloud.
    art.stroke([(140, 590), (512, 578), (892, 586)], 76, (.95, 1, .9), .30, .3)
    tag = Sheet(178)
    tag.centred(TAG, 560, 44, 8, .24, dry=.1)
    return ink.image(), art.image(), tag.image()


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    ink, art, tag = summit()
    Image.alpha_composite(ink, tag).save(OUT / "summit-ink.png", optimize=True)
    art.save(OUT / "summit-art.png", optimize=True)
    print(f"2 pictures in {OUT}")


if __name__ == "__main__":
    main()
