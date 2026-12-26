using System;
using System.Collections.Generic;
using Ski.Sim.Mountain;

namespace Ski.Sim.World
{
    public enum TrailGrade { Green, Blue, Black }

    /// <summary>Who marked a trail. The resort marks what it grooms; off-piste is the players' to mark and grade.</summary>
    public enum TrailMarker { Resort, Player }

    /// <summary>A way down the mountain (or the valley road): a line, how wide, and the smoothed bed it is graded to.</summary>
    public sealed class Trail
    {
        public struct Point
        {
            /// <summary>Where (units), the bed's height, which way it runs, how far along, how much of it is there (0 at its ends), its lean across.</summary>
            public double X, Z, Y, Dx, Dz, S, W, Tilt;
        }

        public string Name;
        public TrailGrade Grade;
        public TrailMarker By = TrailMarker.Resort;
        public bool Road;
        /// <summary>A way from one lift to the next: narrow, cut across the hill, and never uphill.</summary>
        public bool Catwalk;
        public double Half;
        /// <summary>The kind of race course down it (<see cref="Races"/>), or null.</summary>
        public string Race;
        public Point[] Line;
        public double Length => Line[^1].S;
    }

    /// <summary>
    /// Every groomed trail below the resort and the road round the foot of the mountain. A trail finds its own way over
    /// the land: the cheapest line down to a village at the pitch it is meant for, across the hill as little as it can.
    /// </summary>
    public sealed class Trails
    {
        const double M = Units.Metre, Cell = 2, Blend = 11 * M;
        public readonly List<Trail> List = new();
        readonly Dictionary<long, (int trail, int k)[]> cells = new();

        static long Key(int i, int j) => ((long)i << 32) | (uint)j;
        static double Smooth(double t) { t = t < 0 ? 0 : t > 1 ? 1 : t; return t * t * (3 - 2 * t); }

        /// <summary>A trail along <paramref name="way"/>, eased, resampled every unit and given its bed on <paramref name="h"/>.</summary>
        public static Trail Lay(List<(double x, double z)> way, Func<double, double, double> h, double half, bool road = false)
        {
            var p = Even(way);
            for (var pass = 0; pass < 3; pass++) p = Even(Eased(p, road ? 4 : 3));
            var n = p.Count;
            var line = new Trail.Point[n];
            double s = 0;
            for (var k = 0; k < n; k++)
            {
                var a = p[Math.Max(0, k - 1)];
                var b = p[Math.Min(n - 1, k + 1)];
                var l = Math.Max(1e-9, JsMath.Hypot(b.x - a.x, b.z - a.z));
                if (k > 0) s += JsMath.Hypot(p[k].x - p[k - 1].x, p[k].z - p[k - 1].z);
                line[k] = new Trail.Point { X = p[k].x, Z = p[k].z, Dx = (b.x - a.x) / l, Dz = (b.z - a.z) / l, S = s };
            }
            var raw = new double[n];
            var lean = new double[n];
            for (var k = 0; k < n; k++)
            {
                ref var q = ref line[k];
                double e = .8 * half, l = h(q.X - q.Dz * e, q.Z + q.Dx * e), r = h(q.X + q.Dz * e, q.Z - q.Dx * e);
                raw[k] = (l + r + h(q.X, q.Z)) / 3;
                lean[k] = (r - l) / (2 * e);
            }
            for (var k = 0; k < n; k++)
            {
                double y = 0, t = 0, sum = 0;
                for (var j = -5; j <= 5; j++)
                {
                    int a = Math.Min(n - 1, Math.Max(0, k + j)), b = Math.Min(n - 1, Math.Max(0, k - j));
                    var w = Math.Exp(-j * j / 9.0);
                    y += w * (k + j == a ? raw[a] : 2 * raw[k] - raw[b]); t += w * lean[a]; sum += w;
                }
                line[k].Y = y / sum;
                line[k].Tilt = road ? 0 : Math.Max(-.16, Math.Min(.16, .35 * t / sum));
                line[k].W = road ? 1 : Smooth(line[k].S / 2.2) * Smooth((s - line[k].S) / 2.2);
            }
            if (!road) for (var k = 1; k < n; k++) line[k].Y = Math.Min(line[k].Y, line[k - 1].Y - .004 * (line[k].S - line[k - 1].S));
            return new Trail { Line = line, Half = half, Road = road };
        }

        static List<(double x, double z)> Even(List<(double x, double z)> way)
        {
            var result = new List<(double x, double z)> { way[0] };
            double left = 1;
            for (var k = 0; k + 1 < way.Count; k++)
            {
                var (a, b) = (way[k], way[k + 1]);
                double l = JsMath.Hypot(b.x - a.x, b.z - a.z), at = left;
                for (; at < l; at += 1) result.Add((a.x + (b.x - a.x) * at / l, a.z + (b.z - a.z) * at / l));
                left = at - l;
            }
            result.Add(way[^1]);
            return result;
        }

        static List<(double x, double z)> Eased(List<(double x, double z)> p, int reach)
        {
            var closed = JsMath.Hypot(p[0].x - p[^1].x, p[0].z - p[^1].z) < .01;
            var n = p.Count;
            var q = new List<(double x, double z)>(n);
            for (var k = 0; k < n; k++)
            {
                double x = 0, z = 0, sum = 0;
                var r = closed ? reach : Math.Min(reach, Math.Min(k, n - 1 - k)); // its ends stay where they are
                for (var j = -r; j <= r; j++)
                {
                    var a = p[closed ? (k + j + 2 * (n - 1)) % (n - 1) : k + j];
                    var w = reach + 1 - Math.Abs(j);
                    x += w * a.x; z += w * a.z; sum += w;
                }
                q.Add((x / sum, z / sum));
            }
            return q;
        }

        /// <summary>Average pitch over any 90 m of it, at its steepest (rise over run).</summary>
        public static double Steepest(Trail t)
        {
            double most = 0;
            for (var k = 0; k + 7 < t.Line.Length; k++) most = Math.Max(most, (t.Line[k].Y - t.Line[k + 7].Y) / (t.Line[k + 7].S - t.Line[k].S));
            return most;
        }

        public void Index()
        {
            cells.Clear();
            var lists = new Dictionary<long, List<(int, int)>>();
            for (var n = 0; n < List.Count; n++)
            {
                var t = List[n];
                var pad = t.Half + Blend;
                for (var k = 0; k + 1 < t.Line.Length; k++)
                {
                    var (a, b) = (t.Line[k], t.Line[k + 1]);
                    for (var i = (int)Math.Floor((Math.Min(a.X, b.X) - pad) / Cell); i <= (int)Math.Floor((Math.Max(a.X, b.X) + pad) / Cell); i++)
                        for (var j = (int)Math.Floor((Math.Min(a.Z, b.Z) - pad) / Cell); j <= (int)Math.Floor((Math.Max(a.Z, b.Z) + pad) / Cell); j++)
                        {
                            if (!lists.TryGetValue(Key(i, j), out var list)) lists[Key(i, j)] = list = new List<(int, int)>();
                            list.Add((n, k));
                        }
                }
            }
            foreach (var pair in lists) cells[pair.Key] = pair.Value.ToArray();
        }

        (int trail, int k)[] At(double x, double z) =>
            cells.TryGetValue(Key((int)Math.Floor(x / Cell), (int)Math.Floor(z / Cell)), out var list) ? list : null;

        /// <summary>The nearest of a trail's segments from <paramref name="i"/> on in a cell's list; moves i past them.</summary>
        Trail Next((int trail, int k)[] list, ref int i, double x, double z, out int seg, out double t, out double across)
        {
            var n = list[i].trail;
            var trail = List[n];
            double best = double.PositiveInfinity;
            seg = 0; t = 0; across = 0;
            for (; i < list.Length && list[i].trail == n; i++)
            {
                ref readonly var a = ref trail.Line[list[i].k];
                ref readonly var b = ref trail.Line[list[i].k + 1];
                double dx = b.X - a.X, dz = b.Z - a.Z, u = ((x - a.X) * dx + (z - a.Z) * dz) / (dx * dx + dz * dz);
                u = u < 0 ? 0 : u > 1 ? 1 : u;
                double ex = x - a.X - u * dx, ez = z - a.Z - u * dz, d = ex * ex + ez * ez;
                if (d >= best) continue;
                best = d; seg = list[i].k; t = u;
                across = Math.Sqrt(d) * (ex * dz - ez * dx < 0 ? -1 : 1);
            }
            return trail;
        }

        /// <summary>Within <paramref name="pad"/> (units, up to 11 m) of a trail's edge.</summary>
        public bool Near(double x, double z, double pad) => On(x, z, pad) != null;

        /// <summary>The trail there, or null.</summary>
        public Trail On(double x, double z, double pad = 0)
        {
            var list = At(x, z);
            if (list == null) return null;
            for (var i = 0; i < list.Length;)
            {
                var trail = Next(list, ref i, x, z, out _, out _, out var across);
                if (Math.Abs(across) < trail.Half + pad) return trail;
            }
            return null;
        }

        public bool Touches(double x, double z) => At(x, z) != null;

        /// <summary>Grades the ground there to every trail over it.</summary>
        public void Shape(double x, double z, ref Country.Ground g)
        {
            var list = At(x, z);
            if (list == null) return;
            for (var i = 0; i < list.Length;)
            {
                var trail = Next(list, ref i, x, z, out var k, out var t, out var across);
                var edge = Math.Abs(across) - trail.Half;
                if (edge >= Blend) continue;
                ref readonly var a = ref trail.Line[k];
                ref readonly var b = ref trail.Line[k + 1];
                double w = a.W + (b.W - a.W) * t, cut = w * (1 - Smooth(edge / Blend));
                if (cut <= 0) continue;
                var tilt = a.Tilt + (b.Tilt - a.Tilt) * t;
                g.Y += (a.Y + (b.Y - a.Y) * t + tilt * across - g.Y) * cut;
                var pack = w * (1 - Smooth((edge + .4 * M) / (1.8 * M)));
                g.Rock *= 1 - cut;
                g.Hard = Math.Max(g.Hard, cut);
                g.Fill = Math.Max(g.Fill, cut);
                g.Keep = Math.Min(g.Keep, 1 - cut);
                if (pack > g.Pack) { g.Pack = pack; g.Across = across; g.Along = a.S + (b.S - a.S) * t; }
            }
        }

        // --- finding a way down ---

        /// <summary>The land on a coarse grid, and the cheapest way down it from anywhere to one place.</summary>
        public sealed class Router
        {
            const double Step = 1.5, Reach = 156;
            const int N = 2 * (int)(Reach / Step) + 1;
            readonly double[] y = new double[N * N], gx = new double[N * N], gz = new double[N * N], crowd = new double[N * N], cost = new double[N * N];
            readonly bool[] shut = new bool[N * N];
            readonly int[] next = new int[N * N];
            static readonly (int i, int j)[] Ways =
            {
                (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1),
                (2, 1), (2, -1), (-2, 1), (-2, -1), (1, 2), (1, -2), (-1, 2), (-1, -2),
            };

            static double P(int i) => i * Step - Reach;
            static int I(double v) => Math.Min(N - 3, Math.Max(2, (int)Math.Round((v + Reach) / Step)));

            public Router(Func<double, double, double> land, Func<double, double, bool> closed)
            {
                for (var j = 0; j < N; j++)
                    for (var i = 0; i < N; i++)
                    {
                        y[j * N + i] = land(P(i), P(j));
                        shut[j * N + i] = i < 2 || j < 2 || i > N - 3 || j > N - 3 || closed(P(i), P(j));
                    }
                for (var j = 1; j < N - 1; j++)
                    for (var i = 1; i < N - 1; i++)
                    {
                        var c = j * N + i;
                        gx[c] = (y[c - 1] - y[c + 1]) / (2 * Step);
                        gz[c] = (y[c - N] - y[c + N]) / (2 * Step);
                    }
            }

            /// <summary>Works out the way to (x, z) from everywhere at about the pitch <paramref name="want"/>.</summary>
            public void To(double x, double z, double want) => To(new[] { (x, z) }, want, false);

            /// <summary>The same to the nearest of several places; <paramref name="coast"/> for catwalks, that may never climb.</summary>
            public void To(IReadOnlyList<(double x, double z)> goals, double want, bool coast)
            {
                var (x, z) = goals[0];
                Array.Fill(cost, double.PositiveInfinity);
                Array.Fill(next, -1);
                var heap = new Heap();
                foreach (var g0 in goals)
                {
                    var goal = I(g0.z) * N + I(g0.x);
                    cost[goal] = 0;
                    heap.Push(0, goal);
                }
                while (heap.Count > 0)
                {
                    var (d, c) = heap.Pop();
                    if (d > cost[c]) continue;
                    int ci = c % N, cj = c / N;
                    foreach (var (di, dj) in Ways)
                    {
                        int i = ci + di, j = cj + dj;
                        if (i < 2 || j < 2 || i > N - 3 || j > N - 3) continue;
                        var u = j * N + i; // the skier comes from u to c
                        if (shut[u]) continue;
                        // A trail ends where the mountain does: no running round the valley to the next village.
                        if (!coast && y[u] < Massif.Floor + 4 && (P(i) - x) * (P(i) - x) + (P(j) - z) * (P(j) - z) > 30 * 30) continue;
                        double l = Step * Math.Sqrt(di * di + dj * dj), g = (y[u] - y[c]) / l;
                        if (coast && (g < 0 || g > .5)) continue;
                        var flat = y[u] < Massif.Floor + 2.2;
                        double off = (g - want) / .16, side = Math.Abs(gx[u] * dj - gz[u] * di) * Step / l;
                        var price = 1 + (flat ? 1.5 : Math.Min(coast ? 14 : want < .3 ? 11 : want < .5 ? 7 : 3.5, .8 * off * off) + (g < 0 ? 60 + 400 * -g : g < .05 ? 12 : 0)) + (coast || want < .3 ? .5 : want < .5 ? .9 : 1.6) * side + crowd[u];
                        if (d + l * price >= cost[u]) continue;
                        cost[u] = d + l * price;
                        next[u] = c;
                        heap.Push(cost[u], u);
                    }
                }
            }

            /// <summary>Whether there is a way from (x, z), and how dear.</summary>
            public double Cost(double x, double z) => cost[I(z) * N + I(x)];

            /// <summary>Everywhere that can be coasted to from (x, z) within <paramref name="far"/> units: never up, never steeper than a cat track is cut.</summary>
            public List<(double x, double z)> Below(double x, double z, double far)
            {
                var found = new List<(double x, double z)>();
                var length = new Dictionary<int, double> { [I(z) * N + I(x)] = 0 };
                var heap = new Heap();
                heap.Push(0, I(z) * N + I(x));
                while (heap.Count > 0)
                {
                    var (d, c) = heap.Pop();
                    if (d > length[c]) continue;
                    if (d > 2) found.Add((P(c % N), P(c / N)));
                    foreach (var (di, dj) in Ways)
                    {
                        int i = c % N + di, j = c / N + dj;
                        if (i < 2 || j < 2 || i > N - 3 || j > N - 3) continue;
                        var u = j * N + i;
                        double l = Step * Math.Sqrt(di * di + dj * dj), g = (y[c] - y[u]) / l;
                        if (shut[u] || g < 0 || g > .5 || d + l > far || length.TryGetValue(u, out var had) && had <= d + l) continue;
                        length[u] = d + l;
                        heap.Push(d + l, u);
                    }
                }
                return found;
            }

            /// <summary>The way worked out from (x, z), or null when there is none; how dear it is by its length.</summary>
            public List<(double x, double z)> From(double x, double z, out double price)
            {
                var c = I(z) * N + I(x);
                price = double.PositiveInfinity;
                if (next[c] < 0) return null;
                var way = new List<(double x, double z)> { (x, z) };
                double all = cost[c], long_ = 0;
                for (c = next[c]; c >= 0; c = next[c])
                {
                    way.Add((P(c % N), P(c / N)));
                    long_ += JsMath.Hypot(way[^1].x - way[^2].x, way[^1].z - way[^2].z);
                }
                price = all / Math.Max(1, long_);
                return way;
            }

            /// <summary>Keeps later trails from lying along this one.</summary>
            public void Crowd(Trail t)
            {
                foreach (var p in t.Line)
                {
                    int ci = I(p.X), cj = I(p.Z);
                    for (var dj = -3; dj <= 3; dj++)
                        for (var di = -3; di <= 3; di++)
                        {
                            int i = ci + di, j = cj + dj;
                            if (i < 0 || j < 0 || i >= N || j >= N) continue;
                            crowd[j * N + i] = Math.Max(crowd[j * N + i], 7 * Smooth((4 - Math.Sqrt(di * di + dj * dj)) / 3));
                        }
                }
            }

            sealed class Heap
            {
                (double d, int c)[] a = new (double, int)[4096];
                public int Count;
                public void Push(double d, int c)
                {
                    if (Count == a.Length) Array.Resize(ref a, 2 * a.Length);
                    var i = Count++;
                    for (; i > 0 && a[(i - 1) / 2].d > d; i = (i - 1) / 2) a[i] = a[(i - 1) / 2];
                    a[i] = (d, c);
                }
                public (double d, int c) Pop()
                {
                    var top = a[0];
                    var last = a[--Count];
                    var i = 0;
                    while (2 * i + 1 < Count)
                    {
                        var k = 2 * i + 1;
                        if (k + 1 < Count && a[k + 1].d < a[k].d) k++;
                        if (a[k].d >= last.d) break;
                        a[i] = a[k];
                        i = k;
                    }
                    a[i] = last;
                    return top;
                }
            }
        }
    }
}
