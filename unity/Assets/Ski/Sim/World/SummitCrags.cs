using System;
using System.Collections.Generic;
using Ski.Sim.Mountain;

namespace Ski.Sim.World
{
    /// <summary>
    /// The summit crest of a mountain of ridges (<see cref="Massif"/>) close to: the snow is laid as smooth there as anywhere,
    /// so this breaks the crest back to rock from end to end, teeth and ledges and ribs, bare wherever it is steep. The saddle
    /// the runs start in and the bowl under it stay snow, and all that was built up there keeps its ground.
    /// </summary>
    public static class SummitCrags
    {
        const double M = Units.Metre;
        /// <summary>All of it in to the first (units from the crest's line), none from the second.</summary>
        const double Near = 2.2, Far = 6.5;

        public static BuriedCabins.Drifts Shape(WorldResult w, Massif land)
        {
            var undo = new BuriedCabins.Drifts();
            var stands = Stands(w);
            Shape(w.Mesh, land, stands, undo);
            if (w.Bare != w.Mesh) Shape(w.Bare, land, stands, null);
            return undo;
        }

        static List<(double x, double z, double near, double far)> Stands(WorldResult w)
        {
            var list = new List<(double x, double z, double near, double far)>();
            foreach (var route in w.Routes) foreach (var p in route) list.Add((p.X, p.Z, .55, 1.1));
            foreach (var c in w.Cabins) list.Add((c[0], c[1], .6, 1.2));
            foreach (var g in w.Guards) list.Add((g.X, g.Z, .5, 1));
            foreach (var t in w.Trees) list.Add((t.X, t.Z, .04, .3));
            list.RemoveAll(s => Massif.OnCrest(s.x, s.z).d > Far + s.far);
            return list;
        }

        /// <summary>How much of the crest's rock there is at (x, z), 0 to 1, whatever stands there.</summary>
        public static double At(double x, double z)
        {
            var (t, off, d) = Massif.OnCrest(x, z);
            if (d >= Far) return 0;
            // A gully through the saddle, wider as it runs down into the bowl (off below 0).
            var open = Math.Abs(t) - 1.6 - (off < 0 ? .55 * -off : .15 * off);
            return (1 - Smooth((d - Near) / (Far - Near))) * Smooth(open / 1.4);
        }

        /// <summary>
        /// How much of the way off the summit there is at (x, z), 0 to 1: the saddle and the gully down into the bowl. The
        /// land is too steep there to hold snow of its own, and it is where every run from the top starts.
        /// </summary>
        public static double WayOff(double x, double z)
        {
            var (t, off, d) = Massif.OnCrest(x, z);
            if (d >= Far) return 0;
            var open = Math.Abs(t) - 1.6 - (off < 0 ? .55 * -off : .15 * off);
            return (1 - Smooth((d - Near) / (Far - Near))) * (1 - Smooth((open + .7) / .7));
        }

        /// <summary>What lies on the way off, at least (units: 80 cm).</summary>
        const double Laid = .06;

        static void Shape(GroundMesh g, Massif land, List<(double x, double z, double near, double far)> stands, BuriedCabins.Drifts undo)
        {
            var p = g.Position;
            var touched = new Dictionary<int, double>();
            // Only round the crest: past the end of its last horn there is none of it.
            var round = 0.0;
            foreach (var h in Massif.Horns) round = Math.Max(round, Math.Sqrt(h.t * h.t + h.off * h.off));
            round = (round + Far) * (round + Far);
            // What each vertex comes to hangs on nothing but where it is, so the cores share them out; then they are put down in order.
            var near = new List<int>();
            for (var i = 0; i < g.Count; i++)
                if ((double)p[3 * i] * p[3 * i] + (double)p[3 * i + 2] * p[3 * i + 2] <= round) near.Add(i);
            var lay = new double[near.Count];
            var rock = new double[near.Count];
            var height = new double[near.Count];
            const int Batch = 256;
            System.Threading.Tasks.Parallel.For(0, (near.Count + Batch - 1) / Batch, batch =>
            {
                for (var n = batch * Batch; n < Math.Min(near.Count, (batch + 1) * Batch); n++) Weigh(n);
            });
            void Weigh(int n)
            {
                var i = near[n];
                double x = p[3 * i], z = p[3 * i + 2];
                lay[n] = Laid * WayOff(x, z);
                if (lay[n] > g.Snow[i]) return; // no rock where the way off is
                var w = At(x, z);
                if (w <= 0) return;
                foreach (var s in stands)
                {
                    double dx = x - s.x, dz = z - s.z, d2 = dx * dx + dz * dz;
                    if (d2 < s.far * s.far) w *= Smooth((Math.Sqrt(d2) - s.near) / (s.far - s.near));
                }
                if (w <= 0) return;
                // Broken as rock breaks: blocks, and edges on the blocks.
                double Edge(double cell, uint salt) => 1 - 2 * Math.Abs(Noise(x / M, z / M, cell, salt));
                rock[n] = w;
                height[n] = land.Crag(x, z) + M * (4.5 * Edge(19, 3) + 2.6 * Edge(8.5, 4) + 1.4 * Edge(4.6, 5));
            }
            for (var n = 0; n < near.Count; n++)
            {
                var i = near[n];
                var laid = lay[n];
                if (laid > g.Snow[i])
                {
                    undo?.Record(i, p[3 * i + 1], g.Snow[i]);
                    g.Snow[i] = (float)laid;
                    continue; // no rock where the way off is
                }
                var w = rock[n];
                if (w <= 0) continue;
                undo?.Record(i, p[3 * i + 1], g.Snow[i]);
                p[3 * i + 1] = (float)(p[3 * i + 1] + w * (height[n] - p[3 * i + 1]));
                touched[i] = w;
            }
            BuriedCabins.MendNormals(g, new HashSet<int>(touched.Keys));
            if (g.Normal == null) return;
            foreach (var pair in touched)
            {
                // Snow lies on the ledges and blows off the faces.
                var i = pair.Key;
                var bare = pair.Value * Smooth((.79 + .07 * Noise(p[3 * i] / M, p[3 * i + 2] / M, 14, 6) - g.Normal[3 * i + 1]) / .07);
                if (bare > 0) g.Snow[i] = (float)(g.Snow[i] * (1 - bare));
            }
        }

        static double Smooth(double t)
        {
            var c = Math.Min(1, Math.Max(0, t));
            return c * c * (3 - 2 * c);
        }

        /// <summary>Smooth value noise, -1 to 1, on cells of <paramref name="cell"/> metres.</summary>
        static double Noise(double x, double z, double cell, uint salt)
        {
            double u = x / cell, v = z / cell, i = Math.Floor(u), j = Math.Floor(v), fu = Smooth(u - i), fv = Smooth(v - j);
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
