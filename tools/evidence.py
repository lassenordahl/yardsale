#!/usr/bin/env python3
"""List or prune the review runs that tools write to artifacts/runs/, so screenshots cannot fill the disk.

Every tool that defaults to a runs folder asks run_dir() for it, which prunes first:
each kind keeps its newest runs, and all kinds together stay under a size budget.
Runs passed with --output, runs holding a .keep file, and runs touched in the last hour are never pruned.
"""
import argparse
import html
import json
import os
import shutil
import sys
import time
from pathlib import Path

DOWNLOADS = Path(__file__).resolve().parents[1] / "artifacts" / "runs"
KINDS = ("Ski-captures", "Ski-relief", "Ski-look", "Ski-trace")
RECENT_SECONDS = 3600


def setting(name: str, default: float) -> float:
    raw = os.environ.get(name, str(default))
    try:
        value = float(raw)
    except ValueError:
        raise SystemExit(f"{name} must be a number.")
    if value < 0:
        raise SystemExit(f"{name} must not be negative.")
    return value


def size(path: Path) -> int:
    total = 0
    for dirpath, _dirnames, filenames in os.walk(path):
        for name in filenames:
            try:
                stat = os.lstat(os.path.join(dirpath, name))
                # Allocated size where the host reports blocks; Windows has no st_blocks, so use the file size.
                total += stat.st_blocks * 512 if hasattr(stat, "st_blocks") else stat.st_size
            except OSError:
                pass
    return total


def runs(downloads: Path = DOWNLOADS) -> list[dict]:
    """Every run folder, newest first. Symlinks such as latest are not runs."""
    found = []
    for kind in KINDS:
        base = downloads / kind
        if not base.is_dir():
            continue
        for path in base.iterdir():
            if path.is_symlink() or not path.is_dir():
                continue
            found.append({"kind": kind, "path": path, "mtime": path.stat().st_mtime,
                          "bytes": size(path), "kept": (path / ".keep").exists()})
    return sorted(found, key=lambda run: run["mtime"], reverse=True)


def prune(downloads: Path = DOWNLOADS, keep: int | None = None, budget_gib: float | None = None,
          now: float | None = None) -> list[dict]:
    keep = int(setting("SKI_EVIDENCE_KEEP", 6)) if keep is None else keep
    budget = (setting("SKI_EVIDENCE_BUDGET_GIB", 3) if budget_gib is None else budget_gib) * 1024 ** 3
    now = time.time() if now is None else now
    every = runs(downloads)
    doomed, seen, total = [], {}, 0
    for run in every:
        seen[run["kind"]] = seen.get(run["kind"], 0) + 1
        protected = run["kept"] or now - run["mtime"] < RECENT_SECONDS
        if not protected and seen[run["kind"]] > keep:
            doomed.append(run)
            continue
        total += run["bytes"]
    # Over budget: drop the oldest unprotected runs across every kind.
    for run in reversed(every):
        if total <= budget:
            break
        if run in doomed or run["kept"] or now - run["mtime"] < RECENT_SECONDS:
            continue
        doomed.append(run)
        total -= run["bytes"]
    for run in doomed:
        shutil.rmtree(run["path"], ignore_errors=True)
    return doomed


def run_dir(kind: str, name: str, downloads: Path = DOWNLOADS) -> Path:
    """The default Downloads folder for a new run, after pruning old ones. The caller creates it."""
    if kind not in KINDS:
        raise ValueError(f"Unknown evidence kind {kind}")
    for run in prune(downloads):
        print(f"Pruned old review run {run['path']} ({run['bytes'] / 1024 ** 2:.0f} MiB)", file=sys.stderr)
    return downloads / kind / name


def write_runs_index(base: Path, heading: str, label: str, extra: tuple | None = None) -> None:
    """One page over every kept run, newest first, so runs from parallel worktrees are easy to find.
    extra is an optional (column, value from result.json) pair shown before the status."""
    rows = []
    for run in sorted((p for p in base.iterdir() if p.is_dir() and not p.is_symlink()), reverse=True):
        try:
            result = json.loads((run / 'result.json').read_text())
        except (OSError, ValueError):
            result = {}
        link = f'<a href="{html.escape(run.name)}/index.html">{html.escape(run.name)}</a>' if (run / 'index.html').exists() else html.escape(run.name)
        cell = f'<td>{extra[1](result)}</td>' if extra else ''
        rows.append(f'<tr><td>{link}</td><td>{html.escape(result.get("label", ""))}</td>'
                    f'{cell}<td>{html.escape(result.get("status", "running"))}</td></tr>')
    column = f'<th>{extra[0]}</th>' if extra else ''
    (base / 'index.html').write_text(
        f'<!doctype html><meta charset="utf-8"><title>Ski {heading.lower()}</title>'
        '<style>body{background:#1b2226;color:#eef0e6;font:14px system-ui;margin:24px}a{color:#9fd8cf}'
        f'td,th{{padding:4px 12px;text-align:left}}</style><h1>{heading}</h1>'
        f'<table><thead><tr><th>Run</th><th>{label}</th>{column}<th>Status</th></tr></thead>'
        f'<tbody>{"".join(rows)}</tbody></table>')


def link_latest(base: Path, output: Path) -> None:
    latest = base / 'latest'
    if latest.is_symlink() or not latest.exists():
        latest.unlink(missing_ok=True)
        try:
            latest.symlink_to(output.name)
        except OSError:
            pass  # Windows makes symlinks only for admins or in Developer Mode; readers fall back to newest_run()


def newest_run(base: Path) -> Path | None:
    """The newest run folder under a kind's base, for when no latest link could be made."""
    found = sorted((p for p in base.iterdir() if p.is_dir() and not p.is_symlink() and p.name[:1].isdigit()), reverse=True) if base.is_dir() else []
    return found[0] if found else None


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--prune", action="store_true", help="Apply the retention policy now")
    args = parser.parse_args(argv)
    if args.prune:
        removed = prune()
        freed = sum(run["bytes"] for run in removed)
        print(f"Pruned {len(removed)} runs, {freed / 1024 ** 2:.0f} MiB.")
    every = runs()
    for run in every:
        age = (time.time() - run["mtime"]) / 86400
        print(f"{run['bytes'] / 1024 ** 2:8.0f} MiB  {age:5.1f}d  {'keep ' if run['kept'] else ''}{run['path']}")
    total = sum(run["bytes"] for run in every)
    print(f"{len(every)} runs, {total / 1024 ** 3:.2f} GiB. Each kind keeps its newest "
          f"{int(setting('SKI_EVIDENCE_KEEP', 6))}; all kinds stay under "
          f"{setting('SKI_EVIDENCE_BUDGET_GIB', 3):g} GiB. Touch <run>/.keep to protect one.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
