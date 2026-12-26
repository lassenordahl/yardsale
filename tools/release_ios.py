#!/usr/bin/env python3
"""Check, archive and upload the iPhone build (docs/app-store.md).

  tools/dev release ios --check    what is ready and what is missing; changes nothing
  tools/dev release ios            export from Unity, archive in Xcode, leave a signed .ipa in <cache>/ski-ios/ipa
  tools/dev release ios --upload   the same, and send it to App Store Connect (TestFlight sees it after processing)

Signing is Xcode's automatic signing with the Apple account signed in under Xcode's Settings, Accounts. The team id is
read from SKI_APPLE_TEAM_ID or ~/.config/yardsale/apple-team-id, never from this public repo. With an App Store Connect
API key in ~/.config/yardsale (AuthKey_<key id>.p8, and the issuer id in apple-issuer-id) Xcode uses that instead of the
signed-in account, so an upload needs nobody at the Mac.
"""
from __future__ import annotations

import argparse
import os
import plistlib
import re
import shutil
import struct
import subprocess
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import build  # noqa: E402

ROOT = build.ROOT
ASSETS = ROOT / "unity/Assets"
ICON = ASSETS / "Ski/Settings/AppIcon.png"
TEAM_FILE = Path.home() / ".config/yardsale/apple-team-id"
ISSUER_FILE = TEAM_FILE.with_name("apple-issuer-id")
XCODE = Path("/Applications/Xcode.app/Contents/Developer")
MIN_SDK = 26  # App Store Connect, since April 28, 2026
FREE_GB = 15
# Real makers' and athletes' names the web prototype used; none may ship (App Review guideline 5.2).
BRANDS = re.compile(r"red ?bull|\bHEAD (WCR|worldcup)|nordica|enforcer (94|100)|\batomic bent|chetler|ligety|markus eder|youtube\.com", re.I)


def environment() -> dict:
    """Xcode's tools whatever xcode-select points at (changing that needs sudo)."""
    env = dict(os.environ)
    if "DEVELOPER_DIR" not in env and XCODE.is_dir():
        env["DEVELOPER_DIR"] = str(XCODE)
    return env


def output(*argv: str) -> str:
    try:
        done = subprocess.run(argv, env=environment(), capture_output=True, text=True, timeout=120)
    except (FileNotFoundError, subprocess.TimeoutExpired):
        return ""
    return done.stdout.strip() if done.returncode == 0 else ""


def team_id() -> str:
    value = os.environ.get("SKI_APPLE_TEAM_ID", "")
    if not value and TEAM_FILE.is_file():
        value = TEAM_FILE.read_text()
    return value.strip()


def key_arguments() -> list[str]:
    """xcodebuild's sign-in by API key, or none to use the account in Xcode. Only the key's path is passed on."""
    keys = sorted(TEAM_FILE.parent.glob("AuthKey_*.p8"))
    if not keys or not ISSUER_FILE.is_file():
        return []
    return ["-authenticationKeyPath", str(keys[-1]), "-authenticationKeyID", keys[-1].stem.removeprefix("AuthKey_"),
            "-authenticationKeyIssuerID", ISSUER_FILE.read_text().strip()]


def branded() -> list[str]:
    """Shipped files that name a real brand: the data files, the shaders and the strings in the code."""
    found = []
    for path in sorted(ASSETS.rglob("*")):
        if path.suffix not in (".json", ".cs", ".shader", ".hlsl", ".uss") or "Tests" in path.parts:
            continue
        text = path.read_text(errors="replace")
        if path.suffix == ".cs":
            text = "\n".join(re.findall(r'"(?:[^"\\\n]|\\.)*"', text))
        if BRANDS.search(text):
            found.append(path.relative_to(ROOT).as_posix())
    return found


def icon_problem() -> str:
    if not ICON.is_file():
        return "missing"
    width, height, _, colour = struct.unpack(">IIBB", ICON.read_bytes()[16:26])
    if (width, height) != (1024, 1024):
        return f"{width}x{height}, not 1024x1024"
    return "has an alpha channel" if colour in (4, 6) else ""


def privacy_url() -> str:
    source = (ASSETS / "Ski/Game/Play/SkiHud.cs").read_text()
    return re.search(r'PrivacyPolicyUrl = "([^"]+)"', source).group(1)


def privacy_page_problem(url: str) -> str:
    request = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0"})
    try:
        with urllib.request.urlopen(request, timeout=15) as answer:
            text = answer.read(200_000).decode(errors="replace")
    except (urllib.error.URLError, TimeoutError, OSError) as error:
        return str(error)
    # A site that answers every address with its home page would pass a status check.
    return "" if "privacy policy" in text.lower() else "answers, but not with the privacy policy"


def tracks_problem(url: str) -> str:
    """The game sends runs once it has addresses, and the published policy must not still say that it sends nothing."""
    source = (ASSETS / "Ski/Game/World/TracksLink.cs").read_text()
    if re.search(r'Mountain = "", Service = ""', source):
        return ""
    request = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0"})
    try:
        with urllib.request.urlopen(request, timeout=15) as answer:
            text = answer.read(200_000).decode(errors="replace")
    except (urllib.error.URLError, TimeoutError, OSError) as error:
        return str(error)
    return "the published privacy policy says that nothing is sent" if "does not collect, send or share" in text else ""


def checks() -> list[tuple[str, bool, str]]:
    """(what, ready, how to fix it)."""
    version = re.search(r"Xcode (\S+)", output("xcodebuild", "-version"))
    sdk = output("xcrun", "--sdk", "iphoneos", "--show-sdk-version")
    team = team_id()
    names, icon, url = branded(), icon_problem(), privacy_url()
    page, tracks = privacy_page_problem(url), tracks_problem(url)
    free = shutil.disk_usage(Path.home()).free / 1e9
    binary = build.host.HOST.editor_binary(build.editor_version(build.SHARED))
    dirty = output("git", "-C", str(ROOT), "status", "--porcelain")
    return [
        ("Unity's iOS module", build.ios_support(binary) is not None, "Unity Hub, Installs, Add modules, iOS Build Support"),
        (f"Xcode {version.group(1) if version else 'not found'}, iOS SDK {sdk or 'not found'}",
         bool(sdk) and int(sdk.split(".")[0]) >= MIN_SDK, f"the App Store takes builds from Xcode {MIN_SDK} or later only"),
        ("Xcode's first-launch setup", subprocess.run(["xcodebuild", "-checkFirstLaunchStatus"], env=environment(),
                                                    capture_output=True).returncode == 0 if version else False,
         "open Xcode once, accept the licence and let it install its components (the iOS platform too)"),
        (f"{free:.0f} GB free", free >= FREE_GB, f"an archive wants about {FREE_GB} GB"),
        ("Apple team id", bool(re.fullmatch(r"[A-Z0-9]{10}", team)),
         f"developer.apple.com/account, Membership details; write the 10 characters into {TEAM_FILE}"),
        ("App icon", not icon, f"{ICON.relative_to(ROOT)}: {icon} (tools/assets/app_icon.py draws it)"),
        ("No real brands in the build", not names, ", ".join(names)),
        (f"Privacy policy at {url}", not page, f"publish docs/store/privacy.html there ({page})"),
        ("Shared tracks and the privacy policy agree", not tracks, f"docs/shared-tracks.md, Before it goes live ({tracks})"),
        ("Everything committed", not dirty, "commit first, so the build can be made again"),
    ]


def report(rows: list[tuple[str, bool, str]]) -> bool:
    for what, ready, fix in rows:
        print(f"  ok       {what}" if ready else f"  MISSING  {what}: {fix}")
    missing = sum(not ready for _, ready, _ in rows)
    print("  Signs in with the App Store Connect API key." if key_arguments() else
          "  Signs in with the account in Xcode (no API key in ~/.config/yardsale).")
    print("Ready to archive." if not missing else f"{missing} thing(s) missing. docs/app-store.md has the steps.")
    return not missing


def run(argv: list[str], log: Path) -> int:
    with log.open("wb") as out:
        code = subprocess.run(argv, env=environment(), stdout=out, stderr=subprocess.STDOUT).returncode
    if code:
        lines = [line for line in log.read_text(errors="replace").splitlines() if "error" in line.lower()]
        print("\n".join(dict.fromkeys(lines[-20:])))
        print(f"{argv[0]} failed (exit {code}). See {log}")
    return code


def release(upload: bool) -> int:
    if build.build_ios():
        return 1
    xcode = build.IOS_CACHE / "xcode"
    number = time.strftime("%Y%m%d%H%M", time.gmtime())  # every upload needs a higher one
    build.finish_ios_plist(xcode, number)
    archive, ipa = build.IOS_CACHE / "Yardsale.xcarchive", build.IOS_CACHE / "ipa"
    logs = ROOT / "artifacts/logs"
    logs.mkdir(parents=True, exist_ok=True)
    team = team_id()
    shutil.rmtree(archive, ignore_errors=True)
    print(f"Archiving build {number}; IL2CPP compiles for a while.", flush=True)
    if run(["xcodebuild", "-project", str(xcode / "Unity-iPhone.xcodeproj"), "-scheme", "Unity-iPhone", "-configuration", "Release",
            "-destination", "generic/platform=iOS", "-archivePath", str(archive), "-allowProvisioningUpdates", *key_arguments(),
            f"DEVELOPMENT_TEAM={team}", "archive"], logs / f"archive-ios-{number}.log"):
        return 1
    options = build.IOS_CACHE / "ExportOptions.plist"
    options.write_bytes(plistlib.dumps({"method": "app-store-connect", "destination": "upload" if upload else "export", "teamID": team,
                                        "signingStyle": "automatic", "uploadSymbols": True, "manageAppVersionAndBuildNumber": False}))
    shutil.rmtree(ipa, ignore_errors=True)
    if run(["xcodebuild", "-exportArchive", "-archivePath", str(archive), "-exportPath", str(ipa), "-exportOptionsPlist", str(options),
            "-allowProvisioningUpdates", *key_arguments()], logs / f"export-ios-{number}.log"):
        return 1
    print(f"Uploaded build {number}. App Store Connect, TestFlight shows it once processed." if upload
          else f"Signed build {number} in {ipa}. Add --upload to send it.")
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--check", action="store_true", help="Only report what is ready and what is missing")
    parser.add_argument("--upload", action="store_true", help="Send the build to App Store Connect")
    args = parser.parse_args()
    ready = report(checks())
    if args.check or not ready:
        return 0 if ready else 1
    return release(args.upload)


if __name__ == "__main__":
    raise SystemExit(main())
