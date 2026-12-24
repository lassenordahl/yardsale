#!/usr/bin/env python3
"""Paint the menu's trail map (unity/Assets/Ski/Game/Resources/UI/Map) in every palette of MenuTheme.cs.

    tools/dev capture trailmap --size 1170x2532 --output artifacts/runs/map --args="-ski-trees 1 -ski-cam-turn -42 ..."
    tools/assets/trail_map.py artifacts/runs/map

The capture is the real mountain, seen from across the valley: where the light falls, where the rock shows. Everything
else is a painter's: the picture is laid in with thousands of brush strokes that follow the fall of the slope, from wide
to fine, under a brushed sky; then the runs, the lifts, and a little tree for each tree (map.json says where). The
strokes are the same in every palette, only the paint changes. pins.json is where each drop is, for the menu.
"""
import json
import math
import re
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter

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


def main():
    folder = Path(sys.argv[1])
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

    light = shot @ np.array([.3, .59, .11], np.float32)
    cool = shot[..., 2] - shot[..., 0]
    rock = step(.46, .26, light) * ~sky
    snow = np.where(rock > .3, blur(np.where(rock > .3, .62, light), 14), light)
    lit = np.clip(step(.50, .88, snow) - .25 * step(-.12, .10, cool), 0, 1)
    lit = blur(np.where(sky, .6, lit), 3) * .75 + blur(np.where(sky, .6, lit), 16) * .25
    lit = np.clip((lit - .42) * 1.25 + .5, 0, 1)
    depth = np.clip((yy - ridge[None, :]) / (H - ridge[None, :] + 1), 0, 1)

    target = np.where((lit > .5)[..., None, None], mix(P("Shade"), P("Snow"), np.clip(lit * 2 - 1, 0, 1)), mix(P("Deep"), P("Shade"), np.clip(lit * 2, 0, 1)))
    target = mix(target, P("Rock") * .55 + P("Deep") * .45, blur(rock, 2) * (.85 - .45 * depth))
    # The valley falls away into blue shade, where the buttons go.
    target = mix(target, P("Deep") * .7 + P("Shade") * .3, .62 * step(.45, 1, depth))

    # Sky: washes side to side, darker up top, banks of cloud behind the ridge.
    t = np.clip(yy / (H * .40), 0, 1)
    bank = blur(noise(W, H, 150, rng) * .6 + noise(W, H, 60, rng) * .4, 6)
    heaven = mix(P("SkyTop"), P("SkyLow"), step(.30, 1.08, t + .14 * (bank - .5)))
    heaven = mix(heaven, P("Cloud"), .85 * step(.53, .68, bank + .34 * step(.45, .95, t) - .16) * step(.60, .76, t))
    target = np.where(sky[..., None, None], heaven, target)

    canvas = Canvas(target * .97 + .01, rng)
    # Which way the strokes lie: down the fall of the slope, which on this cone fans out from the summit; across, in the sky.
    top = data["pins"]["Summit"]
    sx, sy = top[0] * W, top[1] * H
    soft = blur(light, 10)
    gy, gx = np.gradient(soft)
    for long, wide, count in ((60, 17, 2200), (34, 9, 6500), (20, 5.2, 13000), (12, 3.2, 12000)):
        xs, ys = rng.random(count) * W, rng.random(count) * H
        for x, y in zip(xs, ys):
            i, j = min(H - 1, int(y)), min(W - 1, int(x))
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
                angle = fall + (along - fall) * .7 * strong + rng.normal(0, .12)
                k = 1
            # Every stroke is mixed on the palette: a touch lighter or darker, warmer or cooler than what it covers.
            c = target[i, j] * (1 + rng.normal(0, .028)) + np.array([1, 0, -1], np.float32) * rng.normal(0, .010)
            canvas.stroke(x, y, angle, long * k * rng.uniform(.7, 1.2), wide * rng.uniform(.8, 1.2), c, .92)

    # A cool line of paint under the skyline, and light caught along it.
    for x in range(0, W, 7):
        y = ridge[x]
        if y < H * .6:
            slope = math.atan2(float(ridge[min(W - 1, x + 8)]) - float(ridge[max(0, x - 8)]), 16)
            canvas.stroke(x, y + 3, slope, 13, 3.0, P("Snow"), .85)

    def path(line, colour, wide, every=1, opacity=.95):
        for a, b in zip(line[::every], line[every::every]):
            if a is None or b is None:
                continue
            x0, y0, x1, y1 = a[0] * W, a[1] * H, b[0] * W, b[1] * H
            d = math.hypot(x1 - x0, y1 - y0)
            if .2 < d < 60:
                canvas.stroke((x0 + x1) / 2, (y0 + y1) / 2, math.atan2(y1 - y0, x1 - x0), d * .75 + wide, wide, colour, opacity)

    # Trees first behind, then in front: a shadow, a dark spire of dabs, a lit side. Drawn bigger than life, as maps do.
    trees = sorted(data["trees"], key=lambda q: q[1])
    wood = [tuple(q) for q in trees]
    for x, y, metre, tall, form in trees:  # company for each, so the woods read as woods
        for _ in range(2):
            wood.append((x + rng.normal(0, .013), y + rng.normal(0, .006), metre, tall * rng.uniform(.6, 1), form))
    clear = np.zeros((H, W), bool)
    for run in data["runs"]:
        for q in run:
            if q:
                x, y = int(q[0] * W), int(q[1] * H)
                clear[max(0, y - 11):y + 12, max(0, x - 16):x + 17] = True

    for run in data["runs"]:
        path(run, P("Snow"), 9, 3, .55)

    for x, y, metre, tall, form in sorted(wood, key=lambda q: q[1]):
        px, py = x * W, y * H
        i, j = int(py), int(px)
        if not (0 <= i < H and 0 <= j < W) or sky[i, j] or clear[i, j]:
            continue
        h = min(34, max(10, tall * metre * H * 1.5)) * rng.uniform(.8, 1.15)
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

    # Runs in a confident line of the brush; lifts thin and straight, a tick at each tower.
    for n, run in enumerate(data["runs"]):
        path(run, P(RUN_LOOK.get(n, "Accent")), 2.1, 4, .9)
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
        Image.fromarray((final[:, :, i] * 255).astype(np.uint8), "RGB").save(OUT / f"map-{i}.jpg", quality=88, subsampling=0)
    (OUT / "pins.json").write_text(json.dumps({k: v[:2] for k, v in data["pins"].items()}) + "\n")
    print(f"{len(pal)} maps in {OUT}")


if __name__ == "__main__":
    main()
