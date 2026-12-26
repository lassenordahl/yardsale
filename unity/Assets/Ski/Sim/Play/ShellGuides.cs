using System;
using System.Collections.Generic;
using Ski.Sim.Mountain;
using Ski.Sim.Ride;
using Ski.Sim.World;

namespace Ski.Sim.Play
{
    /// <summary>Where on the screen a mountain point is drawn (three's Vector3.project, in pixels, y down).</summary>
    public interface IGuideView
    {
        double Width { get; }
        double Height { get; }
        void Project(double x, double y, double z, out double sx, out double sy);
    }

    /// <summary>
    /// view.js signposts: a marker at each side of the screen, pointing at the nearest kind of terrain that can be
    /// reached from here by skiing down to it. Looks every 250 ms. Allocation-free once its kinds are known, given
    /// lists the caller fills (the outer mountain's surveyed runs and the wild features near the skier).
    /// </summary>
    public sealed class ShellGuides
    {
        public struct Place
        {
            public int Kind;
            public double X, Y, Z;
            /// <summary>Where a tap on the sign puts the skier, and facing which way (radians; NaN: down the hill from there).</summary>
            public double GoX, GoZ, Heading;
        }

        /// <summary>What a side shows.</summary>
        public struct Pick
        {
            public bool Shown;
            public int Kind;
            public double D, Sx, Sy;
            /// <summary>Pixels from the top of the screen, and the arrow's angle (radians, screen y down).</summary>
            public double Top, Angle;
            public long Metres;
            public double GoX, GoZ, Heading;
        }

        public readonly List<Place> Places = new();
        readonly List<string> kinds = new();
        readonly Dictionary<string, int> kindIndex = new();
        int groomed;

        // Per side and kind: the nearest candidate this look.
        const int MaxKinds = 64;
        readonly double[,] bestD = new double[2, MaxKinds], bestSx = new double[2, MaxKinds], bestSy = new double[2, MaxKinds];
        readonly double[,] bestGoX = new double[2, MaxKinds], bestGoZ = new double[2, MaxKinds], bestHeading = new double[2, MaxKinds];
        readonly bool[,] has = new bool[2, MaxKinds];
        readonly Pick[] picks = new Pick[2];
        readonly int[] shownKind = { -1, -1 };
        double guideAt = double.NegativeInfinity;

        public ShellGuides() { groomed = KindOf("Groomed run"); }

        public string KindName(int kind) => kinds[kind];
        public ref readonly Pick Side(int side) => ref picks[side];
        /// <summary>Bumped when either side changes what it says or where it is.</summary>
        public int Version { get; private set; }

        public int KindOf(string kind)
        {
            if (kindIndex.TryGetValue(kind, out var k)) return k;
            if (kinds.Count == MaxKinds) return -1;
            kinds.Add(kind);
            return kindIndex[kind] = kinds.Count - 1;
        }

        public void Add(string kind, double x, double z, double y) => Add(kind, x, z, y, x, z, double.NaN);

        /// <summary>A place whose sign takes the skier to (goX, goZ), facing <paramref name="heading"/>.</summary>
        public void Add(string kind, double x, double z, double y, double goX, double goZ, double heading)
        {
            if (double.IsNaN(x) || double.IsInfinity(x) || double.IsNaN(z) || double.IsInfinity(z)) return;
            var k = KindOf(kind);
            if (k >= 0) Places.Add(new Place { Kind = k, X = x, Y = y, Z = z, GoX = goX, GoZ = goZ, Heading = heading });
        }

        /// <summary>view.js places: what the prepared world has, in the web's order.</summary>
        public void AddWorld(WorldResult w)
        {
            var surface = w.Surface;
            void At(string kind, (double x, double z)? p) { if (p is { } q) Add(kind, q.x, q.z, surface(q.x, q.z)); }
            // Down a run and not down the hill beside it; to go there from further up it, where that is given.
            void Along(string kind, RunAt p, RunAt? go = null)
            {
                var g = go ?? p;
                Add(kind, p.X, p.Z, surface(p.X, p.Z), g.X, g.Z, Math.Atan2(g.Dx, g.Dz));
            }
            (double, double)? Mark(string name) => w.Landmarks.TryGetValue(name, out var p) ? p : null;
            At("Moguls", Mark("Moguls"));
            if (w.Parks != null && w.Parks.List.Count > 0)
                foreach (var p in w.Parks.List) At("Terrain park", (p.Entry.x, p.Entry.z));
            else At("Terrain park", w.ParkEntry is { } e ? (e.x, e.z) : Mark("Park"));
            if (w.Links != null)
                foreach (var link in w.Links) { var p = link.At(link.Length / 2); Along("Catwalk", p); }
            if (w.Cliffs != null)
                foreach (var c in w.Cliffs) At("Cliff drop", (c.X - 2.4 * c.Dx, c.Z - 2.4 * c.Dz));
            At("Powder field", Mark("Powder"));
            At("Ice chute", Mark("Chute"));
            if (w.Runs is { Count: > 0 }) { var p = w.Runs[0].At(1.5); Along("Giant slalom", p, w.Runs[0].At(.4)); }
            if (w.Runs is { Count: > 1 }) { var p = w.Runs[1].At(1.5); Along("Slalom", p, w.Runs[1].At(.4)); }
            if (w.Ponds != null)
                foreach (var p in w.Ponds.List) At("Frozen lake", (p.X, p.Z));
            // A kicker is aimed at from its in-run, above the lip.
            if (w.Ramps != null)
                foreach (var r in w.Ramps) At("Kicker", (r.X - 1.2 * r.Dx, r.Z - 1.2 * r.Dz));
            if (w.Runs != null)
                for (var i = 2; i < w.Runs.Count; i++)
                {
                    var run = w.Runs[i];
                    for (var s = 1; s < run.Length - 1; s += 1) { Along("Groomed run", run.At(s)); }
                }
        }

        /// <summary>Beyond the web game: the places below the resort, pointed at from above them.</summary>
        public void AddCountry(Country country)
        {
            if (country == null) return;
            foreach (var p in country.Places)
            {
                var (x, z) = p.At(-.55 * p.Radius, 0);
                var (gx, gz) = Country.StartOf(p);
                Add(p.Name, x, z, p.Y, gx, gz, Math.Atan2(p.Dx, p.Dz));
            }
            // A course is joined from above its first gate.
            foreach (var run in country.RaceRuns) { var p = run.At(.5); Add(Races.Title(run.Race.Kind), p.X, p.Z, p.Y, p.X, p.Z, Math.Atan2(p.Dx, p.Dz)); }
            foreach (var t in country.Trails.List)
                if (!t.Road) for (var k = 3; k < t.Line.Length - 8; k += 8) Add("Groomed run", t.Line[k].X, t.Line[k].Z, t.Line[k].Y, t.Line[k].X, t.Line[k].Z, Math.Atan2(t.Line[k].Dx, t.Line[k].Dz));
        }

        /// <summary>
        /// updateGuides: every 250 ms, pick for each side of the screen the nearest reachable kind of place.
        /// Returns true when it looked.
        /// </summary>
        /// <param name="now">Seconds.</param>
        /// <param name="hide">Wiped out, or no skier: both sides hidden.</param>
        /// <param name="onGroomed">The skier is on groomed snow: groomed runs are not pointed at.</param>
        /// <param name="surveyed">The outer mountain's surveyed run points and built marks (groom.mjs surveyedRuns).</param>
        /// <param name="wild">The wild features within 42 units (wild.near), with the ground to stand them on.</param>
        public bool Update(double now, V3 wp, bool hide, bool onGroomed, double baseRadius, IGuideView view,
            List<BuiltMark> surveyed, List<Wild.Feature> wild, SkierGround ground)
        {
            if (now - guideAt < .25) return false;
            guideAt = now;
            if (hide)
            {
                Set(0, default);
                Set(1, default);
                return true;
            }
            double w = view.Width, h = view.Height;
            view.Project(wp.X, wp.Y, wp.Z, out var mx, out var my);
            Array.Clear(has, 0, has.Length);
            foreach (var t in Places) Weigh(t.Kind, t.X, t.Y, t.Z, t.GoX, t.GoZ, t.Heading, wp, mx, my, baseRadius, onGroomed, view);
            if (surveyed != null)
                foreach (var p in surveyed) Weigh(KindOf(p.Kind ?? "Groomed run"), p.X, p.Y, p.Z, p.X, p.Z, double.NaN, wp, mx, my, baseRadius, onGroomed, view);
            if (wild != null)
                foreach (var f in wild)
                {
                    // Beyond the web game: below the resort a sign is for a place; a bump gets one only when it is close by, and out on its own.
                    if (ground?.World?.Country is { } c && !ground.InCore(f.X, f.Z) && (JsMath.Hypot(f.X - wp.X, f.Z - wp.Z) > 5 || c.PlaceAt(f.X, f.Z) != null)) continue;
                    Weigh(KindOf(f.Kind), f.X, double.IsNaN(f.Y) ? ground?.SurfaceY(f.X, f.Z) ?? wp.Y - 100 : f.Y, f.Z, f.X, f.Z, double.NaN, wp, mx, my, baseRadius, onGroomed, view);
                }

            var left = Nearest(0, shownKind[0], -1);
            // The two sides name different things where they can.
            var right = Nearest(1, shownKind[1], left);
            if (right < 0) right = Nearest(1, shownKind[1], -1);
            for (var k = 0; k < 2; k++)
            {
                var kind = k == 0 ? left : right;
                shownKind[k] = kind;
                if (kind < 0) { Set(k, default); continue; }
                double sx = bestSx[k, kind], sy = bestSy[k, kind], d = bestD[k, kind];
                var edge = k == 1 ? w - mx : -mx;
                var y = Math.Max(k == 1 ? .4 * h : .2 * h, Math.Min(.82 * h, my + (Math.Abs(sx) > 1 ? edge * sy / sx : sy)));
                Set(k, new Pick
                {
                    Shown = true, Kind = kind, D = d, Sx = sx, Sy = sy, Top = y, Angle = Math.Atan2(sy, sx),
                    Metres = (long)(JsMath.Round(d / Units.Metre / 10) * 10),
                    GoX = bestGoX[k, kind], GoZ = bestGoZ[k, kind], Heading = bestHeading[k, kind],
                });
            }
            return true;
        }

        void Set(int side, Pick p)
        {
            var was = picks[side];
            picks[side] = p;
            if (was.Shown != p.Shown || was.Kind != p.Kind || was.Metres != p.Metres || Math.Abs(was.Top - p.Top) > .5 || Math.Abs(was.Angle - p.Angle) > .01)
                Version++;
            if (!p.Shown) shownKind[side] = -1;
        }

        // Reachable: below here, on a slope that keeps the skis running, and not a whole mountain away.
        void Weigh(int kind, double x, double y, double z, double goX, double goZ, double heading, V3 wp, double mx, double my, double cap, bool onGroomed, IGuideView view)
        {
            if (kind < 0) return;
            double dx = x - wp.X, dz = z - wp.Z, d = JsMath.Hypot(dx, dz);
            if (d < 2.2 || d > 42 || wp.Y - y < .13 * d || JsMath.Hypot(x, z) > cap) return;
            if (kind == groomed && onGroomed) return;
            view.Project(x, y, z, out var px, out var py);
            double sx = px - mx, sy = py - my;
            var side = sx < 0 ? 0 : 1;
            if (!has[side, kind] || d < bestD[side, kind])
            {
                has[side, kind] = true;
                bestD[side, kind] = d;
                bestSx[side, kind] = sx;
                bestSy[side, kind] = sy;
                bestGoX[side, kind] = goX;
                bestGoZ[side, kind] = goZ;
                bestHeading[side, kind] = heading;
            }
        }

        /// <summary>Stay with the place already shown unless another is clearly nearer.</summary>
        int Nearest(int side, int keep, int skip)
        {
            var pick = -1;
            var best = double.PositiveInfinity;
            for (var k = 0; k < kinds.Count; k++)
            {
                if (!has[side, k] || k == skip) continue;
                var d = k == keep ? bestD[side, k] * .75 : bestD[side, k];
                if (pick < 0 || d < best) { pick = k; best = d; }
            }
            return pick;
        }
    }
}
