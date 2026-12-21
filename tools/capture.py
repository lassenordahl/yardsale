#!/usr/bin/env python3
"""Run the built player with a capture flag and collect its screenshot.

tools/dev capture <shot> launches the last build (tools/dev build) windowed at --size with
`-ski-capture <shot> -ski-capture-out <run>`, waits for it to write done.txt and quit, and checks the shot exists and
nothing was logged as an error. Shots are named `NN-<shot>__game.png` so tools/dev look compare can pair them with the
web captures. Runs land in artifacts/runs/Ski-captures/<stamp>-<shot>/.
"""
import argparse
from datetime import datetime, timezone
import json
from pathlib import Path
import re
import sys
import time

import build
import capture_size
import evidence

SHOTS = ("empty", "terrain", "midrun", "perf")


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("shot", nargs="?", help="Shot name (--list shows them)")
    parser.add_argument("--list", action="store_true")
    parser.add_argument("--size", default=capture_size.DEFAULT, help=capture_size.help_text())
    parser.add_argument("--output", type=Path, help="Run folder (default artifacts/runs/Ski-captures/<stamp>-<shot>)")
    parser.add_argument("--player", type=Path, default=build.player_path())
    parser.add_argument("--timeout", type=float, default=240)
    parser.add_argument("--args", default="", help="Extra player arguments, space separated")
    args = parser.parse_args(argv)
    if args.list or not args.shot:
        print("Shots registered in ShotCapture.cs: " + ", ".join(SHOTS) + " (the player knows the full list).")
        return 0
    if not re.fullmatch(r"[a-z0-9][a-z0-9-]*", args.shot):
        parser.error("shot names are lowercase words joined by dashes")
    width, height = capture_size.parse(args.size)
    if not args.player.is_file():
        print(f"No player at {args.player}; run tools/dev build first.", file=sys.stderr)
        return 2
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ")
    output = (args.output or evidence.run_dir("Ski-captures", f"{stamp}-{args.shot}")).resolve()
    output.mkdir(parents=True, exist_ok=True)
    argv_player = [str(args.player), "-screen-fullscreen", "0", "-screen-width", str(width), "-screen-height", str(height),
                   "-ski-capture", args.shot, "-ski-capture-out", str(output), "-logFile", str(output / "player.log"),
                   *[a for a in args.args.split() if a]]
    started = time.monotonic()
    code = build.capture_player(argv_player, timeout=args.timeout)
    done = (output / "done.txt").read_text().strip() if (output / "done.txt").exists() else None
    raw = output / f"{args.shot}.png"
    shot = output / f"01-{args.shot}__game.png"
    if raw.exists():
        raw.rename(shot)
    console = (output / "console.txt").read_text(errors="replace") if (output / "console.txt").exists() else ""
    errors = [line for line in console.splitlines() if line.startswith(("Error", "Exception", "Assert"))]
    result = {"label": args.shot, "shot": args.shot, "size": [width, height], "exitCode": code, "done": done,
              "image": str(shot) if shot.exists() else None, "errors": errors[:20],
              "seconds": round(time.monotonic() - started, 1)}
    result["status"] = "passed" if code == 0 and done == "captured" and shot.exists() and not errors else "failed"
    (output / "result.json").write_text(json.dumps(result, indent=2) + "\n")
    evidence.link_latest(output.parent, output)
    print(json.dumps(result, indent=2))
    return 0 if result["status"] == "passed" else 1


if __name__ == "__main__":
    raise SystemExit(main())
