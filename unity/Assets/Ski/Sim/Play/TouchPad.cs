using System;

namespace Ski.Sim.Play
{
    /// <summary>The on-screen controls of the phone layout (beyond the web game, whose touch is gestures only).</summary>
    public enum PadKey
    {
        /// <summary>Held: steer toward that side of the screen (in the air: spin).</summary>
        Left, Right,
        /// <summary>Held: ↑ (tuck; from a standstill hike; in the air flip back).</summary>
        Tuck,
        /// <summary>Held: ↓ (slide with a side, pole push alone when slow; in the air flip forward).</summary>
        Slide,
        /// <summary>Held: Space (crouch, let go to pop); a press also stands the skier up after a wipeout.</summary>
        Jump,
        /// <summary>Tapped: back to the first gate of the course (G).</summary>
        Race,
        /// <summary>Tapped: the lift to the summit (T).</summary>
        Summit,
        /// <summary>Tapped: opens and closes the row of views to drop at (the footer's landmark chips).</summary>
        Views,
        /// <summary>Tapped: the next ski (1 2 3).</summary>
        Ski,
        /// <summary>Tapped: the page chrome, header and footer (C).</summary>
        Menu,
    }

    /// <summary>A control's box in screen pixels, y down; drawn round when <see cref="Round"/>.</summary>
    public struct PadRect
    {
        public double X, Y, W, H;
        public bool Round;

        public double Right => X + W;
        public double Bottom => Y + H;

        /// <summary>Is (x, y) on it, with <paramref name="grow"/> pixels of slack all round?</summary>
        public bool Contains(double x, double y, double grow = 0)
        {
            if (Round)
            {
                double cx = X + W * .5, cy = Y + H * .5, r = W * .5 + grow;
                return (x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r;
            }
            return x >= X - grow && x <= X + W + grow && y >= Y - grow && y <= Y + H + grow;
        }

        public bool Overlaps(PadRect o) => X < o.Right && o.X < Right && Y < o.Bottom && o.Y < Bottom;
    }

    /// <summary>
    /// The phone's on-screen controls, engine-free: where they sit (thumb-sized in millimetres, inside the safe area,
    /// landscape) and what the fingers on them mean, as the keyboard's <see cref="HeldKeys"/> and one-shot taps, so
    /// they go through the same <see cref="SkiControls"/> as the keys. Left thumb: ◀ ▶. Right thumb: JUMP (Space), with
    /// TUCK (↑) above it and SLIDE (↓) beside it. Top right: views, ski, gate restart, lift, menu; the views open
    /// as rows of chips under them, over the thumb controls (which are put away until a view is picked). Multi-touch: each finger holds the control it came down on, and may slide to its
    /// neighbour in the same cluster (◀ to ▶, JUMP to TUCK). Taps fire when the finger comes down. Positions are
    /// screen pixels with y down (as the web's); the adapter converts. No garbage after construction.
    /// </summary>
    public sealed class TouchPad
    {
        public const int Max = 10;
        public const int MaxViews = 16;
        public const int Keys = 10;

        // Sizes in millimetres. Apple's smallest comfortable target is 44 pt, about 7 mm; thumbs want more.
        public const double SteerMm = 17, JumpMm = 20, ActionMm = 14, GapMm = 3, EdgeMm = 3;
        public const double RowMm = 8, RowGapMm = 1.5, ChipMm = 15;
        /// <summary>Widths of the top row's buttons, right to left: menu, lift, gate, ski, views.</summary>
        static readonly double[] RowWidthsMm = { 10, 13, 15, 19, 14 };
        static readonly PadKey[] RowKeys = { PadKey.Menu, PadKey.Summit, PadKey.Race, PadKey.Ski, PadKey.Views };
        /// <summary>A held finger keeps a control while within this much of it (mm).</summary>
        const double SlackMm = 4;

        public readonly PadRect[] Rects = new PadRect[Keys];
        public readonly PadRect[] ViewRects = new PadRect[MaxViews];
        public int ViewCount { get; private set; }
        public double Width { get; private set; }
        public double Height { get; private set; }
        public double PixelsPerMm { get; private set; } = 1;

        /// <summary>Drawn and taking fingers (off while the menu or the feel panel covers the picture).</summary>
        public bool Shown
        {
            get => shown;
            set
            {
                if (shown == value) return;
                shown = value;
                if (!value) { Clear(); ViewsOpen = false; }
            }
        }

        /// <summary>The row of views is open.</summary>
        public bool ViewsOpen { get; set; }

        sealed class Finger
        {
            public int Id;
            public bool Live;
            /// <summary>The held control, or -1 for a finger spent on a tap.</summary>
            public int Key;
        }

        readonly Finger[] fingers = new Finger[Max];
        readonly int[] taps = new int[Keys];
        int pickedView = -1;
        bool shown = true;

        public TouchPad()
        {
            for (var i = 0; i < Max; i++) fingers[i] = new Finger();
        }

        public static bool IsHeldKey(PadKey k) => k <= PadKey.Jump;
        static bool SteerCluster(int k) => k == (int)PadKey.Left || k == (int)PadKey.Right;
        static bool ActionCluster(int k) => k is (int)PadKey.Tuck or (int)PadKey.Slide or (int)PadKey.Jump;

        /// <summary>
        /// Lay the controls out on a <paramref name="width"/>×<paramref name="height"/> pixel screen whose safe area
        /// leaves these insets (pixels) at each edge, at <paramref name="pixelsPerMm"/>.
        /// </summary>
        public void Layout(double width, double height, double insetLeft, double insetTop, double insetRight, double insetBottom,
            double pixelsPerMm, int views)
        {
            Width = width;
            Height = height;
            var mm = PixelsPerMm = Math.Max(.5, pixelsPerMm);
            ViewCount = Math.Max(0, Math.Min(MaxViews, views));
            double left = insetLeft + EdgeMm * mm, right = width - insetRight - EdgeMm * mm;
            double top = insetTop + EdgeMm * mm, bottom = height - insetBottom - EdgeMm * mm;

            // On a short screen (an iPhone SE on its side is 42 mm tall) the thumb controls shrink to fit under the row.
            var room = bottom - top - (RowMm + GapMm) * mm;
            var need = (JumpMm + GapMm + ActionMm) * mm;
            var k = Math.Min(1, room / need);
            double steer = SteerMm * mm * k, jump = JumpMm * mm * k, action = ActionMm * mm * k, gap = GapMm * mm * k;

            Rects[(int)PadKey.Left] = Box(left, bottom - steer, steer, steer);
            Rects[(int)PadKey.Right] = Box(left + steer + gap, bottom - steer, steer, steer);
            var j = Box(right - jump, bottom - jump, jump, jump);
            j.Round = true;
            Rects[(int)PadKey.Jump] = j;
            Rects[(int)PadKey.Tuck] = Box(right - jump + (jump - action) * .5, j.Y - gap - action, action, action);
            Rects[(int)PadKey.Slide] = Box(j.X - gap - action, bottom - action, action, action);

            // The top row, right to left.
            var x = right;
            for (var i = 0; i < RowKeys.Length; i++)
            {
                var w = RowWidthsMm[i] * mm;
                x -= w;
                Rects[(int)RowKeys[i]] = Box(x, top, w, RowMm * mm);
                x -= RowGapMm * mm;
            }
            // The views, in rows under it, from its left end rightward.
            double rowLeft = Rects[(int)PadKey.Views].X, chip = ChipMm * mm, chipH = RowMm * mm, step = chip + RowGapMm * mm;
            var perRow = Math.Max(1, (int)((right - rowLeft + RowGapMm * mm) / step));
            for (var i = 0; i < ViewCount; i++)
            {
                int r = i / perRow, c = i % perRow;
                ViewRects[i] = Box(rowLeft + c * step, top + (r + 1) * (chipH + RowGapMm * mm) + GapMm * mm * .5, chip, chipH);
            }
        }

        static PadRect Box(double x, double y, double w, double h) => new() { X = x, Y = y, W = w, H = h };

        /// <summary>The visible control under (x, y), or -1. View chips are <see cref="Keys"/> + index.</summary>
        public int Hit(double x, double y)
        {
            if (!shown) return -1;
            if (ViewsOpen)
                for (var i = 0; i < ViewCount; i++)
                    if (ViewRects[i].Contains(x, y)) return Keys + i;
            for (var i = ViewsOpen ? (int)PadKey.Jump + 1 : 0; i < Keys; i++)
                if (Rects[i].Contains(x, y)) return i;
            return -1;
        }

        /// <summary>Is (x, y) on one of the controls (so the picture's own touch leaves it alone)?</summary>
        public bool Captures(double x, double y) => Hit(x, y) >= 0;

        /// <summary>A finger came down. Returns whether a control took it.</summary>
        public bool Begin(int id, double x, double y)
        {
            var hit = Hit(x, y);
            if (hit < 0)
            {
                // A tap anywhere else closes the views.
                ViewsOpen = false;
                return false;
            }
            Finger free = null;
            for (var i = 0; i < Max; i++)
            {
                if (fingers[i].Live && fingers[i].Id == id) return true;
                if (!fingers[i].Live && free == null) free = fingers[i];
            }
            if (free == null) return false;
            free.Id = id;
            free.Live = true;
            free.Key = -1;
            if (hit >= Keys)
            {
                pickedView = hit - Keys;
                ViewsOpen = false;
                return true;
            }
            taps[hit]++;
            if (hit == (int)PadKey.Views)
            {
                ViewsOpen = !ViewsOpen;
                // The views cover the thumb controls while open: their fingers let go.
                if (ViewsOpen) for (var i = 0; i < Max; i++) fingers[i].Key = -1;
            }
            else if (!IsHeldKey((PadKey)hit)) ViewsOpen = false;
            if (IsHeldKey((PadKey)hit)) free.Key = hit;
            return true;
        }

        /// <summary>A finger moved: it may slide onto the other control of its cluster.</summary>
        public void Move(int id, double x, double y)
        {
            for (var i = 0; i < Max; i++)
            {
                var f = fingers[i];
                if (!f.Live || f.Id != id || f.Key < 0) continue;
                if (Rects[f.Key].Contains(x, y, SlackMm * PixelsPerMm)) return;
                var steer = SteerCluster(f.Key);
                for (var k = 0; k <= (int)PadKey.Jump; k++)
                {
                    if (k == f.Key || (steer ? !SteerCluster(k) : !ActionCluster(k))) continue;
                    if (Rects[k].Contains(x, y, SlackMm * PixelsPerMm * .5)) { f.Key = k; return; }
                }
                // Off its control and not on a neighbour: it keeps holding (thumbs wander).
                return;
            }
        }

        public void End(int id)
        {
            for (var i = 0; i < Max; i++)
                if (fingers[i].Live && fingers[i].Id == id) fingers[i].Live = false;
        }

        public void Clear()
        {
            for (var i = 0; i < Max; i++) fingers[i].Live = false;
            Array.Clear(taps, 0, taps.Length);
            pickedView = -1;
        }

        /// <summary>Is any finger on the controls?</summary>
        public bool Any
        {
            get
            {
                for (var i = 0; i < Max; i++) if (fingers[i].Live) return true;
                return false;
            }
        }

        /// <summary>Is a finger holding this control?</summary>
        public bool Down(PadKey key)
        {
            for (var i = 0; i < Max; i++)
                if (fingers[i].Live && fingers[i].Key == (int)key) return true;
            return false;
        }

        /// <summary>The fingers held on the controls, as keys.</summary>
        public HeldKeys Held() => new()
        {
            Left = Down(PadKey.Left),
            Right = Down(PadKey.Right),
            Up = Down(PadKey.Tuck),
            Down = Down(PadKey.Slide),
            Space = Down(PadKey.Jump),
        };

        /// <summary>A finger came down on this control since it was last taken.</summary>
        public bool Take(PadKey key)
        {
            if (taps[(int)key] == 0) return false;
            taps[(int)key]--;
            return true;
        }

        /// <summary>The view chip picked since last asked, or -1.</summary>
        public int TakeView()
        {
            var v = pickedView;
            pickedView = -1;
            return v;
        }

        /// <summary>Forget taps nobody asked for (once a frame, before reading the new fingers).</summary>
        public void ForgetTaps()
        {
            Array.Clear(taps, 0, taps.Length);
            pickedView = -1;
        }
    }

    /// <summary>The phone's HUD scale: the shell's 11-unit type at a size that reads at arm's length on a ~6 inch screen.</summary>
    public static class HudScale
    {
        /// <summary>Millimetres a shell unit spans on a phone: 11 units of type are about 2 mm, as 13–14 pt on iOS.</summary>
        public const double PhoneMmPerUnit = .18;
        /// <summary>When the screen does not say its density: a phone's diagonal, inches.</summary>
        public const double AssumedDiagonalInches = 6.1;

        /// <summary>Pixels per inch, or a 6.1-inch phone's when the screen says nothing.</summary>
        public static double Dpi(double reported, double width, double height) =>
            reported > 0 ? reported : Math.Sqrt(width * width + height * height) / AssumedDiagonalInches;

        public static double PixelsPerMm(double dpi) => dpi / 25.4;

        /// <summary>Device pixels per shell unit on a phone (UI Toolkit's constant pixel size).</summary>
        public static double PhonePixelsPerUnit(double dpi) => Math.Max(1, dpi * PhoneMmPerUnit / 25.4);
    }

    /// <summary>What a handheld can afford, engine-free so it is tested: worker threads and bake sizes.</summary>
    public static class MobileBudget
    {
        /// <summary>Tiles generated at once: two fewer than the cores on a desktop (2–4); on a phone half its cores
        /// (1–3), so the efficiency cores are left the job workers and the device stays cool.</summary>
        public static int TileWorkers(int cores, bool mobile) =>
            mobile ? Math.Max(1, Math.Min(3, cores / 2)) : Math.Max(2, Math.Min(4, cores - 2));

        /// <summary>The ground's shade bake: 4096² (64 MB) on a desktop, 2048² (16 MB) on a phone.</summary>
        public static int ShadeBakeSize(bool mobile) => mobile ? 2048 : 4096;
    }
}
