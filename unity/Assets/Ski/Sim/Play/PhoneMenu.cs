using System;

namespace Ski.Sim.Play
{
    /// <summary>A box on the screen in pixels, y down.</summary>
    public struct MenuRect
    {
        public double X, Y, W, H;

        public double Right => X + W;
        public double Bottom => Y + H;

        /// <summary>Is (x, y) on it, with <paramref name="grow"/> pixels of slack all round?</summary>
        public bool Contains(double x, double y, double grow = 0) =>
            x >= X - grow && x <= X + W + grow && y >= Y - grow && y <= Y + H + grow;

        public bool Overlaps(MenuRect o) => X < o.Right && o.X < Right && Y < o.Bottom && o.Y < Bottom;
    }

    /// <summary>What a finger on the phone menu landed on.</summary>
    public enum MenuItem
    {
        None = -1,
        /// <summary>The menu's icon, top left: opens and closes it.</summary>
        Icon,
        /// <summary>A view to drop at (the footer's landmark chips, Pipe included).</summary>
        View,
        /// <summary>A ski, by index into <see cref="Ride.Skis.All"/>.</summary>
        Ski,
        /// <summary>Back to the first gate of the course (G).</summary>
        Retry,
        /// <summary>The lift to the summit (T).</summary>
        Lift,
        /// <summary>The page chrome: Mountain size, time, Feel, the camera (C).</summary>
        Settings,
    }

    /// <summary>
    /// The phone's menu (beyond the web game; the web's phone page has a Menu button too). The phone has no visible
    /// controls: skiing is the web's picture gestures (<see cref="ShellTouch"/>) anywhere on the screen. This is the one
    /// thing drawn to touch: a small icon at the top left inside the safe area (clear of the notch or Dynamic Island)
    /// that opens a panel under it: RETRY · LIFT · SETTINGS, the views to drop at, and every ski by name with the one
    /// on marked. While open, every finger that comes down is the menu's (a tap outside the panel closes it), so menu
    /// touches never steer; a pick closes it. Positions are screen pixels with y down; the adapter converts. Engine-free
    /// and without garbage after construction.
    /// </summary>
    public sealed class PhoneMenu
    {
        public const int MaxViews = 16, MaxSkis = 8;

        // Sizes in millimetres. Apple's smallest comfortable target is 44 pt, about 7 mm.
        public const double IconMm = 9, EdgeMm = 2.5, GapMm = 1.5, PadMm = 2.5, HeadMm = 5, ChipMm = 8, RowMm = 9,
            WidthMm = 64, ChipMinWidthMm = 10.5;
        /// <summary>The icon takes a finger this far outside its box (mm): it is small to look at, not to hit.</summary>
        public const double IconSlackMm = 2.5;
        /// <summary>The smallest a row may shrink to on a short screen (mm, about Apple's 44 pt).</summary>
        public const double MinRowMm = 6.9;

        public MenuRect Icon, Panel, ActionsHead, ViewsHead, SkisHead, Retry, Lift, Settings;
        public readonly MenuRect[] ViewRects = new MenuRect[MaxViews];
        public readonly MenuRect[] SkiRects = new MenuRect[MaxSkis];
        public int ViewCount { get; private set; }
        public int SkiCount { get; private set; }
        public double Width { get; private set; }
        public double Height { get; private set; }
        public double PixelsPerMm { get; private set; } = 1;
        /// <summary>The skis are rows (name and model); on a short screen, chips side by side (names only).</summary>
        public bool SkisInRows { get; private set; } = true;

        /// <summary>The panel is open.</summary>
        public bool Open { get; set; }

        /// <summary>Drawn and taking fingers (off while the settings or the feel panel cover the picture).</summary>
        public bool Shown
        {
            get => shown;
            set
            {
                if (shown == value) return;
                shown = value;
                if (!value) Open = false;
            }
        }

        bool shown = true;
        int pickedView = -1, pickedSki = -1;
        bool retry, lift, settings;

        /// <summary>
        /// Lay the menu out on a <paramref name="width"/>×<paramref name="height"/> pixel screen whose safe area leaves
        /// these insets (pixels) at each edge, at <paramref name="pixelsPerMm"/>.
        /// </summary>
        public void Layout(double width, double height, double insetLeft, double insetTop, double insetRight, double insetBottom,
            double pixelsPerMm, int views, int skis)
        {
            Width = width;
            Height = height;
            var mm = PixelsPerMm = Math.Max(.5, pixelsPerMm);
            ViewCount = Math.Max(0, Math.Min(MaxViews, views));
            SkiCount = Math.Max(0, Math.Min(MaxSkis, skis));
            double left = insetLeft + EdgeMm * mm, right = width - insetRight - EdgeMm * mm;
            double top = insetTop + EdgeMm * mm, bottom = height - insetBottom - EdgeMm * mm;

            Icon = Box(left, top, IconMm * mm, IconMm * mm);

            var panelW = Math.Min(right - left, WidthMm * mm);
            var inner = panelW - 2 * PadMm * mm;
            var gap = GapMm * mm;
            var perRow = Math.Max(2, Math.Min(4, (int)((inner + gap) / (ChipMinWidthMm * mm + gap))));
            var viewRows = (ViewCount + perRow - 1) / perRow;

            // Heights: pads, three heads, the actions row, the view chips, the ski rows. On a short screen the skis
            // become one row of chips (names only), then the rows shrink together (not under MinRowMm), the heads and
            // gaps with them.
            var panelTop = Icon.Bottom + gap;
            var room = (bottom - panelTop) / mm;
            var skiPerRow = Math.Max(1, Math.Min(SkiCount, 4));
            var skiChipRows = SkiCount == 0 ? 0 : (SkiCount + skiPerRow - 1) / skiPerRow;
            double Need(bool rowsOfSkis) => RowMm + viewRows * ChipMm + (rowsOfSkis ? SkiCount * RowMm : skiChipRows * RowMm)
                + 2 * PadMm + 3 * HeadMm + (viewRows + (rowsOfSkis ? SkiCount : skiChipRows)) * GapMm;
            SkisInRows = room / Need(true) >= MinRowMm / ChipMm; // rows, shrunk if need be, while they stay a fingertip
            var k = Math.Min(1, room / Need(SkisInRows));
            var rowK = Math.Max(MinRowMm / ChipMm, k);
            double row = RowMm * mm * rowK, chip = ChipMm * mm * rowK, head = HeadMm * mm * k, g = gap * k, pad = PadMm * mm * k;

            double x0 = left + PadMm * mm, y = panelTop + pad;
            ActionsHead = Box(x0, y, inner, head);
            y += head;
            var third = (inner - 2 * gap) / 3;
            Retry = Box(x0, y, third, row);
            Lift = Box(x0 + third + gap, y, third, row);
            Settings = Box(x0 + 2 * (third + gap), y, third, row);
            y += row + g;

            ViewsHead = Box(x0, y, inner, head);
            y += head;
            var chipW = (inner - (perRow - 1) * gap) / perRow;
            for (var i = 0; i < ViewCount; i++)
            {
                int r = i / perRow, c = i % perRow;
                ViewRects[i] = Box(x0 + c * (chipW + gap), y + r * (chip + g), chipW, chip);
            }
            y += viewRows * (chip + g);

            SkisHead = Box(x0, y, inner, head);
            y += head;
            if (SkisInRows)
                for (var i = 0; i < SkiCount; i++)
                {
                    SkiRects[i] = Box(x0, y, inner, row);
                    y += row + g;
                }
            else
            {
                var skiW = (inner - (skiPerRow - 1) * gap) / skiPerRow;
                for (var i = 0; i < SkiCount; i++)
                    SkiRects[i] = Box(x0 + i % skiPerRow * (skiW + gap), y + i / skiPerRow * (row + g), skiW, row);
                y += skiChipRows * (row + g);
            }
            Panel = Box(left, panelTop, panelW, y - g + pad - panelTop);
        }

        static MenuRect Box(double x, double y, double w, double h) => new() { X = x, Y = y, W = w, H = h };

        /// <summary>What is under (x, y): the icon (closed or open), else with the panel open an item in it.</summary>
        public MenuItem Hit(double x, double y, out int index)
        {
            index = -1;
            if (!shown) return MenuItem.None;
            if (Icon.Contains(x, y, IconSlackMm * PixelsPerMm)) return MenuItem.Icon;
            if (!Open) return MenuItem.None;
            if (Retry.Contains(x, y)) return MenuItem.Retry;
            if (Lift.Contains(x, y)) return MenuItem.Lift;
            if (Settings.Contains(x, y)) return MenuItem.Settings;
            for (var i = 0; i < ViewCount; i++)
                if (ViewRects[i].Contains(x, y)) { index = i; return MenuItem.View; }
            for (var i = 0; i < SkiCount; i++)
                if (SkiRects[i].Contains(x, y)) { index = i; return MenuItem.Ski; }
            return MenuItem.None;
        }

        /// <summary>Would a finger coming down at (x, y) be the menu's (so the picture's gestures leave it alone)?</summary>
        public bool Captures(double x, double y) => shown && (Open || Hit(x, y, out _) == MenuItem.Icon);

        /// <summary>A finger came down. Returns whether the menu took it (then it is the menu's until it lifts).</summary>
        public bool Begin(double x, double y)
        {
            if (!shown) return false;
            var hit = Hit(x, y, out var index);
            switch (hit)
            {
                case MenuItem.Icon: Open = !Open; return true;
                case MenuItem.None:
                    if (!Open) return false;
                    // Open: a tap outside the panel closes it; one on the panel's own ground does nothing. Either way
                    // the finger is the menu's, not a turn.
                    if (!Panel.Contains(x, y)) Open = false;
                    return true;
                case MenuItem.View: pickedView = index; break;
                case MenuItem.Ski: pickedSki = index; break;
                case MenuItem.Retry: retry = true; break;
                case MenuItem.Lift: lift = true; break;
                case MenuItem.Settings: settings = true; break;
            }
            Open = false;
            return true;
        }

        /// <summary>The view picked since last asked, or -1.</summary>
        public int TakeView()
        {
            var v = pickedView;
            pickedView = -1;
            return v;
        }

        /// <summary>The ski picked since last asked, or -1.</summary>
        public int TakeSki()
        {
            var v = pickedSki;
            pickedSki = -1;
            return v;
        }

        /// <summary>Was this action picked since last asked (Retry, Lift or Settings)?</summary>
        public bool Take(MenuItem item)
        {
            bool was;
            switch (item)
            {
                case MenuItem.Retry: was = retry; retry = false; return was;
                case MenuItem.Lift: was = lift; lift = false; return was;
                case MenuItem.Settings: was = settings; settings = false; return was;
                default: return false;
            }
        }

        /// <summary>Forget picks nobody asked for (once a frame, before reading the new fingers).</summary>
        public void ForgetPicks()
        {
            pickedView = pickedSki = -1;
            retry = lift = settings = false;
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
