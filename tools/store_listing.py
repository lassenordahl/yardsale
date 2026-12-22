#!/usr/bin/env python3
"""Check docs/store/listing.md against App Store Connect's length limits."""
import re
from pathlib import Path

LISTING = Path(__file__).resolve().parents[1] / "docs/store/listing.md"
LIMITS = {"Name": 30, "Subtitle": 30, "Promotional text": 170, "Keywords": 100, "Description": 4000, "What's new": 4000, "App Review notes": 4000}


def main():
    parts = re.split(r"^## (.+)$", LISTING.read_text(), flags=re.M)
    fields = {name: body.strip() for name, body in zip(parts[1::2], parts[2::2])}
    bad = [name for name, limit in LIMITS.items() if not 0 < len(fields.get(name, "")) <= limit]
    for name, limit in LIMITS.items():
        print(f"{'TOO LONG' if name in bad else 'ok':8} {name}: {len(fields.get(name, ''))} of {limit}")
    return 1 if bad else 0


if __name__ == "__main__":
    raise SystemExit(main())
