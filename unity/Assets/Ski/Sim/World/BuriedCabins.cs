using System;
using System.Collections.Generic;
using Ski.Sim.Paint;

namespace Ski.Sim.World
{
    /// <summary>
    /// Cabins under the snow (beyond the web game, the owner's ask: "sometimes cabins are under the snow"), as on Donner
    /// Summit in a big winter: some are drifted in to the eaves with only the roof showing, some are a smooth mound with a
    /// chimney poking out and smoke rising. The drift is real ground: the core's snow is raised into a mound over the
    /// cabin, so it is skied over like any other snow. A mound goes only where all of it is clear of runs, lifts and
    /// their areas, other cabins, guards, kickers, the pipe and water; a cabin with no room for one stays as it is.
    /// </summary>
    public static class BuriedCabins
    {
        public enum Level { Standing = 0, ToTheEaves = 1, Under = 2 }

        /// <summary>How far past the hut the drift stays at its full height (units): wider than the core's coarsest cell.</summary>
        public const double Flat = .11;

        public sealed class Burial
        {
            public int Cabin;
            public Level Level;
            /// <summary>Centre, yaw, the hut's half-extents in its own frame (units), the ground it stands on and its roof's top over that.</summary>
            public double X, Z, Yaw, HalfX, HalfZ, Base, Roof;
            /// <summary>The mound's plateau over <see cref="Base"/>, and how far it falls away past the hut.</summary>
            public double Height, Reach;
            /// <summary>Where the chimney comes out, in the hut's frame (units).</summary>
            public double FlueX, FlueZ;

            /// <summary>The hut's frame: (lx, lz) of a world point.</summary>
            public (double lx, double lz) Local(double x, double z)
            {
                double c = Math.Cos(Yaw), s = Math.Sin(Yaw), rx = x - X, rz = z - Z;
                return (rx * c - rz * s, rx * s + rz * c);
            }

            public (double x, double z) World(double lx, double lz)
            {
                double c = Math.Cos(Yaw), s = Math.Sin(Yaw);
                return (X + lx * c + lz * s, Z - lx * s + lz * c);
            }

            /// <summary>How high the mound stands over the ground the hut was on, at (x, z): 0 outside its reach.</summary>
            public double MoundAt(double x, double z)
            {
                var (lx, lz) = Local(x, z);
                double ox = Math.Max(0, Math.Abs(lx) - HalfX - Flat), oz = Math.Max(0, Math.Abs(lz) - HalfZ - Flat);
                var d = Math.Sqrt(ox * ox + oz * oz);
                if (d >= Reach) return 0;
                var t = 1 - d / Reach;
                var ease = t * t * (3 - 2 * t);
                // A rounded crown over the hut, and a drift that runs a little longer on the lee (+lz) end.
                var crown = .018 * Math.Max(0, 1 - (lx * lx) / ((HalfX + Flat) * (HalfX + Flat)) - (lz * lz) / ((HalfZ + Flat) * (HalfZ + Flat)));
                var ripple = .006 * Math.Sin(31 * lx + 7 * lz) * ease * (1 - ease);
                return Height * ease + crown * (d == 0 ? 1 : ease) + ripple;
            }
        }

        /// <summary>The share of cabins buried (seeded): a third under, a third to the eaves, a third standing.</summary>
        public static Level LevelFor(int rank) => (rank % 3) switch { 0 => Level.Under, 1 => Level.ToTheEaves, _ => Level.Standing };

        /// <summary>
        /// Which cabins are buried and how deep. <paramref name="clear"/> says whether (x, z) is free of everything a mound
        /// must not cover (it is asked about the mound's whole outline, pad in units); <paramref name="other"/> is the
        /// cabin index being asked about, so a cabin's own footprint does not block its own mound.
        /// </summary>
        public static List<Burial> Plan(List<double[]> cabins, Func<double, double, double> surface, double seed, Func<int, double, double, double, bool> blocked)
        {
            var burials = new List<Burial>();
            var order = new List<(int i, double key)>();
            for (var i = 0; i < cabins.Count; i++)
            {
                var h = Math.Sin(cabins[i][0] * 127.1 + cabins[i][1] * 311.7 + seed * 74.7) * 43758.5453;
                order.Add((i, h - Math.Floor(h)));
            }
            order.Sort((a, b) => a.key != b.key ? a.key.CompareTo(b.key) : a.i.CompareTo(b.i));
            for (var rank = 0; rank < order.Count; rank++)
            {
                var i = order[rank].i;
                var level = LevelFor(rank);
                if (level == Level.Standing) continue;
                var c = cabins[i];
                var b = Measure(surface, c, i);
                // Under: the plateau clears the roof; to the eaves: the walls are hidden, the roof stands out.
                foreach (var tried in level == Level.Under ? new[] { Level.Under, Level.ToTheEaves } : new[] { Level.ToTheEaves })
                {
                    b.Level = tried;
                    b.Height = tried == Level.Under ? b.Roof + .035 : b.Roof * .4;
                    b.Reach = b.Height / Math.Tan(24 * Math.PI / 180) + .06;
                    if (!Blocked(b, blocked)) { burials.Add(b); break; }
                }
            }
            // At least one all under where any cabin has room: deepen a drift, or bury one that was left standing.
            if (!burials.Exists(b => b.Level == Level.Under))
                for (var rank = 0; rank < order.Count; rank++)
                {
                    var i = order[rank].i;
                    var b = Measure(surface, cabins[i], i);
                    b.Level = Level.Under;
                    b.Height = b.Roof + .035;
                    b.Reach = b.Height / Math.Tan(24 * Math.PI / 180) + .06;
                    if (Blocked(b, blocked)) continue;
                    burials.RemoveAll(o => o.Cabin == i);
                    burials.Add(b);
                    break;
                }
            burials.Sort((a, b) => a.Cabin.CompareTo(b.Cabin));
            return burials;
        }

        static Burial Measure(Func<double, double, double> surface, double[] c, int index)
        {
            var layers = Cabin.Build(surface, c[0], c[1], c[2], c.Length > 3 ? c[3] : 178);
            double x0 = double.MaxValue, x1 = double.MinValue, z0 = double.MaxValue, z1 = double.MinValue, top = 0;
            foreach (var layer in layers)
            {
                var flue = layer.Name == "Flue";
                for (var k = 0; k < layer.Count; k++)
                {
                    double x = layer.Pos[3 * k] * layer.Scale, y = layer.Pos[3 * k + 1] * layer.Scale, z = layer.Pos[3 * k + 2] * layer.Scale;
                    if (!flue) top = Math.Max(top, y);
                    x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); z0 = Math.Min(z0, z); z1 = Math.Max(z1, z);
                }
            }
            // Cabin.Build's frame: world = (X + x cos + z sin, Z - x sin + z cos); keep the hut's box centred on its own middle.
            double mx = (x0 + x1) / 2, mz = (z0 + z1) / 2, cy = Math.Cos(c[2]), sy = Math.Sin(c[2]);
            var b = new Burial
            {
                Cabin = index, X = c[0] + mx * cy + mz * sy, Z = c[1] - mx * sy + mz * cy, Yaw = c[2],
                HalfX = (x1 - x0) / 2, HalfZ = (z1 - z0) / 2, Base = surface(c[0], c[1]), Roof = top,
            };
            b.FlueX = -.25 * b.HalfX;
            b.FlueZ = .3 * b.HalfZ;
            return b;
        }

        static bool Blocked(Burial b, Func<int, double, double, double, bool> blocked)
        {
            var r = Flat + b.Reach + .02;
            for (var k = 0; k < 24; k++)
            {
                var a = 2 * Math.PI * k / 24;
                foreach (var f in new[] { 1.0, .55 })
                {
                    double lx = Math.Sign(Math.Cos(a)) * Math.Min(Math.Abs(Math.Cos(a)) * 2, 1) * (b.HalfX + r * f);
                    double lz = Math.Sign(Math.Sin(a)) * Math.Min(Math.Abs(Math.Sin(a)) * 2, 1) * (b.HalfZ + r * f);
                    var (x, z) = b.World(lx, lz);
                    if (blocked(b.Cabin, x, z, .03)) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// The ground as it is now, kept (on a fine grid round each burial) for after the drifts are raised: what the
        /// buried cabins stand on. Elsewhere it is the live surface.
        /// </summary>
        public static Func<double, double, double> Before(Func<double, double, double> surface, List<Burial> burials)
        {
            const double step = .01;
            var boxes = new List<(double x0, double z0, int n, double[] h)>();
            foreach (var b in burials)
            {
                var r = Math.Max(b.HalfX, b.HalfZ) + .05;
                var n = (int)Math.Ceiling(2 * r / step) + 1;
                double x0 = b.X - r, z0 = b.Z - r;
                var h = new double[n * n];
                for (var j = 0; j < n; j++)
                    for (var i = 0; i < n; i++) h[j * n + i] = surface(x0 + i * step, z0 + j * step);
                boxes.Add((x0, z0, n, h));
            }
            return (x, z) =>
            {
                foreach (var (x0, z0, n, h) in boxes)
                {
                    double fx = (x - x0) / step, fz = (z - z0) / step;
                    if (fx < 0 || fz < 0 || fx >= n - 1 || fz >= n - 1) continue;
                    int i = (int)fx, j = (int)fz;
                    double tx = fx - i, tz = fz - j;
                    return (h[j * n + i] * (1 - tx) + h[j * n + i + 1] * tx) * (1 - tz) + (h[(j + 1) * n + i] * (1 - tx) + h[(j + 1) * n + i + 1] * tx) * tz;
                }
                return surface(x, z);
            };
        }

        /// <summary>
        /// Raises the core's snow into each burial's mound (the ground only ever goes up) with deep snow on it, and
        /// mends the normals round them. Returns how many vertices moved.
        /// </summary>
        public static int Shape(GroundMesh g, List<Burial> burials, Drifts undo = null)
        {
            if (burials.Count == 0) return 0;
            var p = g.Position;
            var touched = new HashSet<int>();
            for (var i = 0; i < g.Count; i++)
            {
                double x = p[3 * i], z = p[3 * i + 2];
                foreach (var b in burials)
                {
                    var far = Math.Max(b.HalfX, b.HalfZ) + Flat + b.Reach + .05;
                    if (Math.Abs(x - b.X) > far || Math.Abs(z - b.Z) > far) continue;
                    var rise = b.MoundAt(x, z);
                    if (rise <= 0) continue;
                    var target = b.Base + rise;
                    if (target <= p[3 * i + 1]) continue;
                    if (undo != null && !touched.Contains(i)) undo.Record(i, p[3 * i + 1], g.Snow[i]);
                    p[3 * i + 1] = (float)target;
                    g.Snow[i] = Math.Max(g.Snow[i], .12f);
                    touched.Add(i);
                }
            }
            MendNormals(g, touched);
            return touched.Count;
        }

        /// <summary>Recomputes the normals of the moved vertices and their neighbours only: the rest of the mesh keeps its own.</summary>
        public static void MendNormals(GroundMesh g, HashSet<int> touched)
        {
            if (touched.Count == 0 || g.Normal == null) return;
            var p = g.Position;
            // Mend the normals of the moved vertices and their neighbours only: the rest of the mesh keeps its own.
            // Marks by vertex and not a set: this walks every triangle of the core, a million and more, at each call.
            var mark = new byte[g.Count];
            foreach (var v in touched) mark[v] = 2;
            var idx = g.Index;
            for (var t = 0; t < idx.Length; t += 3)
                if (mark[idx[t]] == 2 || mark[idx[t + 1]] == 2 || mark[idx[t + 2]] == 2)
                    for (var k = 0; k < 3; k++) if (mark[idx[t + k]] == 0) mark[idx[t + k]] = 1;
            var slot = new int[g.Count];
            var sum = new List<(int v, double x, double y, double z)>();
            void Add(int v, double x, double y, double z)
            {
                if (mark[v] == 0) return;
                if (slot[v] == 0) { sum.Add((v, x, y, z)); slot[v] = sum.Count; return; }
                var s = sum[slot[v] - 1];
                sum[slot[v] - 1] = (v, s.x + x, s.y + y, s.z + z);
            }
            for (var t = 0; t < idx.Length; t += 3)
            {
                int a = idx[t], b = idx[t + 1], c = idx[t + 2];
                if (mark[a] == 0 && mark[b] == 0 && mark[c] == 0) continue;
                double cbx = p[3 * c] - p[3 * b], cby = p[3 * c + 1] - p[3 * b + 1], cbz = p[3 * c + 2] - p[3 * b + 2];
                double abx = p[3 * a] - p[3 * b], aby = p[3 * a + 1] - p[3 * b + 1], abz = p[3 * a + 2] - p[3 * b + 2];
                double nx = cby * abz - cbz * aby, ny = cbz * abx - cbx * abz, nz = cbx * aby - cby * abx;
                Add(a, nx, ny, nz); Add(b, nx, ny, nz); Add(c, nx, ny, nz);
            }
            foreach (var (v, x, y, z) in sum)
            {
                var l = Math.Sqrt(x * x + y * y + z * z);
                if (l == 0) continue;
                g.Normal[3 * v] = (float)(x / l); g.Normal[3 * v + 1] = (float)(y / l); g.Normal[3 * v + 2] = (float)(z / l);
            }
        }

        /// <summary>What the drifts and the lift pads moved on a mesh, to see the web's ground again (parity checks), as the pipe's Uncarve.</summary>
        public sealed class Drifts
        {
            public readonly List<int> Index = new();
            public readonly List<float> Y = new(), Snow = new();

            public void Record(int i, float y, float snow) { Index.Add(i); Y.Add(y); Snow.Add(snow); }

            /// <summary>Puts back what was there before (latest move first, so a vertex moved twice ends as it began).</summary>
            public void Undo(float[] position, float[] snow)
            {
                for (var k = Index.Count - 1; k >= 0; k--)
                {
                    if (position != null) position[3 * Index[k] + 1] = Y[k];
                    if (snow != null) snow[Index[k]] = Snow[k];
                }
            }
        }

        /// <summary>A cabin that is all under: its stovepipe through the drift, a cap of snow and a little smoke.</summary>
        public static Painted Chimney(Burial b, Func<double, double, double> surface)
        {
            var paint = new Painter(900 + b.Cabin);
            var (x, z) = b.World(b.FlueX, b.FlueZ);
            var y = surface(x, z);
            var up = new double[] { 0, 1, 0 };
            var across = new double[] { Math.Cos(b.Yaw), 0, -Math.Sin(b.Yaw) };
            // A stone stack (round stones in grey-brown) with an iron pipe and a rain cap.
            for (var i = 0; i < 5; i++)
            {
                var h = -.03 + i * .018;
                paint.Mark(new[] { x - .012, y + h, z }, new[] { x + .012, y + h + .002, z }, up, .014, .014, paint.Pick(new uint[] { 0x6f6a66, 0x857b72, 0x5d5853, 0x7c6d63 }), .2);
            }
            paint.Mark(new[] { x, y + .05, z }, new[] { x, y + .1, z }, across, .0055, .0055, 0x2b2f3a, .05);
            paint.Mark(new[] { x - .009, y + .102, z }, new[] { x + .009, y + .102, z }, up, .004, .009, 0x2b2f3a, .1);
            paint.Mark(new[] { x - .008, y + .109, z }, new[] { x + .008, y + .11, z }, up, .004, .007, 0xfff8e5, .4);
            // Snow heaped on the stack's top course.
            paint.Mark(new[] { x - .014, y + .052, z }, new[] { x + .014, y + .054, z }, up, .012, .008, 0xfffbea, .5);
            // Smoke: soft puffs leaning off downwind as they rise, paler as they go.
            var smoke = new uint[] { 0xd7dde6, 0xe4e8ee, 0xc8d0dc, 0xeef1f4 };
            for (var i = 0; i < 6; i++)
            {
                var t = i / 5.0;
                double sx = x + .03 * t + .01 * t * t, sz = z - .015 * t, sy = y + .125 + .09 * t;
                var w = .008 + .014 * t;
                paint.Mark(new[] { sx - w, sy, sz }, new[] { sx + w, sy + .004, sz + paint.Jitter(.004) }, new double[] { 0, 0, 1 }, w * .8, w * .7, paint.Pick(smoke), .6);
            }
            var mesh = paint.Named("Buried cabin chimney");
            mesh.NoShadow = true;
            return mesh;
        }
    }
}
