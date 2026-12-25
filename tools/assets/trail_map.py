#!/usr/bin/env python3
"""Paint the menu's trail map (unity/Assets/Ski/Game/Resources/UI/Map) in every palette of MenuTheme.cs.

    tools/dev capture trailmap --size 1170x2532 --output artifacts/runs/title \
        --args="-ski-hour 12 -ski-cam-turn 139 -ski-cam-dist 1400 -ski-cam-up 150 -ski-cam-look 215 -ski-cam-wide 1.35"
    tools/assets/trail_map.py artifacts/runs/title title
    tools/dev capture trailmap --size 1170x2532 --output artifacts/runs/map \
        --args="-ski-hour 12 -ski-cam-turn -4 -ski-cam-dist 1150 -ski-cam-up 740 -ski-cam-look 200 -ski-fov 46"
    tools/assets/trail_map.py artifacts/runs/map map

The capture is the real mountain at midday, seen from across the valley, for the title straight up the superpipe, which
runs down the middle under the summit, and for
the trail map from high in front, where every drop shows: every ridge, cliff, hut and lake where it is. This paints that picture: thousands of brush strokes that follow the fall of the slope, wide to
fine, the last of them where the painting is still furthest from the mountain, under a brushed sky; then the runs at
their real width, the lakes, the lifts, and a little tree for each tree (map.json says where). The strokes are the same
in every palette, only the paint changes. The title's mountain is
lit from the left, from its own shape (relief.bin), and its summit is re-made as a rocky peak (CREST, RIBS): the game's own
ends in a smooth spike. pins.json is where each drop is, for the menu.
"""
import json
import math
import re
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "unity/Assets/Ski/Game/Resources/UI/Map"
W, H = 900, 1948
RUN_LOOK = {0: "Primary", 1: "Primary"}  # the race pistes; the rest are the accent's


def palettes():
    text = (ROOT / "unity/Assets/Ski/Sim/Play/MenuTheme.cs").read_text()
    for row in re.findall(r"new\(\) \{ Name = .*", text):
        yield {k: np.array([v >> 16, v >> 8 & 255, v & 255], np.float32) / 255 for k, v in ((k, int(v, 16)) for k, v in re.findall(r"(\w+) = 0x(\w{6})", row))}


def noise(w, h, cell, rng):
    small = rng.random((h // cell + 3, w // cell + 3)).astype(np.float32)
    return np.asarray(Image.fromarray(small, "F").resize((w, h), Image.BICUBIC), np.float32)


def blur(a, r):
    lo, hi = float(a.min()), float(a.max()) + 1e-6
    img = Image.fromarray(((a - lo) / (hi - lo) * 65535).astype(np.uint16).astype(np.int32), "I").convert("F")
    return np.asarray(img.resize((max(2, int(a.shape[1] / r)), max(2, int(a.shape[0] / r))), Image.BOX).resize((a.shape[1], a.shape[0]), Image.BICUBIC), np.float32) / 65535 * (hi - lo) + lo


def step(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


# The summit as it is painted. The mountain's own ends in a smooth spike some 27 m high; a trail map's painter would give it
# the top it ought to have. Ridge lines, in metres across the picture, toward the eye, and down from the summit.
CREST = [(-128, -8, -112), (-92, -4, -78), (-66, 2, -57), (-52, 0, -41), (-41, -2, -37), (-31, 2, -40), (-19, 0, -23), (-9, 1, -9), (-3, 0, -1), (3, 0, 0), (9, -1, -8),
         (17, 1, -21), (23, 0, -25), (30, 0, -20), (37, 1, -27), (47, 0, -44), (62, -3, -50), (78, -2, -66), (104, -6, -88), (132, -8, -116)]
RIBS = [CREST, [(1, 0, 0), (-5, 14, -17), (-3, 30, -34), (-12, 52, -56), (-9, 82, -84), (-16, 120, -120)],
        [(30, 0, -20), (35, 16, -36), (33, 34, -52), (44, 60, -75), (47, 100, -108)],
        [(-41, -2, -37), (-46, 18, -52), (-43, 38, -67), (-56, 66, -90), (-60, 110, -124)],
        [(62, -3, -50), (72, 22, -70), (78, 56, -98), (90, 100, -130)], [(12, -1, -12), (15, 18, -34), (13, 36, -53), (17, 60, -74)]]


def rough(x, y, cell, rng):
    """Smooth noise over metres, -1 to 1."""
    n = 64
    grid = rng.random((n, n)) * 2 - 1
    u, v = (x / cell) % n, (y / cell) % n
    i, j = np.floor(u).astype(int), np.floor(v).astype(int)
    fu, fv = u - i, v - j
    fu, fv = fu * fu * (3 - 2 * fu), fv * fv * (3 - 2 * fv)
    g = lambda a, b: grid[(j + b) % n, (i + a) % n]
    return (g(0, 0) * (1 - fu) + g(1, 0) * fu) * (1 - fv) + (g(0, 1) * (1 - fu) + g(1, 1) * fu) * fv


def crown(grid, right, toward):
    """The summit grid with its top re-made: each rib a sharp edge between two faces, broken up as rock breaks."""
    rng = np.random.default_rng(6)
    top = grid.reshape(-1, 3)[np.argmax(grid[..., 1])]
    off = grid - top
    a, b, old = off @ right, off @ toward, off[..., 1]
    away = np.hypot(a, b)
    a2, b2 = a + 3.5 * rough(a, b, 17, rng) + 1.5 * rough(a, b, 6, rng), b + 3.5 * rough(a, b, 15, rng)
    high = np.full(old.shape, -1e9)
    for rib in RIBS:
        for (a0, b0, y0), (a1, b1, y1) in zip(rib, rib[1:]):
            da, db = a1 - a0, b1 - b0
            t = np.clip(((a2 - a0) * da + (b2 - b0) * db) / (da * da + db * db), 0, 1)
            d = np.hypot(a2 - a0 - da * t, b2 - b0 - db * t)
            high = np.maximum(high, y0 + (y1 - y0) * t - d * 1.25 - .012 * d * d)
    # The mountain under it, its spike taken off.
    under = np.minimum(old, -30 - .62 * away)
    jag = 2.6 * (1 - 2 * np.abs(rough(a, b, 11, rng))) + 1.2 * (1 - 2 * np.abs(rough(a, b, 4.5, rng)))
    made = np.maximum(high + jag, under)
    keep = step(85, 128, away)
    new = grid.copy()
    new[..., 1] = top[1] + made * (1 - keep) + np.maximum(old, made * (1 - keep) + old * keep) * keep
    return new, step(1.0, 4.0, np.abs(new[..., 1] - grid[..., 1])), rough(a, b, 13, rng) * .6 + rough(a, b, 5, rng) * .4


class Shape:
    """The mountain as the eye sees it (relief.bin), its summit re-made: for each pixel how squarely it faces a light on
    the picture's left, whether it is the new summit's, how much of that is bare rock; and where the old summit's things go."""

    def __init__(self, folder, lens):
        raw, at, grids = (folder / "relief.bin").read_bytes(), 0, []
        while at < len(raw):
            n = int(np.frombuffer(raw, np.int32, 1, at)[0])
            grids.append(np.frombuffer(raw, np.float32, n * n * 3, at + 4).reshape(n, n, 3).astype(np.float64))
            at += 4 + n * n * 12
        lens = np.array(lens).reshape(4, 4)
        right = lens[0, :3] / np.linalg.norm(lens[0, :3])
        toward = -lens[3, :3] * (1, 0, 1)
        toward /= np.linalg.norm(toward)
        light = -right * .78 + toward * .28 + np.array([0, .56, 0])
        light /= np.linalg.norm(light)

        def see(g):
            q = g @ lens[:, :3].T + lens[:, 3]
            return (q[..., 0] / q[..., 3] * .5 + .5) * W, (.5 - q[..., 1] / q[..., 3] * .5) * H, q[..., 3]

        whole, fine = grids
        made, new, veins = crown(fine, right, toward)
        self.old, self.new = see(fine), see(made)
        # What stood on the old summit goes with the lie of the new one, not with every tooth of it.
        self.shift = [blur((n - o).astype(np.float32), 26) for n, o in zip(self.new[:2], self.old[:2])]
        half = np.abs(fine[..., 0]).max() - 1
        cells = []
        for g, extra in ((whole, None), (made, (new, veins))):
            x, y, far = see(g)
            across, down = np.gradient(g, axis=1), np.gradient(g, axis=0)
            up = np.cross(across, down)
            up /= np.linalg.norm(up, axis=-1, keepdims=True) + 1e-9
            up *= np.where(up[..., 1:2] < 0, -1, 1)
            ok = np.isfinite(x[:-1, :-1] + x[1:, 1:] + x[1:, :-1] + x[:-1, 1:]) & (far[:-1, :-1] > 120)
            if extra is None:
                ok &= ~((np.abs(g[:-1, :-1, 0]) < half) & (np.abs(g[:-1, :-1, 2]) < half))
            j, i = np.nonzero(ok)
            ring = np.stack([np.stack([v[j + b, i + a] for b, a in ((0, 0), (0, 1), (1, 1), (1, 0))], 1) for v in (x, y)], -1)
            steep = up[..., 1]
            rock = np.zeros_like(steep) if extra is None else step(.60, .47, steep + .15 * extra[1]) * extra[0]
            cells.append((ring, far[j, i], (up @ light)[j, i], np.zeros(len(j)) if extra is None else extra[0][j, i], rock[j, i]))
        ring, far, face, new, rock = (np.concatenate([c[k] for c in cells]) for k in range(5))
        img = Image.new("I", (W, H), 0)
        draw = ImageDraw.Draw(img)
        inside = (ring[..., 0].max(1) > 0) & (ring[..., 0].min(1) < W) & (ring[..., 1].min(1) < H)
        for k in np.argsort(-far):
            if inside[k]:
                draw.polygon(ring[k].ravel().tolist(), fill=int(k) + 1)
        index = np.asarray(img)
        self.land = index > 0
        self.face, self.top, self.rock = (np.where(self.land, v[index - 1], 0).astype(np.float32) for v in (face, new, rock))

    def shifted(self, q):
        """How far a place on the old summit has gone, in pixels; none if it is not on it to be seen."""
        x, y, far = self.old
        d = np.hypot(x - q[0] * W, y - q[1] * H) + (far - far.min()) * .004
        k = np.unravel_index(np.argmin(d), d.shape)
        return None if math.hypot(x[k] - q[0] * W, y[k] - q[1] * H) > 9 else (self.shift[0][k], self.shift[1][k])

    @staticmethod
    def by(q, d):
        """x and y moved by d; and in a run's points (x, y, metre, and its two edges) the edges with them."""
        dx, dy = d[0] / W, d[1] / H
        edges = [v + (dx if n % 2 == 0 else dy) for n, v in enumerate(q[3:])] if len(q) == 7 else q[3:]
        return [q[0] + dx, q[1] + dy, *q[2:3], *edges]

    def move(self, q):
        return q if q is None else self.by(q, self.shifted(q) or (0, 0))

    def move_line(self, line):
        """A run or a lift, all of a piece: no point of it leaps where the ridge hid the ground under it."""
        there = [n for n, q in enumerate(line) if q]
        if len(there) < 2:
            return line
        found = [(n, d) for n, d in ((n, self.shifted(line[n])) for n in there) if d]
        if not found:
            return line
        at = np.arange(len(line))
        wide = max(3, len(line) // 6 | 1)
        out = []
        for axis in (0, 1):
            v = np.pad(np.interp(at, [n for n, _ in found], [d[axis] for _, d in found]), wide, "edge")
            v = np.array([np.median(v[k - wide // 2:k + wide // 2 + 1]) for k in range(wide, len(v) - wide)])
            v = np.convolve(np.pad(v, wide // 2, "edge"), np.ones(wide) / wide, "valid")
            out.append(v)
        return [q and self.by(q, (out[0][n], out[1][n])) for n, q in enumerate(line)]


class Canvas:
    """One picture per palette, painted together: colour is (palettes, 3)."""

    def __init__(self, base, rng):
        self.c, self.rng = base, rng  # h, w, palettes, 3
        self.brushes = [self.brush(rng) for _ in range(12)]

    @staticmethod
    def brush(rng, n=48):
        y, x = np.mgrid[-1:1:n * 1j, -1:1:n * 2j]
        hair = np.interp(np.arange(n), np.arange(0, n + 3, 3), rng.random(n // 3 + 1))[:, None]
        end = .80 + .20 * hair - .12 * y * y
        cover = step(1, .80, np.abs(y)) * step(end, end - .10, x) * step(-1.0, -.90, x - .05 * hair) * (1 - .45 * (hair > .72) * step(.1, .8, x))
        ridge = (hair - .5) * .10 + .05 * step(.5, .9, -y) - .05 * step(.5, .9, y)
        return cover.astype(np.float32), ridge.astype(np.float32)

    def stroke(self, x, y, angle, long, wide, colour, opacity=1.0):
        r = int(math.hypot(long, wide)) + 2
        x0, x1, y0, y1 = max(0, int(x) - r), min(W, int(x) + r), max(0, int(y) - r), min(H, int(y) + r)
        if x1 - x0 < 1 or y1 - y0 < 1:
            return
        cover, ridge = self.brushes[self.rng.integers(len(self.brushes))]
        n, m = cover.shape
        py, px = np.mgrid[y0:y1, x0:x1].astype(np.float32)
        px, py = px - x, py - y
        c, s = math.cos(angle), math.sin(angle)
        u, v = (px * c + py * s) / long, (-px * s + py * c) / wide
        keep = (np.abs(u) < 1) & (np.abs(v) < 1)
        iu, iv = ((u + 1) / 2 * (m - 1)).astype(np.int32), ((v + 1) / 2 * (n - 1)).astype(np.int32)
        iu, iv = np.clip(iu, 0, m - 1), np.clip(iv, 0, n - 1)
        a = (cover[iv, iu] * keep * opacity)[..., None, None]
        self.c[y0:y1, x0:x1] = self.c[y0:y1, x0:x1] * (1 - a) + (colour * (1 + ridge[iv, iu][..., None, None])) * a


def groomed_or_built(data):
    """Where the picture is dark or warm for what is built there: runs and the superpipe's arch are not rock."""
    img = Image.new("L", (W, H))
    draw = ImageDraw.Draw(img)
    for run in data["runs"]:
        for a, b in zip(run, run[1:]):
            if a and b and len(a) > 6 and len(b) > 6:
                draw.polygon([(q[k] * W, q[k + 1] * H) for q, k in ((a, 3), (a, 5), (b, 5), (b, 3))], fill=255)
    if data["pipe"]:
        lips = [q for lip in data["pipe"] for q in lip if q]
        if lips:
            xs, ys = [q[0] * W for q in lips], [q[1] * H for q in lips]
            draw.rectangle((min(xs) - 14, min(ys) - 26, max(xs) + 14, max(ys) + 4), fill=255)
    for x, y, metre in data.get("huts", []):
        r = max(3, 6 * metre * H)
        draw.ellipse((x * W - r, y * H - r, x * W + r, y * H + r), fill=255)
    return np.asarray(img) > 0


def main():
    folder, view = Path(sys.argv[1]), sys.argv[2]
    data = json.loads((folder / "map.json").read_text())
    shot = np.asarray(Image.open(next(folder.glob("*trailmap*.png"))).convert("RGB").resize((W, H), Image.LANCZOS), np.float32) / 255
    rng = np.random.default_rng(178)
    pal = list(palettes())
    P = lambda k: np.stack([p[k] for p in pal])  # palettes, 3
    mix = lambda a, b, t: a + (b - a) * np.asarray(t, np.float32)[..., None, None]

    # The sky is the shot's flat backdrop, from the top down to the ridge.
    flat = np.abs(shot - shot[4, 4]).max(-1) < .02
    ridge = np.array([np.argmin(flat[:, x]) if not flat[:, x].all() else H for x in range(W)])
    ridge = np.minimum(ridge, int(H * .62))
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    sky = yy < ridge[None, :]

    # Nothing hangs in the sky: what has no mountain close under it is round the back.
    def grounded(q):
        if q is None:
            return None
        i, j = int(q[1] * H) + 16, int(q[0] * W)
        return None if 0 <= i < H and 0 <= j < W and sky[i, j] else q
    for kind in ("runs", "lifts", "lakes"):
        data[kind] = [[grounded(q) for q in line] for line in data[kind]]
    data["pins"] = {k: q for k, q in data["pins"].items() if grounded(q)}

    light = shot @ np.array([.3, .59, .11], np.float32)
    warm = shot[..., 0] - shot[..., 2]
    title = view == "title"
    if title:
        shape = Shape(folder, data["lens"])
        # The new summit against the sky, and no trace of the old.
        about = np.zeros(W, bool)
        about[np.nonzero(shape.top.max(0) > .2)[0]] = True
        sky = np.where(about[None, :], ~shape.land, sky)
        ridge = np.where(about, np.argmax(~sky, 0), ridge)
        data["pins"]["Summit"] = shape.move(data["pins"]["Summit"])
        data["trees"] = [shape.move(q) for q in data["trees"]]
        for kind in ("lifts", "runs"):
            data[kind] = [shape.move_line(line) for line in data[kind]]
        light = np.where(shape.top > .02, .95, light)
        warm = np.where(shape.top > .02, .06, warm)
    # Rock (and every built thing) is what is neither the snow's cream nor its blue shade: warm, or dark.
    rock = np.clip(step(.15, .24, warm) + step(.50, .40, light) + step(.035, .08, warm) * step(.91, .82, light), 0, 1) * ~sky
    rock = blur(rock, 1.5)
    snow = np.where(rock > .3, blur(np.where(rock > .3, .82, light), 14), light)
    lit = np.clip((np.where(sky, .8, snow) - .46) / (.985 - .46), 0, 1)
    lit = np.clip(lit + .55 * (lit - blur(lit, 26)), 0, 1)  # the form a little stronger than the light makes it
    if title:
        # Lit from the left: a face in the sun, a face in blue shade, and every rib between them.
        face = blur(shape.face, 1.6)
        form = step(.12, .74, face + .9 * (face - blur(face, 40)))
        lit = np.clip(lit * (.16 + .84 * form), 0, 1)
    depth = np.clip((yy - ridge[None, :]) / (H - ridge[None, :] + 1), 0, 1)

    if title:
        dark = P("Deep") * .62 + P("SkyTop") * .22
    else:
        dark = P("Deep")
    target = np.where((lit > .5)[..., None, None], mix(P("Shade"), P("Snow"), np.clip(lit * 2 - 1, 0, 1)), mix(dark, P("Shade"), np.clip(lit * 2, 0, 1)))
    # The rock as it is, leaning to the palette's; a little deeper, as paint goes.
    stone = np.clip((shot[:, :, None, :] - .5) * 1.12 + .44, 0, 1) * .72 + P("Rock") * .28
    target = mix(target, stone, rock)
    if title:
        # The summit's own rock: its colour from the palette, light and dark from the form, veined down its faces.
        vein = .82 + .36 * noise(W, H, 5, rng)
        bare = (P("Rock") * .74 + P("Deep") * .22) * (.42 + .86 * form)[..., None, None] * vein[..., None, None] + P("Deep") * .10 * (1 - form)[..., None, None]
        # The crags all the way down are the same rock, bolder than they are, as the summit's is; snow lies along their tops.
        crag = np.clip(1.5 * blur(np.where(groomed_or_built(data), 0, rock), 1.6), 0, 1)
        target = mix(target, P("Snow"), .8 * np.clip(np.roll(crag, -5, 0) - crag, 0, 1) * ~sky)
        target = mix(target, np.clip(bare, 0, 1), np.maximum(blur(shape.rock, 1.3), crag) * ~sky)
    # The valley falls away into blue shade, where the buttons go.
    target = mix(target, P("Deep") * .6 + P("Shade") * .4, .55 * step(.62, 1, depth))

    def polygon(ring, grow=1.0):
        pts = [(q[0] * W, q[1] * H) for q in ring if q]
        if len(pts) < 5:
            return None
        cx, cy = np.mean(pts, 0)
        img = Image.new("L", (W, H))
        ImageDraw.Draw(img).polygon([(cx + (x - cx) * grow, cy + (y - cy) * grow) for x, y in pts], fill=255)
        return np.asarray(img, np.float32) / 255

    # The groomed runs, as wide as they are: smooth, pale, combed down their length (the comb goes on in strokes below).
    groomed = np.zeros((H, W), np.float32)
    for run in data["runs"]:
        img = Image.new("L", (W, H))
        draw = ImageDraw.Draw(img)
        for a, b in zip(run, run[1:]):
            if a and b and len(a) > 6 and len(b) > 6:
                draw.polygon([(q[k] * W, q[k + 1] * H) for q, k in ((a, 3), (a, 5), (b, 5), (b, 3))], fill=255)
        groomed = np.maximum(groomed, blur(np.asarray(img, np.float32) / 255, 1.5))
    target = mix(target, P("Snow") * .80 + P("Shade") * .20, groomed * .8 * (1 - rock))
    lakes = [m for m in (polygon(ring) for ring in data["lakes"]) if m is not None]
    water = P("Accent") * .55 + P("Deep") * .15
    still = np.zeros((H, W), bool)
    for m in lakes:
        target = mix(target, water, blur(m, 1.2))
        still |= blur(m, 5) > .04

    # Sky: washes side to side, darker up top, banks of cloud behind the ridge.
    t = np.clip(yy / (H * .40), 0, 1)
    bank = blur(noise(W, H, 150, rng) * .6 + noise(W, H, 60, rng) * .4, 6)
    heaven = mix(P("SkyTop"), P("SkyLow"), step(.30, 1.08, t + .14 * (bank - .5)))
    heaven = mix(heaven, P("Cloud"), .85 * step(.53, .68, bank + .34 * step(.45, .95, t) - .16) * step(.60, .76, t))
    if title:
        # A deep sky for the lit side to stand against; it pales, with what cloud there is, behind the side in shade.
        side = step(.42, .95, xx / W)
        near = step(.42, 1.0, yy / np.maximum(1, ridge[None, :]))
        heaven = mix(P("SkyTop") * .72, P("SkyTop") * .8 + P("SkyLow") * .2, near)
        heaven = mix(heaven, P("SkyLow"), .62 * near * side)
        heaven = mix(heaven, P("Cloud"), .85 * step(.44, .60, bank + .10 * near) * step(.30, .75, xx / W) * step(.55, 1.0, near))
        heaven = heaven * (1 + .10 * (bank - .5))[..., None, None]
    target = np.where(sky[..., None, None], heaven, target)

    canvas = Canvas(target * .97 + .01, rng)
    # Which way the strokes lie: down the fall of the slope, which on this cone fans out from the summit; across, in the sky.
    top = data["pins"]["Summit"]
    sx, sy = top[0] * W, top[1] * H
    soft = blur(lit * .45, 8) if title else blur(light, 10)
    gy, gx = np.gradient(soft)
    # Wide to fine; the finest go where the picture is still furthest from the mountain (its cliffs, huts and gullies).
    for long, wide, count in ((60, 17, 2200), (34, 9, 6500), (19, 4.6, 14000), (11, 2.6, 26000), (6, 1.6, 34000)):
        xs, ys = rng.random(count) * W, rng.random(count) * H
        if wide < 4:
            off = np.abs(canvas.c - target).mean((-1, -2)) * ~sky + 1e-9
            pick = rng.choice(W * H, count, p=(off / off.sum()).ravel())
            xs, ys = pick % W + rng.random(count), pick // W + rng.random(count)
        edge = blur(sky.astype(np.float32), max(3, wide * 1.3)) if title and wide > 3 else None
        for x, y in zip(xs, ys):
            i, j = min(H - 1, int(y)), min(W - 1, int(x))
            if edge is not None and .03 < edge[i, j] < .97:
                continue  # the skyline is drawn with the small brushes, or it is lost
            if sky[i, j]:
                if wide < 5:
                    continue
                angle = rng.normal(-.10, .16)
                k = 1.5
            else:
                fall = math.atan2(y - sy + 150, (x - sx) * .9)
                along = math.atan2(gx[i, j], -gy[i, j])  # along the edge of light and shade
                along += math.pi * round((fall - along) / math.pi)
                strong = min(1, math.hypot(gx[i, j], gy[i, j]) * 90)
                angle = fall + (along - fall) * (.7 if wide > 4 else .95) * strong + rng.normal(0, .12)
                if title and still[i, j]:
                    if wide > 5:
                        continue
                    angle = rng.normal(0, .06)  # water lies flat
                k = 1
            # Every stroke is mixed on the palette: a touch lighter or darker, warmer or cooler than what it covers.
            c = target[i, j] * (1 + rng.normal(0, .028 if wide > 2 else .015)) + np.array([1, 0, -1], np.float32) * rng.normal(0, .010)
            canvas.stroke(x, y, angle, long * k * rng.uniform(.7, 1.2), wide * rng.uniform(.8, 1.2), c, .92)

    # A cool line of paint under the skyline, and light caught along it.
    for x in range(0, W, 7):
        y = ridge[x]
        if y < H * .6:
            slope = math.atan2(float(ridge[min(W - 1, x + 8)]) - float(ridge[max(0, x - 8)]), 16)
            if title:  # only where the snow on the ridge is in the sun: a bright line round the whole of it is a cut-out
                j = min(H - 1, int(y) + 6)
                if lit[j, x] > .55 and shape.rock[j, x] < .3:
                    canvas.stroke(x, y + 2, slope, 9, 1.8, P("Snow"), .7)
            else:
                canvas.stroke(x, y + 3, slope, 13, 3.0, P("Snow"), .85)

    def path(line, colour, wide, every=1, opacity=.95):
        for a, b in zip(line[::every], line[every::every]):
            if a is None or b is None:
                continue
            x0, y0, x1, y1 = a[0] * W, a[1] * H, b[0] * W, b[1] * H
            d = math.hypot(x1 - x0, y1 - y0)
            if .2 < d < 60:
                canvas.stroke((x0 + x1) / 2, (y0 + y1) / 2, math.atan2(y1 - y0, x1 - x0), d * .75 + wide, wide, colour, opacity)

    # The comb of the snowcats, and the shaded edge of each run on the side away from the light.
    for run in data["runs"]:
        whole = [q for q in run if q and len(q) > 6]
        for a, b in zip(whole[::3], whole[3::3]):
            dx, dy = (b[0] - a[0]) * W, (b[1] - a[1]) * H
            if not .5 < math.hypot(dx, dy) < 60:
                continue
            for t in np.linspace(.08, .92, max(2, int(abs(a[5] - a[3]) * W / 3.2))):
                x, y = (a[3] + (a[5] - a[3]) * t) * W + dx / 2, (a[4] + (a[6] - a[4]) * t) * H + dy / 2
                canvas.stroke(x, y, math.atan2(dy, dx), math.hypot(dx, dy) * .62, .7, P("Shade") * .75 + P("Deep") * .25, .5)
    # Lakes: a light along the near shore, a dark one at the far.
    for m in lakes:
        ys, xs = np.nonzero(m > .5)
        for _ in range(int(len(xs) / 22)):
            k = rng.integers(len(xs))
            near = (ys[k] - ys.min()) / max(1, np.ptp(ys))
            canvas.stroke(xs[k], ys[k], rng.normal(0, .06), rng.uniform(3, 8), 1.0, water * (.72 + .5 * near) + .05 * near, .7)
    # The superpipe: down its length in strokes, one wall in the light, one in shade, its floor between; then its lips.
    left, right = data["pipe"] if data["pipe"] else ([], [])
    for (a, b), (c, d) in zip(zip(left, left[1:]), zip(right, right[1:])):
        if not (a and b and c and d):
            continue
        for t in np.linspace(0, 1, 12):
            x, y = (a[0] + (c[0] - a[0]) * t) * W, (a[1] + (c[1] - a[1]) * t) * H
            dx, dy = (b[0] - a[0]) * W, (b[1] - a[1]) * H
            tone = P("Deep") * .7 + P("Shade") * .3 if t < .3 else P("Shade") if t < .45 else P("Snow") * .75 + P("Shade") * .25 if t < .7 else P("Snow")
            if data["pins"]["Pipe"] and a[1] > c[1]:  # the wall nearer the eye is seen from behind: its light side is the far one
                tone = P("Snow") if t < .3 else P("Snow") * .75 + P("Shade") * .25 if t < .55 else P("Shade") if t < .7 else P("Deep") * .7 + P("Shade") * .3
            canvas.stroke(x + dx / 2, y + dy / 2, math.atan2(dy, dx) + rng.normal(0, .03), math.hypot(dx, dy) * .8, 1.7, tone * rng.uniform(.97, 1.03), .85)
    for lip in (left, right):
        path(lip, P("Accent"), 1.5, 1, .95)

    # A tree for each tree: a shadow, a dark spire of dabs, a lit side. Drawn half as big again as life, as maps do.
    wood = [tuple(q) for q in data["trees"]]
    clear = groomed > .4

    for x, y, metre, tall, form in sorted(wood, key=lambda q: q[1]):
        px, py = x * W, y * H
        i, j = int(py), int(px)
        if not (0 <= i < H and 0 <= j < W) or sky[i, j] or clear[i, j]:
            continue
        if title and shape.top[i, j] > .3 and (shape.rock[i, j] > .15 or y < data["pins"]["Summit"][1] + .055):
            continue  # no wood on the cliffs, nor so high
        h = min(34, max(7, tall * metre * H * 1.6)) * rng.uniform(.85, 1.15)
        larch = form == 4
        dark = P("Fir") if not larch else P("Rock") * .6 + P("Accent") * .4
        lit_side = P("FirLit")
        canvas.stroke(px + h * .28, py + h * .05, .25, h * .34, h * .08, P("Deep"), .5)
        for k in range(5):
            u = k / 4
            wide = h * (.05 + .17 * u)
            canvas.stroke(px + rng.normal(0, .4), py - h * (.90 - .84 * u), rng.normal(0, .12), wide, h * .115, dark * rng.uniform(.88, 1.1), .95)
            if k:
                canvas.stroke(px - wide * .42, py - h * (.93 - .84 * u), rng.normal(-.2, .1), wide * .45, h * .055, lit_side * rng.uniform(.92, 1.1), .9)
        if rng.random() < .6:
            canvas.stroke(px - h * .05, py - h * .72, -.5, h * .07, h * .045, P("Snow"), .85)

    # Huts, half as big again as life: a red wall in the light, a dark one, and the snow on the roof.
    for x, y, metre in sorted(data.get("huts", []), key=lambda q: q[1]):
        px, py, h = x * W, y * H, min(13, max(4.5, 8 * metre * H * 1.6))
        if not (0 <= px < W and 0 <= py < H) or sky[int(py), int(px)]:
            continue
        canvas.stroke(px + h * .35, py + h * .12, .1, h * .8, h * .16, P("Deep"), .6)
        canvas.stroke(px, py - h * .18, 0, h * .55, h * .30, P("LogoArt") * .85, 1)
        canvas.stroke(px + h * .30, py - h * .18, 0, h * .24, h * .30, P("LogoArt") * .5, 1)
        canvas.stroke(px - h * .20, py - h * .55, -.42, h * .52, h * .15, P("Snow"), 1)
        canvas.stroke(px + h * .28, py - h * .53, .5, h * .46, h * .14, P("Shade"), 1)

    # Runs in a confident line of the brush; lifts thin and straight, a tick at each tower.
    for n, run in enumerate(data["runs"]):
        path(run, P(RUN_LOOK.get(n, "Accent")), 1.7, 4, .9)
    for lift in data["lifts"]:
        path(lift, P("Ink"), 1.3, 1, .95)
        for q in lift:
            if q:
                canvas.stroke(q[0] * W, q[1] * H, 0, 4.5, 1.6, P("Ink"), .95)

    # The tooth of the paper.
    grain = (noise(W, H, 2, rng) - .5) * .035 + (noise(W, H, 5, rng) - .5) * .02
    final = np.clip(canvas.c + grain[..., None, None], 0, 1)
    OUT.mkdir(parents=True, exist_ok=True)
    for i in range(len(pal)):
        Image.fromarray((final[:, :, i] * 255).astype(np.uint8), "RGB").save(OUT / f"{view}-{i}.jpg", quality=88, subsampling=0)
    if view == "map":  # what is lower lies under the list of trails: it is in the list only
        (OUT / "pins.json").write_text(json.dumps({k: v[:2] for k, v in data["pins"].items() if v[1] < .7}) + "\n")
    print(f"{len(pal)} maps in {OUT}")


if __name__ == "__main__":
    main()
