"""The dev host's platform layer: Unity, caches, locks, processes, and the player layout.

Ported from derailed's tools/host.py. macOS and Windows are supported (Host keeps the POSIX basics a Linux box
would share).
"""
import json
import os
import shutil
import subprocess
import sys
from pathlib import Path


def _silent(cmd, **kw):
    return subprocess.run(cmd, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, check=False, **kw)


def _sysctl_int(name):
    try:
        result = subprocess.run(["sysctl", "-n", name], capture_output=True, text=True, timeout=2)
        return int(result.stdout.strip()) if result.returncode == 0 else None
    except (OSError, ValueError, subprocess.TimeoutExpired):
        return None


def _ps_lines(fmt, timeout):
    try:
        listing = subprocess.run(["ps", "-axo", fmt], capture_output=True, text=True, timeout=timeout)
    except (OSError, subprocess.TimeoutExpired):
        return None
    return None if listing.returncode != 0 else listing.stdout.splitlines()


class Host:
    """POSIX behaviour. MacHost overrides only what differs."""

    name = "posix"
    player_target = "StandaloneLinux64"

    def cache_root(self) -> Path:
        return Path(os.environ.get("XDG_CACHE_HOME") or Path.home() / ".cache")

    def build_root(self) -> Path:
        override = os.environ.get("SKI_BUILD_ROOT")
        return Path(override) if override else self.cache_root()

    def clone_tree(self, source: Path, target: Path) -> None:
        subprocess.run(["cp", "-a", str(source), str(target)], check=True)

    def unity_cli(self) -> str | None:
        return shutil.which(os.environ.get("UNITY_CLI", "unity"))

    def editor_candidates(self, version: str) -> list[Path]:
        return [Path.home() / f"Unity/Hub/Editor/{version}/Editor/Unity"]

    def editor_binary(self, version: str) -> Path:
        override = os.environ.get("UNITY")
        if override:
            return Path(override)
        candidates = self.editor_candidates(version)
        return next((path for path in candidates if path.is_file()), candidates[0])

    def editor_path_argument(self, binary: Path) -> Path:
        return binary

    def editor_scripting(self, binary: Path) -> Path:
        return binary.parent / "Data"

    def editor_builtin_packages(self, binary: Path) -> Path:
        return self.editor_scripting(binary) / "Resources/PackageManager/BuiltInPackages"

    def exe(self, name: str) -> str:
        return name

    def bundled_mono(self, binary: Path) -> tuple[Path, Path]:
        base = self.editor_scripting(binary) / "MonoBleedingEdge"
        return base / "bin" / self.exe("mono"), base / "lib/mono/4.5/csc.exe"

    def player_bundle(self, player_dir: Path, name: str) -> Path:
        return player_dir / name

    def player_binary(self, bundle: Path) -> Path:
        return bundle / "Ski.x86_64"

    def player_build_output(self, bundle: Path) -> Path:
        return self.player_binary(bundle)

    def open(self, path) -> None:
        subprocess.run(["xdg-open", str(path)], check=False)

    def file_in_use(self, path: Path) -> bool:
        if not Path(path).exists():
            return False
        return subprocess.run(["lsof", str(path)], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL).returncode == 0

    def try_lock(self, handle) -> bool:
        import fcntl
        try:
            fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            return False
        return True

    def pid_alive(self, pid: int) -> bool:
        if pid <= 0:
            return False
        try:
            os.kill(pid, 0)
        except PermissionError:
            return True
        except OSError:
            return False
        return True

    def kill_tree(self, pid: int) -> None:
        """Kill pid and its descendants. Only call it on a process this tool started."""
        rows = self.processes() or []
        children = {}
        for child, parent, _name, _args in rows:
            children.setdefault(parent, []).append(child)
        descendants = []
        stack = list(children.get(pid, []))
        while stack:
            child = stack.pop()
            descendants.append(child)
            stack.extend(children.get(child, []))
        for descendant in reversed(descendants):
            _silent(["kill", "-9", str(descendant)])
        _silent(["kill", "-9", str(pid)])

    def processes(self) -> list[tuple[int, int, str, str]] | None:
        lines = _ps_lines("pid=,ppid=,args=", 5)
        if lines is None:
            return None
        rows = []
        for line in lines:
            fields = line.split(None, 2)
            if len(fields) == 3 and fields[0].isdigit() and fields[1].isdigit():
                rows.append((int(fields[0]), int(fields[1]), Path(fields[2].split()[0]).name, fields[2]))
        return rows

    def detached(self) -> dict:
        return {"start_new_session": True}

    def load_average(self) -> float | None:
        return os.getloadavg()[0]

    def unity_process_memory(self) -> list[int] | None:
        lines = _ps_lines("rss=,comm=", 2)
        if lines is None:
            return None
        sizes = []
        for line in lines:
            fields = line.strip().split(maxsplit=1)
            if len(fields) == 2 and Path(fields[1]).name == "Unity" and fields[0].isdigit():
                sizes.append(int(fields[0]) * 1024)
        return sizes

    def memory_pressure(self) -> int | None:
        return None


class MacHost(Host):
    name = "darwin"
    player_target = "StandaloneOSX"

    def cache_root(self) -> Path:
        return Path.home() / "Library/Caches"

    def clone_tree(self, source: Path, target: Path) -> None:
        subprocess.run(["cp", "-cR", str(source), str(target)], check=True)

    def unity_cli(self) -> str | None:
        installed = Path(os.environ.get("UNITY_CLI_HOME") or Path.home() / ".unity") / "bin/unity"
        return super().unity_cli() or (str(installed) if installed.is_file() else None)

    def editor_candidates(self, version: str) -> list[Path]:
        return [Path(f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity")]

    def editor_path_argument(self, binary: Path) -> Path:
        return binary.parents[2]

    def editor_scripting(self, binary: Path) -> Path:
        return binary.parents[1] / "Resources/Scripting"

    def editor_builtin_packages(self, binary: Path) -> Path:
        return self.editor_scripting(binary).parent / "PackageManager/BuiltInPackages"

    def player_bundle(self, player_dir: Path, name: str) -> Path:
        return player_dir / f"{name}.app"

    def player_binary(self, bundle: Path) -> Path:
        return bundle / "Contents/MacOS/Ski"

    def player_build_output(self, bundle: Path) -> Path:
        return bundle

    def open(self, path) -> None:
        subprocess.run(["open", str(path)], check=False)

    def memory_pressure(self) -> int | None:
        return _sysctl_int("kern.memorystatus_vm_pressure_level")


class WindowsHost(Host):
    """Windows: Unity's own layout (Editor/Unity.exe beside Editor/Data), a StandaloneWindows64 player."""

    name = "win32"
    player_target = "StandaloneWindows64"

    def cache_root(self) -> Path:
        return Path(os.environ.get("LOCALAPPDATA") or Path.home() / "AppData/Local")

    def clone_tree(self, source: Path, target: Path) -> None:
        shutil.copytree(source, target, symlinks=True, ignore=shutil.ignore_patterns("EditorInstance.json"))

    def unity_cli(self) -> str | None:
        hub_copy = self.cache_root() / "Unity/bin/unity.exe"
        return super().unity_cli() or (str(hub_copy) if hub_copy.is_file() else None)

    def editor_candidates(self, version: str) -> list[Path]:
        roots = []
        settings = Path(os.environ.get("APPDATA") or Path.home() / "AppData/Roaming") / "UnityHub/secondaryInstallPath.json"
        try:
            custom = json.loads(settings.read_text(encoding="utf-8"))
        except (OSError, ValueError):
            custom = None
        if isinstance(custom, str) and custom:
            roots.append(Path(custom))
        roots.append(Path(os.environ.get("ProgramFiles") or "C:/Program Files") / "Unity/Hub/Editor")
        return [root / version / "Editor/Unity.exe" for root in roots]

    def exe(self, name: str) -> str:
        return name + ".exe"

    def player_binary(self, bundle: Path) -> Path:
        return bundle / "Ski.exe"

    def open(self, path) -> None:
        os.startfile(str(path))  # noqa: S606

    def file_in_use(self, path: Path) -> bool:
        try:
            handle = os.open(path, os.O_RDWR | getattr(os, "O_BINARY", 0))
        except PermissionError:
            return True
        except OSError:
            return False
        os.close(handle)
        return False

    def try_lock(self, handle) -> bool:
        import msvcrt
        try:
            msvcrt.locking(handle.fileno(), msvcrt.LK_NBLCK, 1)
        except OSError:
            return False
        return True

    def pid_alive(self, pid: int) -> bool:
        # Never os.kill(pid, 0) here: on Windows it terminates the process.
        if pid <= 0:
            return False
        import ctypes
        kernel32 = ctypes.windll.kernel32
        handle = kernel32.OpenProcess(0x1000, False, pid)
        if not handle:
            return False
        try:
            code = ctypes.c_ulong()
            return bool(kernel32.GetExitCodeProcess(handle, ctypes.byref(code))) and code.value == 259
        finally:
            kernel32.CloseHandle(handle)

    def kill_tree(self, pid: int) -> None:
        """Kill pid and its descendants. Only call it on a process this tool started."""
        _silent(["taskkill", "/F", "/T", "/PID", str(pid)])

    def processes(self) -> list[tuple[int, int, str, str]] | None:
        command = ("Get-CimInstance Win32_Process | Select-Object ProcessId,ParentProcessId,Name,CommandLine "
                   "| ConvertTo-Json -Compress")
        try:
            listing = subprocess.run(["powershell", "-NoProfile", "-Command", command], capture_output=True, text=True, timeout=30)
            rows = json.loads(listing.stdout or "[]")
        except (OSError, subprocess.TimeoutExpired, ValueError):
            return None
        rows = [rows] if isinstance(rows, dict) else rows
        return [(int(r["ProcessId"]), int(r["ParentProcessId"] or 0), r["Name"] or "", r["CommandLine"] or "") for r in rows]

    def detached(self) -> dict:
        return {"creationflags": 0x8 | 0x200}  # DETACHED_PROCESS | CREATE_NEW_PROCESS_GROUP

    def load_average(self) -> float | None:
        return None

    def unity_process_memory(self) -> list[int] | None:
        try:
            listing = subprocess.run(["tasklist", "/FO", "CSV", "/NH", "/FI", "IMAGENAME eq Unity.exe"],
                                     capture_output=True, text=True, timeout=5)
        except (OSError, subprocess.TimeoutExpired):
            return None
        if listing.returncode != 0:
            return None
        sizes = []
        for line in listing.stdout.splitlines():
            fields = [field.strip('"') for field in line.split('","')]
            if len(fields) >= 5 and fields[0] == "Unity.exe":
                sizes.append(int("".join(ch for ch in fields[4] if ch.isdigit()) or 0) * 1024)
        return sizes


def detect() -> Host:
    if sys.platform == "darwin":
        return MacHost()
    if sys.platform == "win32":
        return WindowsHost()
    return Host()


HOST = detect()


if __name__ == "__main__":
    if sys.argv[1:2] == ["editor-binary"] and len(sys.argv) == 3:
        print(HOST.editor_binary(sys.argv[2]))
        raise SystemExit(0)
    print("usage: host.py editor-binary <unity-version>", file=sys.stderr)
    raise SystemExit(2)
