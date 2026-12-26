"""Command catalog and argument routing for tools/dev. Standard library only.

The registry, the --brief runner (full log to artifacts/logs/, one RESULT:
line), help --json and --dry-run.
"""
import json
import os
import re
import signal
import subprocess
import sys
import time
from dataclasses import asdict, dataclass
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


@dataclass(frozen=True)
class Command:
    name: str
    summary: str
    path: str
    args: tuple = ()
    runner: str = "python"
    guide: str = "AGENTS.md"
    notes: str = ""


COMMANDS = [
    Command("doctor", "Check the Unity Editor, CLI, licence and that no Editor holds the project", "tools/verify-unity.py", ("doctor",)),
    Command("check fast", "Compile Ski.Sim and its tests with Unity's bundled .NET and run them, no Editor (seconds)",
            "tools/fast-tests.py", notes="Optional argument: a substring of the test names to run."),
    Command("test", "Run EditMode tests in a cold batch Editor, with evidence under artifacts/tests/", "tools/verify-unity.py", ("test",),
            notes="tools/dev test [filter] [--label L]: without a filter, the tests that need the engine; Ski is every test, Tests/Sim on "
                  "Mono too. tools/dev test rerun --from <manifest.json>"),
    Command("warm", "Run EditMode tests in a warm batch Editor kept open between runs (2-6 s a rerun)", "tools/verify-unity.py", ("warm",),
            notes="tools/dev warm [filter], as for test; tools/dev warm --stop closes it."),
    Command("gate", "Everything a slice must pass, side by side: lint, check fast, test, build and verify startup", "tools/gate.py",
            notes="--no-player leaves out the build and its startup check."),
    Command("build", "Build the host's player (macOS or Windows) in a cache clone (skipped when Assets/Packages/ProjectSettings are unchanged)", "tools/build.py"),
    Command("build ios", "Export the iPhone's Xcode project (IL2CPP, Metal) from its own cache clone; needs the iOS module (docs/ios.md)",
            "tools/build.py", ("--target", "ios")),
    Command("release ios", "Check everything the App Store needs, then archive and upload the iPhone build (docs/app-store.md)",
            "tools/release_ios.py", guide="docs/app-store.md",
            notes="--check only reports; --upload sends the build to App Store Connect (without it, a signed .ipa is left in the cache)."),
    Command("verify startup", "Launch the built player windowed; require the [Ski] Booted: marker and a clean log", "tools/verify-player-startup.py"),
    Command("capture", "Run the built player with a capture flag and collect its screenshots", "tools/capture.py",
            notes="tools/dev capture <shot> [--size 720p] [--output DIR]; tools/dev capture --list"),
    Command("relief", "Hillshade map of the engine-free terrain, compiled with the bundled .NET runtime (--compare <rev>)", "tools/world-relief.py"),
    Command("look compare", "Stitch two capture folders into before|after sheets", "tools/look-compare.py"),
    Command("lint", "Repo rules: tests on game time, seeded randomness, an engine-free Sim, .meta files", "tools/lint.py"),
]

LONG = frozenset({"gate", "test", "warm", "build", "build ios", "release ios", "verify startup", "capture", "check fast", "relief"})
# Seconds a testing command may take before it is stopped with everything it started. None may ever run on by itself:
# `tools/dev --limit 900 test Ski` is how to ask for longer.
LIMITS = {"gate": 120, "check fast": 120, "test": 120, "warm": 120, "verify startup": 120, "capture": 120}
NOTABLE = re.compile(r"error|fail|exception|traceback|refus|timed out|evidence:|passed", re.IGNORECASE)
TAIL_LINES = 15
PASS_LINES = 6
NOTABLE_LINES = 12


def command_argv(command, arguments):
    return [sys.executable, str(ROOT / command.path), *command.args, *arguments]


def clock(seconds):
    minutes, seconds = divmod(int(seconds), 60)
    return f"{minutes}m{seconds:02d}s" if minutes else f"{seconds}s"


def result_line(name, code, seconds, log=None):
    verdict = "passed" if code == 0 else f"failed (exit {code})"
    return f"RESULT: {name} {verdict} in {clock(seconds)}" + (f" · full log {log}" if log else "")


def _clip(line):
    return line if len(line) <= 300 else line[:297] + "..."


def summarize(lines, failed=True):
    if not failed:
        return lines[-PASS_LINES:]
    head, tail = lines[:-TAIL_LINES], lines[-TAIL_LINES:]
    notable = list(dict.fromkeys(line for line in head if NOTABLE.search(line)))[-NOTABLE_LINES:]
    shown = [_clip(line) for line in notable]
    if notable:
        shown.append(f"... ({len(head)} earlier lines in the log)")
    return shown + [_clip(line) for line in tail]


def _exit_code(code):
    return code if code >= 0 else 128 - code


def _missing(argv):
    print(f"Required executable unavailable: {argv[0]}.", file=sys.stderr)
    return 2


def run_limited(argv, limit, output=None):
    """The command's exit code, or 124 once it has used up its limit and been stopped, children and all."""
    if not limit or os.name == "nt" or os.environ.get("SKI_LIMITED"):  # inside a limited command, that one's limit holds
        try:
            return _exit_code(subprocess.run(argv, cwd=ROOT, stdout=output, stderr=subprocess.STDOUT if output else None,
                                             timeout=None if os.environ.get("SKI_LIMITED") else limit).returncode)
        except subprocess.TimeoutExpired:
            return 124
    process = subprocess.Popen(argv, cwd=ROOT, stdout=output, stderr=subprocess.STDOUT if output else None,
                               start_new_session=True, env={**os.environ, "SKI_LIMITED": "1"})

    def signal_all(number):
        try:
            os.killpg(process.pid, number)
        except (ProcessLookupError, PermissionError):
            pass

    try:
        return _exit_code(process.wait(timeout=limit))
    except (subprocess.TimeoutExpired, KeyboardInterrupt) as stopped:
        signal_all(signal.SIGINT)  # the tools close their Editor or player on this
        try:
            process.wait(timeout=5)
        except subprocess.TimeoutExpired:
            pass
        return 130 if isinstance(stopped, KeyboardInterrupt) else 124
    finally:
        signal_all(signal.SIGKILL)


def run_brief(argv, name, limit=None):
    logs = ROOT / "artifacts/logs"
    logs.mkdir(parents=True, exist_ok=True)
    stamp = time.strftime("%Y%m%d-%H%M%S")
    log = logs / f"{name.replace(' ', '-')}-{stamp}-{os.getpid()}.log"
    shown = log.relative_to(ROOT).as_posix()
    print(f"Brief run: full output goes to {shown}; notable lines and the result print at the end.", flush=True)
    try:
        with log.open("wb") as output:
            code = run_limited(argv, limit, output)
    except FileNotFoundError:
        return _missing(argv), shown
    for line in summarize(log.read_text(errors="replace").splitlines(), failed=code != 0):
        print(line)
    return code, shown


def run_long(argv, name, brief, limit=None):
    started = time.monotonic()
    code, log = run_brief(argv, name, limit) if brief else (run_child(argv, limit), None)
    if code == 124:
        print(f"Stopped: {name} is over its limit of {clock(limit or 0)}. Find out why before running it again.")
    print(result_line(name, code, time.monotonic() - started, log), flush=True)
    return code


def run_child(argv, limit=None):
    try:
        return run_limited(argv, limit)
    except FileNotFoundError:
        return _missing(argv)


def show_help(words=()):
    topic = " ".join(words)
    selected = [c for c in COMMANDS if not topic or c.name == topic or c.name.startswith(topic + " ")]
    if not selected:
        print(f"Unknown command: {topic}. Run tools/dev help.", file=sys.stderr)
        return 2
    if len(selected) == 1 and selected[0].name == topic:
        command = selected[0]
        print(f"tools/dev {command.name}\n{command.summary}")
        if command.notes:
            print(command.notes)
        return run_child(command_argv(command, ["--help"]))
    print(f"Usage: tools/dev [--brief|--dry-run] {topic + ' ' if topic else ''}<command> [arguments]")
    for command in selected:
        print(f"  {command.name:16} {command.summary}")
    print("\ntools/dev help <command> for flags; help --json emits the catalog; --dry-run prints argv without running;")
    print("Testing commands are stopped after 2 minutes; --limit <seconds> before the command changes that.")
    print("--brief writes the full log to artifacts/logs/ and prints notable lines and one RESULT: line.")
    return 0


def main(argv=None):
    words = list(sys.argv[1:] if argv is None else argv)
    if not words or words[0] in ("help", "--help", "-h"):
        topic = words[1:]
        if "--json" in topic:
            print(json.dumps({"schemaVersion": 1, "commands": [asdict(c) for c in COMMANDS]}, indent=2))
            return 0
        return show_help(topic)
    dry_run = brief = False
    limit = None
    while words and words[0] in ("--dry-run", "--brief", "--full", "--limit"):
        flag = words.pop(0)
        if flag == "--limit":
            if not words or not words[0].isdigit():
                print("--limit needs a number of seconds.", file=sys.stderr)
                return 2
            limit = int(words.pop(0))
            continue
        dry_run, brief = dry_run or flag == "--dry-run", (brief or flag == "--brief") and flag != "--full"
    brief = brief or os.environ.get("SKI_BRIEF") == "1"
    if not words:
        return show_help()
    matches = [c for c in COMMANDS if words[:len(c.name.split())] == c.name.split()]
    if not matches:
        return show_help([w for w in words if w not in ("--help", "-h")])
    command = max(matches, key=lambda c: len(c.name.split()))
    arguments = words[len(command.name.split()):]
    if "--brief" in arguments:
        brief = True
        arguments = [a for a in arguments if a != "--brief"]
    if not dry_run and arguments in (["--help"], ["-h"]):
        return show_help(command.name.split())
    child = command_argv(command, arguments)
    if dry_run:
        print(json.dumps({"command": command.name, "argv": child, "cwd": str(ROOT)}))
        return 0
    if command.name in LONG:
        return run_long(child, command.name, brief, limit or (None if "--stop" in arguments else LIMITS.get(command.name)))
    return run_child(child)


if __name__ == "__main__":
    raise SystemExit(main())
