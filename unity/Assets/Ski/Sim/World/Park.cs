using System;
using System.Collections.Generic;

namespace Ski.Sim.World
{
    /// <summary>A box in a terrain park: where its deck starts, which way, its size and shape.</summary>
    public sealed class ParkBox
    {
        public double S, U, Len, Half, H, Arch, Lip, X, Z, Dx, Dz, Y0, Y1;
        public uint Side, Trim;
    }

    /// <summary>park.mjs: the terrain parks' lanes, boxes and kickers, as the ground and the skier see them.</summary>
    public sealed class Park
    {
        public const double Length = 5.6, Half = .6;
        static double Clamp(double v, double a = 0, double b = 1) => JsMath.Max(a, JsMath.Min(b, v));
        static double Ease(double t) { t = Clamp(t); return t * t * (3 - 2 * t); }

        /// <summary>An even, unclaimed fall line for the park, or null if the mountain has none.</summary>
        public static Run Plan(Func<double, double, double> h, double seed, Placements.Blocked blocked, List<(double x, double z)> keepOut, double reach = 20.5)
        {
            double best = 1;
            (double, double)[] winner = null;
            for (var i = 0; i < 120; i++)
            {
                double a = i * Math.PI / 60 + (Math.Abs(seed) % 13) * .004, dx = Math.Sin(a), dz = Math.Cos(a);
                for (var r0 = 4.5; r0 + Length <= reach; r0 += .5)
                {
                    (double, double) At(double t) => ((r0 + t * Length) * dx, (r0 + t * Length) * dz);
                    var (sx, sz) = At(0);
                    var (ex, ez) = At(1);
                    double y0 = h(sx, sz), drop = y0 - h(ex, ez), grade = drop / Length;
                    if (grade < .2 || grade > .5) continue;
                    var steep = 1.2 * Math.Abs(grade - .32);
                    var cost = steep;
                    for (var k = 0; k <= 16 && cost < best; k++)
                    {
                        var (x, z) = At(k / 16.0);
                        var hit = blocked(x, z, 1.1);
                        if (!hit) foreach (var (u, v) in keepOut) if (JsMath.Hypot(u - x, v - z) < 1.4) { hit = true; break; }
                        if (hit) { cost = double.PositiveInfinity; break; }
                        foreach (var u in new[] { -.55, 0, .55 }) cost = JsMath.Max(cost, Math.Abs(h(x + u * dz, z - u * dx) - (y0 - drop * k / 16)) + steep);
                    }
                    if (cost < best)
                    {
                        best = cost;
                        winner = new[] { At(0), At(.25), At(.5), At(.75), At(1) };
                    }
                }
            }
            return winner != null ? new Run(6, winner, Half) : null;
        }

        public Run Run;
        public List<ParkBox> Boxes = new();
        public List<RampSite> Ramps = new();
        public (double x, double z, double heading) Entry;
        public RunAt Middle;
        /// <summary>The gate posts at the start (x, y, z) and the banner's top.</summary>
        public (double x, double y, double z)[] Posts;
        public double GateTop;

        static readonly (double s, double u, double len, double half, double h, double arch, uint side, uint trim)[] Specs =
        {
            // Half as big again as park.mjs's (playtest 11): .46 x .05 x .03 and .5 x .046 x .026, arched .03.
            (1.6, -.46, .68, .075, .045, 0, 0x1f8a9a, 0x136273),
            (1.7, .46, .74, .07, .04, .045, 0xd93a78, 0x9c2457),
        };

        public (double x, double z, double dx, double dz) Spot(double s, double u)
        {
            var p = Run.At(s);
            return (p.X + p.Dz * u, p.Z - p.Dx * u, p.Dx, p.Dz);
        }

        /// <summary>buildPark's logic: boxes, kickers, the gate, the entry; surface is the finished ground.</summary>
        public static Park Build(Run run, Func<double, double, double> surface)
        {
            var park = new Park { Run = run };
            var gate = run.At(.5);
            park.Posts = new (double, double, double)[2];
            var sides = new[] { -1, 1 };
            for (var k = 0; k < 2; k++)
            {
                var u = sides[k] * (gate.HalfWidth + .06);
                double x = gate.X + gate.Dz * u, z = gate.Z - gate.Dx * u;
                park.Posts[k] = (x, surface(x, z), z);
            }
            park.GateTop = JsMath.Max(park.Posts[0].y, park.Posts[1].y) + .5; // .3 in park.mjs
            foreach (var spec in Specs)
            {
                var (ox, oz, odx, odz) = park.Spot(spec.s, spec.u);
                var box = new ParkBox
                {
                    S = spec.s, U = spec.u, Len = spec.len, Half = spec.half, H = spec.h, Arch = spec.arch, Side = spec.side, Trim = spec.trim,
                    X = ox, Z = oz, Dx = odx, Dz = odz, Lip = .3, Y0 = surface(ox, oz), Y1 = surface(ox + odx * spec.len, oz + odz * spec.len),
                };
                park.Boxes.Add(box);
            }
            foreach (var (s, u) in new[] { (2.6, 0.0), (4.65, 0.0) })
            {
                if (!(s < run.Length - .9)) continue;
                var (x, z, dx, dz) = park.Spot(s, u);
                var grade = (surface(x - .16 * dx, z - .16 * dz) - surface(x + .16 * dx, z + .16 * dz)) / .32;
                park.Ramps.Add(new RampSite { X = x, Z = z, Dx = dx, Dz = dz, Grade = Clamp(grade, .14, .6), Y = surface(x, z), Park = true });
            }
            var start = run.At(.25);
            park.Entry = (start.X, start.Z, Math.Atan2(start.Dx, start.Dz));
            park.Middle = run.At(run.Length * .45);
            return park;
        }

        public double BoxTop(double x, double z)
        {
            var top = double.NegativeInfinity;
            foreach (var b in Boxes)
            {
                double rx = x - b.X, rz = z - b.Z, s = rx * b.Dx + rz * b.Dz;
                if (s < -b.Lip || s > b.Len) continue;
                var q = rx * b.Dz - rz * b.Dx;
                if (Math.Abs(q) > (s < 0 ? b.Half * 1.5 : b.Half)) continue;
                var bs = b.Y0 + (b.Y1 - b.Y0) * s / b.Len;
                var t = Clamp(s / b.Len);
                top = JsMath.Max(top, s < 0 ? bs + b.H * Ease(1 + s / b.Lip) : bs + b.H + b.Arch * 4 * t * (1 - t));
            }
            return top;
        }

        public double Cap(double y, double x, double z) => JsMath.Max(y, BoxTop(x, z));
        public bool OnBox(double x, double z) => BoxTop(x, z) > double.NegativeInfinity;
    }

    /// <summary>joinParks: several parks answered as one.</summary>
    public sealed class Parks
    {
        public readonly List<Park> List;
        public Parks(List<Park> parks) { List = parks; }

        public double Cap(double y, double x, double z)
        {
            foreach (var p in List) y = p.Cap(y, x, z);
            return y;
        }

        public bool OnBox(double x, double z)
        {
            // A loop, not List.Exists: the lambda would capture (x, z) and be garbage on every snow sample.
            for (var i = 0; i < List.Count; i++)
                if (List[i].OnBox(x, z)) return true;
            return false;
        }
        public RunAt Middle => List[0].Middle;
        public (double x, double z, double heading) Entry => List[0].Entry;
    }
}
