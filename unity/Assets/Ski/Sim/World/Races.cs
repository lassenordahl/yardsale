using System;
using System.Collections.Generic;
using Ski.Sim.Paint;

namespace Ski.Sim.World
{
    /// <summary>What is set down a groomed run: a slalom or giant slalom to one side of it, or a downhill the whole way across.</summary>
    public sealed class RacePlan
    {
        /// <summary>slalom, gs or downhill.</summary>
        public string Kind;
        public int Gates;
        /// <summary>From gate to gate; half of a gate; how far to each side of the line its middle stands (units).</summary>
        public double Spacing, Ladder, Swing;
    }

    /// <summary>
    /// Race courses on the groomed trails below the resort (playtest 15: "I'm seeing a ton of wide open groomers that should have a race
    /// course, and wider ones can also have normal and slalom to the side"). A green has a slalom down one side, a blue a giant
    /// slalom with a way past it, a black a downhill from edge to edge. The last trail of each grade is left alone.
    /// </summary>
    public static class Races
    {
        const double M = Units.Metre;
        /// <summary>How wide a trail with a course is, to each side (metres), by the grade it was cut as.</summary>
        public static double HalfM(TrailGrade grade) => grade == TrailGrade.Green ? 13.5 : grade == TrailGrade.Blue ? 14 : 12.5;
        public static string KindFor(TrailGrade grade) => grade == TrailGrade.Green ? "slalom" : grade == TrailGrade.Blue ? "gs" : "downhill";
        public static string Title(string kind) => kind == "slalom" ? "Slalom" : kind == "gs" ? "Giant slalom" : "Downhill";

        /// <summary>A course's lane: half its width, from gate to gate, and the most gates there are (metres).</summary>
        static (double half, double spacing, int most) Lane(string kind) => kind == "slalom" ? (5.4, 9.6, 34) : kind == "gs" ? (9.2, 23, 26) : (12, 38, 22);
        const int Least = 8;
        /// <summary>The steepest 27 m there may be on one (rise over run): a slalom is for the easy trails' easy parts, a downhill takes a drop.</summary>
        static double Steepest(string kind) => kind == "slalom" ? .5 : kind == "gs" ? .55 : .72;

        /// <summary>The runs the courses are set on, one to each trail that has a <see cref="Trail.Race"/>, and a second where there is room above or below.</summary>
        public static List<Run> Plan(Country country)
        {
            var runs = new List<Run>();
            var towers = new List<LiftPoint>();
            foreach (var l in country.Lifts) towers.AddRange(l);
            foreach (var t in country.Trails.List)
            {
                if (t.Race == null) continue;
                var (halfM, spacingM, most) = Lane(t.Race);
                double half = halfM * M, spacing = spacingM * M;
                var hand = runs.Count % 2 == 0 ? 1 : -1;
                var plan = new RacePlan
                {
                    Kind = t.Race, Spacing = spacing,
                    Ladder = (t.Race == "slalom" ? 2 : t.Race == "gs" ? 3.2 : 4.5) * M,
                    Swing = (t.Race == "slalom" ? 2.6 : t.Race == "gs" ? 4.6 : 6) * M,
                };
                // Down the longest stretch there is, clear of the lifts' towers, below where the trail opens out and above where it ends.
                const double top = 3, foot = 4;
                double Fall(double s) => (On(t, s - 1, 0, half).Y - On(t, s + 1, 0, half).Y) / 2;
                double Long(int gates) => RaceCourse.Start + (gates - 1) * spacing + 1.1 * spacing + .6;
                double takenFrom = 0, takenTo = 0;
                for (var pass = 0; pass < 2; pass++)
                {
                    (int gates, double from, int hand) best = default;
                    foreach (var side in new[] { hand, -hand })
                        for (var from = top; from + Long(Least) < t.Length - foot; from += 2)
                        {
                            var u = side * Math.Max(0, t.Half - half - .5 * M);
                            if (from < takenTo + 2 && from + Long(Least) > takenFrom - 2) continue;
                            var gates = 0;
                            for (; gates < most && from + Long(gates + 1) < t.Length - foot; gates++)
                            {
                                var at = On(t, from + RaceCourse.Start + gates * spacing, u, half);
                                if (from < takenFrom && from + Long(gates + 1) > takenFrom - 2) break;
                                if (Fall(from + RaceCourse.Start + gates * spacing) > Steepest(t.Race) || Fall(from + RaceCourse.Start + (gates + .5) * spacing) > Steepest(t.Race)) break;
                                if (On(t, from + Long(gates + 1), u, half).Y < Country.Bottom + .25) break; // over before the valley is
                                if (towers.Exists(p => JsMath.Hypot(p.X - at.X, p.Z - at.Z) < half + .5 * spacing)) break;
                            }
                            if (gates > best.gates) best = (gates, from, side);
                        }
                    if (best.gates < Least) break;
                    (takenFrom, takenTo) = (best.from, best.from + Long(best.gates));
                    plan = new RacePlan { Kind = plan.Kind, Spacing = plan.Spacing, Ladder = plan.Ladder, Swing = plan.Swing, Gates = best.gates };
                    var set = plan;
                    var (start, lane) = (best.from, best.hand * Math.Max(0, t.Half - half - .5 * M));
                    runs.Add(new Run(1000 + runs.Count, Long(best.gates), s => On(t, start + s, lane, half)) { Race = set });
                }
            }
            return runs;
        }

        /// <summary>A trail at s, u to its right.</summary>
        static RunAt On(Trail t, double s, double u, double half)
        {
            var line = t.Line;
            var k = Math.Min(line.Length - 2, Math.Max(0, (int)s)); // a point every unit
            while (k > 0 && line[k].S > s) k--;
            while (k < line.Length - 2 && line[k + 1].S < s) k++;
            var (a, b) = (line[k], line[k + 1]);
            double f = Math.Min(1, Math.Max(0, (s - a.S) / (b.S - a.S))), dx = a.Dx + (b.Dx - a.Dx) * f, dz = a.Dz + (b.Dz - a.Dz) * f, l = JsMath.Hypot(dx, dz);
            dx /= l; dz /= l;
            return new RunAt { X = a.X + (b.X - a.X) * f + dz * u, Z = a.Z + (b.Z - a.Z) * f - dx * u, Dx = dx, Dz = dz, HalfWidth = half, Weight = 1, S = s, Y = a.Y + (b.Y - a.Y) * f };
        }
    }
}
