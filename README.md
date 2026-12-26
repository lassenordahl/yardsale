# Yardsale

*Yardsale (noun): a crash so good your skis, poles and dignity end up spread across the hill.*

A ski game for iPhone, made in Unity. One big mountain grown from a seed: ridges and sub-peaks, groomed runs, deep
powder, aspens and firs, cliffs, terrain parks, a superpipe, race courses, and villages at the bottom with lifts back up.
You ski it with two thumbs, with no buttons to steer by. Your tracks stay in the snow and, if you say yes, end up on
everybody else's mountain too.

<p align="center">
  <img src="docs/images/home.jpg" width="32%" alt="The home screen: the painted mountain under the Yardsale logo">
  <img src="docs/images/lift.jpg" width="32%" alt="Skiing off the top of the chairlift">
  <img src="docs/images/trails.jpg" width="32%" alt="The painted trail map with its eighteen starts">
</p>

## Skiing

| | Phone | Keyboard |
| --- | --- | --- |
| Turn | hold a side; pull further out to turn harder | ← → |
| Slide, check speed | drag that thumb down | ↓ |
| Jump | hold both sides to crouch, let go to pop; one foot after the other to spin | Space |
| In the air | swipe for one spin or flip, pull to turn by hand, hold both sides to turn faster | arrow keys |
| After a crash | tap to stand up | Space |

Race skis bite on hard snow, and make speed out of clean carves; the long downhill skis make far more of it and hate to turn; powder skis bounce through deep snow, all-mountain skis do a bit of everything.

<p align="center">
  <img src="docs/images/kicker.jpg" width="32%" alt="In the air off a kicker in the terrain park">
  <img src="docs/images/skis.jpg" width="32%" alt="Choosing between race, all-mountain and powder skis">
  <img src="docs/images/trees.jpg" width="32%" alt="Into a tree, which turns see-through so you can watch">
</p>

And this is a yardsale:

![Over a snow fence at 51 km/h, in four moments: the skis stay behind](docs/images/yardsale.jpg)

## Running it

You need Unity 6000.3.25f1 (with iOS Build Support for a phone) and Python 3. Everything goes through one command:

```bash
tools/dev doctor          # is this machine ready?
tools/dev build           # the desktop player
tools/dev check fast      # the engine-free tests, no Editor needed
tools/dev build ios       # the Xcode project for an iPhone (docs/ios.md)
tools/dev help            # the rest
```

## Where things are

- `unity/Assets/Ski/Sim`: the game's rules in plain C#: terrain, snow, the skier, trees, villages. No Unity in it.
- `unity/Assets/Ski/Game`: what puts that on the screen: meshes, shaders, camera, touch, menus, haptics.
- `services/tracks`: the small Rust service that gathers everyone's tracks into one file ([how](docs/shared-tracks.md)).
- `tests/goldens`: recorded numbers the tests hold the mountain and the ride to.
- `tools`: builds, tests, captures, and the painters that make the icons, logo and trail map.

More: [development](docs/development.md) · [testing](docs/testing.md) · [iPhone](docs/ios.md) ·
[App Store](docs/app-store.md) · [shared tracks](docs/shared-tracks.md)
