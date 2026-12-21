"""Content identity of a local built player. Does not infer source provenance."""
import hashlib
import os
from pathlib import Path
import time


def capture(executable):
    started = time.monotonic()
    executable = Path(executable).expanduser().absolute()
    if not executable.is_file() or not os.access(executable, os.X_OK):
        raise RuntimeError(f'Player is not an executable file: {executable}')
    root = next((p for p in executable.parents if p.suffix == '.app'), None)
    if root is None:
        root = executable.parent if (executable.parent / f'{executable.stem}_Data').is_dir() else executable
    paths = sorted(root.rglob('*')) if root.is_dir() else [root]
    digest, count, size = hashlib.sha256(), 0, 0
    for path in paths:
        relative = path.relative_to(root).as_posix() if root.is_dir() else path.name
        if path.is_symlink():
            # Internal links are covered by the link and its target within this tree.
            if root.is_file() or not path.resolve().is_relative_to(root.resolve()):
                raise RuntimeError(f'Artifact has an external symlink: {path}')
            digest.update(b'link\0' + relative.encode() + b'\0' + str(path.readlink()).encode() + b'\0')
            continue
        if not path.is_file():
            continue
        before = path.stat()
        with path.open('rb') as file:
            content_hash = hashlib.sha256()
            while chunk := file.read(1024 * 1024):
                content_hash.update(chunk)
            content = content_hash.digest()
        after = path.stat()
        if (before.st_ino, before.st_size, before.st_mtime_ns) != (after.st_ino, after.st_size, after.st_mtime_ns):
            raise RuntimeError(f'Artifact changed while hashing: {path}')
        digest.update(b'file\0' + relative.encode() + b'\0' + str(before.st_mode & 0o111).encode() + b'\0' + content)
        count += 1
        size += before.st_size
    return {'schemaVersion': 1, 'executable': str(executable), 'artifactRoot': str(root),
            'coverage': 'unity-player-tree' if root.is_dir() else 'executable-only',
            'sha256': digest.hexdigest(), 'fileCount': count, 'bytesHashed': size,
            'sourceProvenance': 'unknown', 'wallSeconds': time.monotonic() - started}


def require_same(before, after):
    if before['sha256'] != after['sha256'] or before['executable'] != after['executable']:
        raise RuntimeError('Built artifact changed since selection; rerun against an unchanged build')
