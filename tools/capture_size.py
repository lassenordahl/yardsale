"""Image sizes for capture tools: a light default for everyday rounds, and named sizes for when someone asks for more.

Standard library only. `parse('4k')` is (3840, 2160); `parse('1600x900')` is (1600, 900).
"""

DEFAULT = '720p'
NAMED = {
    '540p': (960, 540),
    '720p': (1280, 720),
    '1080p': (1920, 1080),
    '1440p': (2560, 1440),
    '4k': (3840, 2160),
}


def parse(text):
    """A named size or WIDTHxHEIGHT, as (width, height). Raises ValueError for anything else."""
    key = (text or DEFAULT).strip().lower()
    if key in NAMED:
        return NAMED[key]
    parts = key.split('x')
    if len(parts) == 2 and all(part.isdigit() for part in parts):
        width, height = int(parts[0]), int(parts[1])
        if 64 <= width <= 7680 and 64 <= height <= 4320:
            return width, height
    raise ValueError(f'Unknown size {text!r}: use one of {", ".join(NAMED)} or WIDTHxHEIGHT.')


def help_text():
    return (f'Image size: {", ".join(NAMED)} or WIDTHxHEIGHT. Defaults to {DEFAULT} so everyday rounds stay light; '
            'ask for 1080p or 4k only when someone wants the detail.')
