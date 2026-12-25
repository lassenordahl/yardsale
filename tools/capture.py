#!/usr/bin/env python3
"""Run the built player with a capture flag and collect its screenshot.

tools/dev capture <shot> launches the last build (tools/dev build) windowed at --size with
`-ski-capture <shot> -ski-capture-out <run>`, waits for it to write done.txt and quit, and checks the shot exists and
nothing was logged as an error. Shots are named `NN-<shot>__game.png` so tools/dev look compare can pair them with the
web captures. Runs land in artifacts/runs/Ski-captures/<stamp>-<shot>/.

Several shots run a few players at a time, since most of a capture is the mountain loading: `capture crags lift-top buried`.
`--each="-ski-index 2" --each="-ski-index 5"` takes every shot once with each set of player arguments. With --output each
run gets its own folder inside it, <shot> or <shot>-<set number>. `perf` measures frame times, so it always runs alone.
"""
import argparse
from concurrent.futures import ThreadPoolExecutor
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
TIMED = {"perf"}  # another player beside it would change what it measures
AT_ONCE = 3


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("shot", nargs="*", help="Shot names (--list shows them)")
    parser.add_argument("--list", action="store_true")
    parser.add_argument("--size", default=capture_size.DEFAULT, help=capture_size.help_text())
    parser.add_argument("--output", type=Path, help="Run folder (default artifacts/runs/Ski-captures/<stamp>-<shot>)")
    parser.add_argument("--player", type=Path, default=build.player_path())
    parser.add_argument("--timeout", type=float, default=240)
    parser.add_argument("--args", default="", help="Extra player arguments, space separated")
    parser.add_argument("--each", action="append", default=[], metavar="ARGS",
                        help="Take every shot again with these extra player arguments (repeat for more sets)")
    args = parser.parse_args(argv)
    if args.list or not args.shot:
        print("Shots registered in ShotCapture.cs: " + ", ".join(SHOTS) + " (the player knows the full list).")
        return 0
    if not all(re.fullmatch(r"[a-z0-9][a-z0-9-]*", shot) for shot in args.shot):
        parser.error("shot names are lowercase words joined by dashes")
    width, height = capture_size.parse(args.size)
    if not args.player.is_file():
        print(f"No player at {args.player}; run tools/dev build first.", file=sys.stderr)
        return 2
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ")
    runs = plan(args.shot, args.each)
    base = evidence.run_dir("Ski-captures", stamp)  # prunes old runs once, before any player starts
    jobs = []
    for shot, name, extra in runs:
        output = (args.output / name if len(runs) > 1 else args.output) if args.output else base.with_name(f"{stamp}-{name}")
        jobs.append((shot, output.resolve(), [*args.args.split(), *extra.split()]))

    def take(job):
        return capture(args.player, *job, (width, height), args.timeout)

    timed = [job for job in jobs if job[0] in TIMED]
    with ThreadPoolExecutor(AT_ONCE) as pool:
        results = list(pool.map(take, [job for job in jobs if job[0] not in TIMED]))
    results += [take(job) for job in timed]
    for result in results:
        print(json.dumps(result, indent=2))
    failed = [Path(result["output"]).name for result in results if result["status"] != "passed"]
    if len(results) > 1:
        print(f"{len(results) - len(failed)} of {len(results)} captures passed" + (f"; failed: {', '.join(failed)}" if failed else ""))
    return 1 if failed else 0


def plan(shots, each):
    """(shot, run name, extra player arguments) for every shot with every set of arguments."""
    return [(shot, f"{shot}-{number}" if each else shot, extra)
            for shot in dict.fromkeys(shots) for number, extra in enumerate(each or [""], 1)]


def capture(player, name, output, extra, size, timeout):
    """Run one player for one shot and return what result.json says about it."""
    output.mkdir(parents=True, exist_ok=True)
    argv_player = [str(player), "-screen-fullscreen", "0", "-screen-width", str(size[0]), "-screen-height", str(size[1]),
                   "-ski-capture", name, "-ski-capture-out", str(output), "-logFile", str(output / "player.log"), *extra]
    started = time.monotonic()
    code = build.capture_player(argv_player, timeout=timeout)
    done = (output / "done.txt").read_text().strip() if (output / "done.txt").exists() else None
    raw = output / f"{name}.png"
    shot = output / f"01-{name}__game.png"
    if raw.exists():
        raw.rename(shot)
    console = (output / "console.txt").read_text(errors="replace") if (output / "console.txt").exists() else ""
    errors = [line for line in console.splitlines() if line.startswith(("Error", "Exception", "Assert"))]
    result = {"label": name, "shot": name, "args": extra, "output": str(output), "size": list(size), "exitCode": code, "done": done,
              "image": str(shot) if shot.exists() else None, "errors": errors[:20],
              "seconds": round(time.monotonic() - started, 1)}
    result["status"] = "passed" if code == 0 and done == "captured" and shot.exists() and not errors else "failed"
    (output / "result.json").write_text(json.dumps(result, indent=2) + "\n")
    evidence.link_latest(output.parent, output)
    return result


if __name__ == "__main__":
    raise SystemExit(main())
