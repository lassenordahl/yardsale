#!/usr/bin/env python3
"""Make a file of runs to stand for everyone's: the game's own rider skis them down the whole mountain, with no Editor.

Compiles unity/Assets/Ski/Sim with Unity's bundled .NET runtime and skis --skied runs in --jobs processes, each from its
own seed; copies of them, shifted, make up --runs. The file goes to artifacts/shared-tracks/, and the player draws it with
`tools/dev capture <shot> --args="-ski-tracks <file>"`.
"""
import argparse
import importlib.util
import os
from pathlib import Path
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("fast_tests", ROOT / "tools/fast-tests.py")
fast_tests = importlib.util.module_from_spec(spec)
spec.loader.exec_module(fast_tests)


def compiled(work):
    dotnet, csc, framework = fast_tests.runtime()
    tests = ROOT / "unity/Assets/Ski/Tests/Sim"
    files = [ROOT / "tools/shared-tracks/Skiers.cs", tests / "RangeWorld.cs", tests / "Goldens.cs",
             *sorted((ROOT / "unity/Assets/Ski/Sim").rglob("*.cs"))]
    dll = work / "skiers.dll"
    (work / "skiers.runtimeconfig.json").write_text(
        '{"runtimeOptions":{"tfm":"net%s","framework":{"name":"Microsoft.NETCore.App","version":"%s"}}}'
        % (".".join(framework.name.split(".")[:2]), framework.name))
    references = [f"-reference:{d}" for d in sorted(framework.glob("*.dll")) if fast_tests.managed(d)]
    rsp = work / "csc.rsp"
    rsp.write_text("".join(f'"{a}"\n' for a in ["-nologo", "-optimize+", "-langversion:9", "-nostdlib", "-noconfig",
                                                "-nowarn:CS0162,CS0168,CS0219,CS0414,CS0649", *references, f"-out:{dll}", *map(str, files)]))
    result = subprocess.run([str(dotnet), str(csc), f"@{rsp}"], capture_output=True, text=True)
    if result.returncode:
        raise SystemExit(result.stdout + result.stderr)
    return [str(dotnet), str(dll)]


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--runs", type=int, default=3000)
    p.add_argument("--skied", type=int, default=400, help="How many are really skied (10-20 s each on one core); the rest are shifted copies")
    p.add_argument("--jobs", type=int, default=max(1, (os.cpu_count() or 4) - 3))
    p.add_argument("--output", type=Path)
    p.add_argument("--measure", type=Path, metavar="FILE", help="Only measure a file already made")
    args = p.parse_args()
    with tempfile.TemporaryDirectory() as folder:
        work = Path(folder)
        run = compiled(work)
        if args.measure:
            return subprocess.run([*run, "measure", str(args.measure)], cwd=ROOT).returncode
        output = (args.output or ROOT / f"artifacts/shared-tracks/runs-{args.runs}.bin").resolve()
        output.parent.mkdir(parents=True, exist_ok=True)
        jobs, parts, skied = [], [], min(args.skied, args.runs)
        for j in range(args.jobs):
            first, last = skied * j // args.jobs, skied * (j + 1) // args.jobs
            if first == last:
                continue
            parts.append(work / f"{j}.bin")
            jobs.append(subprocess.Popen([*run, "ski", str(parts[-1]), str(first), str(last - first)], cwd=ROOT,
                                         stdout=None if j == 0 else subprocess.DEVNULL))
        if any([job.wait() for job in jobs]):
            raise SystemExit("A skier's process failed.")
        # The skied ones alone: copies of a line pack better than lines of their own, so this says what a run weighs.
        alone = output.with_name(f"skied-{skied}.bin")
        subprocess.run([*run, "join", str(alone), str(skied), *map(str, parts)], cwd=ROOT, check=True)
        subprocess.run([*run, "measure", str(alone)], cwd=ROOT, check=True)
        subprocess.run([*run, "join", str(output), str(args.runs), *map(str, parts)], cwd=ROOT, check=True)
        print(f"Wrote {output}")
        return subprocess.run([*run, "measure", str(output)], cwd=ROOT).returncode


if __name__ == "__main__":
    raise SystemExit(main())
