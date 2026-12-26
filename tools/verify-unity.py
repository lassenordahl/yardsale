#!/usr/bin/env python3
"""Run one filtered Unity EditMode verification with durable, unique evidence.

Doctor, a cold `test` through the Unity CLI, a `warm` run in the kept-open
batch Editor (tools/warm_editor.py), strict NUnit XML parsing, and `rerun --from` a failed run's manifest.
Evidence lands in artifacts/tests/<commit>/<stamp>-<label>/ with a manifest.json.
"""

import argparse
import datetime as dt
import hashlib
import json
import os
from pathlib import Path
import platform
import re
import subprocess
import sys
import time
import xml.etree.ElementTree as ET

sys.path.insert(0, str(Path(__file__).resolve().parent))
import host  # noqa: E402
import warm_editor  # noqa: E402

ROOT = Path(__file__).resolve().parents[1]
PROJECT = ROOT / "unity"
ARTIFACTS = ROOT / "artifacts" / "tests"
CLI_EXIT_GRACE_SECONDS = 10
RUN_TIMEOUT_SECONDS = 3600


def _write_json(path, data):
    path.write_text(json.dumps(data, indent=2) + "\n")


def _failure_fields(node):
    return {"message": node.findtext("failure/message")} if node.find("failure/message") is not None else {}


def git(*args):
    try:
        return subprocess.check_output(["git", *args], cwd=ROOT, text=True, stderr=subprocess.DEVNULL).strip()
    except subprocess.CalledProcessError:
        return "uncommitted" if args[:1] == ("rev-parse",) else ""


def editor_version():
    return warm_editor.editor_version(PROJECT)


def live_editor_lock():
    return host.HOST.file_in_use(PROJECT / "Temp/UnityLockfile")


def redact_cli_output(path):
    if not path.exists():
        return
    text = path.read_text(errors="replace")
    text = re.sub(r'''(?i)(--?access[-_]?token(?:\s+|=|(?:\\r)?\\n))(?:"[^"]*"|'[^']*'|[^\s"\\]+)''', r'\1[redacted]', text)
    text = re.sub(r'(?i)("access_?token"\s*:\s*")[^"]*', r'\1[redacted]', text)
    path.write_text(text)


def doctor(mode="batch"):
    version = editor_version()
    binary = host.HOST.editor_binary(version)
    cli = host.HOST.unity_cli()
    report = {
        "project": str(PROJECT),
        "commit": git("rev-parse", "HEAD"),
        "editorVersion": version,
        "editorBinary": str(binary),
        "editorExecutable": binary.is_file() and os.access(binary, os.X_OK),
        "unityCli": cli,
        "projectEditorOpen": live_editor_lock(),
        "warmEditor": bool(warm_editor.running()),
        "platform": platform.platform(),
    }
    print(json.dumps(report, indent=2))
    healthy = cli is not None and report["editorExecutable"] and report["projectEditorOpen"] == (mode == "editor")
    if report["projectEditorOpen"] and mode == "batch":
        print("An Editor has the project open; batch runs need it closed (a warm Editor counts: tools/dev warm --stop).",
              file=sys.stderr)
    return 0 if healthy else 2


def test_results(results, exit_code):
    """Strict NUnit XML reading: a run passes only with a Passed root, no failed suite, cases, and every case Passed."""
    report = {"rootResult": None, "cases": [], "failedSuites": [], "result": "failed", "nunitDurationSeconds": None}
    if not results.exists():
        report["xmlError"] = "Unity did not write the requested test-results XML"
        return report
    try:
        xml = ET.parse(results).getroot()
    except ET.ParseError as error:
        report["xmlError"] = str(error)
        return report
    report["rootResult"] = xml.get("result")
    try:
        report["nunitDurationSeconds"] = float(xml.get("duration", ""))
    except ValueError:
        report["nunitDurationSeconds"] = None
    report["assemblies"] = sorted(suite.get("name", "").removesuffix(".dll") for suite in xml.iter("test-suite")
                                  if suite.get("type") == "Assembly")
    report["cases"] = [
        {"name": case.get("fullname") or case.get("name"), "result": case.get("result"), **_failure_fields(case)}
        for case in xml.iter("test-case")
        if not (case.get("result") == "Skipped" and case.get("label") == "Explicit")
    ]
    for node in [xml, *xml.iter("test-suite")]:
        failed = (node.get("result") != "Passed"
                  or any(node.get(key) not in (None, "0") for key in ("failed", "failures", "errors"))
                  or node.find("failure") is not None)
        if failed:
            report["failedSuites"].append({"tag": node.tag, **node.attrib, **_failure_fields(node)})
    if not report["cases"]:
        report["xmlError"] = "Unity wrote XML with no selected test cases"
    passed = (xml.tag == "test-run" and report["rootResult"] == "Passed"
              and not report["failedSuites"] and bool(report["cases"])
              and all(case["result"] == "Passed" for case in report["cases"]))
    report["result"] = "passed" if exit_code == 0 and passed else "failed"
    return report


def result_summary(manifest):
    def bounded(value):
        if isinstance(value, str):
            return value[:997] + "..." if len(value) > 1000 else value
        if isinstance(value, list):
            return [bounded(item) for item in value[:10]]
        if isinstance(value, dict):
            return {key: bounded(item) for key, item in value.items()}
        return value

    failed = [case for case in manifest["cases"] if case["result"] != "Passed"]
    summary = {key: manifest.get(key) for key in (
        "result", "unityExitCode", "rootResult", "wallSeconds", "selectionError", "xmlError")}
    summary.update(caseCount=len(manifest["cases"]), failedCaseCount=len(failed),
                   failedSuiteCount=len(manifest["failedSuites"]))
    if manifest.get("selectionError"):
        summary["selectionError"] = {
            **manifest["selectionError"],
            **{key + "Count": len(values) for key, values in manifest["selectionError"].items()}
        }
    for key, records, limit in (("failedCases", failed, 10), ("failedSuites", manifest["failedSuites"], 5)):
        summary[key] = sorted(records, key=lambda record: "message" not in record)[:limit]
    return bounded(summary)


# Every test that needs the engine. Tests/Sim is left out: `check fast` has just run all of it, and on the Editor's Mono the
# same tests take over eight minutes more. `tools/dev --limit 900 test Ski` runs both.
# (\b, not a dot: Ski.Tests.Sim is a suite as well, and a suite that matches brings all its tests.)
ENGINE_TESTS = r"^Ski\.Tests\.(?!Sim\b)"


def cases_filter(names):
    return r"\A(?:" + "|".join(re.escape(name).replace(";", r";") for name in names) + r")\z"


def failed_run(path):
    data = path.read_bytes()
    manifest = json.loads(data)
    if not isinstance(manifest, dict) or manifest.get("result") != "failed":
        raise ValueError("The source manifest must describe a failed run.")
    names = [case.get("name") for case in manifest.get("cases", []) if case.get("result") in ("Failed", "Error")]
    if not names:
        raise ValueError("No failed cases were recorded. Rerun the original filter for suite, startup, or XML failures.")
    return {"manifest": str(path.resolve()), "manifestSha256": hashlib.sha256(data).hexdigest(),
            "commit": manifest.get("commit"), "cases": names, "filter": cases_filter(names)}


def editor_exit_code(log):
    try:
        found = re.findall(rb"Test run completed\. Exiting with code (\d+)", log.read_bytes())
    except OSError:
        return 1
    return int(found[-1]) if found else 1


def run_cli(argv, stdout_path, results):
    """Run the Unity CLI. When the Editor has written results and released the project but the CLI still waits on a
    shared Licensing Client, stop the CLI (our own child) after a grace period and read the code from its log."""
    started = time.perf_counter()
    with stdout_path.open("wb") as output:
        process = subprocess.Popen(argv, cwd=ROOT, stdout=output, stderr=subprocess.STDOUT)
        gone = None
        try:
            while process.poll() is None:
                if results.exists() and not live_editor_lock():
                    gone = gone or time.perf_counter()
                    if time.perf_counter() - gone > CLI_EXIT_GRACE_SECONDS:
                        process.kill()
                        process.wait()
                        output.flush()
                        print(f"The Editor quit but the Unity CLI waited on the Licensing Client; stopped it after "
                              f"{CLI_EXIT_GRACE_SECONDS}s.", flush=True)
                        return editor_exit_code(stdout_path), False
                else:
                    gone = None
                if time.perf_counter() - started > RUN_TIMEOUT_SECONDS:
                    process.kill()
                    process.wait()
                    return 124, True
                time.sleep(0.5)
        finally:
            if process.poll() is None:
                process.kill()
                process.wait()
    redact_cli_output(stdout_path)
    return process.returncode, False


def new_evidence(label):
    commit = git("rev-parse", "HEAD")
    stamp = dt.datetime.now(dt.timezone.utc).strftime("%Y%m%dT%H%M%SZ")
    safe = "".join(c if c.isalnum() or c in "-_" else "-" for c in label)[:60]
    evidence = ARTIFACTS / commit[:12] / f"{stamp}-{os.getpid()}-{safe}"
    evidence.mkdir(parents=True)
    (evidence / "git-status.txt").write_text(git("status", "--porcelain=v1") + "\n")
    with (evidence / "dirty.diff").open("wb") as output:
        subprocess.run(["git", "diff", "--binary", "HEAD"], cwd=ROOT, stdout=output, check=False)
    return commit, evidence


def finish(manifest, manifest_path, evidence, started):
    manifest["finishedUtc"] = dt.datetime.now(dt.timezone.utc).isoformat()
    manifest["wallSeconds"] = round(time.perf_counter() - started, 1)
    _write_json(manifest_path, manifest)
    for line in manifest.get("compileErrors", []):
        print(line)
    print(json.dumps({**result_summary(manifest), "evidence": str(evidence)}, indent=2))
    return 0 if manifest["result"] == "passed" else 1


def test(test_filter, label, rerun=None):
    started = time.perf_counter()
    if warm_editor.running():
        print("Stopping this checkout's warm Editor: a cold batch run needs the project to itself.", flush=True)
        warm_editor.stop(quiet=True)
    if doctor("batch") != 0:
        return 2
    ARTIFACTS.mkdir(parents=True, exist_ok=True)
    with (ARTIFACTS / ".batch.lock").open("w") as guard:
        if not host.HOST.try_lock(guard):
            print("Another verify-unity batch run owns this project.", file=sys.stderr)
            return 2
        commit, evidence = new_evidence(label)
        results = evidence / "editmode-results.xml"
        binary = host.HOST.editor_binary(editor_version())
        argv = [host.HOST.unity_cli(), "--non-interactive", "--json", "test", str(PROJECT),
                "--editor-path", str(host.HOST.editor_path_argument(binary)), "--mode", "EditMode",
                "--filter", test_filter, "--output", str(results), "--timeout", str(RUN_TIMEOUT_SECONDS - 100),
                "--", "-nographics"]
        manifest = {"commit": commit, "filter": test_filter, "editorVersion": editor_version(),
                    "platform": platform.platform(), "startedUtc": dt.datetime.now(dt.timezone.utc).isoformat(),
                    "command": argv, "result": "running", "kind": "cold",
                    "dirtyDiffSha256": hashlib.sha256((evidence / "dirty.diff").read_bytes()).hexdigest()}
        if rerun is not None:
            manifest["rerunSource"] = rerun
        manifest_path = evidence / "manifest.json"
        _write_json(manifest_path, manifest)
        print(f"Evidence: {evidence}", flush=True)
        code, timed_out = run_cli(argv, evidence / "unity-stdout.txt", results)
        manifest["unityExitCode"] = code
        manifest["timedOut"] = timed_out
        manifest.update(test_results(results, code))
        return finish(manifest, manifest_path, evidence, started)


def warm(test_filter, label, idle_minutes=warm_editor.IDLE_MINUTES):
    started = time.perf_counter()
    ARTIFACTS.mkdir(parents=True, exist_ok=True)
    with (ARTIFACTS / ".batch.lock").open("w") as guard:
        if not host.HOST.try_lock(guard):
            print("Another verify-unity batch run owns this project.", file=sys.stderr)
            return 2
        cold = not warm_editor.running()
        launch_started = time.perf_counter()
        editor = warm_editor.start(idle_minutes)
        launch_seconds = time.perf_counter() - launch_started if cold else 0.0
        commit, evidence = new_evidence(label)
        results = evidence / "editmode-results.xml"
        manifest = {"commit": commit, "filter": test_filter, "editorVersion": editor_version(), "kind": "warm",
                    "startedUtc": dt.datetime.now(dt.timezone.utc).isoformat(), "warmEditorPid": editor["pid"],
                    "warmEditorStarted": cold, "result": "running"}
        manifest_path = evidence / "manifest.json"
        _write_json(manifest_path, manifest)
        print(f"Evidence: {evidence}", flush=True)
        done = warm_editor.run(test_filter, results)
        finished = done.get("result") == "finished"
        manifest.update(test_results(results, 0 if finished else 1))
        manifest["warm"] = {key: done.get(key) for key in ("result", "message", "refreshSeconds", "reloadSeconds",
                                                           "waitSeconds", "testSeconds", "runs", "reloads")}
        manifest["warm"]["launchSeconds"] = round(launch_seconds, 1)
        if done.get("compileErrors"):
            manifest["compileErrors"] = done["compileErrors"].splitlines()[:20]
        if not finished:
            manifest["result"] = "failed"
            manifest["xmlError"] = done.get("message")
        manifest["unityExitCode"] = 0 if finished else 1
        code = finish(manifest, manifest_path, evidence, started)
        timing = manifest["warm"]
        print(f"Warm run in {manifest['wallSeconds']:.0f} s: " + (f"Editor start {launch_seconds:.0f} s, " if cold else "")
              + f"refresh {timing['refreshSeconds'] or 0:.1f} s, compile and reload {timing['reloadSeconds'] or 0:.1f} s, "
              f"tests {timing['testSeconds'] or 0:.1f} s. The Editor stays open (tools/dev warm --stop closes it).", flush=True)
        return code


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    check = commands.add_parser("doctor")
    check.add_argument("--mode", choices=("batch", "editor"), default="batch")
    single = commands.add_parser("test", help="Cold EditMode run of a filter (rerun --from <manifest> reruns failures)")
    single.add_argument("filter", nargs="?", help="Unity Test Framework name filter or regex, or 'rerun'; without one, the tests that need the engine (Ski: every test)")
    single.add_argument("--filter", dest="named_filter")
    single.add_argument("--label")
    single.add_argument("--from", dest="source", type=Path, help="With 'rerun': a failed run's manifest.json")
    hot = commands.add_parser("warm", help="Run a filter in this checkout's warm Editor, kept open between runs")
    hot.add_argument("filter", nargs="?")
    hot.add_argument("--filter", dest="named_filter")
    hot.add_argument("--label")
    hot.add_argument("--idle-minutes", type=float, default=warm_editor.IDLE_MINUTES)
    hot.add_argument("--stop", action="store_true", help="Close the warm Editor instead of running")
    args = parser.parse_args()
    if args.command == "doctor":
        return doctor(args.mode)
    if args.command == "warm" and args.stop:
        if not warm_editor.stop():
            print("No warm Editor is running for this checkout.")
        return 0
    if args.command == "test" and args.filter == "rerun":
        if not args.source:
            parser.error("test rerun needs --from <manifest.json>")
        try:
            source = failed_run(args.source)
        except (OSError, ValueError) as error:
            parser.error(str(error))
        print(f"Rerunning {len(source['cases'])} failed case(s) from {source['commit']} on the current checkout.")
        return test(source["filter"], args.label or "failed-rerun", rerun=source)
    test_filter = args.named_filter or args.filter or ENGINE_TESTS
    label = args.label or ("engine" if test_filter == ENGINE_TESTS else test_filter)
    return warm(test_filter, label, args.idle_minutes) if args.command == "warm" else test(test_filter, label)


if __name__ == "__main__":
    sys.exit(main())
