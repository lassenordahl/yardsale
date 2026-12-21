using System;
using System.Collections.Generic;
using Ski.Sim.World;

namespace Ski.Sim.Paint
{
    /// <summary>ponds.mjs pondMeshes: a sheet over each lake (the shader draws ice, snow and water on it) and shore boulders.</summary>
    public static class Tarns
    {
        public sealed class Sheet
        {
            public PondSite Site;
            public int Kind;
            public readonly List<float> Pos = new(), Shore = new();
            public readonly List<int> Idx = new();
            public double HoleX, HoleZ;
        }

        static readonly string[] Kinds = { "frozen", "half", "open" };

        public static List<Sheet> Sheets(List<PondSite> sites, Func<double, double, double> ground)
        {
            var sheets = new List<Sheet>();
            foreach (var site in sites)
            {
                var sheet = new Sheet { Site = site, Kind = Array.IndexOf(Kinds, site.Kind) };
                const int n = 80;
                var half = site.R * 1.32;
                for (var j = 0; j <= n; j++)
                    for (var i = 0; i <= n; i++)
                    {
                        double x = site.X + half * (2.0 * i / n - 1), z = site.Z + half * (2.0 * j / n - 1);
                        sheet.Pos.Add((float)x); sheet.Pos.Add((float)site.L); sheet.Pos.Add((float)z);
                        sheet.Shore.Add((float)(site.L - ground(x, z))); sheet.Shore.Add((float)Ponds.ShoreDistance(site, x, z));
                        if (i > 0 && j > 0)
                        {
                            var a = j * (n + 1) + i;
                            sheet.Idx.AddRange(new[] { a - n - 2, a - 1, a - n - 1, a - 1, a, a - n - 1 });
                        }
                    }
                sheet.HoleX = site.X + .26 * site.R * Math.Cos(site.Phase * 1.7);
                sheet.HoleZ = site.Z + .26 * site.R * Math.Sin(site.Phase * 1.7);
                sheets.Add(sheet);
            }
            return sheets;
        }

        public static Painted Boulders(List<PondSite> sites, Func<double, double, double> ground)
        {
            var mesh = new Painted { Name = "shore boulders" };
            var s = 1789;
            double Rand() => (uint)(s = JsMath.Imul(s, 1664525) + 1013904223) / 4294967296.0;
            double Jitter(double a) => a * (2 * Rand() - 1);
            var brush = new Brush(Jitter, mesh.Pos, mesh.Rgb, mesh.Idx);
            uint[] stone = { 0x3a4660, 0x4b5670, 0x5d6478, 0x2f3a55 }, cap = { 0xfff8e8, 0xf2f5fa, 0xe3ecf6 };
            foreach (var site in sites)
            {
                var count = site.Kind == "frozen" ? 5 : 11;
                for (var k = 0; k < count; k++)
                {
                    double a = Rand() * 6.283, d = 1.0 + Rand() * .16;
                    var r = site.R;
                    for (var it = 0; it < 6; it++) r *= d / Math.Max(.2, Ponds.ShoreDistance(site, site.X + r * Math.Cos(a), site.Z + r * Math.Sin(a)));
                    double x = site.X + r * Math.Cos(a), z = site.Z + r * Math.Sin(a), y = Math.Max(site.L, ground(x, z));
                    double w = .018 + Rand() * .03, tall = w * (.5 + Rand() * .35), yaw = Rand() * 3.14;
                    double ux = Math.Cos(yaw) * w, uz = Math.Sin(yaw) * w;
                    double[] across = { -Math.Sin(yaw), 0, Math.Cos(yaw) };
                    brush.Mark(new[] { x - ux, y + tall * .3, z - uz }, new[] { x + ux, y + tall * .35, z + uz }, across, w * .8, tall, stone[(int)Math.Floor(Rand() * 4)], .3);
                    brush.Mark(new[] { x - ux * .7, y + tall * .75, z - uz * .7 + .004 }, new[] { x + ux * .6, y + tall * .8, z + uz * .6 + .004 }, across, w * .5, tall * .45, stone[2], .5);
                    brush.Mark(new[] { x - ux * .8, y + tall * 1.15, z - uz * .8 }, new[] { x + ux * .75, y + tall * 1.2, z + uz * .75 }, across, w * .72, tall * .32, cap[(int)Math.Floor(Rand() * 3)], .4);
                }
            }
            return mesh;
        }
    }
}
