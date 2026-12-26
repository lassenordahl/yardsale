#!/usr/bin/env python3
"""Everything a slice must pass, in one command: lint, the fast lane, the tests that need the engine, a build and its startup.

What does not wait on anything else runs at the same time. A part that passes says so in one line; one that fails
prints its own summary. The parts are the ordinary commands, so each can be run again by itself.
"""
import argparse
import subprocess
import sys
import threading
import time
from pathlib import Path

DEV = Path(__file__).resolve().parent / "dev"
# Each lane runs its commands in order and stops at one that fails: a startup check needs its own build.
LANES = [["lint"], ["check fast"], ["test"], ["build", "verify startup"]]


def run(name):
    done = subprocess.run([sys.executable, str(DEV), "--brief", *name.split()], stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT, text=True, errors="replace")
    return done.returncode, done.stdout.rstrip()


def lane(names, failed, say):
    for k, name in enumerate(names):
        started = time.monotonic()
        code, output = run(name)
        if code == 0:
            say(f"{name}: passed in {time.monotonic() - started:.0f} s")
            continue
        failed.append(name)
        say(f"{name}: failed (exit {code})\n{output}")
        for skipped in names[k + 1:]:
            failed.append(skipped)
            say(f"{skipped}: not run, because {name} failed")
        return


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--no-player", action="store_true", help="Leave out the build and its startup check: nothing playable changed")
    args = parser.parse_args(argv)
    lock, failed = threading.Lock(), []

    def say(text):
        with lock:
            print(text, flush=True)

    lanes = [names for names in LANES if not (args.no_player and "build" in names)]
    threads = [threading.Thread(target=lane, args=(names, failed, say)) for names in lanes]
    for thread in threads:
        thread.start()
    for thread in threads:
        thread.join()
    if failed:
        print("Failed or not run: " + ", ".join(failed))
    return 1 if failed else 0


if __name__ == "__main__":
    raise SystemExit(main())
