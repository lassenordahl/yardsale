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

    def save(self, name):
        img = Image.merge("RGBA", [self.value] * 3 + [self.alpha.filter(ImageFilter.GaussianBlur(.6))]).resize(self.size, Image.LANCZOS)
        img.save(OUT / name, optimize=True)


def lerp(a, b, t):
    return np.asarray(a, float) * (1 - t) + np.asarray(b, float) * t


def peak(s, top, left, right):
    """A mountain: the shaded face in strokes falling with its right ridge, a gap of light down the middle."""
    top, left, right = map(np.array, (top, left, right))
    for i in range(7):
        t = i / 7
        a, b = lerp(top, left, t * .96), lerp(right, left, t * .96)
        kink = lerp(a, b, .5) + np.array([-16 + 22 * (i % 2), 8])
        end = .98 if i < 1 else s.rng.uniform(.62, .97)
        s.pull(curve([a, kink, lerp(a, b, end)]), 44 - 2 * i, .95, tone=-.045 * (i % 3))
    s.pull(curve([left, lerp(left, top, .5) + np.array([10, 10]), top + np.array([4, -6])]), 26, .3)


TAG = "BACKCOUNTRY SKIING"


def ribbon(s, y):
    """One pull of the art's colour under the tagline, so it reads over cloud."""
    s.pull(curve([(150, y + 6), (512, y - 3), (884, y + 2)]), 72, .5)


def summit():
    ink, art = Sheet(178), Sheet(179)
    peak(art, (520, 26), (150, 372), (900, 372))
    arch = lambda i, n: 30 * (1 - ((i - (n - 1) / 2) / ((n - 1) / 2)) ** 2)
    ink.centred("YARDSALE", 372, 140, 36, .13, 900, rise=arch, tilt=lambda i, n: .025 * (i - (n - 1) / 2), dry=.3)
    ribbon(art, 580)
    ink.centred(TAG, 558, 44, 8, .24, dry=.1)
    return ink, art


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    ink, art = summit()
    ink.save("summit-ink.png")
    art.save("summit-art.png")
    print(f"2 pictures in {OUT}")


if __name__ == "__main__":
    main()
