#!/usr/bin/env python3
"""Render the mountain from the engine-free C# Winter as a hillshade map, in seconds and with no Editor.

Compiles unity/Assets/Ski/Sim with Unity's bundled .NET runtime and Roslyn, samples
Winter.LayersAt on a grid, and shades it with numpy/PIL: snow white, thin snow and rock grey, lit from the north-west.
--compare REV adds the same map from another git revision and a difference panel.
"""
import argparse
from datetime import datetime, timezone
import importlib.util
import json
from pathlib import Path
import struct
import subprocess
import tempfile

import numpy as np
from PIL import Image, ImageDraw

import evidence

ROOT = Path(__file__).resolve().parents[1]
SIM = "unity/Assets/Ski/Sim"
COVER = .08  # core.mjs coverScale

spec = importlib.util.spec_from_file_location("fast_tests", ROOT / "tools/fast-tests.py")
fast_tests = importlib.util.module_from_spec(spec)
spec.loader.exec_module(fast_tests)


def parser():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--seed", type=float, default=178)
    p.add_argument("--span", type=float, default=92, help="Map width in mountain units (the core is about 60)")
    p.add_argument("--size", type=int, default=768, help="Samples (and pixels) per side")
    p.add_argument("--centre", type=float, nargs=2, default=(0, 0), metavar=("X", "Z"))
    p.add_argument("--compare", metavar="REVISION", help="Add the same map from another git revision")
    p.add_argument("--core", action="store_true", help="Write the core grid of the game's land (range.bin) and stop")
    p.add_argument("--output", type=Path, help="Output directory (default: artifacts/runs/Ski-relief/<stamp>)")
    return p


def sources(revision, folder):
    files = []
    tracked = subprocess.run(["git", "ls-files", SIM] if not revision else ["git", "ls-tree", "-r", "--name-only", revision, SIM],
                             cwd=ROOT, check=True, capture_output=True, text=True).stdout.split()
    if not revision:
        tracked += subprocess.run(["git", "ls-files", "--others", "--exclude-standard", SIM], cwd=ROOT, check=True,
                                  capture_output=True, text=True).stdout.split()
    for path in sorted(set(tracked)):
        relative = path[len(SIM) + 1:]
        if not path.endswith(".cs"):
            continue
        if revision:
            target = folder / relative
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(subprocess.run(["git", "show", f"{revision}:{path}"], cwd=ROOT, check=True, capture_output=True).stdout)
            files.append(target)
        else:
            files.append(ROOT / path)
    return files


def compiled(revision, work):
    dotnet, csc, framework = fast_tests.runtime()
    folder = work / (revision or "working-tree").replace("/", "-")
    folder.mkdir()
    files = sources(revision, folder)
    exe = folder / "relief.dll"
    references = [f"-reference:{dll}" for dll in sorted(framework.glob("*.dll")) if fast_tests.managed(dll)]
    (folder / "relief.runtimeconfig.json").write_text(
        '{"runtimeOptions":{"tfm":"net%s","framework":{"name":"Microsoft.NETCore.App","version":"%s"}}}'
        % (".".join(framework.name.split(".")[:2]), framework.name))
    rsp = folder / "csc.rsp"
    rsp.write_text("".join(f'"{a}"\n' for a in ["-nologo", "-optimize+", "-langversion:9", "-nostdlib", "-noconfig",
                                                  "-nowarn:CS0162,CS0168,CS0219,CS0414,CS0649", *references, f"-out:{exe}",
                                                  str(ROOT / "tools/world-relief/Relief.cs"), *map(str, files)]))
    result = subprocess.run([str(dotnet), str(csc), f"@{rsp}"], capture_output=True, text=True)
    if result.returncode:
        raise SystemExit(result.stdout + result.stderr)
    return dotnet, exe, folder


def core(seed):
    """Write the core's grid on the game's land into StreamingAssets (range.bin), after any change to the land."""
    data = ROOT / "unity/Assets/StreamingAssets/ski"
    with tempfile.TemporaryDirectory() as work:
        dotnet, exe, _ = compiled(None, Path(work))
        subprocess.run([str(dotnet), str(exe), "core", str(data / "winter.bin"), str(data / "range.bin"), str(seed)], check=True, timeout=900)
    print(f"Wrote {data / 'range.bin'}")
    return 0


def sample(args, revision, work):
    dotnet, exe, folder = compiled(revision, work)
    half = args.span / 2
    out = folder / "relief.bin"
    subprocess.run([str(dotnet), str(exe), str(out), str(args.seed), str(args.centre[0] - half), str(args.centre[1] - half),
                    str(args.span), str(args.size)], check=True, timeout=900)
    raw = out.read_bytes()
    n, = struct.unpack("<i", raw[:4])
    x0, z0, step = struct.unpack("<ddd", raw[4:28])
    values = np.frombuffer(raw[28:], dtype="<f4").astype(float)
    return values[:n * n].reshape(n, n), values[n * n:].reshape(n, n), step


def shade(h, depth, step):
    # Rows are z, which runs south (three.js +z is toward the default camera); north is up on the map.
    gz, gx = np.gradient(h, step)
    normal = np.stack([-gx, np.ones_like(h), -gz], -1)
    normal /= np.linalg.norm(normal, axis=-1, keepdims=True)
    light = np.array([-.5, .75, -.45]); light /= np.linalg.norm(light)
    lit = .35 + .75 * np.clip(normal @ light, 0, 1)
    cover = np.clip(depth / COVER, 0, 1)
    snow = np.array([.95, .97, 1.0]); rock = np.array([.45, .44, .47])
    t = np.clip((cover - .35) / .3, 0, 1)[..., None]
    colour = (rock * (1 - t) + snow * t) * lit[..., None]
    return Image.fromarray((np.clip(colour, 0, 1) * 255).astype("uint8"))


def difference(a, b):
    d = a - b
    scale = max(1e-9, np.abs(d).max())
    rgb = np.ones(d.shape + (3,))
    rgb[..., 0] -= np.clip(-d / scale, 0, 1); rgb[..., 1] -= np.abs(d) / scale; rgb[..., 2] -= np.clip(d / scale, 0, 1)
    return Image.fromarray((rgb * 255).astype("uint8")), float(np.abs(d).max())


def main(argv=None):
    args = parser().parse_args(argv)
    if args.core:
        return core(args.seed)
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ")
    output = (args.output or evidence.run_dir("Ski-relief", f"{stamp}-seed{args.seed:g}")).resolve()
    output.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as work:
        h, depth, step = sample(args, None, Path(work))
        panels = [("now", shade(h, depth, step))]
        summary = {"seed": args.seed, "span": args.span, "size": args.size, "height": [float(h.min()), float(h.max())],
                   "snowCover": float((depth / COVER >= .5).mean())}
        if args.compare:
            hb, db, _ = sample(args, args.compare, Path(work))
            panels.insert(0, (args.compare, shade(hb, db, step)))
            image, worst = difference(h, hb)
            panels.append(("difference", image))
            summary["compare"] = {"revision": args.compare, "worstHeight": worst}
    width = sum(p.width for _, p in panels)
    sheet = Image.new("RGB", (width, panels[0][1].height + 24), "white")
    draw = ImageDraw.Draw(sheet)
    x = 0
    for label, panel in panels:
        sheet.paste(panel, (x, 24)); draw.text((x + 8, 6), label, fill="black"); x += panel.width
    sheet.save(output / "relief.png")
    (output / "result.json").write_text(json.dumps(summary, indent=2))
    evidence.link_latest(output.parent, output)
    print(json.dumps(summary))
    print(f"Wrote {output / 'relief.png'}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
