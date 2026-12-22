#!/usr/bin/env python3
"""Build the host's player (macOS, or Windows 64-bit on Windows) without a second Editor on unity/.

The build runs in a cache clone (<cache>/ski-play/project; ~/Library/Caches on a Mac, %LOCALAPPDATA% on Windows,
SKI_BUILD_ROOT overrides): Assets, Packages and ProjectSettings are synced
into it, tools/playable/SidePlayBuild.cs is added, and Unity builds there in batch mode, so an open Editor on unity/ is
never touched. A fingerprint of the three source folders skips the build when nothing changed (--force builds anyway).
The player lands at <cache>/ski-play/player/Ski.app, or player/Ski/Ski.exe on Windows (tools/build.py --path prints it).

`--target ios` (tools/dev build ios) exports the iPhone's Xcode project instead, from its own cache clone
(<cache>/ski-ios: switching a Library to iOS reimports everything, so the host's clone is left alone), to
<cache>/ski-ios/xcode. It needs the Editor's iOS Build Support module (Unity Hub, Installs, Add modules); Xcode and
the Apple signing happen on a Mac afterwards (docs/ios.md).
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import plistlib
import shutil
import subprocess
import sys
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import host  # noqa: E402

RECIPE = "3"
SOURCE_DIRS = ("Assets", "Packages", "ProjectSettings")
ROOT = Path(__file__).resolve().parents[1]
SHARED = ROOT / "unity"
PLAY_CACHE = host.HOST.build_root() / "ski-play"
SIDE_SCRIPT = ROOT / "tools/playable/SidePlayBuild.cs"
SIDE_TARGET = "Assets/SkiSideBuild/Editor/SidePlayBuild.cs"
TIMEOUT = 3600


def _digest(path: Path) -> bytes:
    return hashlib.blake2b(path.read_bytes(), digest_size=16).digest()


def snapshot(root: Path) -> dict[str, bytes]:
    found = {}
    for folder in SOURCE_DIRS:
        base = root / folder
        for path in sorted(base.rglob("*")) if base.exists() else []:
            if path.is_file() and not path.name.startswith(".") and "SkiSideBuild" not in path.parts:
                found[path.relative_to(root).as_posix()] = _digest(path)
    return found


def fingerprint(parts: dict[str, bytes]) -> str:
    digest = hashlib.blake2b()
    digest.update(f"recipe={RECIPE} target={host.HOST.player_target}\n".encode() + SIDE_SCRIPT.read_bytes())
    for rel in sorted(parts):
        digest.update(rel.encode() + b"\0" + parts[rel] + b"\0")
    return digest.hexdigest()


def sync_tree(src: Path, dst: Path, snap: dict[str, bytes]) -> int:
    """Make dst's source folders equal src's (dst keeps its Library). Returns how many files changed."""
    changed = 0
    for rel, digest in snap.items():
        target = dst / rel
        if target.is_file() and _digest(target) == digest:
            continue
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(src / rel, target)
        changed += 1
    for folder in SOURCE_DIRS:
        for path in list((dst / folder).rglob("*")) if (dst / folder).exists() else []:
            rel = path.relative_to(dst).as_posix()
            if path.is_file() and rel not in snap and "SkiSideBuild" not in path.parts:
                path.unlink()
                changed += 1
    return changed


def editor_version(project: Path) -> str:
    for line in (project / "ProjectSettings/ProjectVersion.txt").read_text().splitlines():
        if line.startswith("m_EditorVersion: "):
            return line.split(": ", 1)[1]
    raise RuntimeError("No m_EditorVersion in ProjectVersion.txt")


def player_bundle(name: str = "Ski", player_dir: Path | None = None) -> Path:
    return host.HOST.player_bundle(player_dir or PLAY_CACHE / "player", name)


def bundle_binary(bundle: Path) -> Path:
    return host.HOST.player_binary(bundle)


def player_path() -> Path:
    return bundle_binary(player_bundle())


def stop(process: subprocess.Popen | None, timeout: float = 5) -> None:
    """Stop a process this tool started (never any other)."""
    if process is None or process.poll() is not None:
        return
    process.terminate()
    try:
        process.wait(timeout=timeout)
    except subprocess.TimeoutExpired:
        process.kill()
        process.wait(timeout=timeout)


def capture_player(argv: list[str], *, timeout: float) -> int:
    process = subprocess.Popen(argv, cwd=ROOT, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.STDOUT)
    try:
        return process.wait(timeout=timeout)
    except subprocess.TimeoutExpired:
        return 124
    finally:
        stop(process)


def run_unity(clone: Path, log: Path, env: dict, build_target: str | None = None) -> int:
    cli = host.HOST.unity_cli()
    if cli is None:
        raise SystemExit("Unity CLI not found (expected ~/.unity/bin/unity, or %LOCALAPPDATA%/Unity/bin/unity.exe on Windows).")
    binary = host.HOST.editor_binary(editor_version(clone))
    argv = [cli, "--non-interactive", "run", str(clone), "--editor-path", str(host.HOST.editor_path_argument(binary)),
            "--log-file", str(log), "--no-tail", "--timeout", str(TIMEOUT),
            "--", *(["-buildTarget", build_target] if build_target else []), "-executeMethod", "SidePlayBuild.Build"]
    process = subprocess.Popen(argv, env=env, stdout=subprocess.DEVNULL, stderr=subprocess.STDOUT)
    lock = clone / "Temp/UnityLockfile"
    gone = None
    try:
        while process.poll() is None:
            # The Unity CLI can wait on a shared Licensing Client after the Editor has quit: stop our own CLI then.
            if log.exists() and "Side play build" in log.read_text(errors="replace") and not host.HOST.file_in_use(lock):
                gone = gone or time.monotonic()
                if time.monotonic() - gone > 10:
                    stop(process)
                    break
            time.sleep(1)
    finally:
        stop(process)
    text = log.read_text(errors="replace") if log.exists() else ""
    return 0 if "Side play build Succeeded" in text else (process.returncode or 1)


def print_log_errors(log: Path) -> None:
    if log.exists():
        lines = [line for line in log.read_text(errors="replace").splitlines()
                 if "error CS" in line or "Build Failed" in line or "Exception" in line]
        for line in sorted(set(lines))[:20]:
            print(line)
    print(f"See {log}")


IOS_CACHE = host.HOST.build_root() / "ski-ios"


def finish_ios_plist(xcode: Path, build_number: str | None = None) -> None:
    """What the App Store asks of Info.plist that Unity has no setting for, and the upload's build number."""
    path = xcode / "Info.plist"
    info = plistlib.loads(path.read_bytes())
    # No encryption of our own (the game has no networking at all): skips the export question on every upload.
    info["ITSAppUsesNonExemptEncryption"] = False
    info["LSApplicationCategoryType"] = "public.app-category.sports-games"
    if build_number:
        info["CFBundleVersion"] = build_number
    path.write_bytes(plistlib.dumps(info, sort_keys=False))


def ios_support(binary: Path) -> Path | None:
    """The Editor's iOS Build Support module, or None when it is not installed."""
    candidates = [binary.parent / "Data/PlaybackEngines/iOSSupport",  # Windows and Linux
                  binary.parents[3] / "PlaybackEngines/iOSSupport" if len(binary.parents) > 3 else None,  # macOS: next to Unity.app
                  binary.parents[1] / "PlaybackEngines/iOSSupport"]
    return next((c for c in candidates if c is not None and c.is_dir()), None)


def build_ios(force: bool = False, simulator: bool = False) -> int:
    """Export the Xcode project for the iPhone (IL2CPP, ARM64, Metal; the settings live in ProjectSettings)."""
    binary = host.HOST.editor_binary(editor_version(SHARED))
    if ios_support(binary) is None:
        print(f"No iOS Build Support module beside {binary}. Install it in Unity Hub (Installs, the gear, Add modules, "
              "iOS Build Support) and run tools/dev build ios again. See docs/ios.md.", file=sys.stderr)
        return 2
    IOS_CACHE.mkdir(parents=True, exist_ok=True)
    clone, record_path, xcode = IOS_CACHE / "project", IOS_CACHE / "record.json", IOS_CACHE / "xcode"
    if simulator:
        record_path, xcode = IOS_CACHE / "record-simulator.json", IOS_CACHE / "xcode-simulator"
    with (IOS_CACHE / "build.lock").open("w") as guard:
        if not host.HOST.try_lock(guard):
            print("Another build owns the iOS cache; leaving it alone.", file=sys.stderr)
            return 2
        snap = snapshot(SHARED)
        digest = hashlib.blake2b()
        digest.update(f"ios{' simulator' if simulator else ''} {fingerprint(snap)}".encode())
        current = digest.hexdigest()
        record = json.loads(record_path.read_text()) if record_path.exists() else None
        if not force and record and record.get("fingerprint") == current and (xcode / "Unity-iPhone.xcodeproj").is_dir():
            print(f"Xcode project is current ({current[:12]}); skipped the export. {xcode}")
            return 0
        changed = sync_tree(SHARED, clone, snap)
        side = clone / SIDE_TARGET
        side.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(SIDE_SCRIPT, side)
        print(f"Synced {changed} changed file(s) into {clone}; the first export imports every asset for iOS (minutes).", flush=True)
        log = ROOT / "artifacts/logs" / f"build-ios-{time.strftime('%Y%m%d-%H%M%S')}.log"
        log.parent.mkdir(parents=True, exist_ok=True)
        started = time.monotonic()
        env = dict(os.environ, SKI_PLAYER=str(xcode), SKI_BUILD_TARGET="iOS", SKI_IOS_SIMULATOR="1" if simulator else "0")
        code = run_unity(clone, log, env, build_target="iOS")
        if code != 0 or not (xcode / "Unity-iPhone.xcodeproj").is_dir():
            print(f"iOS export failed (exit {code}).")
            print_log_errors(log)
            return 1
        finish_ios_plist(xcode)
        record_path.write_text(json.dumps({"fingerprint": current, "builtUtc": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
                                           "seconds": round(time.monotonic() - started, 1), "log": str(log)}, indent=2) + "\n")
        print(f"Exported the Xcode project to {xcode} in {time.monotonic() - started:.0f} s.")
        print(f"Next (docs/ios.md): open {xcode / 'Unity-iPhone.xcodeproj'}, pick your team under Signing & Capabilities, "
              "choose the iPhone and press Run.")
        return 0


def build(force: bool = False) -> int:
    PLAY_CACHE.mkdir(parents=True, exist_ok=True)
    clone, record_path = PLAY_CACHE / "project", PLAY_CACHE / "record.json"
    with (PLAY_CACHE / "build.lock").open("w") as guard:
        if not host.HOST.try_lock(guard):
            print("Another build owns the cache; leaving it alone.", file=sys.stderr)
            return 2
        snap = snapshot(SHARED)
        current = fingerprint(snap)
        record = json.loads(record_path.read_text()) if record_path.exists() else None
        player = player_bundle()
        if not force and record and record.get("fingerprint") == current and player.is_dir():
            print(f"Player is current ({current[:12]}); skipped the build. {player}")
            return 0
        if not (clone / "Library").exists() and (SHARED / "Library").exists():
            clone.mkdir(parents=True, exist_ok=True)
            print("Seeding the cache clone's Library from unity/Library (copy-on-write).", flush=True)
            host.HOST.clone_tree(SHARED / "Library", clone / "Library")
            for stale in ("EditorInstance.json", "ArtifactDB-lock"):
                (clone / "Library" / stale).unlink(missing_ok=True)
        changed = sync_tree(SHARED, clone, snap)
        side = clone / SIDE_TARGET
        side.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(SIDE_SCRIPT, side)
        print(f"Synced {changed} changed file(s) into {clone}.", flush=True)
        staging = player_bundle("staging")
        shutil.rmtree(staging, ignore_errors=True)
        log = ROOT / "artifacts/logs" / f"build-{time.strftime('%Y%m%d-%H%M%S')}.log"
        log.parent.mkdir(parents=True, exist_ok=True)
        started = time.monotonic()
        env = dict(os.environ, SKI_PLAYER=str(host.HOST.player_build_output(staging)), SKI_BUILD_TARGET=host.HOST.player_target)
        code = run_unity(clone, log, env)
        if code != 0 or not staging.exists():
            print(f"Build failed (exit {code}).")
            print_log_errors(log)
            return 1
        shutil.rmtree(player, ignore_errors=True)
        staging.rename(player)
        record_path.write_text(json.dumps({"fingerprint": current, "builtUtc": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
                                           "seconds": round(time.monotonic() - started, 1), "log": str(log)}, indent=2) + "\n")
        print(f"Built {player} in {time.monotonic() - started:.0f} s.")
        return 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--force", action="store_true", help="Build even when the fingerprint is unchanged")
    parser.add_argument("--path", action="store_true", help="Print the player executable path and exit")
    parser.add_argument("--target", choices=("host", "ios"), default="host",
                        help="host: this machine's player (default); ios: the iPhone's Xcode project (needs the iOS module)")
    parser.add_argument("--simulator", action="store_true", help="With --target ios: the project for the iOS Simulator, in xcode-simulator")
    args = parser.parse_args()
    if args.target == "ios":
        if args.path:
            print(IOS_CACHE / ("xcode-simulator" if args.simulator else "xcode"))
            return 0
        return build_ios(args.force, args.simulator)
    if args.path:
        print(player_path())
        return 0
    return build(args.force)


if __name__ == "__main__":
    raise SystemExit(main())
