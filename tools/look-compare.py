#!/usr/bin/env python3
"""Stitch two lookbook runs into before|after sheets, one per subject, for judging a look round by round.

Shots pair by name without their number (`17-mountain-vista__shipping.png` matches `15-mountain-vista__shipping.png`),
so a run that gained or lost shots still lines up. --sheets picks the subjects: each sheet gathers the shots whose
name contains that dash-separated word, one row per shot. The default is one sheet per lookbook stage.
Sheets land in artifacts/runs/Ski-<topic>-compare/<name>/ with doc-sized copies of every shot under shots/,
ready for a field-notes page. These folders are not pruned; keep the lookbook run holding the baseline with
`touch <run>/.keep`.

With --across a,b,c and one run, the columns are that run's presets instead: one capture of several candidate
presets becomes one sheet per subject with the candidates side by side, the first column as the reference.
"""
import argparse
import json
import re
import sys
from pathlib import Path

DOWNLOADS = Path(__file__).resolve().parents[1] / "artifacts" / "runs"
SHOT = re.compile(r"^\d+-(?P<key>.+)__(?P<preset>[^_]+)\.png$")
BEFORE_INK, AFTER_INK, PAPER = (240, 200, 160), (150, 230, 190), (24, 26, 28)


def shot_key(filename, preset):
    """The shot's name without its lookbook number, or None for another preset or a non-shot file."""
    match = SHOT.match(filename)
    return match["key"] if match and match["preset"] == preset else None


def shots(folder, preset):
    found = {}
    for path in sorted(Path(folder).glob("*.png")):
        key = shot_key(path.name, preset)
        if key:
            found.setdefault(key, path)
    return found


def stages(folder):
    """Shot key to stage name, from the run's lookbook.json captions ("Vista across the land · mountain")."""
    try:
        listed = json.loads((Path(folder) / "lookbook.json").read_text())["shots"]
    except (OSError, ValueError, KeyError):
        return {}
    named = {}
    for shot in listed:
        key = re.sub(r"^\d+-", "", shot.get("name", ""))
        if " · " in shot.get("caption", ""):
            named[key] = shot["caption"].rsplit(" · ", 1)[1]
    return named


def group(keys, sheets=None, stage_of=None):
    """Sheet name to its ordered shot keys. A key joins every sheet whose word it contains."""
    grouped = {}
    for key in keys:
        if sheets:
            words = key.split("-")
            for sheet in sheets:
                if all(word in words for word in sheet.split("-")):
                    grouped.setdefault(sheet, []).append(key)
        else:
            stage = (stage_of or {}).get(key) or key.split("-")[0]
            grouped.setdefault(stage, []).append(key)
    return grouped


def label(folder):
    try:
        return json.loads((Path(folder) / "result.json").read_text())["label"]
    except (OSError, ValueError, KeyError):
        return Path(folder).name


def row_name(key, sheet):
    rest = [word for word in key.split("-") if word not in sheet.split("-")]
    return "-".join(rest) or key


def fit(draw, text, font, room):
    while len(text) > 1 and draw.textlength(text, font=font) > room:
        text = text[:-2] + "…"
    return text


def stitch(sheet, keys, columns, width, out):
    """columns: (title, shots) in order; the first is the reference and gets the before ink."""
    from PIL import Image, ImageDraw, ImageFont
    try:
        font = ImageFont.truetype("/System/Library/Fonts/Supplemental/Arial Bold.ttf", 26)
        small = ImageFont.truetype("/System/Library/Fonts/Supplemental/Arial.ttf", 20)
    except OSError:
        font = small = ImageFont.load_default()
    rows = []
    for key in keys:
        row = []
        for _, found in columns:
            image = Image.open(found[key]).convert("RGB") if key in found else Image.new("RGB", (width, width * 9 // 16), "gray")
            row.append(image.resize((width, round(image.height * width / image.width)), Image.LANCZOS))
        rows.append((key, row))
    height = 60 + sum(row[0].height + 10 for _, row in rows)
    page = Image.new("RGB", (width * len(columns) + 10 * (len(columns) - 1), height), PAPER)
    draw = ImageDraw.Draw(page)
    for index, (title, _) in enumerate(columns):
        heading = f"{sheet.upper()} · {title}" if index == 0 else title
        draw.text((index * (width + 10) + 12, 14), fit(draw, heading, font, width - 24), font=font,
                  fill=BEFORE_INK if index == 0 else AFTER_INK)
    y = 60
    for key, row in rows:
        for index, image in enumerate(row):
            page.paste(image, (index * (width + 10), y))
        name = row_name(key, sheet)
        draw.rectangle(draw.textbbox((10, y + 8), name, font=small), fill=PAPER, outline=PAPER, width=5)
        draw.text((10, y + 8), name, font=small, fill="white")
        y += row[0].height + 10
    page.save(out / f"{sheet}.jpg", quality=86)


def doc_copy(source, target, edge=1280):
    from PIL import Image
    image = Image.open(source).convert("RGB")
    image.thumbnail((edge, edge), Image.LANCZOS)
    image.save(target, quality=80)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("before", type=Path, help="Lookbook run folder for the before column")
    parser.add_argument("after", type=Path, nargs="?", help="Lookbook run folder for the after column; omit with --across")
    parser.add_argument("--topic", required=True, help="Study name, such as terrain or atmosphere")
    parser.add_argument("--name", required=True, help="Round name, such as r1 or final")
    parser.add_argument("--sheets", help="Comma-separated subjects, such as forest,mountain; defaults to one per stage")
    parser.add_argument("--preset", default="game", help="Shot suffix to compare (default: game; web captures use it too)")
    parser.add_argument("--across", help="Comma-separated presets of one run to set side by side, reference first")
    parser.add_argument("--width", type=int, default=900, help="Width of each column in pixels")
    parser.add_argument("--output", type=Path, help="Folder for the sheets (default: artifacts/runs/Ski-<topic>-compare/<name>)")
    args = parser.parse_args(argv)
    if not re.fullmatch(r"[a-z0-9][a-z0-9-]*", args.topic) or not re.fullmatch(r"[a-z0-9][a-z0-9._-]*", args.name):
        parser.error("--topic and --name take lowercase words joined by dashes")
    if args.across:
        if args.after:
            parser.error("--across compares presets within one run; pass a single run")
        presets = [word.strip() for word in args.across.split(",") if word.strip()]
        columns = [(preset, shots(args.before, preset)) for preset in presets]
        runs = [args.before]
    else:
        if not args.after:
            parser.error("pass a before and an after run, or one run with --across")
        titles = (label(args.before), label(args.after))
        columns = [(f"BEFORE · {titles[0]}", shots(args.before, args.preset)), (f"AFTER · {titles[1]}", shots(args.after, args.preset))]
        runs = [args.before, args.after]
    after = columns[-1][1]
    if not after:
        parser.error(f"No {columns[-1][0]} shots in {runs[-1]}")
    sheets = [word.strip() for word in args.sheets.split(",") if word.strip()] if args.sheets else None
    stage_of = {}
    for run in runs:
        stage_of.update(stages(run))
    grouped = group(sorted(after), sheets, stage_of)
    if not grouped:
        parser.error(f"No shot names contain any of {args.sheets}")
    out = args.output or DOWNLOADS / f"Ski-{args.topic}-compare" / args.name
    (out / "shots").mkdir(parents=True, exist_ok=True)
    reference = columns[0][1]
    for sheet, keys in grouped.items():
        stitch(sheet, keys, columns, args.width, out)
        missing = [key for key in keys if key not in reference]
        print(f"{out / (sheet + '.jpg')}: {len(keys)} rows" + (f", no {columns[0][0]} for {', '.join(missing)}" if missing else ""))
    names = presets if args.across else ["before", "after"]
    for key in sorted({key for keys in grouped.values() for key in keys}):
        for name, (_, found) in zip(names, columns):
            if key in found:
                doc_copy(found[key], out / "shots" / f"{name}-{key}.jpg")
    (out / "compare.json").write_text(json.dumps({
        "topic": args.topic, "name": args.name, "preset": args.preset, "across": names if args.across else None,
        "runs": [str(run) for run in runs], "columns": [title for title, _ in columns],
        "sheets": grouped}, indent=2) + "\n")
    return 0


if __name__ == "__main__":
    sys.exit(main())
