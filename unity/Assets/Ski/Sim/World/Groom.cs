using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Ski.Sim.Ride;

namespace Ski.Sim.World
{
    /// <summary>A point down a run: where, which way, how wide, how groomed (makeRun's at(s), plus what later
    /// passes add: s, the graded height y, and how built the snow is).</summary>
    public struct RunAt
    {
        public double X, Z, Dx, Dz, HalfWidth, Weight, S, Y, Built;
    }

    /// <summary>groom.mjs makeRun: a piste drawn on a Catmull-Rom curve through its survey points.</summary>
    public sealed class Run
    {
        public int Id;
        public double Length, Width;
        public (double x, double z)[] Points;
        readonly CatmullRom curve;
        internal RunAt[] stations;
        /// <summary>What course is set down it below the resort (<see cref="Races"/>); null: the web's, by its number.</summary>
        public RacePlan Race;
        /// <summary>Park runs (park.mjs) carry their plan here.</summary>
        public object Tag;

        public Run(int id, (double x, double z)[] points, double width = .465)
        {
            Id = id;
            Points = points;
            Width = width;
            var v = new V3[points.Length];
            for (var i = 0; i < v.Length; i++) v[i] = new V3(points[i].x, 0, points[i].z);
            curve = new CatmullRom(v);
            Length = curve.GetLength();
        }

        readonly Func<double, RunAt> custom;

        /// <summary>A run given by its own stations (the test pistes of gates.test.mjs).</summary>
        public Run(int id, double length, Func<double, RunAt> at)
        {
            Id = id;
            Length = length;
            custom = at;
            Points = Array.Empty<(double, double)>();
        }

        public RunAt At(double s)
        {
            if (custom != null) return custom(s);
            var t = Groom.Clamp(s / Length);
            var p = curve.GetPointAt(t);
            var d = curve.GetTangentAt(t);
            // Here and there a piste opens out into a wide apron, half as wide again or more, then necks back
            // down: one or two a run, at places that differ from run to run. Not at either end.
            var swell = JsMath.Max(0, Math.Sin(.4 * s + Id * 2.3) - .5) / .5;
            var apron = .95 * swell * swell * (3 - 2 * swell) * Groom.Ease(s / 2.5) * Groom.Ease((Length - s) / 3);
            var halfWidth = Width * (1 + .08 * Math.Sin(1.63 * s + Id) + .035 * Math.Cos(3 * s) + apron);
            var weight = Groom.Ease(s) * Groom.Ease((Length - s) / 1.8);
            return new RunAt { X = p.X, Z = p.Z, Dx = d.X, Dz = d.Z, HalfWidth = halfWidth, Weight = weight };
        }

        /// <summary>run.at(-1)-style helpers used by the pipeline: the point at s, as JS arrays index.</summary>
        public RunAt this[double s] => At(s);
    }

    /// <summary>One graded line: a run's stations with their graded heights (groom.mjs profile / district).</summary>
    public sealed class GroomLine
    {
        public int Id;
        public RunAt[] Line;
        public double X0, X1, Z0, Z1;
        public List<BuiltMark> Marks;
    }

    public struct BuiltMark
    {
        public string Kind;
        public double X, Y, Z, Weight;
    }

    /// <summary>groom.mjs: the runs, how they are cut into the mountain, and the groomed districts further out.</summary>
    public static class Groom
    {
        public const double Inset = .03; // about 40 cm

        public static double Clamp(double t) => JsMath.Max(0, JsMath.Min(1, t));
        public static double Ease(double t) => JsMath.Pow(Clamp(t), 2) * (3 - 2 * Clamp(t));
        public static double Mix(double a, double b, double t) => a + (b - a) * t;

        public static Run MakeRun(int id, (double, double)[] points, double width = .465) => new(id, points, width);

        /// <summary>Survey lines around the shoulders of the original seed 178 bowl.</summary>
        public static List<Run> PlanRuns() => new()
        {
            new Run(0, new[] { (.13, 6.29), (.33, 7.62), (1.71, 9.2), (1.68, 11.81), (2.47, 13.98), (2.36, 16.47) }),
            new Run(1, new[] { (3.63, 4.03), (4.19, 6.29), (5.25, 9.01), (5.18, 10.75), (6.19, 12.41), (7.02, 14.22) }),
            new Run(2, new[] { (4.25, -1.42), (6.98, -1.76), (9.23, -3.29), (11.97, -3.18), (14.4, -4.85), (15.99, -5.17) }),
        };

        public static RunAt[] Stations(Run run)
        {
            if (run.stations != null) return run.stations;
            var n = (int)Math.Ceiling(run.Length / .08);
            var a = new RunAt[n + 1];
            for (var i = 0; i <= n; i++)
            {
                var s = i * run.Length / n;
                a[i] = run.At(s);
                a[i].S = s;
            }
            return run.stations = a;
        }

        public static bool OnRun(IReadOnlyList<Run> runs, double x, double z, double padding = 0) =>
            runs.Count > 0 && StationIndex.For(runs).Near(x, z, padding);

        static RunAt[] Profile(Run run, Func<double, double, double> h)
        {
            var line = Stations(run);
            // Suppress small rolls but retain the changing pitch of the face.
            var bed = new double[line.Length];
            for (var i = 0; i < line.Length; i++)
            {
                var p = line[i];
                bed[i] = (2 * h(p.X, p.Z) + h(p.X + .31 * p.Dz, p.Z - .31 * p.Dx) + h(p.X - .31 * p.Dz, p.Z + .31 * p.Dx)) / 4;
            }
            var smooth = new RunAt[line.Length];
            for (var i = 0; i < line.Length; i++)
            {
                double y = 0, sum = 0;
                for (var j = Math.Max(0, i - 12); j <= Math.Min(i + 12, line.Length - 1); j++)
                {
                    var w = Math.Exp(-JsMath.Pow((j - i) / 6.0, 2));
                    y += w * bed[j];
                    sum += w;
                }
                smooth[i] = line[i];
                smooth[i].Y = y / sum;
            }
            for (var i = 1; i < smooth.Length; i++)
                smooth[i].Y = JsMath.Min(smooth[i].Y, smooth[i - 1].Y - .13 * (smooth[i].S - smooth[i - 1].S));
            return smooth;
        }

        static void Bounds(GroomLine g)
        {
            double x0 = double.PositiveInfinity, x1 = double.NegativeInfinity, z0 = double.PositiveInfinity, z1 = double.NegativeInfinity;
            foreach (var a in g.Line)
            {
                x0 = JsMath.Min(x0, a.X); x1 = JsMath.Max(x1, a.X); z0 = JsMath.Min(z0, a.Z); z1 = JsMath.Max(z1, a.Z);
            }
            g.X0 = x0 - 1.2; g.X1 = x1 + 1.2; g.Z0 = z0 - 1.2; g.Z1 = z1 + 1.2;
        }

        /// <summary>Nearest segment of a line to (x, z) within 1.2 units: (segment, t, squared distance), segment 0 if none.</summary>
        static int Nearest(RunAt[] line, double x, double z, out double t, out double best)
        {
            best = 1.44;
            var segment = 0;
            t = 0;
            for (var j = 1; j < line.Length; j++)
            {
                var a = line[j - 1];
                var b = line[j];
                if (Math.Abs(x - a.X) > 1.3 || Math.Abs(z - a.Z) > 1.3) continue;
                double dx = b.X - a.X, dz = b.Z - a.Z;
                var u = Clamp(((x - a.X) * dx + (z - a.Z) * dz) / (dx * dx + dz * dz));
                var d = JsMath.Pow(x - a.X - u * dx, 2) + JsMath.Pow(z - a.Z - u * dz, 2);
                if (d < best) { best = d; segment = j; t = u; }
            }
            return segment;
        }

        /// <summary>groom.mjs shape: cut the lines into positions and snow, and write the groom attribute.</summary>
        public static float[] Shape(float[] p, float[] snow, IReadOnlyList<GroomLine> profiles)
        {
            var count = p.Length / 3;
            var groom = new float[count * 4];
            foreach (var profile in profiles)
            {
                var line = profile.Line;
                Bounds(profile);
                for (var i = 0; i < count; i++)
                {
                    double x = p[3 * i], z = p[3 * i + 2];
                    if (x < profile.X0 || x > profile.X1 || z < profile.Z0 || z > profile.Z1) continue;
                    var segment = Nearest(line, x, z, out var t, out var best);
                    if (segment == 0) continue;
                    var a = line[segment - 1];
                    var b = line[segment];
                    double s = Mix(a.S, b.S, t), w = Mix(a.Weight, b.Weight, t);
                    var across = JsMath.Sign((x - a.X) * a.Dz - (z - a.Z) * a.Dx) * Math.Sqrt(best);
                    var edge = Math.Abs(across) - Mix(a.HalfWidth, b.HalfWidth, t);
                    var cut = w * (1 - Ease(edge / .52));
                    var pack = w * (1 - Ease((edge + .05) / .13));
                    groom[4 * i] = (float)across;
                    groom[4 * i + 1] = (float)s;
                    groom[4 * i + 2] = (float)pack;
                    groom[4 * i + 3] = profile.Id;
                    if (cut == 0) continue;
                    var bed = Mix(a.Y, b.Y, t) - .016 * JsMath.Pow(across, 2);
                    // The cat cuts the run a little into the slope: the bed sits below the snow either side.
                    p[3 * i + 1] = (float)(Mix(p[3 * i + 1], bed, cut) - Inset * w * (1 - Ease((edge + .02) / .13)));
                    snow[i] = (float)JsMath.Max(snow[i], .052 * cut);
                }
            }
            return groom;
        }

        /// <summary>groom.mjs gradeRuns: profile each run and cut it into the mesh.</summary>
        public static List<Run> GradeRuns(GroundMesh g, Func<double, double, double> h, List<Run> runs)
        {
            var profiles = new List<GroomLine>();
            foreach (var run in runs) profiles.Add(new GroomLine { Id = run.Id, Line = Profile(run, h) });
            g.Groom = Shape(g.Position, g.Snow, profiles);
            g.ComputeVertexNormals();
            return runs;
        }

        // --- The outer mountain's districts ---

        static readonly (string kind, double rise, double approach, double fall)[] Built =
        {
            ("Kicker", .13, 1.3, .26), ("Rollers", .04, 2.7, .1), ("Drop", .27, 2.3, .32),
            ("Kicker", .16, 1.6, .28), ("Knoll", .2, 1.1, .5), ("Kicker", .2, 1.9, .3),
        };

        /// <summary>
        /// One district spans multiple streamed tiles; sample the whole fall line from the procedural source
        /// (h: the generator's surface, seed: its world seed).
        /// </summary>
        public static List<GroomLine> District(Func<double, double, double> h, double worldSeed, int i, int j)
        {
            var profiles = new List<GroomLine>();
            double x = i * 22, z = j * 22, r = JsMath.Hypot(x, z);
            if (Math.Max(Math.Abs(i), Math.Abs(j)) < 2 || (i == 0 && j == -2)) return profiles;
            var seed = JsMath.Imul(i, 73856093) ^ JsMath.Imul(j, 19349663) ^ JsMath.ToInt32(worldSeed - 178);
            if ((uint)seed % 5 > 3) return profiles; // four districts in five are groomed
            foreach (var (side, off) in new[] { (-1, 1.7), (1, 1.7), (-1, 5.6), (1, 5.6) })
                foreach (var (count, mid) in new[] { (10, 4.5), (7, 3.0) })
                {
                    var points = new (double, double)[count];
                    for (var k = 0; k < count; k++)
                    {
                        var along = (k - mid) * 2.15;
                        var cross = side * off + .64 * Math.Sin(1.48 * k + (seed % 37) + side * .35 + (off > 3 ? off : 0));
                        points[k] = (x + (x * along + z * cross) / r, z + (z * along - x * cross) / r);
                    }
                    var run = new Run((side < 0) == (off < 3) ? 4 : 5, points, .51);
                    var probe = new double[count];
                    for (var k = 0; k < count; k++) probe[k] = h(points[k].Item1, points[k].Item2);
                    var skip = false;
                    for (var k = 1; k < count; k++)
                        if (probe[k - 1] - probe[k] < .2 || probe[k - 1] - probe[k] > 2.55) { skip = true; break; }
                    if (skip) continue;
                    var line = Profile(run, h);
                    for (var k = 0; k < line.Length && !skip; k += 4)
                    {
                        var a = line[k];
                        foreach (var u in new[] { -.48, 0, .48 })
                            if (Math.Abs(h(a.X + u * a.Dz, a.Z - u * a.Dx) - a.Y) > .65) { skip = true; break; }
                    }
                    if (skip) continue;
                    var profile = new GroomLine { Id = run.Id, Line = line };
                    profile.Marks = Furnish(line, seed + side * 7 + JsMath.Round(off));
                    Bounds(profile);
                    profiles.Add(profile);
                    break;
                }
            return profiles;
        }

        // Things built into an outer run: step-down kickers, benches that end in a drop, and sets of rollers,
        // every fifty metres or so, shaped into the run's own height profile. Each station also learns how built
        // the snow under it is (0..1): built snow is ridden exactly as shaped.
        static List<BuiltMark> Furnish(RunAt[] line, double seed)
        {
            var marks = new List<BuiltMark>();
            var length = line[line.Length - 1].S;
            double Rand(double k)
            {
                var v = Math.Sin((seed % 9973) * 12.9898 + k * 78.233) * 43758.5453;
                return v - Math.Floor(v);
            }
            var lift = new float[line.Length];
            var built = new float[line.Length];
            var n = 1;
            for (var s0 = 3.4 + Rand(0) * 1.5; s0 < length - 3.2; s0 += 2.7 + Rand(n) * 1.4, n++)
            {
                var (kind, rise, approach, fall) = Built[(int)Math.Floor(Rand(n + 40) * Built.Length)];
                var found = false;
                RunAt at = default;
                for (var i = 0; i < line.Length; i++)
                {
                    var d = line[i].S - s0;
                    if (d < -approach - .4 || d > fall + .4) continue;
                    double y = 0;
                    if (d >= -approach && d <= 0)
                    {
                        var e = (d + approach) / approach;
                        y = kind == "Rollers" ? rise * .5 * (1 - Math.Cos(6 * Math.PI * e)) : kind == "Drop" || kind == "Knoll" ? rise * e * e * (3 - 2 * e) : rise * e * e;
                    }
                    else if (d > 0 && d < fall) y = kind == "Rollers" ? 0 : rise * (1 - Ease(d / fall));
                    lift[i] = (float)JsMath.Max(lift[i], y);
                    built[i] = (float)JsMath.Max(built[i], Ease((d + approach + .4) / .4) * Ease((fall + .4 - d) / .4));
                    if (!found && d >= 0) { found = true; at = line[i]; }
                }
                if (found) marks.Add(new BuiltMark { Kind = kind, X = at.X, Z = at.Z, Y = at.Y + rise, Weight = 1 });
            }
            for (var i = 0; i < line.Length; i++)
            {
                line[i].Y += lift[i] * line[i].Weight;
                line[i].Built = built[i] * line[i].Weight;
            }
            return marks;
        }

        // Districts are deterministic per seed, so one shared survey serves every tile worker and the skier.
        static readonly ConcurrentDictionary<(double seed, int i, int j), List<GroomLine>> districts = new();

        public static List<GroomLine> DistrictCached(Func<double, double, double> h, double seed, int i, int j) =>
            // Asked every step of the skis: the survey's closure is made only when there is a survey to do.
            districts.TryGetValue((seed, i, j), out var known) ? known : Surveyed(h, seed, i, j);

        static List<GroomLine> Surveyed(Func<double, double, double> h, double seed, int i, int j) =>
            districts.GetOrAdd((seed, i, j), key => District(h, key.seed, key.i, key.j));

        /// <summary>Every surveyed outer run point and built feature so far (surveyedRuns), for the signposts.</summary>
        public static List<BuiltMark> SurveyedRuns(double seed) => SurveyedRuns(seed, new List<BuiltMark>());

        /// <summary>SurveyedRuns, into a list the caller keeps (the signposts). M9 shell.</summary>
        public static List<BuiltMark> SurveyedRuns(double seed, List<BuiltMark> output)
        {
            output.Clear();
            foreach (var pair in districts)
            {
                if (pair.Key.seed != seed) continue;
                foreach (var profile in pair.Value)
                {
                    var line = profile.Line;
                    for (var k = 6; k < line.Length - 12; k += 12)
                        if (line[k].Weight > .9) output.Add(new BuiltMark { X = line[k].X, Y = line[k].Y, Z = line[k].Z, Weight = line[k].Weight });
                    if (profile.Marks != null) output.AddRange(profile.Marks);
                }
            }
            return output;
        }

        /// <summary>districtField's answer for one point.</summary>
        public struct DistrictAt
        {
            public double Y, Pack, Hard;
        }

        /// <summary>
        /// What the districts do to one point of the outer mountain (x, z, y the ungroomed height): the same cut and
        /// pack shape() gives the tile meshes.
        /// </summary>
        public static DistrictAt DistrictField(Func<double, double, double> h, double seed, double x, double z, double y)
        {
            double pack = 0, hard = 0;
            for (var i = (int)Math.Ceiling((x - 13) / 22); i <= (x + 13) / 22; i++)
                for (var j = (int)Math.Ceiling((z - 13) / 22); j <= (z + 13) / 22; j++)
                    foreach (var profile in DistrictCached(h, seed, i, j))
                    {
                        if (x < profile.X0 || x > profile.X1 || z < profile.Z0 || z > profile.Z1) continue;
                        var line = profile.Line;
                        var segment = Nearest(line, x, z, out var t, out var best);
                        if (segment == 0) continue;
                        var a = line[segment - 1];
                        var b = line[segment];
                        var w = Mix(a.Weight, b.Weight, t);
                        var across = JsMath.Sign((x - a.X) * a.Dz - (z - a.Z) * a.Dx) * Math.Sqrt(best);
                        var edge = Math.Abs(across) - Mix(a.HalfWidth, b.HalfWidth, t);
                        var cut = w * (1 - Ease(edge / .52));
                        pack = JsMath.Max(pack, w * (1 - Ease((edge + .05) / .13)));
                        if (cut != 0)
                        {
                            y = Mix(y, Mix(a.Y, b.Y, t) - .016 * JsMath.Pow(across, 2), cut) - Inset * w * (1 - Ease((edge + .02) / .13));
                            hard = JsMath.Max(hard, cut * Mix(a.Built, b.Built, t));
                        }
                    }
            return new DistrictAt { Y = y, Pack = pack, Hard = hard };
        }

        /// <summary>groom.mjs gradeTile: cut the districts near a tile into it; returns its groom attribute.</summary>
        public static float[] GradeTile(float[] p, float[] snow, Func<double, double, double> h, double seed)
        {
            var count = p.Length / 3;
            var profiles = new List<GroomLine>();
            for (var i = (int)Math.Ceiling((p[0] - 9) / 22); i <= (p[3 * (count - 1)] + 9) / 22; i++)
                for (var j = (int)Math.Ceiling((p[2] - 9) / 22); j <= (p[3 * (count - 1) + 2] + 9) / 22; j++)
                    profiles.AddRange(DistrictCached(h, seed, i, j));
            return Shape(p, snow, profiles);
        }
    }
}
