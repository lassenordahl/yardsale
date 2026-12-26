using System;
using System.Collections.Generic;

namespace Ski.Sim.Play
{
    public enum MenuScreen { None, Title, Pause, Mountain, Skis, Settings, HowTo, Feel, Share }

    /// <summary>
    /// Which of the phone's screens is up, engine-free. The game waits while any is. Title and Pause are the two roots;
    /// the rest are pushed over whichever they were opened from, and Back returns there. Picking somewhere to ski, or
    /// Drop in, puts everything away.
    /// </summary>
    public sealed class MenuFlow
    {
        readonly Stack<MenuScreen> stack = new();

        public MenuScreen Current => stack.Count > 0 ? stack.Peek() : MenuScreen.None;
        public bool Open => stack.Count > 0;
        /// <summary>Raised with the new screen whenever it changes.</summary>
        public event Action<MenuScreen> Changed;

        /// <summary>A root: whatever was up is put away first.</summary>
        public void Show(MenuScreen root)
        {
            if (root != MenuScreen.Title && root != MenuScreen.Pause) throw new ArgumentException($"{root} is opened from another screen", nameof(root));
            stack.Clear();
            stack.Push(root);
            Changed?.Invoke(root);
        }

        /// <summary>A screen over the one that is up.</summary>
        public void Push(MenuScreen screen)
        {
            if (screen == MenuScreen.None || stack.Contains(screen)) return;
            if (!Open) stack.Push(MenuScreen.Pause);
            stack.Push(screen);
            Changed?.Invoke(screen);
        }

        /// <summary>One screen back: Pause goes back to skiing, the title stays.</summary>
        public void Back()
        {
            if (!Open || Current == MenuScreen.Title) return;
            stack.Pop();
            Changed?.Invoke(Current);
        }

        /// <summary>To the snow.</summary>
        public void Close()
        {
            if (!Open) return;
            stack.Clear();
            Changed?.Invoke(MenuScreen.None);
        }
    }

    /// <summary>A trail's sign, as North American maps mark them, and an orange oval for the park.</summary>
    public enum TrailSign { Green, Blue, Black, DoubleBlack, Park }

    /// <summary>The mountain's drops as the trail map lists them.</summary>
    public static class TrailMap
    {
        /// <summary>The seed the painted map is a picture of (tools/assets/trail_map.py); others have no pins.</summary>
        public const double PaintedSeed = 178;

        public static (string label, TrailSign sign) Entry(string view) => view switch
        {
            "Course" => ("Giant slalom", TrailSign.Blue),
            "Slalom" => ("Slalom", TrailSign.Black),
            "Moguls" => ("Moguls", TrailSign.Black),
            "Ramp" => ("Ski jump", TrailSign.Park),
            "Catwalk" => ("Catwalk", TrailSign.Green),
            "Chute" => ("The chute", TrailSign.DoubleBlack),
            "Summit" => ("Summit", TrailSign.Black),
            "Lip" => ("Wind lip", TrailSign.DoubleBlack),
            "Lifts" => ("Lifts", TrailSign.Green),
            "Powder" => ("Powder", TrailSign.Black),
            "Park" => ("Terrain park", TrailSign.Park),
            "Pond" => ("The tarn", TrailSign.Blue),
            "Pipe" => ("Superpipe", TrailSign.Park),
            "LowerPeak" => ("Rock peak", TrailSign.DoubleBlack),
            "Cliffs" => ("Cliff bands", TrailSign.DoubleBlack),
            "Village" => ("The village", TrailSign.Green),
            "Canyon" => ("The canyon", TrailSign.Black),
            "JumpLine" => ("Jump line", TrailSign.Park),
            "OldForest" => ("Aspen grove", TrailSign.Blue),
            _ => (view, TrailSign.Blue),
        };

        /// <summary>Move labels off each other until no two centres are nearer than <paramref name="gap"/>, staying
        /// inside the box; each keeps a leader back to its spot. The same answer every time.</summary>
        public static void Spread(double[] x, double[] y, double gap, double left, double top, double right, double bottom)
        {
            for (var pass = 0; pass < 200; pass++)
            {
                var moved = false;
                for (var i = 0; i < x.Length; i++)
                    for (var j = i + 1; j < x.Length; j++)
                    {
                        double dx = x[j] - x[i], dy = y[j] - y[i], d = Math.Sqrt(dx * dx + dy * dy);
                        if (d >= gap - 1e-6) continue;
                        if (d < 1e-6) { dx = 1; dy = .1 * (j - i); d = Math.Sqrt(dx * dx + dy * dy); }
                        var push = (gap - Math.Min(d, gap)) / 2 + .01;
                        x[i] -= dx / d * push; y[i] -= dy / d * push;
                        x[j] += dx / d * push; y[j] += dy / d * push;
                        moved = true;
                    }
                for (var i = 0; i < x.Length; i++)
                {
                    x[i] = Math.Min(right, Math.Max(left, x[i]));
                    y[i] = Math.Min(bottom, Math.Max(top, y[i]));
                }
                if (!moved) return;
            }
        }
    }
}
