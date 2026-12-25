#!/usr/bin/env python3
"""Draw the game's icons: art/icons/<name>.svg, and the pictures of them the HUD shows
(unity/Assets/Ski/Game/Resources/UI/Icons/<name>.png).

    tools/assets/icons.py            # writes both; the pictures need macOS (AppKit draws the SVG)
    tools/assets/icons.py --sheet F  # also a sheet of all of them, big and at the size they are played at

One family: a 64-unit square, a thick dark line with round corners round flat colour, one light and one shade. The line
is what lets an icon sit on snow, rock or a see-through sign.
"""
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SVG, PNG = ROOT / "art/icons", ROOT / "unity/Assets/Ski/Game/Resources/UI/Icons"
INK, SNOW, SHADE, ICE, RED, RUST, GOLD, TEAL, GREEN, PINE, PLUM, LILAC, ORANGE, STEEL, ROCK = (
    "#14202c", "#fffdf6", "#b9cdea", "#7fc4ee", "#e5492a", "#a92f16", "#ffc62e", "#1f7f92", "#46a35f", "#1f6040", "#6b3f96", "#b48be0", "#f08a2c", "#8b98a8", "#8a7466")


def line(d, color, wide=3.2, edge=3):
    """A coloured line with the family's dark edge."""
    return (f'<path d="{d}" fill="none" stroke="{INK}" stroke-width="{wide + 2 * edge}"/>'
            f'<path d="{d}" fill="none" stroke="{color}" stroke-width="{wide}"/>')


def flat(d, color, opacity=1):
    return f'<path d="{d}" fill="{color}" stroke="none" opacity="{opacity}"/>'


def ski(x, y, turn, body, stripe, long=1.0):
    """A ski from above: a round tip with its colour on it, a little waist, a tail cut square, a boot's binding."""
    t, w, q = 29 * long, 5.4, 4.3
    return f'''<g transform="translate({x} {y}) rotate({turn})">
<path d="M{-w + .4} {t} L{-q} {t * .25} L{-q} {-t * .25} L{-w} {-t * .72} C{-w} {-t * .92} -2.6 {-t} 0 {-t} C2.6 {-t} {w} {-t * .92} {w} {-t * .72} L{q} {-t * .25} L{q} {t * .25} L{w - .4} {t}Z" fill="{body}"/>
<path d="M{-w + 1.5} {-t * .70} C{-w + 1.6} {-t * .86} -1.6 {-t + 1.5} 0 {-t + 1.5} C1.6 {-t + 1.5} {w - 1.6} {-t * .86} {w - 1.5} {-t * .70} L{q - 1} {-t * .52} L{-q + 1} {-t * .52}Z" fill="{stripe}" stroke="none"/>
<path d="M{-q + 1.1} {t * .56} H{q - 1.1} L{w - 1.8} {t * .74} H{-w + 1.8}Z" fill="{stripe}" stroke="none"/>
<rect x="-2" y="{-t * .2}" width="4" height="{t * .42}" rx="1.6" fill="{INK}" stroke="none"/>
</g>'''


def snowbank(top, y=58):
    return f'<path d="{top} L58 {y} Q32 {y + 3} 6 {y}Z" fill="{SNOW}"/>'


ICONS = {
    # --- what the buttons do ---
    # An avalanche transceiver: its screen with the arrow to follow, its strap, its signal going out.
    "beacon": f'''{line("M50 12 Q58 20 55 31", GOLD, 3)}{line("M14 12 Q6 20 9 31", GOLD, 3)}
<path d="M24 14 Q24 5 32 5 Q40 5 40 14" fill="none" stroke-width="4.6"/>
<rect x="17" y="12" width="30" height="47" rx="9" fill="{RED}"/>
<path d="M41 14 Q45.5 15 45.5 21 L45.5 50 Q45.5 57 38 57.5 Q41 54 41 48Z" fill="{RUST}" stroke="none"/>
<rect x="21.5" y="17.5" width="21" height="19" rx="3.5" fill="#d9f3df" stroke-width="2.6"/>
<path d="M32 20.5 L38 29 L34 28.4 L34 33.6 L30 33.6 L30 28.4 L26 29Z" fill="{INK}" stroke="none"/>
<circle cx="32" cy="47" r="5.6" fill="{GOLD}" stroke-width="2.6"/>
<path d="M22.5 43 v8" stroke="{SNOW}" stroke-width="2.4" fill="none"/>''',
    "skis": ski(32, 32, 33, TEAL, GOLD, 1.08) + ski(32, 32, -33, RED, SNOW, 1.08),
    "return": f'''{line("M20 23 L36 23 A13 13 0 0 1 36 49 L20 49", GOLD, 6.4)}
<path d="M23 9.5 L6.5 23 L23 36.5Z" fill="{GOLD}"/>{flat("M20.5 15.5 L11.5 23 L20.5 23Z", SNOW, .75)}''',
    "pause": f'''<rect x="14" y="11" width="13" height="42" rx="5" fill="{SNOW}"/><rect x="37" y="11" width="13" height="42" rx="5" fill="{SNOW}"/>
{flat("M22 13.5 Q24.8 14 24.8 17 L24.8 47 Q24.8 50 22 50.5Z M45 13.5 Q47.8 14 47.8 17 L47.8 47 Q47.8 50 45 50.5Z", SHADE)}''',
    "trails": f'''<path d="M6 15 L23 9 L41 15 L58 9 L58 49 L41 55 L23 49 L6 55Z" fill="{SNOW}"/>
{flat("M23 10.8 L39.5 16.2 L39.5 52.8 L23 47.4Z", SHADE)}{flat("M7.7 45 L23 39 L41 45 L56.3 40 L56.3 48 L41 53.3 L23 47.4 L7.7 52.8Z", GREEN)}
<path d="M14 41 Q17 28 26 31 Q36 34 37 24" fill="none" stroke="{RED}" stroke-width="3.6" stroke-dasharray="5 5.4"/>
<path d="M44 17 L52 25 M52 17 L44 25" stroke="{RED}" stroke-width="4.2"/>''',
    "settings": f'''<path d="M27 5 H37 L38.6 12.4 L43 14.2 L49.4 10.2 L55.8 17 L51.6 23 L53 27 L60 28.6 V37 L52.8 38.8 L51.2 42.8 L55 49 L48.4 55.4 L42.4 51.4 L38.4 53 L36.8 60 H27.4 L25.6 53 L21.4 51.4 L15.4 55 L9 48.4 L12.8 42.4 L11.2 38.4 L4 36.8 V27.4 L11.2 25.8 L12.8 21.6 L8.8 15.4 L15.4 9 L21.6 12.8 L25.4 11.4Z" fill="{STEEL}"/>
<circle cx="32" cy="32.4" r="13" fill="{SNOW}"/>
<path d="M32 24 V41 M24.6 28.2 L39.4 36.6 M39.4 28.2 L24.6 36.6" stroke="{TEAL}" stroke-width="3.2" fill="none"/>''',
    # --- what a skier does ---
    "turn": f'''<clipPath id="c"><circle cx="32" cy="32" r="26"/></clipPath><circle cx="32" cy="32" r="26" fill="{SNOW}"/>
<g clip-path="url(#c)"><path d="M27 2 C52 16 50 25 32 31 C14 37 14 46 38 62" fill="none" stroke="{SHADE}" stroke-width="16"/>
<path d="M22 2 C46 17 46 24 28 29.6 C8 36 10 48 32 62 M32 2 C56 16 54 27 35 33.4 C19 39 19 46 43 60" fill="none" stroke="{TEAL}" stroke-width="3.6"/></g><circle cx="32" cy="32" r="26" fill="none"/>''',
    # Pizza: what every ski school calls a snowplough.
    "slow": f'''<path d="M8 17 Q32 3 56 17 L33.5 58 Q32 60.5 30.5 58Z" fill="{GOLD}"/>
{flat("M44 20 L54 18.3 L33 56.5 L32 56Z", ORANGE, .55)}
<path d="M6 17.5 Q32 2 58 17.5" fill="none" stroke="{INK}" stroke-width="12"/><path d="M6 17.5 Q32 2 58 17.5" fill="none" stroke="#d58a45" stroke-width="6.4"/>
<circle cx="24" cy="26" r="4.6" fill="{RED}" stroke-width="2.4"/><circle cx="39" cy="28.5" r="4.6" fill="{RED}" stroke-width="2.4"/><circle cx="31.5" cy="41" r="4.2" fill="{RED}" stroke-width="2.4"/>''',
    "jump": f'''{snowbank("M6 52 Q26 52 38 36 L45 36 L45 52 L58 52")}{flat("M39.5 37.8 L43.4 37.8 L43.4 57 L34 57.6 Q39 50 39.5 37.8Z", SHADE)}
{line("M13 40 Q26 36 31 22", GOLD, 4.4)}<path d="M21.5 22.5 L36 6.5 L42 26.5Z" fill="{GOLD}"/>{flat("M27 20.6 L35 11.5 L35.6 21.6Z", SNOW, .75)}''',
    "spin": f'''{line("M51.5 38 A21 21 0 1 1 48 18.5", LILAC, 5.6)}<path d="M57 9 L54.5 28 L38.5 18.5Z" fill="{LILAC}"/>{ski(31, 33, 40, RED, GOLD, .62)}''',
    "push": f'''{line("M15 12 L43 52", RED, 4)}{line("M49 12 L21 52", TEAL, 4)}
<rect x="-5" y="-8" width="10" height="16" rx="4.4" transform="translate(14 11) rotate(-35)" fill="{GOLD}"/><rect x="-5" y="-8" width="10" height="16" rx="4.4" transform="translate(50 11) rotate(35)" fill="{GOLD}"/>
<path d="M43 52 L48 59 M21 52 L16 59" stroke-width="3.6" fill="none"/>
<ellipse cx="42" cy="50.5" rx="8.6" ry="4" transform="rotate(-35 42 50.5)" fill="{SNOW}"/><ellipse cx="22" cy="50.5" rx="8.6" ry="4" transform="rotate(35 22 50.5)" fill="{SNOW}"/>''',
    "climb": f'''<path d="M4 57 L24 25 L32 35 L43 14 L60 57Z" fill="{SHADE}"/><path d="M43 14 L50 32 L44 28 L40 32 L36 28Z" fill="{SNOW}" stroke-width="2.6"/>
{line("M14 47 L14 22", GOLD, 5)}<path d="M4.5 24 L14 6 L23.5 24Z" fill="{GOLD}"/>''',
    "crash": f'''{ski(17, 41, -58, TEAL, GOLD, .62)}{ski(47, 43, 40, RED, SNOW, .62)}
<path d="M17 28 Q17 9 33 9 Q49 9 49 27 L49 31 L17 31Z" fill="{ORANGE}"/>{flat("M40 12 Q47.3 16 47.3 27 L42 27 Q43 18 40 12Z", RUST, .5)}
<rect x="14" y="24.5" width="38" height="13" rx="6" fill="{INK}"/><rect x="18" y="27" width="30" height="8" rx="4" fill="{ICE}" stroke="none"/>{flat("M23 28.4 H31 L27 33.8 H21Z", SNOW, .8)}
<path d="M9 8 L10.8 12.4 L15.2 14 L10.8 15.7 L9 20 L7.2 15.7 L3 14 L7.2 12.4Z M55 6 L56.6 10 L60.6 11.6 L56.6 13.2 L55 17.4 L53.4 13.2 L49.4 11.6 L53.4 10Z" fill="{GOLD}" stroke-width="2"/>''',
    # --- what there is on the mountain ---
    "cliff": f'''<path d="M5 14 L33 14 L37 24 L32 33 L36 44 L33 58 L5 58Z" fill="{ROCK}"/>{flat("M24 26 L31 22 L35 24.4 L30.4 33 L34.2 44 L31.6 56.3 L22 56.3 L26 42Z", INK, .28)}
<path d="M3 20 Q3 9 13 9 L33 9 Q40 9 39 16 Q37 21 32 18 Q28 24 22 19 Q16 25 11 20 Q6 25 3 20Z" fill="{SNOW}"/>
{line("M49 14 L49 39", GOLD, 5)}<path d="M39.5 36 L58.5 36 L49 53Z" fill="{GOLD}"/>''',
    "kicker": f'''<path d="M5 57 Q33 54 43 25 L56 25 L56 57Z" fill="{SNOW}"/>{flat("M45 26.6 L54.4 26.6 L54.4 55.4 L36 55.6 Q44 44 45 26.6Z", SHADE)}
<path d="M43 25 L56 25" stroke="{RED}" stroke-width="5" fill="none"/>{ski(24, 21, 62, RED, GOLD, .66)}''',
    "pipe": f'''<path d="M4 14 L15 14 Q16 41 32 41 Q48 41 49 14 L60 14 L60 57 L4 57Z" fill="{SNOW}"/>{flat("M49.6 24 Q46 46 28 45.4 Q12 44 7 34 L5.6 55.4 L58.4 55.4 L58.4 16 L50.4 16Z", SHADE)}
<path d="M4 14 L15 14 M49 14 L60 14" stroke="{TEAL}" stroke-width="5" fill="none"/>
{line("M22 26 Q31 35 41 22", GOLD, 3.4, 2.6)}<path d="M34 20 L46 10 L46.6 26Z" fill="{GOLD}"/>''',
    "park": f'''{snowbank("M6 50 Q32 46 58 50")}<path d="M17 50 L17 32 M46 50 L46 26" stroke-width="7.6" fill="none"/><path d="M17 50 L17 32 M46 50 L46 26" stroke="{STEEL}" stroke-width="2.6" fill="none"/>
{line("M6 33 L24 33 L42 24 L59 24", ORANGE, 5)}{ski(30, 14, 74, TEAL, GOLD, .6)}''',
    "moguls": f'''<path d="M20 36 Q32 14 44 36Z" fill="{SNOW}"/>{flat("M34 24 Q39 27 42 35 L35 35 Q36 29 34 24Z", SHADE)}
<path d="M3 47 Q15 22 30 47Z" fill="{SNOW}"/><path d="M34 47 Q49 22 61 47Z" fill="{SNOW}"/>{flat("M18 34.6 Q24 38 27.5 45.6 L20 45.6 Q21 39.6 18 34.6Z M50 34.6 Q55 38 58.5 45.6 L51.4 45.6 Q52.6 39.6 50 34.6Z", SHADE)}
<path d="M15 59 Q32 33 49 59Z" fill="{SNOW}"/>{flat("M35 47.4 Q42 51 46 57.6 L37.6 57.6 Q38.4 52 35 47.4Z", SHADE)}
{line("M7 25 Q14 6 25 15 Q31 19 38 9", GOLD, 3.6, 2.6)}<path d="M33 5.5 L49 3.5 L43.5 18.5Z" fill="{GOLD}"/>''',
    "powder": f'''<path d="M13 55 Q3 54 4 44 Q5 36 13 36 Q13 26 23 26 Q28 14 40 19 Q50 23 48 33 Q60 34 60 45 Q60 55 49 55Z" fill="{SNOW}"/>
{flat("M13 53.4 Q6 52.6 5.6 46 Q12 50 20 46 Q28 52 37 46 Q46 51 58.4 43 Q59 53 49 53.4Z", SHADE)}
<path d="M12 7 V21 M6 10.5 L18 17.5 M18 10.5 L6 17.5" stroke-width="7" fill="none"/><path d="M12 7 V21 M6 10.5 L18 17.5 M18 10.5 L6 17.5" stroke="{ICE}" stroke-width="2.8" fill="none"/>
<circle cx="52" cy="13" r="4.4" fill="{SNOW}" stroke-width="2.6"/>''',
    # Something lives under the ice.
    "lake": f'''<ellipse cx="32" cy="35" rx="28" ry="22" fill="{SNOW}"/><ellipse cx="32" cy="36" rx="22" ry="16" fill="{ICE}" stroke-width="2.6"/>
<path d="M18 37 Q26 27 37 35 L45 29 L44 43 L37 38.6 Q26 46 18 37Z" fill="{ORANGE}" stroke-width="2.6"/><circle cx="24.6" cy="36" r="1.8" fill="{INK}" stroke="none"/>
<path d="M36 22 L40 26 L46 24 M14 44 L20 46" stroke="{SNOW}" stroke-width="2.6" fill="none"/>''',
    "gate": f'''{snowbank("M6 53 Q32 47 58 53")}<path d="M14 9 V52 M50 9 V52" stroke-width="7.4" fill="none"/><path d="M14 9 V52" stroke="{RED}" stroke-width="3" fill="none"/><path d="M50 9 V52" stroke="{ICE}" stroke-width="3" fill="none"/>
<path d="M14 12 L30 12 L30 29 L14 29Z" fill="{RED}"/><path d="M50 12 L36 12 L36 29 L50 29Z" fill="{ICE}"/>{flat("M15.8 13.8 H28.2 V18.4 H15.8Z M37.8 13.8 H48.2 V18.4 H37.8Z", SNOW, .6)}''',
    # The snowcat that grooms it.
    "groomed": f'''<path d="M23 12 L45 12 L51 28 L51 39 L17 39 L17 28Z" fill="{RED}"/><path d="M27 16.5 L42 16.5 L46 27 L23 27Z" fill="{ICE}" stroke-width="2.6"/>{flat("M29 18.4 H35 L31 25.4 H26Z", SNOW, .8)}
<rect x="12" y="36" width="42" height="15" rx="7.5" fill="{STEEL}"/><circle cx="21" cy="43.5" r="3.4" fill="{INK}" stroke="none"/><circle cx="33" cy="43.5" r="3.4" fill="{INK}" stroke="none"/><circle cx="45" cy="43.5" r="3.4" fill="{INK}" stroke="none"/>
<path d="M5 31 L11 31 L11 53 L3 53Z" fill="{GOLD}"/><path d="M7 59 H57" stroke-width="3.4" fill="none"/><circle cx="34" cy="8" r="3.4" fill="{ORANGE}" stroke-width="2.4"/>''',
    "ice": f'''<path d="M9 15 L55 15 L49 33 L45 26 L39 55 L32 32 L26 45 L21 27 L16 36Z" fill="{ICE}"/>{flat("M14 22 L19 22 L17 31Z M27 22 L32 22 L27.6 39Z M37 22 L42 22 L39.6 45Z", SNOW, .8)}
<path d="M5 17 Q4 8 14 8 L50 8 Q60 8 59 17 Q55 23 49 18 Q43 24 37 18 Q31 24 25 18 Q18 24 14 18 Q8 23 5 17Z" fill="{SNOW}"/>''',
    "lift": f'''<path d="M3 13 L61 7" stroke-width="4.4" fill="none"/><path d="M32 10 L32 26 Q32 30 28 30 L15 30 L15 42" stroke-width="8" fill="none"/><path d="M32 10 L32 26 Q32 30 28 30 L15 30 L15 42" stroke="{STEEL}" stroke-width="2.8" fill="none"/>
<rect x="13" y="27" width="38" height="13" rx="4" fill="{RED}"/><rect x="11" y="41" width="42" height="8.6" rx="4" fill="{RED}"/><path d="M32 28.6 V38.4 M22.5 28.6 V38.4 M41.5 28.6 V38.4" stroke="{RUST}" stroke-width="2.4" fill="none"/>
<path d="M18 50 V57 H46 V50" stroke-width="3.4" fill="none"/>''',
    "summit": f'''<path d="M3 57 L27 20 L38 35 L44 28 L61 57Z" fill="{TEAL}"/><path d="M27 20 L38 35 L33 34 L28 40 L23 34 L17 36Z" fill="{SNOW}" stroke-width="2.6"/>
<path d="M27 21 V4" stroke-width="3.8" fill="none"/><path d="M27 4.5 L46 9.5 L27 16Z" fill="{RED}"/>''',
    "forest": f'''{snowbank("M5 54 Q32 49 59 54")}<path d="M17 53 V44 M45 53 V42" stroke-width="5" fill="none"/>
<path d="M17 18 L27 33 L23 33 L30 46 L4 46 L11 33 L7 33Z" fill="{TEAL}"/><path d="M44 5 L56 22 L51 22 L61 44 L28 44 L37 22 L32 22Z" fill="{GREEN}"/>{flat("M44 9.5 L51.5 20.4 L45 18 L38 20Z M17 21.5 L22 29.5 L17 28 L12.5 30Z", SNOW)}''',
    "village": f'''{snowbank("M4 54 Q32 50 60 54")}<path d="M41 21 V9 H48 V27" fill="{STEEL}"/><path d="M14 31 H50 V54 H14Z" fill="{ROCK}"/>
<path d="M32 12 L58 34 L52 39 L32 23 L12 39 L6 34Z" fill="{SNOW}"/><path d="M20 40 H29 V48 H20Z" fill="{GOLD}" stroke-width="2.6"/><path d="M36 54 V39 H45 V54Z" fill="{RED}" stroke-width="2.6"/>''',
    "canyon": f'''<path d="M4 10 L21 8 L24 22 L20 31 L26 57 L4 57Z" fill="{ROCK}"/><path d="M60 10 L43 8 L40 24 L45 34 L38 57 L60 57Z" fill="{ROCK}"/>
<path d="M26 57 L20.6 34 Q34 30 44.6 36 L38 57Z" fill="{SNOW}"/>{flat("M5.6 11.4 L19.8 9.8 L20.8 15 L5.6 17Z M58.4 11.4 L44.2 9.8 L43.2 15 L58.4 17Z", SNOW)}''',
    "boulders": f'''{snowbank("M4 53 Q32 48 60 53")}<path d="M5 53 L8 38 L18 31 L28 38 L30 53Z" fill="{STEEL}"/><path d="M22 53 L27 25 L40 12 L53 23 L58 53Z" fill="{ROCK}"/>
{flat("M28.4 25.4 L40 14 L51.6 23.6 L42 28 L37 24Z", SNOW)}{flat("M43 30 L52.6 25 L56.2 51.5 L45 51.5Z", INK, .25)}''',
    "clock": f'''<path d="M32 13 V6 M25 5 H39 M49 16 L53 12" stroke-width="5" fill="none"/><circle cx="32" cy="36" r="23" fill="{RED}"/><circle cx="32" cy="36" r="16" fill="{SNOW}" stroke-width="2.6"/>
<path d="M32 36 V24.5 A11.5 11.5 0 0 1 41.8 42Z" fill="{GOLD}" stroke="none"/><path d="M32 36 V25 M32 36 L40.6 41" stroke-width="3.2" fill="none"/>''',
}

SWIFT = '''
import AppKit
let a = CommandLine.arguments
for f in a[2...] {
  let url = URL(fileURLWithPath: f), n = Int(a[1])!
  guard let img = NSImage(contentsOf: url) else { print("cannot read", f); exit(1) }
  let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: n, pixelsHigh: n, bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
  NSGraphicsContext.saveGraphicsState()
  NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: rep)
  img.draw(in: NSRect(x: 0, y: 0, width: n, height: n))
  NSGraphicsContext.restoreGraphicsState()
  try! rep.representation(using: .png, properties: [:])!.write(to: url.deletingPathExtension().appendingPathExtension("png"))
}
'''


def main():
    SVG.mkdir(parents=True, exist_ok=True)
    PNG.mkdir(parents=True, exist_ok=True)
    for name, body in ICONS.items():
        (SVG / f"{name}.svg").write_text(
            f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" width="64" height="64">\n'
            f'<g stroke="{INK}" stroke-width="3" stroke-linejoin="round" stroke-linecap="round">\n{body}\n</g>\n</svg>\n')
    with tempfile.TemporaryDirectory() as t:
        t = Path(t)
        (t / "draw.swift").write_text(SWIFT)
        for name in ICONS:
            (t / f"{name}.svg").write_bytes((SVG / f"{name}.svg").read_bytes())
        subprocess.run(["swift", str(t / "draw.swift"), "192", *(str(t / f"{n}.svg") for n in ICONS)], check=True)
        for name in ICONS:
            (PNG / f"{name}.png").write_bytes((t / f"{name}.png").read_bytes())
    print(f"{len(ICONS)} icons in {SVG} and {PNG}")
    if "--sheet" in sys.argv:
        sheet(sys.argv[sys.argv.index("--sheet") + 1])


def sheet(out):
    from PIL import Image, ImageDraw, ImageFont
    cols, cell = 6, 250
    rows = -(-len(ICONS) // cols)
    s = Image.new("RGB", (cols * cell, rows * cell), "#e9eef6")
    draw = ImageDraw.Draw(s)
    font = ImageFont.truetype("/System/Library/Fonts/Avenir Next.ttc", 20)
    for i, name in enumerate(ICONS):
        x, y = i % cols * cell, i // cols * cell
        icon = Image.open(PNG / f"{name}.png").convert("RGBA")
        big, small = icon.resize((150, 150), Image.LANCZOS), icon.resize((54, 54), Image.LANCZOS)
        s.paste(big, (x + 22, y + 28), big)
        s.paste(small, (x + 186, y + 116), small)
        draw.text((x + 97, y + 212), name, font=font, fill=INK, anchor="mm")
    s.save(out)


if __name__ == "__main__":
    main()
