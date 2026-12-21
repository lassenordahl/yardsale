#!/usr/bin/env python3
"""Observe one owned player startup; save logs and a verdict, then close only that process."""
import argparse
from datetime import datetime, timezone
import json
import math
from pathlib import Path
import re
import subprocess
import time

import build

ERROR = re.compile(r'\b\w*Exception\b|error CS\d+|\bERROR\b|\[Error\]|Shader error')


def smoke(player, output, seconds):
    if not math.isfinite(seconds) or seconds <= 0:
        raise ValueError('Observation seconds must be finite and positive')
    player, output = Path(player).resolve(), Path(output).resolve()
    output.mkdir(parents=True, exist_ok=False)
    log = output / 'player.log'
    started = time.monotonic()
    process = None
    identity = None
    report = {'result': 'failed', 'player': str(player), 'observationSeconds': seconds}
    try:
        import artifact_identity
        identity = artifact_identity.capture(player)
        report['artifactBefore'] = identity
        with (output / 'stdout.txt').open('w') as stdout:
            process = subprocess.Popen(
                [str(player), '-screen-fullscreen', '0', '-screen-width', '640',
                 '-screen-height', '480', '-logFile', str(log)],
                stdin=subprocess.DEVNULL, stdout=stdout, stderr=subprocess.STDOUT)
            report['ownedPid'] = process.pid
            deadline = time.monotonic() + seconds
            while time.monotonic() < deadline:
                if process.poll() is not None:
                    raise RuntimeError(f'Player exited during startup (code {process.returncode})')
                time.sleep(min(0.1, max(0, deadline - time.monotonic())))
            if process.poll() is not None:
                raise RuntimeError(f'Player exited during startup (code {process.returncode})')
            text = log.read_text(errors='replace') if log.exists() else ''
            report['bootMarker'] = '[Ski] Booted:' in text
            report['loggedErrors'] = [line for line in text.splitlines() if ERROR.search(line)][:20]
            if not report['bootMarker']:
                raise RuntimeError('Boot marker absent; inspect player.log and stdout.txt')
            if report['loggedErrors']:
                raise RuntimeError('Player logged errors; inspect player.log')
            report['result'] = 'passed'
    except (OSError, RuntimeError) as error:
        report['error'] = str(error)
    finally:
        build.stop(process)
        if identity is not None:
            try:
                report['artifactAfter'] = artifact_identity.capture(player)
                artifact_identity.require_same(identity, report['artifactAfter'])
            except (OSError, RuntimeError) as error:
                report.update(result='failed', error=str(error))
        report['wallSeconds'] = time.monotonic() - started
        (output / 'result.json').write_text(json.dumps(report, indent=2) + '\n')
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--player', type=Path, default=build.player_path(), help='Defaults to the last tools/dev build')
    parser.add_argument('--seconds', type=float, default=8)
    parser.add_argument('--output', type=Path)
    args = parser.parse_args()
    if not math.isfinite(args.seconds) or args.seconds <= 0:
        parser.error('--seconds must be finite and positive')
    stamp = datetime.now(timezone.utc).strftime('%Y%m%dT%H%M%S%fZ')
    output = args.output or build.ROOT / 'artifacts/player-startup' / stamp
    report = smoke(args.player, output, args.seconds)
    print(json.dumps({**report, 'evidence': str(output.resolve())}, indent=2))
    return int(report['result'] != 'passed')


if __name__ == '__main__':
    raise SystemExit(main())
