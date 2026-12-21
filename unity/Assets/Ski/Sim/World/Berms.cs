using System;
using System.Collections.Generic;

namespace Ski.Sim.World
{
    /// <summary>
    /// berms.mjs: the windrow a snowcat leaves along each side of a groomed run, as a height field on a .02 grid that
    /// the skier rides over and the ground shader lights (bermTexture). Built once from the runs.
    /// </summary>
    public sealed class Berms
    {
        const double Centre = .05, Half = .085, Height = .03;
        public const double Top = Height * 1.15;
        public float[] Field;
        public int Nx, Nz;
        public double X0, Z0, Cell = .02;

        static double Clamp(double t) => Math.Max(0, Math.Min(1, t));
        static double Ease(double t) => Clamp(t) * Clamp(t) * (3 - 2 * Clamp(t));

        static double Lump(double s, double id) => .78 + .16 * Math.Sin(9.1 * s + 2.3 * id) + .1 * Math.Sin(23.7 * s + id) + .06 * Math.Sin(51 * s - 1.7 * id);

        public static double Profile(double u, double s, double id)
        {
            var d = u - Centre - .012 * Math.Sin(5.3 * s + id);
            var t = d < 0 ? d / (Half * .75) : d / (Half * 1.25);
            if (t <= -1 || t >= 1) return 0;
            return Height * Lump(s, id) * Math.Pow(Math.Cos(.5 * Math.PI * t), 2);
        }

        struct Station { public double S, Ex, Ez, Ax, Az, W; }

        /// <summary>buildBerms(runs, surface, open): open(x, z, run) is false where the ridge is left out.</summary>
        public static Berms Build(List<Run> runs, Func<Run, double, double, bool> open)
        {
            double x0 = double.PositiveInfinity, x1 = double.NegativeInfinity, z0 = double.PositiveInfinity, z1 = double.NegativeInfinity;
            var strips = new List<(Run run, Station[] line)>();
            foreach (var run in runs)
            {
                var n = (int)Math.Ceiling(run.Length / .035);
                foreach (var side in new[] { -1, 1 })
                {
                    var line = new Station[n + 1];
                    for (var i = 0; i <= n; i++)
                    {
                        var s = i * run.Length / n;
                        var p = run.At(s);
                        double ax = side * p.Dz, az = -side * p.Dx;
                        double ex = p.X + ax * p.HalfWidth, ez = p.Z + az * p.HalfWidth;
                        var w = Ease((p.Weight - .5) * 2) * (open(run, ex + ax * Centre, ez + az * Centre) ? 1 : 0);
                        line[i] = new Station { S = s, Ex = ex, Ez = ez, Ax = ax, Az = az, W = w };
                    }
                    for (var pass = 0; pass < 4; pass++)
                        for (var i = 1; i < line.Length - 1; i++) line[i].W = Math.Min(line[i].W, (line[i - 1].W + line[i + 1].W) / 2 + .12);
                    strips.Add((run, line));
                    foreach (var st in line)
                    {
                        x0 = Math.Min(x0, st.Ex); x1 = Math.Max(x1, st.Ex); z0 = Math.Min(z0, st.Ez); z1 = Math.Max(z1, st.Ez);
                    }
                }
            }
            var b = new Berms();
            const double cell = .02, pad = .3;
            x0 -= pad; z0 -= pad;
            var finite = !double.IsInfinity(x0);
            b.Nx = finite ? (int)Math.Ceiling((x1 + pad - x0) / cell) + 1 : 1;
            b.Nz = finite ? (int)Math.Ceiling((z1 + pad - z0) / cell) + 1 : 1;
            b.X0 = x0; b.Z0 = z0;
            b.Field = new float[b.Nx * b.Nz];
            foreach (var (run, line) in strips)
                for (var i = 0; i < line.Length - 1; i++)
                {
                    var a = line[i];
                    if (a.W <= 0 && (i == 0 || line[i - 1].W <= 0) && line[i + 1].W <= 0) continue;
                    var c = line[i + 1];
                    for (double f = 0; f < 1; f += .25)
                        for (var u = Centre - Half; u <= Centre + Half; u += .01)
                        {
                            double x = a.Ex + (c.Ex - a.Ex) * f + a.Ax * u, z = a.Ez + (c.Ez - a.Ez) * f + a.Az * u;
                            var h = (a.W + (c.W - a.W) * f) * Profile(u, a.S + (c.S - a.S) * f, run.Id);
                            var k = (int)JsMath.Round((z - z0) / cell) * b.Nx + (int)JsMath.Round((x - x0) / cell);
                            if (h > b.Field[k]) b.Field[k] = (float)h;
                        }
                }
            return b;
        }

        public double HeightAt(double x, double z)
        {
            double u = (x - X0) / Cell, v = (z - Z0) / Cell;
            if (!(u >= 0 && v >= 0 && u < Nx - 1 && v < Nz - 1)) return 0;
            int i = (int)u, j = (int)v;
            double fu = u - i, fv = v - j;
            var k = j * Nx + i;
            double a = Field[k] + (Field[k + 1] - Field[k]) * fu, b = Field[k + Nx] + (Field[k + Nx + 1] - Field[k + Nx]) * fu;
            return a + (b - a) * fv;
        }
    }
}
