#!/usr/bin/env python3
"""Repo rules for the ski port: tests on game time, seeded randomness, an engine-free Ski.Sim, .meta parity, no [Ignore],
bounded test polling, and the AGENTS.md line budget. A trimmed port of derailed's tools/lint.py.

Pre-existing violations can be ratcheted in tools/lint-baseline.json (counts may only go down).
Suppress one line with a reason:
  C#:     // lint-allow: <rule-id> (reason)
  Python: # lint-allow: <rule-id> (reason)
or a whole file with `// lint-allow-file: <rule-id> (reason)`.
"""
from __future__ import annotations

import argparse
import json
import re
import subprocess
import sys
import time
from dataclasses import dataclass
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "unity/Assets/Ski"
ASSETS_PREFIX = "unity/Assets/Ski/"
BASELINE_PATH = ROOT / "tools" / "lint-baseline.json"
AGENTS_MAX_LINES = 70

ALLOW_LINE_RE = re.compile(r"(?://|#)\s*lint-allow:\s*([a-z0-9,-]+)")
ALLOW_FILE_RE = re.compile(r"(?://|#)\s*lint-allow-file:\s*([a-z0-9,-]+)")
COMMENT_RE = re.compile(r"//[^\n]*|/\*.*?\*/", re.S)
STRING_RE = re.compile(r'@?"(?:[^"\\\n]|\\.)*"')


@dataclass(frozen=True)
class Rule:
    id: str
    summary: str
    hint: str


@dataclass(frozen=True)
class Hit:
    rule: str
    path: str
    line: int
    snippet: str
    message: str


RULES = (
    Rule("no-wall-wait", "Disallow wall-clock waits (WaitForSeconds, Thread.Sleep, Task.Delay)",
         "Use SimClock.Advance for simulated time or GameClock.Frames/Seconds/Until in Play Mode tests."),
    Rule("no-raw-time-in-tests", "Disallow raw UnityEngine.Time.* reads in test files",
         "Use SimClock.Now / GameClock.Now instead of raw UnityEngine.Time."),
    Rule("no-unseeded-random", "Disallow unseeded System.Random() and global UnityEngine.Random.*",
         "Use the game's seeded hashes (h32) or System.Random(seed) so runs are deterministic."),
    Rule("sim-no-unity-using", "Keep Ski.Sim engine-free (no UnityEngine/UnityEditor usings)",
         "Remove UnityEngine/UnityEditor from Sim/ so tools/dev check fast runs it without Unity."),
    Rule("unity-meta-parity", "Every file/folder under unity/Assets/Ski/ needs a .meta, and no orphan .meta files",
         "Commit every Unity asset and directory with its .meta file, and delete orphan .meta files."),
    Rule("bounded-test-polling", "Require a deadline when a test polls for readiness",
         "Use GameClock.Until(predicate, description, timeout) so an unmet condition fails the case."),
    Rule("no-ignore", "Disallow [Ignore] attributes on tests",
         "Delete the test instead: a flake is deleted, not quarantined."),
    Rule("agents-size", f"Keep AGENTS.md at or under {AGENTS_MAX_LINES} lines",
         "Move procedures to docs/."),
)
RULE_BY_ID = {rule.id: rule for rule in RULES}

RE_WALL_WAIT = re.compile(r"\bnew\s+WaitForSeconds(?:Realtime)?\b|\bThread\.Sleep\b|\bTask\.Delay\b")
RE_RAW_TIME = re.compile(
    r"\bTime\.(?:time|deltaTime|unscaledTime|unscaledDeltaTime|realtimeSinceStartup|timeAsDouble|realtimeSinceStartupAsDouble)\b")
RE_UNSEEDED_RANDOM = re.compile(
    r"\bnew\s+(?:System\.)?Random\s*\(\s*\)|\b(?:UnityEngine\.)?Random\.(?:Range|value|insideUnitSphere|insideUnitCircle"
    r"|onUnitSphere|rotation|rotationUniform|ColorHSV)\b")
RE_SIM_UNITY_USING = re.compile(r"^\s*using\s+(?:UnityEngine|UnityEditor)\b")
RE_IGNORE_ATTR = re.compile(r"[\[,]\s*(?:NUnit\.Framework\.)?Ignore(?:Attribute)?\s*[\](,]")
RE_TEST_YIELD_POLL = re.compile(r"\byield\s+return\s+new\s+(?:UnityEngine\.)?Wait(?:Until|While)\s*\(")
RE_TEST_WHILE_POLL = re.compile(
    r"\bwhile\s*\(\s*!?\s*[\w.]+(?:\s*\(\s*\))?(?:\s*(?:==|!=)\s*null)?\s*\)\s*"
    r"(?:yield\s+return\s+null\s*;|\{\s*yield\s+return\s+null\s*;\s*\})")


def tracked_files() -> list[str]:
    listed = subprocess.run(["git", "ls-files", "-co", "--exclude-standard"], cwd=ROOT, capture_output=True, text=True)
    return sorted(set(listed.stdout.splitlines()))


def file_allows(text: str) -> set[str]:
    return {rule for match in ALLOW_FILE_RE.finditer(text) for rule in match.group(1).split(",")}


def line_hits(rule: str, rel: str, raw_lines: list[str], pattern: re.Pattern, allowed: set[str]) -> list[Hit]:
    if rule in allowed:
        return []
    hits = []
    for number, raw in enumerate(raw_lines, 1):
        code = STRING_RE.sub('""', COMMENT_RE.sub("", raw))
        if not pattern.search(code):
            continue
        allow = ALLOW_LINE_RE.search(raw)
        if allow and rule in allow.group(1).split(","):
            continue
        hits.append(Hit(rule, rel, number, raw.strip()[:160], RULE_BY_ID[rule].hint))
    return hits


def source_hits(rule: str, rel: str, text: str, pattern: re.Pattern, allowed: set[str]) -> list[Hit]:
    if rule in allowed:
        return []
    clean = STRING_RE.sub('""', COMMENT_RE.sub(lambda m: re.sub(r"[^\n]", " ", m.group(0)), text))
    lines = text.splitlines()
    hits = []
    for match in pattern.finditer(clean):
        number = clean.count("\n", 0, match.start()) + 1
        raw = lines[number - 1] if number - 1 < len(lines) else ""
        allow = ALLOW_LINE_RE.search(raw)
        if allow and rule in allow.group(1).split(","):
            continue
        hits.append(Hit(rule, rel, number, raw.strip()[:160], RULE_BY_ID[rule].hint))
    return hits


def check_cs(rel: str, text: str) -> list[Hit]:
    raw_lines = text.splitlines()
    allowed = file_allows(text)
    test_file = "/Tests/" in rel
    support_file = "/Tests/Support/" in rel
    sim_file = rel.startswith(ASSETS_PREFIX + "Sim/")
    hits = []
    if not support_file:
        hits += line_hits("no-wall-wait", rel, raw_lines, RE_WALL_WAIT, allowed)
    if test_file and not support_file:
        hits += line_hits("no-raw-time-in-tests", rel, raw_lines, RE_RAW_TIME, allowed)
        hits += source_hits("bounded-test-polling", rel, text, RE_TEST_YIELD_POLL, allowed)
        hits += source_hits("bounded-test-polling", rel, text, RE_TEST_WHILE_POLL, allowed)
        hits += line_hits("no-ignore", rel, raw_lines, RE_IGNORE_ATTR, allowed)
    hits += line_hits("no-unseeded-random", rel, raw_lines, RE_UNSEEDED_RANDOM, allowed)
    if sim_file:
        hits += line_hits("sim-no-unity-using", rel, raw_lines, RE_SIM_UNITY_USING, allowed)
    return hits


def meta_parity(files: list[str]) -> list[Hit]:
    hint = RULE_BY_ID["unity-meta-parity"].hint
    present = set(files)
    hits = []
    dirs = set()
    for rel in files:
        if not rel.startswith(ASSETS_PREFIX):
            continue
        parts = rel[len(ASSETS_PREFIX):].split("/")
        for depth in range(1, len(parts)):
            dirs.add(ASSETS_PREFIX + "/".join(parts[:depth]))
        if rel.endswith(".meta"):
            target = rel[:-5]
            if target not in present and not (ROOT / target).is_dir():
                hits.append(Hit("unity-meta-parity", rel, 1, rel, f"Orphan .meta file. {hint}"))
        elif rel + ".meta" not in present:
            hits.append(Hit("unity-meta-parity", rel, 1, rel, f"Missing {Path(rel).name}.meta. {hint}"))
    for folder in sorted(dirs):
        if folder + ".meta" not in present:
            hits.append(Hit("unity-meta-parity", folder, 1, folder, f"Missing directory .meta. {hint}"))
    if (ASSETS_PREFIX.rstrip("/") + ".meta") not in present and any(f.startswith(ASSETS_PREFIX) for f in files):
        hits.append(Hit("unity-meta-parity", ASSETS_PREFIX, 1, ASSETS_PREFIX, f"Missing directory .meta. {hint}"))
    return hits


def agents_size() -> list[Hit]:
    agents = ROOT / "AGENTS.md"
    if not agents.exists():
        return []
    count = len(agents.read_text().splitlines())
    if count > AGENTS_MAX_LINES:
        return [Hit("agents-size", "AGENTS.md", AGENTS_MAX_LINES + 1, f"{count} lines", RULE_BY_ID["agents-size"].hint)]
    return []


def collect() -> list[Hit]:
    files = tracked_files()
    hits = []
    for rel in files:
        if rel.endswith(".cs") and rel.startswith(ASSETS_PREFIX):
            path = ROOT / rel
            if path.is_file():
                hits += check_cs(rel, path.read_text(encoding="utf-8-sig", errors="replace"))
    return hits + meta_parity([f for f in files if (ROOT / f).exists()]) + agents_size()


def load_baseline() -> dict[str, dict[str, int]]:
    if not BASELINE_PATH.exists():
        return {}
    return json.loads(BASELINE_PATH.read_text()).get("rules", {})


def save_baseline(hits: list[Hit]) -> None:
    rules: dict[str, dict[str, int]] = {}
    for hit in hits:
        rules.setdefault(hit.rule, {}).setdefault(hit.path, 0)
        rules[hit.rule][hit.path] += 1
    BASELINE_PATH.write_text(json.dumps({"note": "Ratchet baseline for pre-existing lint hits; counts may only go down.",
                                         "rules": rules}, indent=2, sort_keys=True) + "\n")


def install_hook() -> int:
    hook = ROOT / ".git/hooks/pre-commit"
    hook.write_text("#!/bin/sh\nexec python3 tools/lint.py --quiet\n")
    hook.chmod(0o755)
    print(f"Installed {hook.relative_to(ROOT)}")
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--strict", action="store_true", help="Ignore the baseline and report every hit")
    parser.add_argument("--update-baseline", action="store_true")
    parser.add_argument("--install-hook", action="store_true", help="Install the pre-commit hook that runs lint")
    parser.add_argument("--list", action="store_true", help="List the rules")
    parser.add_argument("--quiet", action="store_true")
    args = parser.parse_args()
    if args.install_hook:
        return install_hook()
    if args.list:
        for rule in RULES:
            print(f"{rule.id:22} {rule.summary}")
        return 0
    started = time.perf_counter()
    hits = collect()
    if args.update_baseline:
        save_baseline(hits)
        print(f"Baseline written with {len(hits)} hit(s).")
        return 0
    baseline = {} if args.strict else load_baseline()
    counted: dict[tuple[str, str], int] = {}
    failing = []
    for hit in hits:
        key = (hit.rule, hit.path)
        counted[key] = counted.get(key, 0) + 1
        if counted[key] > baseline.get(hit.rule, {}).get(hit.path, 0):
            failing.append(hit)
    for hit in failing:
        print(f"{hit.path}:{hit.line}: [{hit.rule}] {hit.snippet}\n    {hit.message}")
    status = "failed" if failing else "passed"
    if failing or not args.quiet:
        print(f"lint {status}: {len(failing)} failure(s) ({len(hits)} total) in {(time.perf_counter() - started) * 1000:.0f} ms.")
    return 1 if failing else 0


if __name__ == "__main__":
    sys.exit(main())
