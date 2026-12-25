# iPhone

How to put the game on an iPhone from a Mac, and what to look at once it runs. The export and the ARM64 compile of the
game's code have been run on the Mac; signing and a real iPhone have not. For the App Store: `docs/app-store.md`.

## What is set up

- **Player settings** (`unity/ProjectSettings/ProjectSettings.asset`): bundle id `com.lassenordahl.yardsale`
  (a placeholder: change it if you want another), portrait only (held upright, never upside down or on its side),
  Metal only, IL2CPP on ARM64, minimum iOS 15.0, status bar hidden, full screen, no camera, microphone or location use,
  automatic signing with **no team stored** (you choose it in Xcode, so no team id goes into the public repo).
- **Quality**: a `Mobile` quality level, the default on iPhone (and Android), drawn by its own URP asset
  `Assets/Ski/Settings/SkiURPMobile.asset`: MSAA 2×, no HDR, main-light shadows 1024² over 2 cascades to 160 m,
  no depth texture, FSR 1 for upscaling. The picture is drawn at most 1500 pixels on its long side and paced down
  further when frames run late (`HudResolution`, the web's rule for phones). 60 fps (`Application.targetFrameRate`).
- **Budgets** (`MobileTier`, `MobileBudget`): the ground's shade bake at 2048² (16 MB, not 64), tiles generated
  on half the cores (3 on a 6-core iPhone), the screen kept awake while playing.
- **Controls**: none drawn. The phone is held upright and skied with the web game's thumb gestures anywhere on the
  screen (`ShellTouch`, read by `TouchSkiInput` behind `DeviceSkiInput`):
  - hold a side of the screen to turn toward it;
  - drag that thumb down to slide and check speed (the further, the harder; in the air, flip forward);
  - push a thumb up to tuck (from a standstill: hike uphill; in the air, flip back);
  - hold both thumbs to crouch, let go to pop;
  - flick a thumb up to jump (harder flicks jump higher): both thumbs is a straight pop, one thumb pushes off one leg
    and starts a spin toward that side;
  - both thumbs swept down when slow: a pole push;
  - in the air a held side spins;
  - after a wipeout, tap anywhere to stand up.
- **Title and menus** (`MenuView`, `MenuFlow`): solid signs, coloured by what they are about, over a painting of the
  real mountain, in one of three resort sign styles (Settings, Signs). Title: Drop in, Trails, Skis, Settings. Pause: a button at the top left inside the
  safe area. The trail map drops you at any of the thirteen starts (tap a pin or its line in the legend). **The game
  waits while any screen is up**, and fingers on a button never steer. A first-run card teaches the gestures and fades
  at the first thumb (or after 12 s).
- **While skiing**: the speed at the top middle, the race clock under it on a course, pause at the top left, the mountain
  as a line down the left edge with the metres to go, and the signposts in the bottom corners. These are see-through. The
  avalanche beacon at the top right marks the spot; the skis under it open a tray to swap skis; the arrow, once there is a beacon, goes back to it. The shell is scaled to about 0.18 mm a unit, inside the safe area.
- **Camera upright**: the lens spans the screen's width and the skier sits a little above the middle, so more of the
  slope coming toward the camera shows. The distance is Close, Medium (the default: the skier is drawn 2.5 times as big as on the web) or
  Far (`CameraSettings.Phone*`).

## Build and run on the iPhone (on the Mac)

1. **Unity's iOS Build Support** is installed on the Mac. **Xcode** comes from the App Store; open it once so it
   installs the iOS platform and accepts the licence.
2. **Xcode → Settings → Accounts → +** and sign in with your Apple ID (a free one is enough for your own phone; the
   app then expires after 7 days and needs a rebuild).
3. **Plug the iPhone in**, unlock it, tap *Trust This Computer*. On the iPhone turn on **Settings → Privacy &
   Security → Developer Mode** (it restarts once).
4. In the repo: `tools/dev build ios` (or `--brief`). The first run imports every asset for iOS in its own cache
   clone (`~/Library/Caches/ski-ios/project`, several minutes); later runs only sync what changed. It prints where the
   Xcode project is: `~/Library/Caches/ski-ios/xcode/Unity-iPhone.xcodeproj` (`tools/build.py --target ios --path`).
5. `open ~/Library/Caches/ski-ios/xcode/Unity-iPhone.xcodeproj`. Select the **Unity-iPhone** target →
   **Signing & Capabilities** → tick *Automatically manage signing* (already on) and pick your **Team**. If Xcode
   says the bundle id is taken, change it there (e.g. `com.<you>.yardsale`) or in Unity's Player settings.
6. Choose your iPhone as the run destination (top bar) and press **Run** (⌘R). The first build compiles IL2CPP and
   Burst for ARM64 and takes a while.
7. First launch only: on the iPhone, **Settings → General → VPN & Device Management → your Apple ID → Trust**, then
   open the app again.

If the export fails, the log is in `artifacts/logs/build-ios-*.log` (`tools/dev build ios` prints the errors).
If something goes wrong in Xcode, the Unity part of the log is in Xcode's console (filter on `[Ski]`).

## What to check on the device

- **Tips**: the first-run card shows once, over the picture, and names the gestures.
- **Boot**: Xcode's console shows `[Ski] Tier: Mobile, phone shell True, 6 cores ...` and `[Ski] Booted: entering
  the game.` The world takes about 6 s on a desktop; expect roughly 8–15 s on an iPhone, behind the
  loading screen. Note how long it takes (`[Ski] Core seed 178: ... world N ms`).
- **Picture**: the ground, rock and crags, trees, snow, spray and the skier's shadow all draw (Metal compiles every
  shader of ours in the Editor test, but nothing has run on an Apple GPU from this branch); no pink materials.
- **Frame rate**: 60 fps while skiing. If it is not, the picture should go softer (the pace lowers the render scale)
  rather than stutter. Xcode's Debug navigator shows FPS, CPU, memory and thermal state.
- **Memory**: Xcode's memory gauge. The Windows player peaks at about 1.1 GB working set on the mobile tier; on a
  4 GB iPhone the limit is about 2 GB, on 6 GB and up about 3 GB. A jetsam kill shows as the app vanishing.
- **Controls**: both thumbs at once (hold left and right: crouch, let go: pop), a flick up with one thumb and with two,
  dragging down to slide, pause with a thumb already steering, each screen and Back, a pin and a legend line on the
  trail map, a ski, each setting. The Dynamic Island and the home bar should not cover anything; the
  phone should stay upright when turned.
- **Feel of the gestures**: the web's thresholds in CSS pixels (a flick is 42 px in 140 ms) at 160 dpi a CSS pixel;
  whether they suit a real thumb on glass is untested.
- **Heat**: ski for five minutes. iOS lowers the frame rate itself when the phone runs hot
  (`adjustIOSFPSUsingThermalState`: 30 fps when serious, 15 when critical).
- **Text**: the HUD line, race clock, signposts and cards are readable at arm's length.

## In the iOS Simulator (Apple silicon Mac)

`tools/dev build ios --simulator` exports a second project to `~/Library/Caches/ski-ios/xcode-simulator`; a phone's build does
not run in the Simulator. Build it with `xcodebuild -scheme Unity-iPhone -sdk iphonesimulator ARCHS=arm64
CODE_SIGNING_ALLOWED=NO`. First run 2026-12-22 (iPhone 18 Pro Max, iOS 27.3): it loads, skis and takes
touches. The Simulator links Unity's development engine, so it shows a red console and has no 32-bit depth texture (the baked
sun shadows are missing there). Take pictures with `xcrun simctl io booted screenshot`. It shows crashes, layout and touch; it says nothing about an iPhone's speed, memory or heat.

## Trying the phone layout without a phone

On a desktop player (`tools/dev build`), `-ski-phone` gives the phone shell: the mouse acts as one finger (Input
System touch simulation), a 6.1-inch screen's density, an iPhone 15 Pro's safe area (upright: 59 pt top, 34 pt
bottom), and the mobile tier.
`-ski-mobile` takes only the mobile tier and budgets (a perf proxy); `-ski-dpi N` and `-ski-safe l,t,r,b` override
the density and insets. The capture shot of the layout:
`tools/dev capture phone --size 997x2160 --args=-ski-phone` (an iPhone 15 Pro's shape at the height a 4K monitor
allows; `1179x2556` is clamped by Windows to the screen). Add `-ski-screen title|pause|mountain|skis|settings|howto|feel`,
`-ski-signs 0|1|2`, `-ski-howto`. `capture screens` takes every screen in every style in one run;
an SE: `--size 750x1334 --args="-ski-phone -ski-dpi 326 -ski-safe 0,0,0,0"`.
