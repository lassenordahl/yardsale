using System;
using System.Collections.Generic;

namespace Ski.Sim.World
{
    /// <summary>
    /// Beyond the web game: the snow that must stay open for the skier, whatever is placed later (crags, homemade
    /// jumps, the ski jumps): each race course from above its start to past its finish with a margin either side, and
    /// the first seconds of every drop (a fan down the way the drop points). Mountain units.
    /// </summary>
    public static class KeepClear
    {
        /// <summary>How far outside a race piste's edge the course's corridor reaches (units, about 13 m).</summary>
        public const double CourseMargin = 1.0;
        /// <summary>How far round a drop point nothing stands (units, about 21 m).</summary>
        public const double DropRound = 1.6;
        /// <summary>How far down from a drop its fan reaches (units, about 60 m: four seconds at a normal pace).</summary>
        public const double DropReach = 4.5;
        /// <summary>The fan's half width at the drop and how fast it opens (units per unit down).</summary>
        public const double FanHalf = 1.0, FanOpen = .6;

        /// <summary>A drop: where the skier comes in and which way (a unit vector in plan).</summary>
        public readonly struct Start
        {
            public readonly string Name;
            public readonly double X, Z, Dx, Dz;
            public Start(string name, double x, double z, double dx, double dz) { Name = name; X = x; Z = z; Dx = dx; Dz = dz; }
            public override string ToString() => $"{Name} ({X:0.00}, {Z:0.00})";
        }

        /// <summary>The way down at (x, z): the fall line of <paramref name="surface"/>, or away from the summit on the flat.</summary>
        public static (double dx, double dz) FallLine(Func<double, double, double> surface, double x, double z)
        {
            const double e = .04;
            double gx = surface(x - e, z) - surface(x + e, z), gz = surface(x, z - e) - surface(x, z + e);
            var d = JsMath.Hypot(gx, gz);
            if (d > 1e-4) return (gx / d, gz / d);
            var r = JsMath.Hypot(x, z);
            return r > 0 ? (x / r, z / r) : (0, 1);
        }

        /// <summary>
        /// Every place the skier is dropped in on this mountain: the summit, both race pistes, the kicker's in-run,
        /// the park's entry, the pipe, every landmark, the world's own named drops, and any <paramref name="more"/>
        /// (the web's authored view points on seed 178).
        /// </summary>
        public static List<Start> Starts(WorldResult w, IEnumerable<(string name, double x, double z)> more = null)
        {
            var list = new List<Start>();
            void Fall(string name, double x, double z)
            {
                var (dx, dz) = FallLine(w.Surface, x, z);
                list.Add(new Start(name, x, z, dx, dz));
            }
            var a = 247 * Math.PI / 180;
            list.Add(new Start("Summit", .55 * Math.Sin(a), .55 * Math.Cos(a), Math.Sin(a), Math.Cos(a)));
            for (var i = 0; i < Math.Min(2, w.Runs.Count); i++)
            {
                var run = w.Runs[i];
                var p = run.At(Math.Min(.6, run.Length * .1));
                var d = JsMath.Hypot(p.Dx, p.Dz);
                list.Add(new Start(i == 0 ? "Course" : "Slalom", p.X, p.Z, p.Dx / d, p.Dz / d));
            }
            if (w.Landmarks != null && w.Landmarks.TryGetValue("Ramp", out var rp) && rp is { } r0)
            {
                var r = w.Ramps.Find(k => k.X == r0.x && k.Z == r0.z);
                if (r != null) list.Add(new Start("Ramp", r.X - r.Dx * 2.1, r.Z - r.Dz * 2.1, r.Dx, r.Dz));
            }
            if (w.ParkEntry is { } e) list.Add(new Start("Park", e.x, e.z, Math.Sin(e.heading), Math.Cos(e.heading)));
            if (w.Pipe != null) { var (px, pz) = w.Pipe.World(0, 3); list.Add(new Start("Pipe", px, pz, w.Pipe.Dx, w.Pipe.Dz)); }
            if (w.Landmarks != null)
                foreach (var kv in w.Landmarks)
                    if (kv.Value is { } q) Fall(kv.Key, q.x, q.z);
            if (w.Drops != null)
                foreach (var kv in w.Drops)
                {
                    var d = kv.Value;
                    list.Add(new Start(kv.Key, d.X, d.Z, Math.Sin(d.Heading), Math.Cos(d.Heading)));
                }
            if (more != null)
                foreach (var (name, x, z) in more) Fall(name, x, z);
            return list;
        }

        /// <summary>The web's authored view points on seed 178 (rail.mjs presets), whose drops stay clear too; elsewhere the landmarks stand in.</summary>
        public static List<(string name, double x, double z)> WebViews(double seed)
        {
            var list = new List<(string, double, double)>();
            if (seed == 178) foreach (var v in Play.SkiSession.Presets) list.Add((v.name, v.x, v.z));
            return list;
        }

        /// <summary>In the first seconds of any of <paramref name="starts"/> (within pad).</summary>
        public static bool InDrop(List<Start> starts, double x, double z, double pad = 0)
        {
            foreach (var s in starts)
            {
                double rx = x - s.X, rz = z - s.Z;
                if (rx * rx + rz * rz < (DropRound + pad) * (DropRound + pad)) return true;
                var along = rx * s.Dx + rz * s.Dz;
                if (along < 0 || along > DropReach + pad) continue;
                var across = Math.Abs(rx * s.Dz - rz * s.Dx);
                if (across < FanHalf + FanOpen * along + pad) return true;
            }
            return false;
        }

        /// <summary>On a race course's corridor: its piste from the top to the bottom, and <see cref="CourseMargin"/> either side.</summary>
        public static bool OnCourse(WorldResult w, double x, double z, double pad = 0)
        {
            if (w.Courses == null) return false;
            if (w.CourseRuns == null)
            {
                var runs = new List<Run>();
                foreach (var c in w.Courses)
                {
                    var run = w.Runs.Find(r => r.Id == c.RunId);
                    if (run != null) runs.Add(run);
                }
                w.CourseRuns = runs;
            }
            return Groom.OnRun(w.CourseRuns, x, z, CourseMargin + pad);
        }
    }
}
