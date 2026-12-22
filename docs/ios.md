# iPhone

How to put the game on an iPhone from a Mac, and what to look at once it runs. The export and the ARM64 compile of the
game's code have been run on the Mac; signing and a real iPhone have not. For the App Store: `docs/app-store.md`.

## What is set up

- **Player settings** (`unity/ProjectSettings/ProjectSettings.asset`): bundle id `com.lassenordahl.yardsale`
  (a placeholder: change it if you want another), landscape only (left and right, autorotating between them), Metal
  only, IL2CPP on ARM64, minimum iOS 15.0, status bar hidden, full screen, no camera, microphone or location use,
  automatic signing with **no team stored** (you choose it in Xcode, so no team id goes into the public repo).
- **Quality**: a `Mobile` quality level, the default on iPhone (and Android), drawn by its own URP asset
  `Assets/Ski/Settings/SkiURPMobile.asset`: MSAA 2×, no HDR, main-light shadows 1024² over 2 cascades to 160 m,
  no depth texture, FSR 1 for upscaling. The picture is drawn at most 1500 pixels on its long side and paced down
  further when frames run late (`HudResolution`, the web's rule for phones). 60 fps (`Application.targetFrameRate`).
- **Budgets** (`MobileTier`, `MobileBudget`): the ground's shade bake at 2048² (16 MB, not 64), tiles generated
  on half the cores (3 on a 6-core iPhone), the screen kept awake while playing.
- **Controls**: on-screen thumb controls (`TouchPad`, `TouchPadInput`, `TouchPadView`) behind the input adapter.
  Left thumb ◀ ▶ steer (in the air: spin). Right thumb JUMP (hold to crouch, let go to pop; also stands you up after
  a wipeout), TUCK above it (↑: tuck, hike from a standstill, flip back in the air) and SLIDE beside it (↓: slide
  with a side, pole push alone when slow, flip forward in the air). Top row: VIEWS (a menu of drops, Pipe included),
  the ski (tap for the next), RETRY (back to the first gate, the G key), LIFT (summit, T) and MENU (the page chrome:
  Mountain size, time, Feel, camera sliders; Done puts it away). Fingers on the open picture still work the web's
  gestures. The HUD is scaled to about 0.18 mm a unit (its type about 2 mm tall) inside the safe area.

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

- **Tips**: the first-run card names the on-screen buttons.
- **Boot**: Xcode's console shows `[Ski] Tier: Mobile, phone shell True, 6 cores ...` and `[Ski] Booted: entering
  the game.` The world takes about 6 s on a desktop; expect roughly 8–15 s on an iPhone, behind the
  loading screen. Note how long it takes (`[Ski] Core seed 178: ... world N ms`).
- **Picture**: the ground, rock and crags, trees, snow, spray and the skier's shadow all draw (Metal compiles every
  shader of ours in the Editor test, but nothing has run on an Apple GPU from this branch); no pink materials.
- **Frame rate**: 60 fps while skiing. If it is not, the picture should go softer (the pace lowers the render scale)
  rather than stutter. Xcode's Debug navigator shows FPS, CPU, memory and thermal state.
- **Memory**: Xcode's memory gauge. The Windows player peaks at about 1.1 GB working set on the mobile tier; on a
  4 GB iPhone the limit is about 2 GB, on 6 GB and up about 3 GB. A jetsam kill shows as the app vanishing.
- **Controls**: both thumbs at once (◀ and JUMP), sliding from ◀ to ▶, the views menu (Pipe drops into the
  superpipe), RETRY on a course, the ski button, MENU then Done. The notch side and the home bar should not cover
  anything; turn the phone round (landscape the other way).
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
System touch simulation), a 6.1-inch screen's density, an iPhone 15's landscape safe area, and the mobile tier.
`-ski-mobile` takes only the mobile tier and budgets (a perf proxy); `-ski-dpi N` and `-ski-safe l,t,r,b` override
the density and insets. The capture shot of the layout:
`tools/dev capture phone --size 2556x1179 --args=-ski-phone` (add `-ski-views` for the views menu).
