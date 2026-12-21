using System;
using System.Collections.Generic;

namespace Ski.Sim.World
{
    /// <summary>chute.mjs: the frozen gully on site 3, carved into a finer mesh, with its ice.</summary>
    public static class Chute
    {
        public sealed class Site
        {
            public double X, Z, S, C, Floor;
        }

        public static readonly Site Original = new() { X = -7.62744587659, Z = 2.79656447447, S = -.92684193865, C = .37545175558, Floor = -3.74 };

        static double Ease(double v) { v = JsMath.Max(0, JsMath.Min(1, v)); return v * v * (3 - 2 * v); }
        static double Bell(double v) => Math.Exp(-v * v);

        struct Section { public double T, U, D, Side, Taper; }

        static Section Cut(double x, double z, Site site)
        {
            var t = (x - site.X) * site.S + (z - site.Z) * site.C;
            var q = (x - site.X) * site.C - (z - site.Z) * site.S;
            // Frozen gully thalweg, bending across the slope into the existing outlet.
            var center = .19 + .73 * Ease((t + .89) / 1.87) + .037 * Math.Sin(6 * t + .7);
            var u = q - center;
            var side = JsMath.Sign(u);
            var radius = .158 + .037 * Math.Sin(5 * t + side) + .05 * Math.Abs(t) + .022 * Math.Sin(16 * t + side * 3) + .007 * Math.Cos(39 * t + side);
            var d = Math.Abs(u) - radius;
            var taper = Ease((t + 1.48) / .68) * Ease((1.24 - t) / .86);
            return new Section { T = t, U = u, D = d, Side = side, Taper = taper };
        }

        public static bool InIce(double x, double z, Site site = null)
        {
            var s = Cut(x, z, site ?? Original);
            return s.Taper > .05 && s.D < .13;
        }

        static (double y, double w) Carve(double x, double z, double old, Site site)
        {
            var c = Cut(x, z, site);
            double t = c.T, u = c.U, d = c.D, side = c.Side, taper = c.Taper;
            var width = .091 + .026 * Math.Sin(9 * t + side) + .08 * Bell((t - .25 * side) / .17);
            var floor = site.Floor - .61 * t + .105 * t * t + .017 * Math.Sin(5 * t) + .04 * u + .039 * Ease((d + .117) / .16);
            var v = Ease((d + .009 * Math.Sin(52 * t + side) * Math.Sin(7 * t) + .003 * Math.Sin(124 * t)) / width);
            var toe = v * v * (2 - v);
            var seam = Bell((t - .07 * toe + .12 * Math.Sin(5 * t + side) + .38) / .018) + Bell((t + .055 * toe - .04) / .016);
            var bank = old + .027 * Bell((d - width) / .13) + .009 * Math.Sin(24 * t + 3 * u);
            var target = floor + (bank - floor) * toe - .048 * seam * toe * Bell((d - width) / .093);
            var weight = taper * (1 - Ease((d - width) / .19));
            return (old + weight * (target - old), weight);
        }

        /// <summary>The carved mesh (with its glacier mask and shelter) and the carved surface function.</summary>
        public static (GroundMesh mesh, Func<double, double, double> surface) Incise(GroundMesh g, Func<double, double, double> height, Site site = null)
        {
            site ??= Original;
            double x0 = site.X, z0 = site.Z;
            var pos = new List<double>(g.Position.Length + 30000);
            foreach (var v in g.Position) pos.Add(v);
            var snow = new List<double>(g.Snow.Length + 10000);
            foreach (var v in g.Snow) snow.Add(v);
            var normal = g.Normal;
            var src = g.Index;
            var indices = new List<int>(src.Length + 60000);
            var edges = new Dictionary<long, int>();
            bool Near(int i)
            {
                double x = pos[3 * i], z = pos[3 * i + 2];
                if (Math.Abs(x - x0) > 2 || Math.Abs(z - z0) > 2) return false;
                var s = Cut(x, z, site);
                return s.T > -1.55 && s.T < 1.31 && s.D < .42;
            }
            int Mid(int a, int b, int depth)
            {
                if (depth == 1)
                {
                    var da = Cut(pos[3 * a], pos[3 * a + 2], site).D;
                    var db = Cut(pos[3 * b], pos[3 * b + 2], site).D;
                    if (!(da > -.04 && da < .20) && !(db > -.04 && db < .20)) return -1;
                }
                if (depth > 1 && !Near(a) && !Near(b)) return -1;
                var key = (long)Math.Min(a, b) * (1L << 24) + Math.Max(a, b);
                if (edges.TryGetValue(key, out var found)) return found;
                var i = snow.Count;
                for (var j = 0; j < 3; j++) pos.Add((pos[3 * a + j] + pos[3 * b + j]) * .5);
                snow.Add((snow[a] + snow[b]) * .5);
                edges[key] = i;
                return i;
            }
            void Split(int a, int b, int c, int depth)
            {
                if (depth == 0) { indices.Add(a); indices.Add(b); indices.Add(c); return; }
                int ab = Mid(a, b, depth), bc = Mid(b, c, depth), ca = Mid(c, a, depth);
                if (ab >= 0 && bc >= 0 && ca >= 0)
                {
                    Split(a, ab, ca, depth - 1); Split(ab, b, bc, depth - 1);
                    Split(ca, bc, c, depth - 1); Split(ab, bc, ca, depth - 1);
                }
                else if (ab >= 0)
                {
                    if (bc >= 0) { Split(a, ab, c, depth - 1); Split(ab, bc, c, depth - 1); Split(ab, b, bc, depth - 1); }
                    else { Split(a, ab, ca, depth - 1); Split(ab, b, c, depth - 1); Split(ab, c, ca, depth - 1); }
                }
                else if (bc >= 0) { Split(a, b, bc, depth - 1); Split(a, bc, ca, depth - 1); Split(ca, bc, c, depth - 1); }
                else { indices.Add(a); indices.Add(b); indices.Add(c); }
            }
            for (var i = 0; i < src.Length; i += 3)
            {
                int a = src[i], b = src[i + 1], c = src[i + 2];
                if (Near(a) || Near(b) || Near(c)) Split(a, b, c, 4);
                else { indices.Add(a); indices.Add(b); indices.Add(c); }
            }
            var count = snow.Count;
            var mask = new float[count];
            var shade = new float[count];
            for (var i = 0; i < count; i++)
            {
                if (!Near(i)) continue;
                var (y, w) = Carve(pos[3 * i], pos[3 * i + 2], pos[3 * i + 1], site);
                pos[3 * i + 1] = y;
                mask[i] = (float)w;
                if (w > 0)
                    for (var dir = 0; dir < 8; dir++)
                    {
                        double dx = Math.Cos(dir * Math.PI / 4), dz = Math.Sin(dir * Math.PI / 4);
                        double high = 0;
                        foreach (var step in new[] { .055, .14, .26, .44 })
                        {
                            double x = pos[3 * i] + step * dx, z = pos[3 * i + 2] + step * dz;
                            var dy = Carve(x, z, height(x, z), site).y - y;
                            high = JsMath.Max(high, dy / Math.Sqrt(step * step + dy * dy));
                        }
                        shade[i] = (float)(shade[i] + high / 8);
                    }
                snow[i] = JsMath.Max(snow[i], w * .05);
            }
            var mesh = new GroundMesh
            {
                Position = new float[pos.Count], Snow = new float[count], Index = indices.ToArray(), Glacier = mask, Shelter = shade,
            };
            for (var i = 0; i < pos.Count; i++) mesh.Position[i] = (float)pos[i];
            for (var i = 0; i < count; i++) mesh.Snow[i] = (float)snow[i];
            // The chute is outside the pistes; its additional vertices remain ungraded.
            if (g.Groom != null)
            {
                mesh.Groom = new float[count * 4];
                Array.Copy(g.Groom, mesh.Groom, g.Groom.Length);
            }
            mesh.ComputeVertexNormals();
            for (var i = 0; i < normal.Length; i += 3)
                if (!Near(i / 3)) { mesh.Normal[i] = normal[i]; mesh.Normal[i + 1] = normal[i + 1]; mesh.Normal[i + 2] = normal[i + 2]; }
            return (mesh, (x, z) => Carve(x, z, height(x, z), site).y);
        }
    }
}
