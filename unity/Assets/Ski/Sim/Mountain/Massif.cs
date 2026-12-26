using System;
using System.Collections.Generic;

namespace Ski.Sim.Mountain
{
    /// <summary>
    /// The land the mountain is made of. The baseline's generator starts from
    /// height = 3.26 - .73 x distance from the summit, a cone; this takes that term's place. It is a network of ridges and
    /// nothing else: mountains of different heights joined by passes, each with ridges of its own running out all round it
    /// and branching as they fall, the ground dropping away from the nearest crest, and a flat valley floor all of it comes
    /// down to. Distance from the summit is nowhere in it. The landforms, rock and snow are laid on it by the
    /// generator as they were on the cone. Made of + - * / and roots only, so the Burst form gives the same bits.
    /// </summary>
    public sealed class Massif
    {
        /// <summary>Numbers to a segment: x0 z0 dx dz 1/len² high0 dhigh line round.</summary>
        public const int Stride = 9;
        /// <summary>The valley floor (units): the summit stands 800 m over it.</summary>
        public const double Floor = -57;
        public const double Summit = 3.3;
        /// <summary>How softly ridge runs into ridge, and the mountain into its floor.</summary>
        const double Soft = 2.2, Apron = 9;

        public readonly double[] Table;
        public readonly int Count;
        /// <summary>The summit crest's own teeth, as <see cref="Table"/> is laid.</summary>
        public readonly double[] Teeth;

        /// <summary>The land in squares, and which segments could show through in each: starts (one more than squares), then the segments.</summary>
        public const int Squares = 56;
        public const double Square = 6, Edge = Squares * Square / 2;
        public readonly int[] Index;

        public enum Kind { Peak, Pass, Shoulder }

        /// <summary>A named point of a crest, and which way the crest runs on from it.</summary>
        public readonly struct Point
        {
            public readonly Kind Kind;
            public readonly double X, Z, Y, Dx, Dz;
            public Point(Kind kind, double x, double z, double y, double dx, double dz) { Kind = kind; X = x; Z = z; Y = y; Dx = dx; Dz = dz; }
        }

        public readonly List<Point> Points = new();
        /// <summary>Every crest as laid, the divide first.</summary>
        public readonly List<List<(double x, double z, double y)>> Crests = new();

        /// <summary>The surveys kept per seed (Groom's districts) are other ones on this land: their key.</summary>
        public static double Key(double seed) => seed + .5;

        /// <summary>The other mountains of the range: bearing (degrees from +x to +z), distance, height. None stands across the open side, about -135, where the way down to the village is.</summary>
        static readonly (double bearing, double r, double y)[] Others = { (14, 47, -4), (92, 60, -15), (163, 40, -7.5), (-68, 53, -11), (128, 86, -27), (-20, 90, -30) };
        /// <summary>Which mountain each of them is joined to by a pass: -1 the summit.</summary>
        static readonly int[] JoinedTo = { -1, 0, -1, -1, 2, 0 };

        /// <summary>The summit's crest: how far along it, how far off its line, how high (units), and which way it runs (degrees).</summary>
        static readonly (double t, double off, double y)[] Crown =
        {
            (-25, 2.2, -4.5), (-19.5, .4, 1.7), (-15, -1.1, .3), (-10.5, .6, 2.1), (-5.6, 1.0, 4.4), (0, 0, 3.3), (4.4, .9, 4.7), (8.4, 1.8, 5.2), (13, .2, 2.0), (17.5, -1.6, 3.2), (23, -.4, -3.5),
        };
        const double CrownBearing = -43;
        /// <summary>What is seen of it: horns and notches from end to end, all of a height, so that no one of them is the mountain's point.</summary>
        public static readonly (double t, double off, double y)[] Horns =
        {
            (-27, 2.6, -4), (-23.4, 1.6, 2.4), (-20.6, -.2, .9), (-16.4, -1.4, 4.3), (-13.4, .3, 2.0), (-9.8, .9, 4.9), (-7.6, -.3, 3.4), (-5.0, 1.0, 5.0), (0, 0, 3.3),
            (4.4, .9, 5.2), (6.6, 2.0, 3.5), (9.8, 1.4, 5.5), (13.0, -.8, 2.3), (16.6, -1.8, 4.6), (19.2, -.6, 2.6), (22.4, .6, 3.4), (27, -.4, -4),
        };

        /// <summary>Where (x, z) is by the summit's crest: along it from the start saddle, off it (below 0 the bowl's side), and how far from its line.</summary>
        static readonly double CrownCos = Math.Cos(CrownBearing * Math.PI / 180), CrownSin = Math.Sin(CrownBearing * Math.PI / 180);
        public static (double t, double off, double d) OnCrest(double x, double z)
        {
            double c = CrownCos, n = CrownSin, t = x * c + z * n, off = z * c - x * n, best = double.PositiveInfinity;
            for (var k = 0; k + 1 < Horns.Length; k++)
            {
                var (a, b) = (Horns[k], Horns[k + 1]);
                double dt = b.t - a.t, d = b.off - a.off, f = Math.Min(1, Math.Max(0, ((t - a.t) * dt + (off - a.off) * d) / (dt * dt + d * d)));
                best = Math.Min(best, Maths.Hypot(t - a.t - f * dt, off - a.off - f * d));
            }
            return (t, off, best);
        }

        public Massif(double seed)
        {
            var s = unchecked((uint)Maths.ToInt32(seed) * 2654435761u ^ 0x83edu);
            double Rand() => (s = unchecked(1664525u * s + 1013904223u)) / 4294967296.0;
            double J(double a) => a * (2 * Rand() - 1);
            const double deg = Math.PI / 180;
            var tops = new List<(double x, double z, double y)>();
            // The ways a ridge already leaves each mountain (degrees): the next one goes where there is most room.
            var ways = new List<List<double>>();
            foreach (var (bearing, r, y) in Others)
            {
                double a = (bearing + J(7)) * deg, d = r * (1 + J(.08));
                tops.Add((d * Math.Cos(a), d * Math.Sin(a), y + J(1.5)));
                ways.Add(new List<double>());
            }
            var home = new List<double>();
            // The main mountain is no cone: a long crest across the way down, of tops no two alike, and its ridges leave it from
            // one end to the other. The runs start in the saddle between its two highest.
            var crown = new List<(double x, double z, double y)>();
            foreach (var (t, off, y) in Crown) { double c = Math.Cos(CrownBearing * deg), n = Math.Sin(CrownBearing * deg); crown.Add((t * c - off * n, t * n + off * c, y)); }
            var horns = new List<(double x, double z, double y)>();
            foreach (var (t, off, y) in Horns) { double c = Math.Cos(CrownBearing * deg), n = Math.Sin(CrownBearing * deg); horns.Add((t * c - off * n, t * n + off * c, y)); }
            Crests.Add(horns);
            foreach (var (x, z, y) in horns) if (y > Summit) Points.Add(new Point(Kind.Peak, x, z, y, Math.Cos(CrownBearing * deg), Math.Sin(CrownBearing * deg)));
            (double x, double z, double y) Leave(double bearing)
            {
                // From the part of the crest that lies that way, never the saddle.
                var want = Math.Cos((bearing - CrownBearing) * deg) * 19;
                var best = 0;
                for (var k = 0; k < Crown.Length; k++) if (Crown[k].t != 0 && Math.Abs(Crown[k].t - want) < Math.Abs(Crown[best].t - want)) best = k;
                return crown[best];
            }
            // What runs down off a crest: ribs to either hand, as water leaves them between its gullies.
            void Ribs(List<(double x, double z, double y)> line, double size)
            {
                var hand = Rand() < .5 ? -1 : 1;
                for (var k = 0; k + 1 < line.Count; k++)
                {
                    var (x0, z0, y0) = line[k];
                    var (x1, z1, y1) = line[k + 1];
                    double len = Math.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0)), along = Math.Atan2(z1 - z0, x1 - x0) / deg;
                    var n = Math.Max(1, (int)Math.Round(len / 5.5));
                    for (var i = 0; i < n; i++)
                    {
                        var t = (i + .3 + .4 * Rand()) / n;
                        double x = x0 + t * (x1 - x0), z = z0 + t * (z1 - z0), y = y0 + t * (y1 - y0) - .25;
                        // They leave a falling crest down the hill, not square to it.
                        var lean = 90 - 30 * Math.Max(-1, Math.Min(1, 1.6 * (y0 - y1) / len));
                        hand = -hand;
                        var a = along + hand * (lean + J(12));
                        var rib = new List<(double, double, double)> { (x, z, y) };
                        var reach = size * (.6 + .8 * Rand());
                        for (var d = 0.0; d < reach && y > Floor - 2;)
                        {
                            var step = 3.5 + 2 * Rand();
                            d += step;
                            a += J(16);
                            x += step * Math.Cos(a * deg); z += step * Math.Sin(a * deg);
                            y -= step * (.5 + .4 * Rand());
                            rib.Add((x, z, y));
                        }
                        Crests.Add(rib);
                    }
                }
            }
            // A spur: knobs and steps down to the valley floor, a lesser one leaving it at every knob, to one hand and then the other.
            void Spur(double x, double z, double y, double heading, double fall, double reach, int depth)
            {
                var line = new List<(double x, double z, double y)> { (x, z, y) };
                double a = heading, gone = 0;
                var hand = Rand() < .5 ? -1 : 1;
                for (var k = 1; gone < reach && y > Floor - 4; k++)
                {
                    var step = (depth == 0 ? 8 : 6) + 3 * Rand();
                    gone += step;
                    a += J(depth == 0 ? 11 : 17);
                    x += step * Math.Cos(a * deg); z += step * Math.Sin(a * deg);
                    y -= step * (k % 2 == 1 ? fall * (1.7 + .3 * Rand()) : fall * (.4 * Rand() - .1));
                    line.Add((x, z, y));
                    if (k % 2 != 0) continue;
                    if (y > Floor + 6) Points.Add(new Point(Kind.Shoulder, x, z, y, Math.Cos(a * deg), Math.Sin(a * deg)));
                    if (depth == 1) continue;
                    hand = -hand;
                    Spur(x, z, y, a + hand * (48 + 14 * Rand()), .62 + .1 * Rand(), 20 + 16 * Rand(), 1);
                }
                Crests.Add(line);
                Ribs(line, depth == 0 ? 10 : 7);
            }
            // The passes: from mountain to mountain, down and up again over knolls no two alike.
            for (var k = 0; k < tops.Count; k++)
            {
                var (x1, z1, y1) = tops[k];
                var (x0, z0, y0) = JoinedTo[k] < 0 ? Leave(Math.Atan2(z1, x1) / deg) : tops[JoinedTo[k]];
                double dx = x1 - x0, dz = z1 - z0, len = Math.Sqrt(dx * dx + dz * dz), deep = Math.Min(y0, y1) - (6 + 6 * Rand()), low = .35 + .3 * Rand(), bow = J(.22);
                var line = new List<(double x, double z, double y)> { (x0, z0, y0) };
                var n = Math.Max(3, (int)Math.Round(len / 9));
                for (var i = 1; i < n; i++)
                {
                    double t = (i + J(.25)) / n, off = len * (bow * 4 * t * (1 - t)) + J(2.2);
                    var y = t < low ? y0 + (deep - y0) * Ease(t / low) : deep + (y1 - deep) * Ease((t - low) / (1 - low));
                    line.Add((x0 + t * dx - off * dz / len, z0 + t * dz + off * dx / len, y + 3.4 * (Rand() - .35)));
                }
                line.Add((x1, z1, y1));
                Crests.Add(line);
                Ribs(line, 11);
                var least = 1;
                for (var i = 1; i + 1 < line.Count; i++) if (line[i].y < line[least].y) least = i;
                Points.Add(new Point(Kind.Pass, line[least].x, line[least].z, line[least].y, dx / len, dz / len));
                Points.Add(new Point(Kind.Peak, x1, z1, y1, dx / len, dz / len));
                (JoinedTo[k] < 0 ? home : ways[JoinedTo[k]]).Add(Math.Atan2(line[1].z - z0, line[1].x - x0) / deg);
                ways[k].Add(Math.Atan2(line[^2].z - z1, line[^2].x - x1) / deg);
            }
            // Then every mountain's own ridges, out into whatever room is left round it: long and short, sharp and blunt.
            void Radiate((double x, double z, double y)? from, List<double> taken, int count)
            {
                for (var k = 0; k < count; k++)
                {
                    double best = 0, most = -1;
                    for (var i = 0; i < 24; i++)
                    {
                        var a = 360 * Rand();
                        double room = 180;
                        foreach (var b in taken) room = Math.Min(room, Math.Abs(Math.IEEERemainder(a - b, 360)));
                        // Near enough the most room, not always: no star has even points.
                        room *= .7 + .3 * Rand();
                        if (room > most) { most = room; best = a; }
                    }
                    taken.Add(best);
                    var great = Rand();
                    var top = from ?? Leave(best);
                    Spur(top.x, top.z, top.y, best, .43 + .2 * Rand(), great < .3 ? 45 + 25 * Rand() : 150, 0);
                }
            }
            home.Add(-135); // the way down to the village
            Radiate(null, home, 8);
            for (var k = 0; k < tops.Count; k++) Radiate(tops[k], ways[k], (k < 4 ? 5 : 4) + (int)(2 * Rand()));
            // The open side is a bowl in two halves: a low rib down the middle of it, from well under the summit.
            Spur(17 * Math.Cos(-124 * deg), 17 * Math.Sin(-124 * deg), Summit - 14, -122 + J(5), .45, 60, 0);
            // Buttresses off both ends of the summit's crest, with gullies between them; none by the saddle, where the runs start.
            // Last, so that what they draw moves nothing else in the range.
            // Great ones down the back, and one down either side of the bowl the runs start in: gentler than the face, to stand out of it.
            foreach (var (horn, way) in new[] { (5, 70.0), (9, 38.0), (1, -166.0), (15, -98.0) })
                Spur(horns[horn].x, horns[horn].z, horns[horn].y - .4, way + J(6), .38 + .06 * Rand(), 38 + 8 * Rand(), 1);
            Ribs(horns.GetRange(0, 8), 22);
            Ribs(horns.GetRange(9, 8), 22);
            // The crest close to: teeth along it and short sharp ribs off them, cut and not blended. In a table of their own, for
            // whoever builds the crest (SummitCrags): nobody else should pay for them. Not in the saddle, nor in the bowl under it: that is the way the runs go.
            var teeth = new List<List<(double x, double z, double y)>>();
            {
                double c = Math.Cos(CrownBearing * deg), n = Math.Sin(CrownBearing * deg);
                for (var k = 0; k + 1 < Horns.Length; k++)
                {
                    var (a, b) = (Horns[k], Horns[k + 1]);
                    var steps = Math.Max(1, (int)Math.Round((b.t - a.t) / 1.15));
                    var line = new List<(double x, double z, double y)>();
                    for (var i = 0; i <= steps; i++)
                    {
                        var f = (double)i / steps;
                        double t = a.t + f * (b.t - a.t), off = a.off + f * (b.off - a.off) + J(.4), y = a.y + f * (b.y - a.y) + .1 + J(.6);
                        double x = t * c - off * n, z = t * n + off * c, side = J(1), reach = 3 + 5 * Rand(), fall = .7 + .22 * Rand(), way = J(24), low = 3 + 4 * Rand(), drop = .7 + .22 * Rand(), wander = J(24);
                        if (Math.Abs(t) < 2.6) { line.Clear(); continue; }
                        line.Add((x, z, y));
                        // Back, and on the bowl's side only well off to either hand.
                        Rib(x, z, y - .1, CrownBearing + 90 + way, reach, fall, side);
                        if (Math.Abs(t) > 8) Rib(x, z, y - .15, CrownBearing - 90 + wander, low, drop, -side);
                    }
                    if (line.Count > 1) teeth.Add(line);
                }
                void Rib(double x, double z, double y, double way, double reach, double fall, double bend)
                {
                    double u = Math.Cos(way * deg), v = Math.Sin(way * deg), m = .5 * reach, o = .5 * bend;
                    // A step half way down: a ledge over a wall.
                    teeth.Add(new() { (x, z, y), (x + m * u - o * v, z + m * v + o * u, y - .72 * fall * m), (x + (m + .5) * u - o * v, z + (m + .5) * v + o * u, y - .72 * fall * m - .8), (x + reach * u, z + reach * v, y - fall * reach - .5) });
                }
            }
            var table = new List<double>();
            for (var n = 0; n < Crests.Count; n++)
            {
                for (var k = 0; k + 1 < Crests[n].Count; k++)
                {
                    var (x0, z0, y0) = Crests[n][k];
                    var (x1, z1, y1) = Crests[n][k + 1];
                    double dx = x1 - x0, dz = z1 - z0;
                    table.AddRange(new[] { x0, z0, dx, dz, 1 / (dx * dx + dz * dz), y0, y1 - y0, n, n == 0 ? .6 : .4 });
                }
            }
            Table = table.ToArray();
            var edges = new List<double>();
            foreach (var tooth in teeth)
                for (var k = 0; k + 1 < tooth.Count; k++)
                {
                    var ((x0, z0, y0), (x1, z1, y1)) = (tooth[k], tooth[k + 1]);
                    double dx = x1 - x0, dz = z1 - z0;
                    edges.AddRange(new[] { x0, z0, dx, dz, 1 / (dx * dx + dz * dz), y0, y1 - y0, 0, .12 });
                }
            Teeth = edges.ToArray();
            boxes = new double[Teeth.Length / Stride * Box];
            for (int o = 0, b = 0; o < Teeth.Length; o += Stride, b += Box)
            {
                double x0 = Teeth[o], z0 = Teeth[o + 1], x1 = x0 + Teeth[o + 2], z1 = z0 + Teeth[o + 3];
                boxes[b] = Math.Min(x0, x1); boxes[b + 1] = Math.Max(x0, x1);
                boxes[b + 2] = Math.Min(z0, z1); boxes[b + 3] = Math.Max(z0, z1);
                boxes[b + 4] = Math.Max(Teeth[o + 5], Teeth[o + 5] + Teeth[o + 6]);
            }
            Count = Table.Length / Stride;
            // No crest's flank is steeper than this, so what is this far under at a square's middle is under it all over.
            const double steepest = 1.75, under = 2 * steepest * Square * .7072 + Soft;
            var starts = new int[Squares * Squares + 1];
            var shown = new List<int>();
            var high = new double[Count];
            for (var c = 0; c < Squares * Squares; c++)
            {
                double x = (c % Squares + .5) * Square - Edge, z = (c / Squares + .5) * Square - Edge, best = Floor - Apron;
                for (var k = 0; k < Count; k++) best = Math.Max(best, high[k] = One(Table, k * Stride, x, z));
                starts[c] = shown.Count;
                for (var k = 0; k < Count; k++) if (high[k] > best - under) shown.Add(k);
            }
            starts[^1] = shown.Count;
            Index = new int[starts.Length + shown.Count];
            starts.CopyTo(Index, 0);
            shown.CopyTo(Index, starts.Length);
        }

        /// <summary>
        /// How far the ground is under a crest, <paramref name="d"/> units from it: a headwall of 47 degrees that has eased, 300 m
        /// out, to 32. No gentler than that: what lies far from any ridge has to be valley, or the gaps fill to a dome.
        /// </summary>
        static double Fall(double d) => Far * d + (d < Wall ? (Head - Far) * d * (1 - d / (2 * Wall)) : .5 * (Head - Far) * Wall);
        const double Far = .62, Head = 1.08;
        const double Wall = 23;

        /// <summary>The height of the segment at <paramref name="o"/> and its flanks at (x, z).</summary>
        static double One(ReadOnlySpan<double> table, int o, double x, double z)
        {
            double rx = x - table[o], rz = z - table[o + 1], dx = table[o + 2], dz = table[o + 3], t = (rx * dx + rz * dz) * table[o + 4];
            t = t < 0 ? 0 : t > 1 ? 1 : t;
            double ex = rx - t * dx, ez = rz - t * dz, round = table[o + 8], d = Math.Sqrt(ex * ex + ez * ez + round * round) - round;
            return table[o + 5] + table[o + 6] * t - Fall(d);
        }

        static double Ease(double t) => t * t * (3 - 2 * t);

        static double Blend(double a, double b, double k)
        {
            var gap = a > b ? a - b : b - a;
            var high = a > b ? a : b;
            return gap < k ? high + .25 * k * (1 - gap / k) * (1 - gap / k) : high;
        }

        /// <summary>
        /// <see cref="At(ReadOnlySpan{double}, ReadOnlySpan{int}, double, double)"/> to the bit, off the arrays themselves: planning the
        /// country asks for this many millions of times, and the player's Mono reads a span several times slower than an array.
        /// </summary>
        public double At(double x, double z)
        {
            int i = (int)Math.Floor((x + Edge) / Square), j = (int)Math.Floor((z + Edge) / Square);
            if (i < 0 || j < 0 || i >= Squares || j >= Squares) return Floor;
            var c = j * Squares + i;
            const int first = Squares * Squares + 1;
            const double none = Floor - 3 * Apron;
            double[] table = Table;
            int[] index = Index;
            double all = none, line = none, on = -1;
            for (int k = first + index[c], end = first + index[c + 1]; k < end; k++)
            {
                var o = index[k] * Stride;
                var crest = table[o + 7];
                if (crest != on)
                {
                    all = Blend(all, line, Soft);
                    line = none;
                    on = crest;
                }
                var y = Flank(table, o, x, z);
                if (y > line) line = y;
            }
            return Blend(Blend(all, line, Soft), Floor, Apron);
        }

        /// <summary>The height of the segment at <paramref name="o"/> and its flanks at (x, z), off an array.</summary>
        public static double Flank(double[] table, int o, double x, double z)
        {
            double rx = x - table[o], rz = z - table[o + 1], dx = table[o + 2], dz = table[o + 3], t = (rx * dx + rz * dz) * table[o + 4];
            t = t < 0 ? 0 : t > 1 ? 1 : t;
            double ex = rx - t * dx, ez = rz - t * dz, round = table[o + 8], d = Math.Sqrt(ex * ex + ez * ez + round * round) - round;
            return table[o + 5] + table[o + 6] * t - Fall(d);
        }

        /// <summary>The same with the summit crest's teeth on it: slow, for the few points near them.</summary>
        public double Crag(double x, double z)
        {
            var y = At(x, z);
            for (int o = 0, b = 0; o < Teeth.Length; o += Stride, b += Box)
            {
                // A tooth whose top, fallen the least way it can fall to here, is under the ground already changes nothing.
                // (One's d is at least the distance less its rounding; the hair is for the arithmetic's own.)
                var top = boxes[b + 4];
                if (top < y - Hair) continue;
                double ex = x < boxes[b] ? boxes[b] - x : x > boxes[b + 1] ? x - boxes[b + 1] : 0, ez = z < boxes[b + 2] ? boxes[b + 2] - z : z > boxes[b + 3] ? z - boxes[b + 3] : 0;
                var d = Math.Sqrt(ex * ex + ez * ez) - Teeth[o + 8];
                if (d > 0 && top - Fall(d) < y - Hair) continue;
                y = Math.Max(y, Flank(Teeth, o, x, z));
            }
            return y;
        }

        /// <summary>Each tooth's bounds, for <see cref="Crag"/> to pass over the ones that cannot show: x from and to, z from and to, top.</summary>
        readonly double[] boxes;
        const int Box = 5;
        const double Hair = 1e-9;

        /// <summary>The land's height at (x, z), units.</summary>
        public static double At(ReadOnlySpan<double> table, ReadOnlySpan<int> index, double x, double z)
        {
            int i = (int)Math.Floor((x + Edge) / Square), j = (int)Math.Floor((z + Edge) / Square);
            if (i < 0 || j < 0 || i >= Squares || j >= Squares) return Floor;
            var c = j * Squares + i;
            const int first = Squares * Squares + 1;
            const double none = Floor - 3 * Apron;
            double all = none, line = none, on = -1;
            for (int k = first + index[c], end = first + index[c + 1]; k < end; k++)
            {
                var o = index[k] * Stride;
                if (table[o + 7] != on)
                {
                    all = Blend(all, line, Soft);
                    line = none;
                    on = table[o + 7];
                }
                var y = One(table, o, x, z);
                if (y > line) line = y;
            }
            return Blend(Blend(all, line, Soft), Floor, Apron);
        }

        /// <summary>0 on the valley floor, 1 where the mountain is a mountain, by its height there.</summary>
        public static double Rise(double y)
        {
            var t = (y - Floor - .8) / 6;
            t = t < 0 ? 0 : t > 1 ? 1 : t;
            return t * t * (3 - 2 * t);
        }
    }
}
