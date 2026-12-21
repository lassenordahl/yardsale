using System;
using System.Collections.Generic;
using Ski.Sim.World;

namespace Ski.Sim.Paint
{
    /// <summary>tracks.mjs: animal trails through the forest snow, as quads with a dent (uv) and shade (lit wall, depth).</summary>
    public sealed class AnimalTracks
    {
        public readonly List<float> Pos = new(), Uv = new(), Shade = new();
        public readonly List<int> Idx = new();
        public int Prints => Idx.Count / 6;

        const double Up = .0014, Size = 1.7;

        public static AnimalTracks Build(Func<double, double, double> surface, List<Tree> trees, Placements.Blocked blocked, double seed = 178)
        {
            var o = new AnimalTracks();
            var s = (uint)(JsMath.ToInt32(seed) ^ 0x7a11);
            double Rand() => (s = (uint)(JsMath.Imul((int)s, 1664525) + 1013904223)) / 4294967296.0;
            var cells = new Dictionary<double, List<Tree>>();
            static double Key(double x, double z) => Math.Floor(x / 2) * 4096 + Math.Floor(z / 2);
            foreach (var t in trees)
            {
                var k = Key(t.X, t.Z);
                if (!cells.TryGetValue(k, out var list)) cells[k] = list = new List<Tree>();
                list.Add(t);
            }
            Tree? NextTree(double x, double z, double hx, double hz)
            {
                Tree? best = null;
                var score = double.NegativeInfinity;
                for (var i = -1; i <= 1; i++)
                    for (var j = -1; j <= 1; j++)
                    {
                        if (!cells.TryGetValue(Key(x + 2 * i, z + 2 * j), out var list)) continue;
                        foreach (var t in list)
                        {
                            double dx = t.X - x, dz = t.Z - z, d = JsMath.Hypot(dx, dz);
                            if (d < .5 || d > 3.2) continue;
                            var v = (dx * hx + dz * hz) / d + .9 * Rand() - .12 * d;
                            if (v > score) { score = v; best = t; }
                        }
                    }
                return best;
            }
            void Print(double x, double z, double fx, double fz, double length, double width, double depth)
            {
                var y = surface(x, z);
                const double e = .02;
                double gx = (surface(x + e, z) - surface(x - e, z)) / (2 * e), gz = (surface(x, z + e) - surface(x, z - e)) / (2 * e);
                var b = o.Pos.Count / 3;
                length *= Size; width *= Size;
                foreach (var (a, c) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                {
                    double ox = fx * a * length - fz * c * width, oz = fz * a * length + fx * c * width;
                    o.Pos.Add((float)(x + ox)); o.Pos.Add((float)(y + gx * ox + gz * oz + Up)); o.Pos.Add((float)(z + oz));
                    o.Uv.Add(a); o.Uv.Add(c);
                    o.Shade.Add(.9 * ox - .44 * oz < 0 ? 1 : 0); o.Shade.Add((float)depth);
                }
                o.Idx.Add(b); o.Idx.Add(b + 1); o.Idx.Add(b + 2); o.Idx.Add(b); o.Idx.Add(b + 2); o.Idx.Add(b + 3);
            }
            var starts = trees.FindAll(t => JsMath.Hypot(t.X, t.Z) < 24);
            var trails = Math.Min(95, starts.Count / 22);
            for (var n = 0; n < trails; n++)
            {
                var from = starts[(int)Math.Floor(Rand() * starts.Count)];
                var kind = Rand() < .5 ? "hare" : Rand() < .6 ? "fox" : "deer";
                double x = from.X + .08, z = from.Z + .05, a = Rand() * 6.283, hx = Math.Cos(a), hz = Math.Sin(a);
                var target = NextTree(x, z, hx, hz);
                var beat = 0;
                var stride = kind == "hare" ? .095 : kind == "fox" ? .034 : .05;
                var steps = (int)Math.Floor((4 + Rand() * 7) / stride);
                for (var i = 0; i < steps && target != null; i++)
                {
                    var tg = target.Value;
                    double tx = tg.X + .09 * hz - x, tz = tg.Z - .09 * hx - z, td = JsMath.Hypot(tx, tz);
                    if (td < .16) { target = NextTree(x, z, hx, hz); continue; }
                    const double turn = .22;
                    hx += turn * (tx / td - hx) + .05 * (Rand() - .5);
                    hz += turn * (tz / td - hz) + .05 * (Rand() - .5);
                    var weave = .09 * Math.Sin(i * stride * 8 + n);
                    (hx, hz) = (hx - weave * hz, hz + weave * hx);
                    var hl = JsMath.Hypot(hx, hz);
                    hx /= hl; hz /= hl;
                    x += hx * stride; z += hz * stride;
                    if (blocked(x, z, .06)) break;
                    double lx = -hz, lz = hx;
                    Print(x - hx * stride * .5, z - hz * stride * .5, hx, hz, stride * .42, kind == "fox" ? .0028 : .0052, .3);
                    if (kind == "hare")
                    {
                        Print(x + lx * .007, z + lz * .007, hx, hz, .0085, .0034, .9);
                        Print(x - lx * .007, z - lz * .007, hx, hz, .0085, .0034, .9);
                        Print(x - hx * .02 + lx * .002, z - hz * .02 + lz * .002, hx, hz, .0036, .003, .7);
                        Print(x - hx * .03 - lx * .002, z - hz * .03 - lz * .002, hx, hz, .0036, .003, .7);
                    }
                    else if (kind == "fox")
                    {
                        var w = (beat++ % 2 != 0 ? 1 : -1) * .0012;
                        Print(x + lx * w, z + lz * w, hx, hz, .0042, .0034, .8);
                    }
                    else
                    {
                        var w = (beat++ % 2 != 0 ? 1 : -1) * .0065;
                        Print(x + lx * w, z + lz * w, hx, hz, .0062, .0036, 1);
                        Print(x + lx * w - hx * .012, z + lz * w - hz * .012, hx, hz, .009, .0016, .45);
                    }
                }
            }
            return o;
        }
    }
}
