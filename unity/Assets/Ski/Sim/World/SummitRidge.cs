using System;
using System.Collections.Generic;

namespace Ski.Sim.World
{
    /// <summary>
    /// Beyond the web game, asked for by the owner: the summit as a mountain's. The web's ends in a smooth 60 degree cone,
    /// 25 m high on 38 degree slopes. This takes it off and puts a bent rocky ridge there: two horns with a snowy notch
    /// between them, where the skier drops in, ribs running down from them, and open snow between the ribs. It has run out
    /// into the mountain's own slopes <see cref="Reach"/> units out, and lets everything built up there stand as it stood.
    /// </summary>
    public static class SummitRidge
    {
        const double M = Units.Metre;
        /// <summary>From here out (units, 48 m) the mountain is as it was.</summary>
        public const double Reach = 3.6;
        /// <summary>The snow is the notch's in to the first (metres out) and the mountain's own from the second.</summary>
        const double Own = 11, Theirs = 27;
        /// <summary>How far the notch is under the old summit, and how steep the snow falls away from it (metres, a grade).</summary>
        const double Notch = 28, Fall = .74, Ease = 5;
        /// <summary>How steeply a rib's faces fall away to either side.</summary>
        const double Face = 1.0;

        /// <summary>The ribs, crest points as (bearing in degrees, metres out, metres over the snow): the first of each two is its horn.</summary>
        static readonly (double a, double r, double up)[][] Ribs =
        {
            new[] { (339.0, 14.0, 21.0), (346, 21, 11.5), (338, 31, 7), (341, 46, 1) }, // the north horn and its ridge
            new[] { (339.0, 14.0, 21.0), (318, 21, 9.0), (301, 32, 4.5), (298, 46, 0) }, // its west rib, the north wall of the drop
            new[] { (339.0, 14.0, 21.0), (8, 17, 9), (22, 29, 5), (20, 46, 0) }, // its east rib
            new[] { (121.0, 14.5, 14.5), (134, 23, 8), (127, 34, 5), (131, 46, 0) }, // the lower south horn and its ridge
            new[] { (121.0, 14.5, 14.5), (99, 23, 5), (86, 36, 3), (88, 46, 0) }, // its east rib
            new[] { (121.0, 14.5, 14.5), (158, 12, 6), (196, 13.5, 1) }, // a shoulder over the lift's top station
        };

        /// <summary>The gully the runs start down, from the notch between the horns (bearing in degrees, metres out): snow from side
        /// to side, <see cref="GullyHalf"/> and a quarter of a metre more for each metre down.</summary>
        static readonly (double a, double r)[] Gully = { (247, 0), (247, 7), (240, 14), (233, 24), (228, 36), (226, 52) };
        const double GullyHalf = 5, GullyWall = 6;

        /// <summary>0 in the gully, 1 clear of its walls, at (x, z) metres.</summary>
        static double OutOfGully(double x, double z)
        {
            var clear = double.PositiveInfinity;
            for (var k = 0; k + 1 < Gully.Length; k++)
            {
                var (a0, r0) = Gully[k];
                var (a1, r1) = Gully[k + 1];
                double x0 = r0 * Math.Sin(a0 * Math.PI / 180), z0 = r0 * Math.Cos(a0 * Math.PI / 180);
                double dx = r1 * Math.Sin(a1 * Math.PI / 180) - x0, dz = r1 * Math.Cos(a1 * Math.PI / 180) - z0;
                var t = Math.Min(1, Math.Max(0, ((x - x0) * dx + (z - z0) * dz) / (dx * dx + dz * dz)));
                double ex = x - x0 - t * dx, ez = z - z0 - t * dz;
                clear = Math.Min(clear, Math.Sqrt(ex * ex + ez * ez) - GullyHalf - .25 * (r0 + (r1 - r0) * t));
            }
            return Smooth(clear / GullyWall);
        }

        /// <summary>What the ridge moved, to see the web's summit again (parity checks).</summary>
        public static BuriedCabins.Drifts Shape(WorldResult w)
        {
            var undo = new BuriedCabins.Drifts();
            var top = double.NegativeInfinity;
            for (var i = 0; i < w.Mesh.Count; i++) if (JsMath.Hypot(w.Mesh.X(i), w.Mesh.Z(i)) < .6) top = Math.Max(top, w.Mesh.Y(i));
            var stands = Stands(w);
            Shape(w.Mesh, top, stands, undo);
            if (w.Bare != w.Mesh) Shape(w.Bare, top, stands, null);
            return undo;
        }

        /// <summary>What stands near the top and keeps its ground: how near nothing moves, and from where on it may (units).</summary>
        static List<(double x, double z, double near, double far)> Stands(WorldResult w)
        {
            var list = new List<(double x, double z, double near, double far)>();
            void Add(double x, double z, double near, double far) { if (JsMath.Hypot(x, z) < Reach + far) list.Add((x, z, near, far)); }
            foreach (var route in w.Routes) foreach (var p in route) Add(p.X, p.Z, .55, 1.0);
            foreach (var c in w.Cabins) Add(c[0], c[1], .5, .85);
            foreach (var g in w.Guards) Add(g.X, g.Z, .5, .9);
            foreach (var t in w.Trees) Add(t.X, t.Z, .04, .3);
            return list;
        }

        static void Shape(GroundMesh g, double top, List<(double x, double z, double near, double far)> stands, BuriedCabins.Drifts undo)
        {
            var p = g.Position;
            var touched = new HashSet<int>();
            for (var i = 0; i < g.Count; i++)
            {
                double x = p[3 * i], z = p[3 * i + 2], r = JsMath.Hypot(x, z);
                if (r >= Reach) continue;
                var w = 1 - Smooth((r - .85 * Reach) / (.15 * Reach));
                foreach (var s in stands) w *= Smooth((JsMath.Hypot(x - s.x, z - s.z) - s.near) / (s.far - s.near));
                if (w <= 0) continue;
                var down = Height(x / M, z / M, (p[3 * i + 1] - top) / M, out var rock);
                undo?.Record(i, p[3 * i + 1], g.Snow[i]);
                p[3 * i + 1] = (float)(p[3 * i + 1] + w * (top + down * M - p[3 * i + 1]));
                g.Snow[i] = (float)(g.Snow[i] + w * ((1 - rock) * .075 - g.Snow[i]));
                touched.Add(i);
            }
            BuriedCabins.MendNormals(g, touched);
            // Snow does not lie on a face: what came out steep is bare, whatever was meant.
            if (g.Normal == null) return;
            foreach (var i in touched)
            {
                var bare = Smooth((.66 - g.Normal[3 * i + 1]) / .06) * OutOfGully(p[3 * i] / M, p[3 * i + 2] / M);
                if (bare > 0) g.Snow[i] = (float)(g.Snow[i] * (1 - bare));
            }
        }

        /// <summary>The ridge at (x, z) metres from the old summit, metres over it (so below 0), where the ground was at <paramref name="old"/>, and how much of it is bare rock.</summary>
        static double Height(double x, double z, double old, out double rock)
        {
            var r = Math.Sqrt(x * x + z * z);
            var notch = -Notch - Fall * (r - Ease * (1 - Math.Exp(-r / Ease)));
            var snow = notch + (old - notch) * Smooth((r - Own) / (Theirs - Own));
            // The crests wander, so no rib is a ruled line.
            double wx = x + 2.2 * Noise(x, z, 11, 1), wz = z + 2.2 * Noise(x, z, 11, 2);
            var rib = double.NegativeInfinity;
            foreach (var line in Ribs)
                for (var k = 0; k + 1 < line.Length; k++)
                {
                    var (a0, r0, u0) = line[k];
                    var (a1, r1, u1) = line[k + 1];
                    double x0 = r0 * Math.Sin(a0 * Math.PI / 180), z0 = r0 * Math.Cos(a0 * Math.PI / 180);
                    double dx = r1 * Math.Sin(a1 * Math.PI / 180) - x0, dz = r1 * Math.Cos(a1 * Math.PI / 180) - z0;
                    var t = Math.Min(1, Math.Max(0, ((wx - x0) * dx + (wz - z0) * dz) / (dx * dx + dz * dz)));
                    double ex = wx - x0 - t * dx, ez = wz - z0 - t * dz;
                    rib = Math.Max(rib, snow + u0 + (u1 - u0) * t - Face * Math.Sqrt(ex * ex + ez * ez));
                }
            // The way down between them is open.
            if (rib > snow) rib = snow + (rib - snow) * OutOfGully(x, z);
            // Broken as rock breaks, only where it stands out of the snow.
            var over = Smooth((rib - snow) / 5);
            rib += over * (2.8 * (1 - 2 * Math.Abs(Noise(x, z, 8.5, 3))) + 1.7 * (1 - 2 * Math.Abs(Noise(x, z, 4.2, 4))));
            const double soft = 1.1;
            var high = Math.Max(rib, snow);
            var y = high + soft * Math.Log(1 + Math.Exp(-Math.Abs(rib - snow) / soft));
            rock = Smooth((rib - snow - 1.2 + 1.6 * Noise(x, z, 6, 5)) / 1.6) * OutOfGully(x, z);
            return y;
        }

        static double Smooth(double t)
        {
            var c = Math.Min(1, Math.Max(0, t));
            return c * c * (3 - 2 * c);
        }

        /// <summary>Smooth value noise, -1 to 1, on cells of <paramref name="cell"/> metres.</summary>
        static double Noise(double x, double z, double cell, uint salt)
        {
            double u = x / cell, v = z / cell, i = Math.Floor(u), j = Math.Floor(v);
            double fu = Smooth(u - i), fv = Smooth(v - j);
            double At(double a, double b)
            {
                unchecked
                {
                    var h = (uint)(int)a * 374761393u + (uint)(int)b * 668265263u + salt * 2246822519u;
                    h = (h ^ (h >> 13)) * 1274126177u;
                    return (h ^ (h >> 16)) / 2147483647.5 - 1;
                }
            }
            return (At(i, j) * (1 - fu) + At(i + 1, j) * fu) * (1 - fv) + (At(i, j + 1) * (1 - fu) + At(i + 1, j + 1) * fu) * fv;
        }
    }
}
