using System;
using System.Collections.Generic;
using Ski.Sim.Mountain;
using Ski.Sim.Paint;

namespace Ski.Sim.World
{
    /// <summary>
    /// solids.mjs solidGrid: what is built on the mountain that a skier can run into (cabins, lift towers, snow fences,
    /// the snowcat), read from the drawn meshes onto a grid of 0.4 m cells, each with the span of height its geometry
    /// covers. A cell is kept where that span crosses a skier's body: a lift cable overhead is not, the tower under it
    /// is. Mountain units throughout.
    /// </summary>
    public sealed class SolidGrid : ISolids
    {
        // A value and not an object: there are hundreds of thousands, and the garbage collector would follow every one.
        public struct Cell { public double Lo, Hi, X, Z; public bool Soft, Rock; }

        readonly Dictionary<long, Cell> cells = new();
        public readonly double Size, Body;
        public int Count => cells.Count;

        static long Key(long ix, long iz) => (ix + 32768) * 65536 + (iz + 32768);

        SolidGrid(double cell, double body) { Size = cell; Body = body; }

        /// <param name="objects">The painted meshes and whether each is skied through (soft).</param>
        /// <param name="rocks">Crag columns (beyond the web game): every cell inside a piece's foot, up to its top, is rock.</param>
        public static SolidGrid Build(IEnumerable<(Painted mesh, bool soft)> objects, Func<double, double, double> groundAt, double cell, double body,
            IEnumerable<Crags.Column> rocks = null)
        {
            var g = new SolidGrid(cell, body);
            void Mark(double x, double y, double z, bool soft)
            {
                var k = Key((long)Math.Floor(x / cell), (long)Math.Floor(z / cell));
                if (!g.cells.TryGetValue(k, out var c)) g.cells[k] = new Cell { Lo = y, Hi = y, Soft = soft };
                else
                {
                    if (y < c.Lo) c.Lo = y;
                    if (y > c.Hi) c.Hi = y;
                    if (!soft) c.Soft = false;
                    g.cells[k] = c;
                }
            }
            foreach (var (mesh, soft) in objects)
            {
                if (mesh == null || mesh.Empty) continue;
                var world = new (double x, double y, double z)[mesh.Count];
                for (var i = 0; i < world.Length; i++) world[i] = mesh.World(i);
                var idx = mesh.Idx;
                for (var t = 0; t + 2 < idx.Count; t += 3)
                {
                    var a = world[idx[t]];
                    var b = world[idx[t + 1]];
                    var c = world[idx[t + 2]];
                    var longest = Math.Max(Dist(a, b), Math.Max(Dist(b, c), Dist(c, a)));
                    var n = Math.Min(16, Math.Max(1, (int)Math.Ceiling(longest / (cell * .6))));
                    for (var u = 0; u <= n; u++)
                        for (var v = 0; v <= n - u; v++)
                        {
                            double s = (double)u / n, q = (double)v / n, w = 1 - s - q;
                            Mark(a.x * w + b.x * s + c.x * q, a.y * w + b.y * s + c.y * q, a.z * w + b.z * s + c.z * q, soft);
                        }
                }
            }
            if (rocks != null)
                foreach (var col in rocks)
                {
                    double x0 = double.MaxValue, x1 = double.MinValue, z0 = double.MaxValue, z1 = double.MinValue;
                    foreach (var (x, z) in col.Ring) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); z0 = Math.Min(z0, z); z1 = Math.Max(z1, z); }
                    for (var ix = (long)Math.Floor(x0 / cell); ix <= (long)Math.Floor(x1 / cell); ix++)
                        for (var iz = (long)Math.Floor(z0 / cell); iz <= (long)Math.Floor(z1 / cell); iz++)
                        {
                            double cx = (ix + .5) * cell, cz = (iz + .5) * cell;
                            if (!Inside(col.Ring, cx, cz)) continue;
                            var k = Key(ix, iz);
                            var ground = groundAt(cx, cz);
                            if (!g.cells.TryGetValue(k, out var c)) c = new Cell { Lo = ground, Hi = col.Top };
                            else { c.Lo = Math.Min(c.Lo, ground); c.Hi = Math.Max(c.Hi, col.Top); c.Soft = false; }
                            c.Rock = true;
                            g.cells[k] = c;
                        }
                }
            // Keep what stands in the way of a body: taller than a shin, and not wholly overhead.
            var drop = new List<long>();
            foreach (var pair in new List<KeyValuePair<long, Cell>>(g.cells))
            {
                var k = pair.Key;
                long ix = k / 65536 - 32768, iz = k % 65536 - 32768;
                var s = pair.Value;
                var ground = groundAt((ix + .5) * cell, (iz + .5) * cell);
                if (s.Hi - ground < body * .18 || s.Lo - ground > body * 1.1) drop.Add(k);
                else { s.X = (ix + .5) * cell; s.Z = (iz + .5) * cell; s.Lo = Math.Min(s.Lo, ground); g.cells[k] = s; }
            }
            foreach (var k in drop) g.cells.Remove(k);
            return g;
        }

        /// <summary>Is (x, z) inside the closed polygon (even-odd)?</summary>
        static bool Inside((double x, double z)[] ring, double x, double z)
        {
            var inside = false;
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
            {
                var (xi, zi) = ring[i];
                var (xj, zj) = ring[j];
                if ((zi > z) != (zj > z) && x < (xj - xi) * (z - zi) / (zj - zi) + xi) inside = !inside;
            }
            return inside;
        }

        static double Dist((double x, double y, double z) a, (double x, double y, double z) b) => JsMath.Hypot(a.x - b.x, a.y - b.y, a.z - b.z);

        // Beyond the web game: the grids of the places near by (Country), each with the circle it lies in.
        readonly List<(SolidGrid grid, double x, double z, double r)> others = new();
        public void Attach(SolidGrid grid, double x, double z, double r) => others.Add((grid, x, z, r));
        public void Detach(SolidGrid grid)
        {
            for (var i = others.Count - 1; i >= 0; i--) if (others[i].grid == grid) others.RemoveAt(i);
        }

        /// <summary>hit: the nearest solid cell within r of (x, z) that a body standing at height y would touch.</summary>
        public bool Hit(double x, double y, double z, double r, out BuiltHit hit)
        {
            if (Own(x, y, z, r, out hit)) return true;
            for (var i = 0; i < others.Count; i++)
            {
                var o = others[i];
                double dx = x - o.x, dz = z - o.z;
                if (dx * dx + dz * dz < o.r * o.r && o.grid.Own(x, y, z, r, out hit)) return true;
            }
            return false;
        }

        bool Own(double x, double y, double z, double r, out BuiltHit hit)
        {
            hit = default;
            var reach = (long)Math.Ceiling((r + Size * .5) / Size);
            long cx = (long)Math.Floor(x / Size), cz = (long)Math.Floor(z / Size);
            Cell best = default;
            var found = false;
            var bestD = double.PositiveInfinity;
            for (var dz = -reach; dz <= reach; dz++)
                for (var dx = -reach; dx <= reach; dx++)
                {
                    if (!cells.TryGetValue(Key(cx + dx, cz + dz), out var s) || y > s.Hi || y + Body < s.Lo) continue;
                    var d = JsMath.Hypot(x - s.X, z - s.Z);
                    if (d < r + Size * .5 && d < bestD) { best = s; bestD = d; found = true; }
                }
            if (!found) return false;
            var dd = bestD == 0 ? 1 : bestD;
            hit = new BuiltHit { Top = best.Hi, Soft = best.Soft, Rock = best.Rock, Depth = r + Size * .5 - bestD, Nx = (x - best.X) / dd, Nz = (z - best.Z) / dd };
            return true;
        }

        /// <summary>near: solid (not soft) cells within range of (x, z), nearest first, at most max.</summary>
        public List<Cell> Near(double x, double z, double range, int max) => Near(x, z, range, max, others.ToArray());

        /// <summary>The same on a worker: what is attached is read here and now, the thousands of cells there.</summary>
        public System.Threading.Tasks.Task<List<Cell>> NearSoon(double x, double z, double range, int max)
        {
            var at = others.ToArray();
            return System.Threading.Tasks.Task.Run(() => Near(x, z, range, max, at));
        }

        List<Cell> Near(double x, double z, double range, int max, (SolidGrid grid, double x, double z, double r)[] others)
        {
            var list = new List<Cell>();
            foreach (var s in cells.Values)
                if (!s.Soft && Math.Max(Math.Abs(s.X - x), Math.Abs(s.Z - z)) < range) list.Add(s);
            foreach (var o in others)
                if (JsMath.Hypot(o.x - x, o.z - z) < o.r + 1.5 * range)
                    foreach (var s in o.grid.cells.Values)
                        if (!s.Soft && Math.Max(Math.Abs(s.X - x), Math.Abs(s.Z - z)) < range) list.Add(s);
            list.Sort((p, q) => JsMath.Hypot(p.X - x, p.Z - z).CompareTo(JsMath.Hypot(q.X - x, q.Z - z)));
            if (list.Count > max) list.RemoveRange(max, list.Count - max);
            return list;
        }
    }
}
