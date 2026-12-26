#!/usr/bin/env python3
"""Run the engine-free NUnit tests in seconds, outside Unity, on the .NET runtime and compiler Unity bundles.

Every project script that never touches UnityEngine or UnityEditor is a candidate, test or not.
They compile together; a file that only builds against engine code is dropped and the build
retried, so the lane keeps whatever pure closure remains. This is an inner loop for logic, not
the Unity gate: run `tools/dev test` once at the end of a slice.
"""
import argparse
import base64
import hashlib
import json
import os
import queue
import re
import shutil
import subprocess
import sys
import threading
import time
from pathlib import Path

import host

ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "unity/Assets/Ski"
PACKAGES = ROOT / "unity/Packages"
RUNNER = ROOT / "tools/fast-tests/Runner.cs"
BOOK = ROOT / "tools/fast-tests/LayerBook.cs"
CACHE = host.HOST.build_root() / "ski-fast-tests"
ENGINE = re.compile(r"\bUnityEngine\b|\bUnityEditor\b|^\s*using\s+Unity\.|\bMonoBehaviour\b|\bScriptableObject\b|\[UnityTest\]", re.M)
COMMENT = re.compile(r"//[^\n]*|/\*.*?\*/", re.S)
TEST = re.compile(r"\[(?:Test|TestCase|TestCaseSource)\b")
ERROR = re.compile(r"^(.+?\.cs)\(\d+,\d+\): error (CS\d+): (.*)$", re.M)
# Only a missing type, name or namespace means a script leans on engine code. Any other error is a real
# compile failure and must stop the lane rather than quietly drop the file and its tests. A partial class split across
# engine-free and engine files compiles here without its engine half, so a member or nested type that half
# declares is missing too: CS0426 (no such nested type), CS0117 and CS1061 (no such member).
MISSING = {"CS0246", "CS0103", "CS0234", "CS0012", "CS0426", "CS0117", "CS1061"}


def runtime():
    """Unity's bundled CoreCLR, Roslyn and framework assemblies. CoreCLR runs these sweeps several times
    faster than standalone Mono and compiles in under a second."""
    version = (ROOT / "unity/ProjectSettings/ProjectVersion.txt").read_text().splitlines()[0].split(": ")[1]
    base = host.HOST.editor_scripting(host.HOST.editor_binary(version))
    dotnet, csc = base / "NetCoreRuntime" / host.HOST.exe("dotnet"), base / "DotNetSdkRoslyn/csc.dll"
    frameworks = sorted((base / "NetCoreRuntime/shared/Microsoft.NETCore.App").glob("*"))
    if not dotnet.is_file() or not csc.is_file() or not frameworks:
        raise SystemExit(f"Unity's bundled .NET runtime was not found under {base}. Install Unity {version} or set UNITY.")
    return dotnet, csc, frameworks[-1]


def nunit(package_cache, editor_packages):
    """The newest NUnit DLL, preferring the project's resolved package over the Editor's built-in copy."""
    for base, pattern in ((package_cache, "com.unity.ext.nunit@*/net40/unity-custom/nunit.framework.dll"),
                          (editor_packages, "com.unity.ext.nunit/net40/unity-custom/nunit.framework.dll")):
        found = sorted(base.glob(pattern))
        if found:
            return found[-1]
    raise SystemExit(
        "nunit.framework.dll is missing: checked "
        f"{package_cache / 'com.unity.ext.nunit@*'} and {editor_packages / 'com.unity.ext.nunit'}. "
        "Open or import the project once, or repair the Unity installation.")


def project_nunit():
    version = (ROOT / "unity/ProjectSettings/ProjectVersion.txt").read_text().splitlines()[0].split(": ")[1]
    editor = host.HOST.editor_binary(version)
    return nunit(ROOT / "unity/Library/PackageCache", host.HOST.editor_builtin_packages(editor))


def candidates(assets=ASSETS):
    """Engine-free scripts outside Editor folders, split into sources and test files."""
    sources, tests = [], []
    for path in sorted(assets.rglob("*.cs")):
        if "Editor" in path.relative_to(assets).parts:
            continue
        text = COMMENT.sub("", path.read_text(encoding="utf-8-sig"))
        if ENGINE.search(text):
            continue
        (tests if TEST.search(text) else sources).append(path)
    return sources, tests


def failing(output, root=ROOT):
    """Project files the compiler rejected, keyed by path, with their first error, and any errors that are
    not a missing symbol."""
    found, broken = {}, []
    for path, code, message in ERROR.findall(output):
        resolved = (root / path).resolve() if not Path(path).is_absolute() else Path(path).resolve()
        found.setdefault(resolved, f"{code} {message.strip()}")
        if code not in MISSING:
            broken.append(f"{path}: {code} {message.strip()}")
    return found, broken


def managed(dll):
    """Whether a DLL is a .NET assembly: its PE header has a CLI (COR20) directory. Windows ships native DLLs
    (api-ms-win-*, coreclr) in the same framework folder, and the compiler rejects those as references."""
    with open(dll, "rb") as image:
        header = image.read(4096)
    if header[:2] != b"MZ" or len(header) < 64:
        return False
    pe = int.from_bytes(header[60:64], "little")
    if header[pe:pe + 4] != b"PE\0\0":
        return False
    optional = pe + 24
    directories = optional + (96 if header[optional:optional + 2] == b"\x0b\x01" else 112)  # PE32 or PE32+
    cli = directories + 14 * 8
    return int.from_bytes(header[cli:cli + 4], "little") != 0


def plugins(packages=PACKAGES):
    """Managed DLLs vendored as runtime plugins in embedded packages, which engine-free code
    can call. Editor-only and code-analysis DLLs are left out."""
    found = []
    for dll in sorted(packages.glob("*/Runtime/**/*.dll")):
        parts = dll.relative_to(packages).parts
        if "Editor" in parts or any("CodeAnalysis" in part for part in parts):
            continue
        if managed(dll):
            found.append(dll)
    return found


def build(dotnet, csc, framework, library, files, out, extra=()):
    started = time.monotonic()
    dropped = {}
    references = [f"-reference:{dll}" for dll in sorted(framework.glob("*.dll")) if managed(dll)]
    references += [f"-reference:{dll}" for dll in extra]
    (out.parent / (out.stem + ".runtimeconfig.json")).write_text(
        '{"runtimeOptions":{"tfm":"net%s","framework":{"name":"Microsoft.NETCore.App","version":"%s"}}}'
        % (".".join(framework.name.split(".")[:2]), framework.name))
    while True:
        # A response file keeps the hundreds of source paths off the command line (Windows caps it at 32K chars).
        arguments = ["-nologo", "-optimize+", "-unsafe", "-langversion:9", "-nostdlib", "-noconfig",
                     "-nowarn:CS0162,CS0168,CS0219,CS0414,CS0649,CS1701,CS1702", *references,
                     f"-reference:{library}", f"-out:{out}", str(RUNNER), str(BOOK), *map(str, files)]
        response = out.parent / "csc.rsp"
        response.write_text("".join(f'"{argument}"\n' for argument in arguments), encoding="utf-8")
        result = subprocess.run([str(dotnet), str(csc), f"@{response}"],
                                cwd=ROOT, capture_output=True, text=True)
        if result.returncode == 0:
            return dropped, time.monotonic() - started
        rejected, broken = failing(result.stdout + result.stderr)
        # Drop the files that lean on engine code first: what fails only because of them (a deconstruction of a type
        # whose engine half is gone) goes with them on the next pass. Any other error left once none lean is real.
        leaning = {path for path, reason in rejected.items() if reason.split(" ", 1)[0] in MISSING}
        if leaning & {f.resolve() for f in files}:
            rejected = {path: reason for path, reason in rejected.items() if path in leaning}
            broken = []
        if broken:
            sys.stdout.write("".join(line + "\n" for line in broken))
            raise SystemExit("Compile errors that are not engine dependencies; fix them before the fast lane can run.")
        if RUNNER.resolve() in rejected or not rejected or not set(rejected) & {f.resolve() for f in files}:
            sys.stdout.write(result.stdout + result.stderr)
            raise SystemExit("The fast lane could not compile.")
        dropped.update({path: reason for path, reason in rejected.items() if path not in dropped})
        files = [f for f in files if f.resolve() not in rejected]


def unpack(text):
    return base64.b64decode(text).decode("utf-8", "replace")


def prune(cache, keep=20, days=1):
    """Drop builds nobody will ask for again: every edit to a file leaves one. The newest stay, and any used in the last
    day, so a checkout running its own at this moment never loses it."""
    builds = []
    for path in cache.glob("*"):
        if re.fullmatch(r"[0-9a-f]{20}", path.name) and path.is_dir():
            try:
                builds.append((path.stat().st_mtime, path))
            except FileNotFoundError:  # another checkout is pruning too
                pass
    for used, path in sorted(builds, reverse=True)[keep:]:
        if used < time.time() - days * 86400:
            shutil.rmtree(path, ignore_errors=True)


def layer_book(framework):
    """The file of heights already worked out (LayerBook.cs), named after everything they depend on: the terrain's sources, how
    they are compiled, and the runtime's maths. The last three are kept, for going back and forth between branches."""
    digest = hashlib.sha256(BOOK.read_bytes() + Path(__file__).read_bytes() + framework.name.encode())
    for path in sorted([*(ASSETS / "Sim/Mountain").glob("*.cs"), *(ASSETS / "Sim").rglob("Maths.cs")]):
        digest.update(path.name.encode() + path.read_bytes())
    folder = CACHE / "heights"
    folder.mkdir(parents=True, exist_ok=True)
    book = folder / f"{digest.hexdigest()[:20]}.bin"
    book.touch()
    for old in sorted(folder.glob("*.bin"), key=lambda p: p.stat().st_mtime, reverse=True)[3:]:
        old.unlink(missing_ok=True)
    return book


class Schedule:
    """Which case a free worker takes next: the longest left, but first one of a fixture it already has set up
    (the fixtures share static worlds that take seconds to build). Times come from the runs before."""

    def __init__(self, cases, times):
        self.lock = threading.Lock()
        self.left = {}
        for number, fixture, name in cases:
            self.left.setdefault(fixture, []).append((times.get(name, 1.0), number))
        for waiting in self.left.values():
            waiting.sort()

    def take(self, had):
        with self.lock:
            if not self.left:
                return None
            fixture = next((f for f in reversed(had) if f in self.left), None)
            if fixture is None:
                fixture = max(self.left, key=lambda f: sum(seconds for seconds, _ in self.left[f]))
            waiting = self.left[fixture]
            _, number = waiting.pop()
            if not waiting:
                del self.left[fixture]
            return fixture, number


def spread(command, cases, jobs, times):
    """Run the cases in worker processes. Yields (number, status, seconds, printed, why) as they finish."""
    schedule, answers = Schedule(cases, times), queue.Queue()

    def work():
        process = subprocess.Popen([*command, "--worker"], cwd=ROOT, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                   text=True, encoding="utf-8")
        had = []
        try:
            while (taken := schedule.take(had)) is not None:
                fixture, number = taken
                if fixture not in had:
                    had.append(fixture)
                process.stdin.write(f"{number}\n")
                process.stdin.flush()
                line = process.stdout.readline()
                if not line:
                    answers.put((number, "failed", 0.0, "", f"the test process died (exit {process.wait()})"))
                    process = subprocess.Popen([*command, "--worker"], cwd=ROOT, stdin=subprocess.PIPE,
                                               stdout=subprocess.PIPE, text=True, encoding="utf-8")
                    had = []
                    continue
                back, status, ms, printed, why = line.rstrip("\n").split("\t")
                answers.put((int(back), status, float(ms) / 1000, unpack(printed), unpack(why)))
            process.stdin.close()
            if process.wait() != 0:
                answers.put((-1, "failed", 0.0, "", "a fixture failed its teardown"))
        except BaseException as error:  # a thread's error would otherwise be lost, and its case with it
            answers.put((-1, "failed", 0.0, "", f"the test runner failed: {error!r}"))
        finally:
            if process.poll() is None:
                process.kill()
                process.wait()
            answers.put(None)

    for _ in range(jobs):
        threading.Thread(target=work, daemon=True).start()
    done = 0
    while done < jobs:
        answer = answers.get()
        if answer is None:
            done += 1
        else:
            yield answer


def run_parallel(command, jobs, verbose, chatty):
    started = time.monotonic()
    listed = subprocess.run([*command, "--list"], cwd=ROOT, capture_output=True, text=True, encoding="utf-8")
    if listed.returncode != 0:
        sys.stdout.write(listed.stdout + listed.stderr)
        return listed.returncode
    cases = [(int(n), unpack(fixture), unpack(name)) for n, fixture, name in
             (line.split("\t") for line in listed.stdout.splitlines() if line)]
    names = {number: name for number, _, name in cases}
    book = CACHE / "times.json"
    # The long ones' usual times, for a cache that has none yet: started late, one of them is all there is to wait for.
    usual = json.loads((ROOT / "tools/fast-tests/times.json").read_text())
    try:
        times = {**usual, **json.loads(book.read_text())}
    except (OSError, ValueError):
        times = usual
    count, slow, seen = {"passed": 0, "failed": 0, "skipped": 0}, [], set()
    for number, status, seconds, printed, why in spread(command, cases, max(1, min(jobs, len(cases))), times):
        name = names.get(number, "(runner)")
        seen.add(number)
        count[status] += 1
        if status != "skipped":
            slow.append((seconds, name))
            times[name] = round(seconds, 3)
        if printed and (chatty or status == "failed"):
            sys.stdout.write(printed)
        if status == "failed":
            print(f"FAIL {name}\n  " + why.replace("\n", "\n  "))
        elif verbose:
            print(f"{status.upper()} {name}")
        sys.stdout.flush()
    for number in names.keys() - seen:
        count["failed"] += 1
        print(f"FAIL {names[number]}\n  no worker ran it")
    temporary = book.with_name(f"times.{os.getpid()}.tmp")
    temporary.write_text(json.dumps(times))
    os.replace(temporary, book)
    for seconds, name in sorted(slow, reverse=True)[:3]:
        if seconds > .5:
            print(f"slowest {seconds:.1f}s {name}")
    print(f"fast tests: {count['passed']} passed, {count['failed']} failed, {count['skipped']} skipped "
          f"in {time.monotonic() - started:.1f}s")
    return 1 if count["failed"] else 0


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("filter", nargs="?", help="Run only tests whose full name contains this text")
    parser.add_argument("--verbose", action="store_true", help="Print every passing test and every dropped file")
    parser.add_argument("--jobs", type=int, default=max(1, (os.cpu_count() or 4) - 2),
                        help="Test processes at once (default: the cores but two; 1 runs them in one process, in order)")
    parser.add_argument("--print", dest="chatty", action="store_true",
                        help="Show what passing tests print too (a filtered run always does)")
    args = parser.parse_args()
    dotnet, csc, framework = runtime()
    library = project_nunit()
    sources, tests = candidates()
    files = sources + tests
    extra = plugins()
    # The runner and this script (its compiler flags) are part of every build, and so are the plugins.
    digest = hashlib.sha256(RUNNER.read_bytes() + BOOK.read_bytes() + Path(__file__).read_bytes())
    for dll in extra:
        digest.update(dll.read_bytes())
    for path in files:
        digest.update(str(path.relative_to(ROOT)).encode())
        digest.update(path.read_bytes())
    target = CACHE / digest.hexdigest()[:20]
    executable = target / "fast-tests.dll"
    if executable.is_file():
        os.utime(target)
        dropped = {Path(line.split("\t", 1)[0]): line.split("\t", 1)[1] for line in (target / "dropped.tsv").read_text().splitlines() if line}
        print(f"Reused the build of {len(files) - len(dropped)} engine-free files.")
    else:
        prune(CACHE)
        staging = target.with_name(target.name + ".tmp")
        shutil.rmtree(staging, ignore_errors=True)
        staging.mkdir(parents=True)
        shutil.copy(library, staging / "nunit.framework.dll")
        for dll in extra:
            shutil.copy(dll, staging / dll.name)
        dropped, seconds = build(dotnet, csc, framework, library, files, staging / "fast-tests.dll", extra)
        (staging / "dropped.tsv").write_text("".join(f"{path}\t{reason}\n" for path, reason in dropped.items()))
        shutil.rmtree(target, ignore_errors=True)
        staging.rename(target)
        print(f"Compiled {len(files) - len(dropped)} engine-free files in {seconds:.1f}s.")
    lost = [path for path in dropped if path in {t.resolve() for t in tests}]
    if lost:
        print(f"{len(lost)} test files need engine code and only run in Unity: " + ", ".join(p.name for p in lost))
    if args.verbose:
        for path, reason in dropped.items():
            print(f"  dropped {path.relative_to(ROOT)}: {reason}")
    os.environ["SKI_LAYER_BOOK"] = str(layer_book(framework))
    run = [str(dotnet), str(executable)] + ([args.filter] if args.filter else [])
    if args.jobs > 1:
        return run_parallel(run, args.jobs, args.verbose, args.chatty or args.verbose or args.filter is not None)
    run += ["--verbose"] if args.verbose else []
    return subprocess.run(run, cwd=ROOT).returncode


if __name__ == "__main__":
    sys.exit(main())
