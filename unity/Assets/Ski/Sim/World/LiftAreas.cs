using System;
using System.Collections.Generic;

namespace Ski.Sim.World
{
    /// <summary>
    /// The ground round a lift's terminals (beyond the web game, the owner's ask: "ski lifts should have little loading
    /// areas" and "those metal fences at the top of ski mountains near a ski lift"). At the bottom: a packed pad, a rope
    /// maze in switchbacks beside the terminal, the load line under the up-going chairs just past the bullwheel, and the
    /// operator's shack on the other side. At the top: an unload ramp off the chair side, a galvanised railing with
    /// dark caps round the back of the terminal and along the far edge of the ramp, and wooden snow fences out on
    /// the windward side. Each piece is laid only where it is clear of runs, catwalks, other lifts, cabins, guards,
    /// kickers, the pipe, ponds, ice and trees; a piece that is not clear is left out, never moved onto something.
    /// </summary>
    public static class LiftAreas
    {
        public enum Kind { Pad, Maze, LoadLine, Shack, Ramp, Rail, SnowFence }

        /// <summary>One piece of an area: what it is and its line (or, for the shack and the pad, its outline) in mountain units.</summary>
        public sealed class Piece
        {
            public Kind Kind;
            public List<(double x, double z)> Line;
        }

        /// <summary>The bottom pad (along the line from the terminal, across toward the maze), and its banks, units.</summary>
        public const double PadS0 = -.5, PadS1 = .42, PadC0 = .0, PadC1 = .6, Bank = .25;
        /// <summary>How much higher the ground beyond a top snow fence may rise (units, half a metre), looked at
        /// <see cref="Beyond"/> further out along the line: any higher and skiers come down from there into it.</summary>
        public const double Uphill = .04;
        static readonly double[] Beyond = { .3, .6, 1, 1.5 };
        /// <summary>The pad's grade up the line: about 1.5%, as a load area is built.</summary>
        public const double PadGrade = .015;

        public sealed class Area
        {
            public int Route;
            public bool Bottom;
            /// <summary>The terminal's route point.</summary>
            public double X, Y, Z;
            /// <summary>1 when laid out on the chairs' side, -1 mirrored.</summary>
            public int Mirror = 1;
            /// <summary>Along the line from the bottom to the top (unit), and across toward the up-going chairs (unit).</summary>
            public double Ux, Uz, Cx, Cz;
            public readonly List<Piece> Pieces = new();
            /// <summary>Pieces the plan wanted but found something in the way of.</summary>
            public int Dropped;

            /// <summary>The point s along the line (toward the top) and c across (toward the up-going chairs) from the terminal.</summary>
            public (double x, double z) At(double s, double c) => (X + s * Ux + c * Cx, Z + s * Uz + c * Cz);
        }

        /// <summary>The up-going chairs ride <see cref="Lifts.Gauge"/> to this side (lifts.mjs circuit: +x from route[0]).</summary>
        public static int ChairSide(List<LiftPoint> route) => route[0].Y <= route[route.Count - 1].Y ? 1 : -1;

        /// <summary>Plan the areas of every route: the bottom one and the top one.</summary>
        /// <param name="closed">Where nothing may stand (runs, built things, water, ice...), pad in units.</param>
        /// <param name="trees">Tree trunks the pieces keep clear of.</param>
        /// <param name="ground">The ground's height: a top area's snow fences stand only on a crest, where the
        /// ground beyond them (away from the lift) rises no higher, never where skiers come down past the station.</param>
        public static List<Area> Plan(List<List<LiftPoint>> routes, Func<int, double, double, double, bool> closed, IReadOnlyList<Tree> trees,
            Func<double, double, double> ground = null)
        {
            var areas = new List<Area>();
            for (var r = 0; r < routes.Count; r++)
            {
                var route = routes[r];
                if (route.Count < 2) continue;
                var first = route[0];
                var last = route[route.Count - 1];
                var length = JsMath.Hypot(last.X - first.X, last.Z - first.Z);
                if (length < 1e-6) continue;
                // lifts.mjs's frame: v along the line from route[0], +x across (u = (v.z, -v.x)) is the side the chairs go up.
                double vx = (last.X - first.X) / length, vz = (last.Z - first.Z) / length;
                var side = ChairSide(route);
                var bottom = side > 0 ? first : last;
                var top = side > 0 ? last : first;
                // Toward the top along the line, and toward the up-going chairs across it.
                double ux = side * vx, uz = side * vz;
                double cx = vz, cz = -vx;
                // Each end laid out on the chairs' side first, then mirrored (the load or unload point stays under the
                // chairs): whichever leaves out fewer pieces, the chairs' side on a tie.
                foreach (var (end, isBottom) in new[] { (bottom, true), (top, false) })
                {
                    var plain = Lay(r, isBottom, end, ux, uz, cx, cz, 1, closed, trees, ground);
                    var mirrored = Lay(r, isBottom, end, ux, uz, cx, cz, -1, closed, trees, ground);
                    areas.Add(mirrored.Dropped < plain.Dropped ? mirrored : plain);
                }
            }
            return areas;
        }

        static Area Lay(int route, bool bottom, LiftPoint at, double ux, double uz, double cx, double cz, int mirror, Func<int, double, double, double, bool> closed, IReadOnlyList<Tree> trees,
            Func<double, double, double> ground)
        {
            var area = new Area { Route = route, Bottom = bottom, X = at.X, Y = at.Y, Z = at.Z, Ux = ux, Uz = uz, Cx = cx, Cz = cz, Mirror = mirror };
            void Add(Kind kind, double pad, params (double s, double c)[] line)
            {
                var pts = new List<(double x, double z)>();
                // The load line and the ramp's head keep to the chairs; everything else follows the mirror.
                foreach (var (s, c) in line) pts.Add(area.At(s, kind == Kind.LoadLine ? c : mirror * c));
                if (kind == Kind.Ramp) pts[0] = area.At(line[0].s, line[0].c);
                if (Blocked(route, pts, closed, trees, pad)) { area.Dropped++; return; }
                if (!bottom && ground != null && kind == Kind.SnowFence && Across(pts, ux, uz))
                    foreach (var (x, z) in Dense(pts, .04))
                    {
                        var here = ground(x, z);
                        foreach (var d in Beyond)
                            if (ground(x + d * ux, z + d * uz) > here + Uphill) { area.Dropped++; return; }
                    }
                area.Pieces.Add(new Piece { Kind = kind, Line = pts });
            }
            if (bottom)
            {
                // The packed pad under the maze and the load line (an outline), then the maze's four rope lines in
                // switchbacks (open at alternate ends), its metal side and front rails, the load line under the up-going
                // chairs, and the operator's shack across the line, looking at it.
                // The pad is graded flat (Grade), its banks reaching Bank past it: all of that has to be clear.
                Add(Kind.Pad, Bank, (PadS0, PadC0), (PadS1, PadC0), (PadS1, PadC1), (PadS0, PadC1));
                for (var k = 0; k < 4; k++)
                {
                    var c = .22 + .08 * k;
                    var open = k % 2 == 0;
                    Add(Kind.Maze, .01, (open ? -.34 : -.44, c), (open ? .14 : .06, c));
                }
                Add(Kind.Rail, .02, (-.46, .54), (.34, .54), (.34, .2));
                Add(Kind.LoadLine, .01, (.27, Lifts.Gauge - .065), (.27, Lifts.Gauge + .065));
                Add(Kind.Shack, .03, (.24, -.25), (.24, -.36), (.36, -.36), (.36, -.25));
            }
            else
            {
                // The unload ramp falls away from the chairs as they arrive, short of the terminal; the railing wraps the
                // back of the terminal and runs along the ramp's far edge; snow fences stand out beyond, on the crest.
                Add(Kind.Ramp, .02, (-.27, Lifts.Gauge + .02), (-.2, .5));
                Add(Kind.Rail, .02, (-.08, -.3), (.34, -.3), (.34, .3), (.14, .3));
                Add(Kind.Rail, .02, (-.42, .6), (-.04, .6));
                Add(Kind.SnowFence, .02, (.62, -.55), (.62, .02));
                Add(Kind.SnowFence, .02, (.7, .14), (.7, .7));
                Add(Kind.SnowFence, .02, (.5, -.95), (.3, -.62));
                // One along the line on the far side, down the fall line as the lift is: it stands even where skiers
                // come down past the station, as they ride beside it rather than into it.
                Add(Kind.SnowFence, .02, (-.3, -.62), (.3, -.62));
            }
            return area;
        }

        /// <summary>Does the line run across the lift's line (rather than along it, down the fall line)?</summary>
        static bool Across(List<(double x, double z)> pts, double ux, double uz)
        {
            var (ax, az) = pts[0];
            var (bx, bz) = pts[pts.Count - 1];
            var l = JsMath.Hypot(bx - ax, bz - az);
            return l < 1e-9 || Math.Abs(((bx - ax) * ux + (bz - az) * uz) / l) < .7;
        }

        static bool Blocked(int route, List<(double x, double z)> pts, Func<int, double, double, double, bool> closed, IReadOnlyList<Tree> trees, double pad)
        {
            foreach (var (x, z) in Dense(pts, .04))
            {
                if (closed(route, x, z, pad)) return true;
                if (trees != null)
                    foreach (var t in trees)
                        if (!t.Debris && Math.Abs(t.X - x) < .1 && Math.Abs(t.Z - z) < .1 && JsMath.Hypot(t.X - x, t.Z - z) < .06 + pad) return true;
            }
            return false;
        }

        /// <summary>The line's points every step or closer (its corners kept).</summary>
        public static List<(double x, double z)> Dense(List<(double x, double z)> pts, double step)
        {
            var list = new List<(double x, double z)>();
            if (pts.Count == 1) { list.Add(pts[0]); return list; }
            for (var i = 0; i + 1 < pts.Count; i++)
            {
                var (ax, az) = pts[i];
                var (bx, bz) = pts[i + 1];
                var n = Math.Max(1, (int)Math.Ceiling(JsMath.Hypot(bx - ax, bz - az) / step));
                for (var k = 0; k < n; k++) list.Add((ax + (bx - ax) * k / n, az + (bz - az) * k / n));
            }
            list.Add(pts[pts.Count - 1]);
            return list;
        }

        /// <summary>The graded pad's height at (x, z) and how much of it holds there (1 on the pad, easing to 0 over its banks).</summary>
        public static (double y, double weight) PadAt(Area a, double x, double z)
        {
            double rx = x - a.X, rz = z - a.Z;
            double s = rx * a.Ux + rz * a.Uz, c = (rx * a.Cx + rz * a.Cz) * a.Mirror;
            double ds = Math.Max(0, Math.Max(PadS0 - s, s - PadS1)), dc = Math.Max(0, Math.Max(PadC0 - c, c - PadC1));
            var d = Math.Sqrt(ds * ds + dc * dc);
            if (d >= Bank) return (0, 0);
            var t = d / Bank;
            return (a.Y + PadGrade * Math.Max(PadS0, Math.Min(PadS1, s)), 1 - t * t * (3 - 2 * t));
        }

        /// <summary>
        /// Grades each bottom area's pad into the ground: flat at the terminal's own height, rising gently up the line,
        /// banked back into the slope round it, packed snow on it. Moves are recorded in <paramref name="undo"/>.
        /// </summary>
        public static int Grade(GroundMesh g, List<Area> areas, BuriedCabins.Drifts undo = null)
        {
            var pads = areas.FindAll(a => a.Bottom && a.Pieces.Exists(p => p.Kind == Kind.Pad));
            if (pads.Count == 0) return 0;
            var p = g.Position;
            var moved = new HashSet<int>();
            for (var i = 0; i < g.Count; i++)
            {
                double x = p[3 * i], z = p[3 * i + 2];
                foreach (var a in pads)
                {
                    if (Math.Abs(x - a.X) > 1.2 || Math.Abs(z - a.Z) > 1.2) continue;
                    var (y, w) = PadAt(a, x, z);
                    if (w <= 0) continue;
                    var now = p[3 * i + 1];
                    var to = now + w * (y - now);
                    if (Math.Abs(to - now) < 1e-7) continue;
                    undo?.Record(i, now, g.Snow[i]);
                    p[3 * i + 1] = (float)to;
                    if (w > .5) g.Snow[i] = Math.Max(g.Snow[i], .05f);
                    moved.Add(i);
                }
            }
            BuriedCabins.MendNormals(g, moved);
            return moved.Count;
        }

        /// <summary>Is (x, z) on any area's piece, within pad?</summary>
        public static bool Covers(List<Area> areas, double x, double z, double pad = 0)
        {
            if (areas == null) return false;
            foreach (var a in areas)
            {
                if (JsMath.Hypot(x - a.X, z - a.Z) > 1.4 + pad) continue;
                foreach (var p in a.Pieces)
                {
                    if (p.Kind == Kind.Pad || p.Kind == Kind.Shack)
                    {
                        if (InQuad(p.Line, x, z, pad)) return true;
                        continue;
                    }
                    foreach (var (px, pz) in Dense(p.Line, .04))
                        if (JsMath.Hypot(x - px, z - pz) < .04 + pad) return true;
                }
            }
            return false;
        }

        static bool InQuad(List<(double x, double z)> q, double x, double z, double pad)
        {
            // Convex outline: inside every edge, grown by pad.
            var sign = 0;
            for (var i = 0; i < q.Count; i++)
            {
                var (ax, az) = q[i];
                var (bx, bz) = q[(i + 1) % q.Count];
                double ex = bx - ax, ez = bz - az, l = JsMath.Hypot(ex, ez);
                var cross = (ex * (z - az) - ez * (x - ax)) / l;
                var s = Math.Sign(ex * (q[(i + 2) % q.Count].z - az) - ez * (q[(i + 2) % q.Count].x - ax));
                if (sign == 0) sign = s;
                if (cross * sign < -pad) return false;
            }
            return true;
        }
    }
}
