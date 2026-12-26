#!/usr/bin/env python3
"""Draw the skier's paint into PNGs the game loads.

Brush strokes of nearby tones, a dry pass, ink at the edges, and for each ski a top sheet, a base and a sidewall, from a
seeded generator, drawn once with PIL at 2x and scaled down; the PNGs are committed. The lettering is ours: these are
house skis, never a real maker's (docs/app-store.md).

  Textures/Skier/paint-<colour hex>-<seed>.png   a painted cloth, 128 x 128
  Textures/Skier/ski-<id>.png                    a ski, 1024 x 320
"""
import colorsys
import math
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFont

SS = 2
OUT = Path(__file__).resolve().parents[2] / "unity/Assets/Ski/Game/Resources/Textures/Skier"
M32 = 0xFFFFFFFF


def imul(a, b):
    return ((a & M32) * (b & M32)) & M32


def i32(x):
    x &= M32
    return x - (1 << 32) if x & 0x80000000 else x


def rng(seed):
    state = [i32(seed)]

    def next_():
        state[0] = i32(state[0] + 0x6D2B79F5)
        s = state[0] & M32
        t = imul(s ^ (s >> 15), 1 | s)
        t = i32((t + imul(t ^ (t >> 7), 61 | t)) ^ t) & M32
        return ((t ^ (t >> 14)) & M32) / 4294967296

    return next_


def hexrgb(h):
    return ((h >> 16) & 255, (h >> 8) & 255, h & 255)


def css(h):
    return "#%06x" % h


def shade(h, k):
    """Lighter or darker by k (-1..1), a touch warmer when lighter."""
    r, g, b = [c / 255 for c in hexrgb(h)]
    hh, ll, ss = colorsys.rgb_to_hls(r, g, b)
    hh = (hh + 0.012 * k + 1) % 1
    ss = min(1, ss * (1 + 0.15 * abs(k)))
    ll = min(0.97, max(0.02, ll + 0.5 * k * ((1 - ll) if k > 0 else ll)))
    r, g, b = colorsys.hls_to_rgb(hh, ll, ss)
    return "#%02x%02x%02x" % (round(r * 255), round(g * 255), round(b * 255))


def rgba(color, alpha):
    c = color.lstrip("#")
    return (int(c[0:2], 16), int(c[2:4], 16), int(c[4:6], 16), max(0, min(255, round(alpha * 255))))


class Canvas:
    def __init__(self, w, h):
        self.w, self.h = w, h
        self.img = Image.new("RGBA", (w * SS, h * SS), (0, 0, 0, 0))
        self.clip = None  # an L mask, or None

    def _layer(self, draw_fn, bbox):
        x0, y0, x1, y1 = [int(v) for v in bbox]
        x0, y0 = max(0, x0), max(0, y0)
        x1, y1 = min(self.w * SS, x1), min(self.h * SS, y1)
        if x1 <= x0 or y1 <= y0:
            return
        layer = Image.new("RGBA", (x1 - x0, y1 - y0), (0, 0, 0, 0))
        draw_fn(ImageDraw.Draw(layer), x0, y0)
        if self.clip is not None:
            a = layer.getchannel("A")
            layer.putalpha(ImageChops.multiply(a, self.clip.crop((x0, y0, x1, y1))))
        self.img.alpha_composite(layer, (x0, y0))

    def line_path(self, pts, width, color, alpha):
        """A round-capped, round-joined polyline (canvas stroke with lineCap round)."""
        w = width * SS
        xs = [p[0] * SS for p in pts]
        ys = [p[1] * SS for p in pts]
        bbox = (min(xs) - w, min(ys) - w, max(xs) + w + 1, max(ys) + w + 1)
        fill = rgba(color, 1)

        def draw(d, ox, oy):
            q = [(x - ox, y - oy) for x, y in zip(xs, ys)]
            d.line(q, fill=fill, width=max(1, round(w)), joint="curve")
            r = w / 2
            for x, y in (q[0], q[-1]):
                d.ellipse([x - r, y - r, x + r, y + r], fill=fill)

        # Draw opaque on its own layer, then scale its alpha: a stroke does not darken where it overlaps itself.
        x0, y0, x1, y1 = [int(v) for v in bbox]
        x0, y0 = max(0, x0), max(0, y0)
        x1, y1 = min(self.w * SS, x1), min(self.h * SS, y1)
        if x1 <= x0 or y1 <= y0:
            return
        layer = Image.new("RGBA", (x1 - x0, y1 - y0), (0, 0, 0, 0))
        draw(ImageDraw.Draw(layer), x0, y0)
        a = layer.getchannel("A").point(lambda v: v * alpha)
        if self.clip is not None:
            a = ImageChops.multiply(a, self.clip.crop((x0, y0, x1, y1)))
        layer.putalpha(a)
        self.img.alpha_composite(layer, (x0, y0))

    def fill_rect(self, x, y, w, h, color, alpha=1):
        self._layer(lambda d, ox, oy: d.rectangle([x * SS - ox, y * SS - oy, (x + w) * SS - ox, (y + h) * SS - oy], fill=rgba(color, alpha)),
                    (x * SS, y * SS, (x + w) * SS + 1, (y + h) * SS + 1))

    def circle(self, cx, cy, r, color, alpha):
        self._layer(lambda d, ox, oy: d.ellipse([(cx - r) * SS - ox, (cy - r) * SS - oy, (cx + r) * SS - ox, (cy + r) * SS - oy], fill=rgba(color, alpha)),
                    ((cx - r) * SS, (cy - r) * SS, (cx + r) * SS + 2, (cy + r) * SS + 2))


def quad(ax, ay, cx, cy, bx, by, n=10):
    return [((1 - u) ** 2 * ax + 2 * (1 - u) * u * cx + u * u * bx, (1 - u) ** 2 * ay + 2 * (1 - u) * u * cy + u * u * by)
            for u in (k / n for k in range(n + 1))]


def stroke(cv, rnd, ax, ay, bx, by, width, color, alpha=1):
    dx, dy = bx - ax, by - ay
    ln = math.hypot(dx, dy) or 1
    nx, ny = -dy / ln, dx / ln
    bend = (rnd() - 0.5) * 0.12 * ln
    cv.line_path(quad(ax, ay, (ax + bx) / 2 + nx * bend, (ay + by) / 2 + ny * bend, bx, by), width, color, alpha)
    for _ in range(2):
        o = (rnd() - 0.5) * width * 0.7
        col = shade(int(color[1:], 16), (rnd() - 0.5) * 0.3)
        cv.line_path(quad(ax + nx * o, ay + ny * o, (ax + bx) / 2 + nx * (bend + o), (ay + by) / 2 + ny * (bend + o), bx + nx * o, by + ny * o),
                     max(1, width * 0.12), col, alpha * 0.35)


def mask_of(cv, shape):
    m = Image.new("L", (cv.w * SS, cv.h * SS), 0)
    d = ImageDraw.Draw(m)
    kind, data = shape
    if kind == "rect":
        x, y, w, h = data
        d.rectangle([x * SS, y * SS, (x + w) * SS - 1, (y + h) * SS - 1], fill=255)
    else:
        d.polygon([(px * SS, py * SS) for px, py in data], fill=255)
    return m


def wash(cv, rnd, shape, box, hexc, angle=0, size=10, vary=0.1, cover=1.3):
    x, y, w, h = box
    saved = cv.clip
    cv.clip = mask_of(cv, shape)
    cv.fill_rect(x - 2, y - 2, w + 4, h + 4, css(hexc))
    cx, sy = math.cos(angle), math.sin(angle)
    count = math.ceil((w * h) / (size * size * 6) * cover)
    for _ in range(count):
        px, py, ln = x + rnd() * w, y + rnd() * h, size * (2 + rnd() * 5)
        stroke(cv, rnd, px - cx * ln, py - sy * ln, px + cx * ln, py + sy * ln, size * (0.6 + rnd() * 0.8), shade(hexc, (rnd() - 0.5) * 2 * vary), 0.55)
    cv.clip = saved


def rect(x, y, w, h):
    return ("rect", (x, y, w, h))


def poly(pts):
    return ("poly", pts)


# --- paintedMaterial -------------------------------------------------------------------------------------------------

def painted(hexc, seed):
    S = 128
    cv = Canvas(S, S)
    rnd = rng(hexc ^ (seed * 7919))
    wash(cv, rnd, rect(0, 0, S, S), (0, 0, S, S), hexc, angle=math.pi / 2 + (rnd() - 0.5) * 0.3, size=13, vary=0.24, cover=1.5)
    for i in range(6):
        stroke(cv, rnd, rnd() * S, rnd() * S * 0.3, rnd() * S, S * (0.7 + rnd() * 0.3), 4 + rnd() * 6, shade(hexc, 0.3 if i % 2 else -0.22), 0.4)
    ink = shade(hexc, -0.62)
    e = 6
    for ax, ay, bx, by in ((e, e, S - e, e), (S - e, e, S - e, S - e), (S - e, S - e, e, S - e), (e, S - e, e, e)):
        j = lambda: (rnd() - 0.5) * 5
        stroke(cv, rnd, ax + j(), ay + j(), bx + j(), by + j(), 6 + rnd() * 5, ink, 0.9)
    return cv


# --- skiMaterial -----------------------------------------------------------------------------------------------------

W, H, BAND = 1024, 320, 96
# Helvetica Neue's heaviest face is Bold (Bold Italic for italic).
HELVETICA = "/System/Library/Fonts/HelveticaNeue.ttc"
FONTS = {(True, 900): 3, (False, 900): 1, (True, 700): 3, (False, 700): 1}


def letter(cv, rnd, text, x, y, size, color, italic=True, weight=900, spacing=0, mirror=False, alpha=1, dry=None, outline=False):
    """Sign-painter's lettering: four passes slightly off register, then dry strokes of the ground colour."""
    font = ImageFont.truetype(HELVETICA, round(size * SS), index=FONTS[(italic, weight)])
    # Lay the word out on its own layer (letter spacing by hand), shear it for italic, flip it for mirror.
    widths = [font.getlength(ch) for ch in text]
    total = sum(widths) + spacing * SS * len(text)
    asc, desc = font.getmetrics()
    pad = size * SS
    lw, lh = int(total + 2 * pad), int(asc + desc + 2 * pad)
    passes = []
    for i in range(4):
        dx = (rnd() - 0.5) * size * 0.05 if i else 0
        dy = (rnd() - 0.5) * size * 0.05 if i else 0
        passes.append((dx, dy, alpha * (0.45 if i else 1)))
    for dx, dy, a in passes:
        layer = Image.new("RGBA", (lw, lh), (0, 0, 0, 0))
        d = ImageDraw.Draw(layer)
        cx = pad
        mid = pad + (asc + desc) / 2
        for ch, wch in zip(text, widths):
            if outline:
                d.text((cx, mid), ch, font=font, anchor="lm", fill=(0, 0, 0, 0), stroke_width=max(2, round(size * 0.035 * SS)), stroke_fill=rgba(color, 1))
            else:
                d.text((cx, mid), ch, font=font, anchor="lm", fill=rgba(color, 1))
            cx += wch + spacing * SS
        if mirror:
            layer = layer.transpose(Image.FLIP_TOP_BOTTOM)
            mid = lh - mid
        layer.putalpha(layer.getchannel("A").point(lambda v: v * a))
        ox = round((x + dx) * SS - pad)
        oy = round((y + dy) * SS - mid)
        cv.img.alpha_composite(layer, (max(0, ox), max(0, oy)), (max(0, -ox), max(0, -oy)))
        if mirror:
            mid = lh - mid
    w = total / SS
    if dry:
        for _ in range(round(w / 26)):
            sx, sy = x + rnd() * w, y + (rnd() - 0.5) * size * 0.8
            stroke(cv, rnd, sx, sy, sx + 10 + rnd() * 22, sy + (rnd() - 0.5) * 4, 1.2 + rnd() * 1.6, dry, 0.35)
    return w


def on_both(draw):
    draw(BAND / 2, False)
    draw(BAND + BAND / 2, False)


def art_race(cv, rnd):
    P = 2 * BAND
    wash(cv, rnd, rect(0, 0, W, P), (0, 0, W, P), 0xF4F3EE, size=12, vary=0.05)
    for top in (0, BAND):
        y0, y1 = top, top + BAND
        wash(cv, rnd, poly([(W * 0.86, y0), (W, y0), (W, y1), (W * 0.82, y1)]), (W * 0.82, y0, W * 0.18, BAND), 0x121317, size=9, vary=0.2)
        wash(cv, rnd, poly([(0, y0), (W * 0.2, y0), (W * 0.16, y1), (0, y1)]), (0, y0, W * 0.2, BAND), 0x121317, size=9, vary=0.2)
        wash(cv, rnd, poly([(W * 0.835, y0), (W * 0.85, y0), (W * 0.81, y1), (W * 0.795, y1)]), (W * 0.79, y0, W * 0.07, BAND), 0xD7F205, size=5, vary=0.08)
        wash(cv, rnd, poly([(W * 0.21, y0), (W * 0.222, y0), (W * 0.182, y1), (W * 0.17, y1)]), (W * 0.17, y0, W * 0.06, BAND), 0xE3262D, size=5, vary=0.1)
        edge = y1 - 9 if top == 0 else y0 + 9
        stroke(cv, rnd, W * 0.22, edge, W * 0.8, edge, 3, "#d7f205", 0.95)

    def words(y, mirror):
        letter(cv, rnd, "YARDSALE", W * 0.45, y + 2, 60, "#121317", spacing=3, mirror=mirror, dry="#f4f3ee")
        letter(cv, rnd, "GATECRASHER", W * 0.24, y - 14, 21, "#121317", spacing=2, mirror=mirror)
        letter(cv, rnd, "SLALOM", W * 0.24, y + 16, 19, "#e3262d", spacing=2, mirror=mirror)
        letter(cv, rnd, "165", W * 0.05, y, 34, "#f4f3ee", spacing=2, mirror=mirror)
        letter(cv, rnd, "RACE", W * 0.9, y, 26, "#d7f205", spacing=1, mirror=mirror)

    on_both(words)
    b0 = 2 * BAND
    wash(cv, rnd, rect(0, b0, W, BAND), (0, b0, W, BAND), 0x121317, size=12, vary=0.25)
    letter(cv, rnd, "YARDSALE", W * 0.29, b0 + BAND / 2 + 3, 62, "#f4f3ee", spacing=6, dry="#121317", mirror=True)
    letter(cv, rnd, "GATECRASHER", W * 0.72, b0 + BAND / 2, 24, "#d7f205", spacing=2, mirror=True)
    wash(cv, rnd, poly([(W * 0.2, b0), (W * 0.235, b0), (W * 0.275, b0 + BAND), (W * 0.24, b0 + BAND)]), (W * 0.2, b0, W * 0.08, BAND), 0xD7F205, size=7, vary=0.1)
    return 0x121317


def art_downhill(cv, rnd):
    """The long one: black, a yellow stripe the length of it, red at the tip."""
    P = 2 * BAND
    wash(cv, rnd, rect(0, 0, W, P), (0, 0, W, P), 0x15171C, size=12, vary=0.2)
    for top in (0, BAND):
        y0, y1 = top, top + BAND
        wash(cv, rnd, poly([(W * 0.9, y0), (W, y0), (W, y1), (W * 0.87, y1)]), (W * 0.87, y0, W * 0.13, BAND), 0xE3262D, size=9, vary=0.12)
        wash(cv, rnd, poly([(W * 0.875, y0), (W * 0.888, y0), (W * 0.858, y1), (W * 0.845, y1)]), (W * 0.845, y0, W * 0.05, BAND), 0xF4F3EE, size=5, vary=0.08)
        edge = y1 - 15 if top == 0 else y0 + 15
        stroke(cv, rnd, W * 0.02, edge, W * 0.85, edge, 9, "#f5c518", 0.95)

    def words(y, mirror):
        y += 12 if y > BAND else -3  # clear of the stripe
        letter(cv, rnd, "YARDSALE", W * 0.5, y - 3, 60, "#f4f3ee", spacing=8, mirror=mirror, dry="#15171c")
        letter(cv, rnd, "RUNAWAY TRAIN", W * 0.16, y - 6, 26, "#f5c518", spacing=2, mirror=mirror)
        letter(cv, rnd, "215", W * 0.04, y - 3, 34, "#e3262d", spacing=2, mirror=mirror)
        letter(cv, rnd, "DH", W * 0.925, y, 32, "#f4f3ee", spacing=1, mirror=mirror)

    on_both(words)
    b0 = 2 * BAND
    wash(cv, rnd, rect(0, b0, W, BAND), (0, b0, W, BAND), 0xF5C518, size=12, vary=0.1)
    letter(cv, rnd, "YARDSALE", W * 0.25, b0 + BAND / 2 + 3, 72, "#15171c", spacing=14, dry="#f5c518", mirror=True)
    return 0x15171C


def art_all_mountain(cv, rnd):
    P = 2 * BAND
    wash(cv, rnd, rect(0, 0, W, P), (0, 0, W, P), 0x1D2026, angle=0.5, size=11, vary=0.35)
    for top in (0, BAND):
        y0, y1, mid = top, top + BAND, top + BAND / 2
        wash(cv, rnd, rect(W * 0.8, y0, W * 0.2, BAND), (W * 0.8, y0, W * 0.2, BAND), 0xD3302A, angle=0.5, size=10, vary=0.15)
        wash(cv, rnd, rect(W * 0.9, y0, W * 0.1, BAND), (W * 0.9, y0, W * 0.1, BAND), 0xEE7A1E, angle=0.5, size=10, vary=0.15)
        for _ in range(26):
            stroke(cv, rnd, W * (0.78 + rnd() * 0.05), y0 + rnd() * BAND, W * (0.82 + rnd() * 0.05), y0 + rnd() * BAND, 5 + rnd() * 5,
                   "#d3302a" if rnd() < 0.5 else "#1d2026", 0.7)
        for _ in range(16):
            stroke(cv, rnd, W * (0.88 + rnd() * 0.03), y0 + rnd() * BAND, W * (0.91 + rnd() * 0.03), y0 + rnd() * BAND, 5 + rnd() * 4,
                   "#ee7a1e" if rnd() < 0.5 else "#d3302a", 0.7)
        wash(cv, rnd, rect(0, y0, W * 0.07, BAND), (0, y0, W * 0.07, BAND), 0xD3302A, size=8, vary=0.15)
        px, py = W * 0.12, mid
        for i in range(1, 23):
            nx, ny = W * (0.12 + 0.62 * i / 22), mid + (-1 if i % 2 else 1) * (6 + rnd() * 16)
            stroke(cv, rnd, px, py, nx, ny, 3.2, "#9aa0aa", 0.9)
            px, py = nx, ny
        e = y1 - 14 if top == 0 else y0 + 14
        stroke(cv, rnd, W * 0.1, e, W * 0.78, e, 2.5, "#ee7a1e", 0.9)

    def words(y, mirror):
        letter(cv, rnd, "LOST POLE", W * 0.38, y, 54, "#e9e6df", spacing=5, mirror=mirror, outline=True)
        letter(cv, rnd, "94", W * 0.715, y, 60, "#ee7a1e", mirror=mirror, dry="#1d2026")
        letter(cv, rnd, "YARDSALE", W * 0.1, y - 4, 30, "#e9e6df", spacing=3, mirror=mirror, italic=False)
        letter(cv, rnd, "ALL MOUNTAIN", W * 0.105, y + 24, 13, "#9aa0aa", spacing=3, mirror=mirror, italic=False, weight=700)

    on_both(words)
    b0 = 2 * BAND
    wash(cv, rnd, rect(0, b0, W, BAND), (0, b0, W, BAND), 0xD3302A, size=12, vary=0.12)
    wash(cv, rnd, rect(W * 0.8, b0, W * 0.2, BAND), (W * 0.8, b0, W * 0.2, BAND), 0x16181D, size=9, vary=0.25)
    letter(cv, rnd, "YARDSALE", W * 0.14, b0 + BAND / 2 + 3, 80, "#f4f1ea", spacing=12, italic=False, dry="#d3302a", mirror=True)
    letter(cv, rnd, "LOST POLE 94", W * 0.815, b0 + BAND / 2, 20, "#ee7a1e", spacing=2, mirror=True)
    return 0x1D2026


def art_powder(cv, rnd):
    P = 2 * BAND
    sky = [(0, 0x141A3C), (0.3, 0x1F3F7A), (0.52, 0x2F77B8), (0.68, 0x57B7B0), (0.8, 0xF0A868), (0.9, 0xF3B23A), (1, 0xE8743A)]
    for i in range(len(sky) - 1):
        x0, x1 = W * sky[i][0], W * sky[i + 1][0]
        wash(cv, rnd, rect(x0, 0, x1 - x0 + 1, P), (x0, 0, x1 - x0, P), sky[i][1], angle=math.pi / 2, size=12, vary=0.12)
    for _ in range(260):
        u = rnd()
        k = next((j for j, s in enumerate(sky) if s[0] > u), -1) - 1
        x = W * u + (rnd() - 0.5) * 50
        stroke(cv, rnd, x, rnd() * P, x + (rnd() - 0.5) * 16, rnd() * P, 8 + rnd() * 10, shade(sky[max(0, k)][1], (rnd() - 0.5) * 0.25), 0.35)
    sx, sy = W * 0.82, BAND
    for r, c, a in ((62, 0xF7D98A, 0.35), (46, 0xFBE9A8, 0.6), (30, 0xFFF6D6, 0.95)):
        cv.circle(sx, sy, r, css(c), a)
    ridges = [(0.7, 0x3A8F9C, 26), (0.58, 0x2A6AA6, 34), (0.44, 0x214C86, 40), (0.3, 0x1A2F63, 44), (0.16, 0x10183A, 30)]
    for u, c, jag in ridges:
        pts = [(W * (u - 0.16), 0)]
        n = 9
        for i in range(n + 1):
            pts.append((W * u + (1 if i % 2 else -0.4) * jag * (0.5 + rnd()), P * i / n))
        pts.append((W * (u - 0.16), P))
        wash(cv, rnd, poly(pts), (W * (u - 0.16), 0, W * 0.16 + jag * 1.6, P), c, angle=0.2, size=9, vary=0.18)
        for i in range(1, n, 2):
            stroke(cv, rnd, pts[i + 1][0] - 4, pts[i + 1][1], pts[i + 1][0] - 22 - rnd() * 14, pts[i + 1][1] + (rnd() - 0.5) * 16, 4 + rnd() * 3, "#eaf4ff", 0.75)
    for _ in range(46):
        a = 0.5 + rnd() * 0.5
        x, y, r = W * rnd() * 0.14, rnd() * P, 1 + rnd() * 1.8
        cv.circle(x, y, r, "#fdf6d8", a)
    for y, c in ((P * 0.2, 0xF5CF5A), (P * 0.52, 0xF08FA0), (P * 0.82, 0x8FE0D0)):
        px, py = 0, y
        for i in range(1, 17):
            nx, ny = W * 0.72 * i / 16, y + math.sin(i * 0.9 + y) * 13
            stroke(cv, rnd, px, py, nx, ny, 2.6, css(c), 0.8)
            px, py = nx, ny

    def words(y, mirror):
        letter(cv, rnd, "YARDSALE", W * 0.86, y, 20, "#1a2148", spacing=3, mirror=mirror, weight=900)
        letter(cv, rnd, "SNORKEL", W * 0.245, y - 12, 34, "#fbf3dc", spacing=3, mirror=mirror)
        letter(cv, rnd, "110", W * 0.435, y - 12, 34, "#f5cf5a", spacing=1, mirror=mirror)
        letter(cv, rnd, "POWDER", W * 0.335, y + 20, 15, "#fbf3dc", spacing=5, mirror=mirror, italic=False, weight=700)

    on_both(words)
    b0 = 2 * BAND
    wash(cv, rnd, rect(0, b0, W, BAND), (0, b0, W, BAND), 0xF2EAD8, size=12, vary=0.06)
    for k, (c, at, w) in enumerate(((0x1F3F7A, 0.3, 15), (0x57B7B0, 0.5, 12), (0xF5CF5A, 0.68, 9), (0xF08FA0, 0.82, 6))):
        px, py = W * 0.06, b0 + BAND * at
        for i in range(1, 27):
            nx, ny = W * (0.06 + 0.88 * i / 26), b0 + BAND * at + math.sin(i * 0.55 + k * 1.7) * 15
            stroke(cv, rnd, px, py, nx, ny, w, css(c), 0.9)
            px, py = nx, ny
    letter(cv, rnd, "YARDSALE", W * 0.2, b0 + BAND / 2 + 3, 76, "#1a2148", spacing=8, dry="#f2ead8", mirror=True)
    letter(cv, rnd, "SNORKEL 110", W * 0.76, b0 + BAND / 2, 26, "#e8743a", spacing=3, mirror=True)
    return 0xF2EAD8


ART = {"race": art_race, "downhill": art_downhill, "allMountain": art_all_mountain, "powder": art_powder}


def ski(id_):
    cv = Canvas(W, H)
    rnd = rng(len(id_) * 9973 + ord(id_[0]))
    side = ART[id_](cv, rnd)
    wash(cv, rnd, rect(0, 3 * BAND, W, H - 3 * BAND), (0, 3 * BAND, W, H - 3 * BAND), side, size=8, vary=0.12)
    return cv


# The outfit's colours, in order: each colour's seed is its place in the list, plus one.
COLORS = [("jacket", 0xFF5A1F), ("pants", 0xB8622B), ("helmet", 0xF2F2F2), ("boot", 0xCFCFCF), ("left", 0xFFFFFF),
          ("right", 0xFFD400), ("ski", 0xF2D14B), ("pole", 0x999999), ("hat", 0x2F6FD0), ("block", 0xFF5A1F)]


def save(cv, name):
    img = cv.img.resize((cv.w, cv.h), Image.LANCZOS)
    flat = Image.new("RGB", img.size, (0, 0, 0))
    flat.paste(img, mask=img.getchannel("A"))
    flat.save(OUT / name)


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    for i, (name, hexc) in enumerate(COLORS):
        save(painted(hexc, i + 1), f"paint-{name}.png")
    for id_ in ART:
        save(ski(id_), f"ski-{id_}.png")
    print(f"Wrote {OUT}")


if __name__ == "__main__":
    main()
