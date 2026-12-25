using System;
using System.Collections.Generic;
using Ski.Sim.Paint;
using Ski.Sim.World;

namespace Ski.Sim.Play
{
    /// <summary>
    /// A time trial on the race courses, beyond the web game (the owner's ask): the clock starts when the skier crosses
    /// a course's first gate, stops at its finish line (<see cref="FinishLine"/>), and keeps the best time per course for
    /// the session. A restart puts the skier just above the first gate with the clock reset. Engine-free and
    /// allocation-free per step; positions are mountain units.
    /// </summary>
    public sealed class RaceClock
    {
        public enum Phase { Ready, Running, Finished }

        /// <summary>A line across a course: its middle, the course's way down (unit), and half its length.</summary>
        public readonly struct Line
        {
            public readonly double X, Z, Dx, Dz, Half;
            public Line(double x, double z, double dx, double dz, double half) { X = x; Z = z; Dx = dx; Dz = dz; Half = half; }
            public Line(RunAt at, double pad) : this(at.X, at.Z, at.Dx, at.Dz, at.HalfWidth + pad) { }

            /// <summary>Whether a move from a to b crosses the line going down the course; <paramref name="f"/> is how far along the move.</summary>
            public bool Crossed(double ax, double az, double bx, double bz, out double f)
            {
                f = 0;
                double a0 = (ax - X) * Dx + (az - Z) * Dz, a1 = (bx - X) * Dx + (bz - Z) * Dz;
                if (!(a0 < 0 && a1 >= 0)) return false;
                f = a0 / (a0 - a1);
                double px = ax + (bx - ax) * f, pz = az + (bz - az) * f;
                return Math.Abs((px - X) * Dz - (pz - Z) * Dx) <= Half;
            }
        }

        public sealed class Course
        {
            public string Name;
            public RaceCourse Race;
            public Run Run;
            /// <summary>Along the run (mountain units): the first gate, and the finish line after the last.</summary>
            public double StartS, FinishS;
            public Line Start, Finish;
            /// <summary>The run's middle every <see cref="Step"/> units from a little above the start to past the finish.</summary>
            public RunAt[] Stations;
            /// <summary>The session's best time (seconds), or NaN.</summary>
            public double Best = double.NaN;
        }

        /// <summary>How far past the last gate the finish line is, in gate spacings.</summary>
        public const double FinishAfter = 1.1;
        /// <summary>How far above the first gate a restart puts the skier (mountain units, about 7 m).</summary>
        public const double StartAbove = .5;
        /// <summary>Further than this outside the piste's edge (mountain units, about 22 m) and the run is abandoned.</summary>
        public const double OffCourse = 1.6;
        /// <summary>A move longer than this in one frame (mountain units) is a drop or a lift, not skiing.</summary>
        public const double Teleport = 1.0;
        const double Spacing = .1;

        public readonly List<Course> Courses = new();
        public Phase State { get; private set; } = Phase.Ready;
        /// <summary>The course being run or last finished, or null.</summary>
        public Course Active { get; private set; }
        /// <summary>Seconds since the first gate while running; the finished time once over the line.</summary>
        public double Elapsed { get; private set; }
        /// <summary>Seconds since the finish line (while <see cref="Phase.Finished"/>).</summary>
        public double SinceFinish { get; private set; }
        /// <summary>The finished run beat the course's best before it (or was its first).</summary>
        public bool NewBest { get; private set; }
        /// <summary>The best before this finish (NaN if there was none), for the HUD.</summary>
        public double PreviousBest { get; private set; } = double.NaN;
        /// <summary>Counts abandoned runs (off the course too far, dropped elsewhere), for the HUD's note.</summary>
        public int Abandoned { get; private set; }

        /// <summary>Whether the last step was within about 65 m of the active course's first gate: until the clock runs, the
        /// only place it means anything.</summary>
        public bool AtStart { get; private set; }

        bool has;
        double lastX, lastZ;
        int near;

        public RaceClock(IEnumerable<RaceCourse> courses, IReadOnlyList<Run> runs)
        {
            if (courses == null || runs == null) return;
            foreach (var race in courses)
            {
                if (race.Gates.Count == 0) continue;
                Run run = null;
                foreach (var r in runs) if (r.Id == race.RunId) { run = r; break; }
                if (run == null) continue;
                var startS = race.Gates[0].S;
                var finishS = FinishS(race, run);
                var from = Math.Max(0, startS - StartAbove - .3);
                var to = Math.Min(run.Length, finishS + .5);
                var n = (int)Math.Ceiling((to - from) / Spacing);
                var stations = new RunAt[n + 1];
                for (var i = 0; i <= n; i++) { stations[i] = run.At(from + i * (to - from) / n); stations[i].S = from + i * (to - from) / n; }
                Courses.Add(new Course
                {
                    Name = race.Kind == "slalom" ? "Slalom" : "Giant slalom", Race = race, Run = run, StartS = startS, FinishS = finishS,
                    Start = new Line(run.At(startS), .15), Finish = new Line(run.At(finishS), .15), Stations = stations,
                });
            }
        }

        /// <summary>Where a course's finish line is along its run: a little over a gate spacing past the last gate.</summary>
        public static double FinishS(RaceCourse race, Run run) =>
            Math.Min(run.Length - .3, race.Gates[race.Gates.Count - 1].S + FinishAfter * race.Spacing);

        /// <summary>One frame: the skier's feet moved to (x, z) (mountain units) over dt seconds.</summary>
        public void Step(double dt, double x, double z)
        {
            AtStart = Active != null && JsMath.Hypot(x - Active.Start.X, z - Active.Start.Z) < 5;
            if (!has || JsMath.Hypot(x - lastX, z - lastZ) > Teleport)
            {
                if (has && State == Phase.Running) Abandon();
                has = true;
                lastX = x;
                lastZ = z;
                return;
            }
            double ax = lastX, az = lastZ;
            lastX = x;
            lastZ = z;
            if (State == Phase.Running)
            {
                Elapsed += dt;
                if (Active.Finish.Crossed(ax, az, x, z, out var f))
                {
                    Elapsed -= dt * (1 - f);
                    State = Phase.Finished;
                    SinceFinish = 0;
                    PreviousBest = Active.Best;
                    NewBest = double.IsNaN(Active.Best) || Elapsed < Active.Best;
                    if (NewBest) Active.Best = Elapsed;
                    return;
                }
                if (OffTheCourse(Active, x, z)) Abandon();
                return;
            }
            if (State == Phase.Finished) SinceFinish += dt;
            foreach (var course in Courses)
            {
                if (!course.Start.Crossed(ax, az, x, z, out var f)) continue;
                Active = course;
                State = Phase.Running;
                Elapsed = dt * (1 - f);
                NewBest = false;
                near = 0;
                return;
            }
        }

        void Abandon()
        {
            State = Phase.Ready;
            Elapsed = 0;
            Abandoned++;
        }

        /// <summary>Further than <see cref="OffCourse"/> outside the piste, judged against its nearest station (kept from frame to frame).</summary>
        bool OffTheCourse(Course c, double x, double z)
        {
            var st = c.Stations;
            int lo = Math.Max(0, near - 12), hi = Math.Min(st.Length - 1, near + 12);
            var best = double.PositiveInfinity;
            for (var i = lo; i <= hi; i++)
            {
                var d = (st[i].X - x) * (st[i].X - x) + (st[i].Z - z) * (st[i].Z - z);
                if (d < best) { best = d; near = i; }
            }
            return Math.Sqrt(best) > st[near].HalfWidth + OffCourse;
        }

        /// <summary>
        /// The restart: the course being run (or else the one nearest to (x, z), anywhere along it), just above its first gate,
        /// facing down the course. The clock is reset; it starts again at the first gate.
        /// </summary>
        public bool Restart(double x, double z, out double sx, out double sz, out double heading)
        {
            sx = sz = heading = 0;
            var c = State == Phase.Running ? Active : null;
            if (c == null)
            {
                var best = double.PositiveInfinity;
                foreach (var k in Courses)
                    foreach (var st in k.Stations)
                    {
                        var d = (st.X - x) * (st.X - x) + (st.Z - z) * (st.Z - z);
                        if (d < best) { best = d; c = k; }
                    }
            }
            if (c == null) return false;
            var at = c.Run.At(Math.Max(.05, c.StartS - StartAbove));
            sx = at.X;
            sz = at.Z;
            heading = Math.Atan2(at.Dx, at.Dz);
            Active = c;
            State = Phase.Ready;
            Elapsed = 0;
            NewBest = false;
            has = false;
            return true;
        }

        /// <summary>m:ss.t (tenths, while running) or m:ss.cc (hundredths), into <paramref name="into"/>; returns the length. No allocation.</summary>
        public static int Format(double seconds, bool hundredths, char[] into)
        {
            if (double.IsNaN(seconds) || seconds < 0) seconds = 0;
            var units = hundredths ? 100 : 10;
            var total = (long)Math.Floor(seconds * units + 1e-9);
            var frac = (int)(total % units);
            var whole = total / units;
            var minutes = whole / 60;
            var secs = (int)(whole % 60);
            var n = 0;
            if (minutes >= 10) into[n++] = (char)('0' + (int)(minutes / 10 % 10));
            into[n++] = (char)('0' + (int)(minutes % 10));
            into[n++] = ':';
            into[n++] = (char)('0' + secs / 10);
            into[n++] = (char)('0' + secs % 10);
            into[n++] = '.';
            if (hundredths) into[n++] = (char)('0' + frac / 10);
            into[n++] = (char)('0' + frac % 10);
            return n;
        }

        /// <summary><see cref="Format(double, bool, char[])"/> as a string (the HUD, when the text changes).</summary>
        public static string Format(double seconds, bool hundredths = true)
        {
            var buffer = new char[12];
            return new string(buffer, 0, Format(seconds, hundredths, buffer));
        }
    }
}
