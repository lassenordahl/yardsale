using Ski.Sim.Play;
using UnityEngine;
using UnityEngine.InputSystem.EnhancedTouch;

namespace Ski.Game
{
    /// <summary>
    /// The phone: on an iPhone (or any handheld) the game takes the mobile quality tier (its own URP asset), 60 fps,
    /// landscape, the phone shell (on-screen controls, the HUD at a size read at arm's length, inside the safe area)
    /// and lighter worker and bake budgets. On a desktop the same can be asked for, to test it without a phone:
    /// <list type="bullet">
    /// <item><c>-ski-phone</c>: the phone shell, the mouse as a finger (the Input System's touch simulation), the
    /// mobile tier, a 6.1-inch screen's density and an iPhone's landscape safe area (notch and home bar).</item>
    /// <item><c>-ski-mobile</c>: the mobile tier and budgets only (a perf proxy).</item>
    /// <item><c>-ski-dpi &lt;n&gt;</c> overrides the density; <c>-ski-safe l,t,r,b</c> the insets (pixels).</item>
    /// </list>
    /// </summary>
    public static class MobileTier
    {
        public const string QualityName = "Mobile";

        /// <summary>Running on a phone or tablet.</summary>
        public static bool Handheld => Application.isMobilePlatform;

        /// <summary>The phone shell: on-screen controls, the phone HUD scale, the safe area.</summary>
        public static bool Phone => Handheld || LaunchArgs.Has("-ski-phone");

        /// <summary>The mobile quality tier and budgets.</summary>
        public static bool Active => Phone || LaunchArgs.Has("-ski-mobile");

        /// <summary>The screen's pixels per inch (a 6.1-inch phone's when simulating one, or when the screen says nothing).</summary>
        public static float Dpi
        {
            get
            {
                var forced = LaunchArgs.Float("-ski-dpi", 0);
                if (forced > 0) return forced;
                var reported = Handheld || !Phone ? Screen.dpi : 0;
                return (float)HudScale.Dpi(reported, Screen.width, Screen.height);
            }
        }

        /// <summary>
        /// The safe area as insets from each edge, in pixels: left, top, right, bottom (y down). An iPhone reports its
        /// own; a simulated one gets an iPhone 15's landscape insets scaled to the window (59 pt each side, 21 pt for
        /// the home bar, at 3 pixels a point on 1179 pixels of height).
        /// </summary>
        public static (float left, float top, float right, float bottom) Insets
        {
            get
            {
                if (LaunchArgs.Value("-ski-safe") is { } given)
                {
                    var p = given.Split(',');
                    if (p.Length == 4 && Parse(p[0], out var l) && Parse(p[1], out var t) && Parse(p[2], out var r) && Parse(p[3], out var b))
                        return (l, t, r, b);
                }
                if (Phone && !Handheld)
                {
                    var k = Screen.height / 1179f;
                    return (177 * k, 0, 177 * k, 63 * k);
                }
                var s = Screen.safeArea;
                return (s.xMin, Screen.height - s.yMax, Screen.width - s.xMax, s.yMin);
            }
        }

        static bool Parse(string s, out float v) =>
            float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v);

        /// <summary>Before anything is built: the tier, the frame rate, the orientation, a simulated touch screen.</summary>
        public static void Apply()
        {
            var level = System.Array.IndexOf(QualitySettings.names, QualityName);
            if (Active)
            {
                if (level >= 0 && QualitySettings.GetQualityLevel() != level) QualitySettings.SetQualityLevel(level, true);
            }
            else if (level >= 0 && QualitySettings.GetQualityLevel() == level)
            {
                // A desktop player keeps the last quality level in its prefs: a -ski-mobile run must not leave the
                // next plain run on the phone tier. Back to the desktop default (Ultra).
                var desktop = System.Array.IndexOf(QualitySettings.names, "Ultra");
                if (desktop >= 0) QualitySettings.SetQualityLevel(desktop, true);
            }
            if (Handheld)
            {
                // iOS ignores vSyncCount: the frame rate is asked for (ProMotion screens would otherwise run at 30).
                Application.targetFrameRate = 60;
                Screen.orientation = ScreenOrientation.AutoRotation;
                Screen.autorotateToPortrait = Screen.autorotateToPortraitUpsideDown = false;
                Screen.autorotateToLandscapeLeft = Screen.autorotateToLandscapeRight = true;
                Screen.sleepTimeout = SleepTimeout.NeverSleep;
            }
            if (Phone && !Handheld && !TouchSimulation.instance) TouchSimulation.Enable();
            Debug.Log($"[Ski] Tier: {QualitySettings.names[QualitySettings.GetQualityLevel()]}, phone shell {Phone}, " +
                      $"{SystemInfo.processorCount} cores, {SystemInfo.systemMemorySize} MB, {SystemInfo.graphicsDeviceType}.");
        }
    }
}
