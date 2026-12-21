#!/usr/bin/env python3
"""A warm Editor: one batch Editor kept open for this checkout that serves EditMode test runs.

`tools/dev warm <filter>` sends each run to it, so a rerun pays an asset refresh (compiling what
changed) and one domain reload instead of a whole Editor launch. The Editor side is
`unity/Assets/Ski/Editor/WarmTests/WarmTestServer.cs`; the two talk through files in `artifacts/warm-editor/`.

- It is this checkout's one Editor: a cold batch run (`tools/dev test`) stops it first, and it refuses to start
  beside any other Editor on the checkout.
- It quits by itself after `--idle-minutes` (default 30) without a run.

Standard library only.
"""
import argparse
import json
import os
import subprocess
import sys
import time
import uuid
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import host  # noqa: E402

ROOT = Path(__file__).resolve().parents[1]
PROJECT = ROOT / "unity"
FOLDER = ROOT / "artifacts" / "warm-editor"
IDLE_MINUTES = 30
START_TIMEOUT = 20 * 60  # a first launch on a stale Library imports and compiles everything


def editor_version(project=PROJECT):
    for line in (project / "ProjectSettings/ProjectVersion.txt").read_text().splitlines():
        if line.startswith("m_EditorVersion: "):
            return line.split(": ", 1)[1]
    raise RuntimeError("Unity editor version is absent from ProjectVersion.txt")


def read_json(path):
    for _ in range(5):
        try:
            return json.loads(path.read_text(encoding="utf-8-sig"))
        except FileNotFoundError:
            return None
        except (OSError, ValueError):
            time.sleep(0.1)  # caught mid-write
    return None


def state(folder=FOLDER):
    """The warm Editor's last state, with `alive`, or None when there has never been one here."""
    found = read_json(folder / "state.json")
    if not isinstance(found, dict):
        return None
    found["alive"] = host.HOST.pid_alive(int(found.get("pid") or 0)) and found.get("phase") != "quitting"
    return found


def running(folder=FOLDER):
    found = state(folder)
    return found if found and found["alive"] else None


def project_open(project=PROJECT):
    return host.HOST.file_in_use(project / "Temp/UnityLockfile")


def editor_log(folder=FOLDER):
    return folder / "editor.log"


def log_tail(lines=30, folder=FOLDER):
    try:
        text = editor_log(folder).read_text(errors="replace").splitlines()
    except OSError:
        return ""
    return "\n".join(text[-lines:])


def start(idle_minutes=IDLE_MINUTES, folder=FOLDER, project=PROJECT, quiet=False):
    """Start the warm Editor unless it runs; wait until it serves. Returns its state."""
    found = running(folder)
    if found:
        return found
    if project_open(project):
        raise SystemExit(f"Another Editor has {project} open; a warm Editor would be a second one. Close it, or "
                         "run cold with tools/dev verify unity test.")
    binary = host.HOST.editor_binary(editor_version(project))
    if not binary.is_file():
        raise SystemExit(f"Unity not found at {binary} (set UNITY=...)")
    folder.mkdir(parents=True, exist_ok=True)
    for stale in [folder / "state.json", folder / "request.json", *folder.glob("done-*.json"), *folder.glob("progress-*.txt")]:
        stale.unlink(missing_ok=True)
    argv = [str(binary), "-batchmode", "-nographics", "-projectPath", str(project), "-logFile", str(editor_log(folder)),
            "-skiWarmTests", str(folder), "-skiWarmIdleMinutes", str(idle_minutes)]
    started = time.monotonic()
    if not quiet:
        print(f"Starting a warm Editor for {project} (quits after {idle_minutes} idle minutes; log {editor_log(folder)}).", flush=True)
    if True:
        process = subprocess.Popen(argv, cwd=ROOT, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                                   stderr=subprocess.DEVNULL, **host.HOST.detached())
        while True:
            found = state(folder)
            if found and found["alive"] and found.get("phase") == "idle":
                break
            if process.poll() is not None:
                raise SystemExit(f"The warm Editor quit while starting (exit {process.returncode}). Its log ends:\n{log_tail()}")
            if time.monotonic() - started > START_TIMEOUT:
                process.kill()
                raise SystemExit(f"The warm Editor did not start within {START_TIMEOUT // 60} minutes; stopped it. Log:\n{log_tail()}")
            time.sleep(1)
    if not quiet:
        print(f"Warm Editor {found['pid']} ready in {time.monotonic() - started:.0f} s.", flush=True)
    return found


def stop(folder=FOLDER, timeout=60, quiet=False):
    """Ask the warm Editor to quit; stop it if it does not. True when one was running."""
    found = running(folder)
    if not found:
        return False
    pid = int(found["pid"])
    request = {"id": "quit-" + uuid.uuid4().hex[:8], "quit": True}
    write_request(request, folder)
    deadline = time.monotonic() + timeout
    while host.HOST.pid_alive(pid) and time.monotonic() < deadline:
        time.sleep(0.5)
    if host.HOST.pid_alive(pid):
        # Our own Editor that ignored the request (busy in a hung test): stop it.
        host.HOST.kill_tree(pid)
    (folder / "request.json").unlink(missing_ok=True)
    if not quiet:
        print(f"Stopped the warm Editor {pid}.", flush=True)
    return True


def write_request(request, folder=FOLDER):
    temporary = folder / "request.json.tmp"
    temporary.write_text(json.dumps(request), encoding="utf-8")
    os.replace(temporary, folder / "request.json")


def run(test_filter, results, folder=FOLDER, timeout=3500, progress=print):
    """Send one run to the warm Editor and wait for it. Returns its done record (see WarmTestServer.Done)."""
    found = running(folder)
    if not found:
        raise RuntimeError("No warm Editor is running.")
    pid = int(found["pid"])
    run_id = time.strftime("%H%M%S") + "-" + uuid.uuid4().hex[:6]
    write_request({"id": run_id, "filter": test_filter, "results": str(results)}, folder)
    done_path, progress_path = folder / f"done-{run_id}.json", folder / f"progress-{run_id}.txt"
    started, shown = time.monotonic(), 0
    while True:
        if progress_path.exists():
            lines = progress_path.read_text(errors="replace").splitlines()
            for line in lines[shown:]:
                status, seconds, name = (line.split("\t") + ["", ""])[:3]
                progress(f"  {status:8} {seconds:>6} s  {name}")
            shown = max(shown, len(lines))
        done = read_json(done_path)
        if done:
            return done
        if not host.HOST.pid_alive(pid):
            return {"id": run_id, "result": "error", "message": f"The warm Editor quit mid-run. Its log ends:\n{log_tail()}"}
        if time.monotonic() - started > timeout:
            return {"id": run_id, "result": "error", "message": f"No result within {timeout} s."}
        time.sleep(0.5)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command")
    begin = commands.add_parser("start", help="Start this checkout's warm Editor and wait until it serves")
    begin.add_argument("--idle-minutes", type=float, default=IDLE_MINUTES, help="Quit after this long without a run")
    commands.add_parser("stop", help="Close this checkout's warm Editor")
    commands.add_parser("status", help="Say whether a warm Editor serves this checkout")
    args = parser.parse_args()
    if args.command == "start":
        start(args.idle_minutes)
        return 0
    if args.command == "stop":
        if not stop():
            print("No warm Editor is running for this checkout.")
        return 0
    found = running()
    if not found:
        print("No warm Editor is running for this checkout. tools/dev warm <filter> starts one.")
        return 0
    print(f"Warm Editor {found['pid']}: {found['phase']}, {found['runs']} run(s), idle {found['idleSeconds'] / 60:.0f} of "
          f"{found['quitAfterIdleSeconds'] / 60:.0f} minutes. Log: {editor_log()}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
