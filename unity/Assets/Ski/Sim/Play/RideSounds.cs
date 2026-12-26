using System;
using System.Collections.Generic;
using Ski.Sim.Ride;
using Ski.Sim.World;

namespace Ski.Sim.Play
{
    /// <summary>What can be heard once. Each has one or more takes (<see cref="SoundBank"/>).</summary>
    public enum Sound
    {
        Click, Back, Confirm, PolePlant, CarveShort, Carve, CarveIce, SkidShort, SkidStop, GatePass, GateHit, Branch, Rock, Charge, Charged,
        Launch, Whoosh, Spin, LandLight, Land, LandHard, Spray, Crash, CrashHard, Yardsale, RaceGo, RaceFinish,
    }

    /// <summary>What is always there, louder or softer.</summary>
    public enum SoundLoop { Wind, Speed, Groomed, Powder, Ice, Forest, Lift, Snowcat }

    /// <summary>The recordings: Game/Resources/Sounds/&lt;name&gt;.wav.</summary>
    public static class SoundBank
    {
        public static readonly int Sounds = Enum.GetValues(typeof(Sound)).Length, Loops = Enum.GetValues(typeof(SoundLoop)).Length;

        public static string[] Takes(Sound sound) => sound switch
        {
            Sound.Click => new[] { "ui-click" },
            Sound.Back => new[] { "ui-back" },
            Sound.Confirm => new[] { "ui-confirm" },
            Sound.PolePlant => new[] { "pole-plant", "pole-plant-b", "pole-plant-c" },
            Sound.CarveShort => new[] { "carve-b" },
            Sound.Carve => new[] { "carve", "carve-c" },
            Sound.CarveIce => new[] { "carve-ice" },
            Sound.SkidShort => new[] { "skid-short" },
            Sound.SkidStop => new[] { "skid-stop-b", "skid-stop" },
            Sound.GatePass => new[] { "gate-pass" },
            Sound.GateHit => new[] { "gate-hit", "gate-hit-b" },
            Sound.Branch => new[] { "branch-brush", "branch-brush-b", "branch-snap" },
            Sound.Rock => new[] { "rock-scrape", "rock-scrape-b" },
            Sound.Charge => new[] { "jump-charge" },
            Sound.Charged => new[] { "charge-full" },
            Sound.Launch => new[] { "jump-launch", "jump-launch-b" },
            Sound.Whoosh => new[] { "air-whoosh" },
            Sound.Spin => new[] { "spin-whoosh" },
            Sound.LandLight => new[] { "landing-thump-light" },
            Sound.Land => new[] { "landing-thump" },
            Sound.LandHard => new[] { "landing-thump-hard" },
            Sound.Spray => new[] { "landing-spray", "landing-spray-b" },
            Sound.Crash => new[] { "crash", "crash-b" },
            Sound.CrashHard => new[] { "crash-hard" },
            Sound.Yardsale => new[] { "yardsale-tumble" },
            Sound.RaceGo => new[] { "race-go" },
            Sound.RaceFinish => new[] { "race-finish" },
            _ => throw new ArgumentOutOfRangeException(nameof(sound)),
        };

        public static string Take(SoundLoop loop) => loop switch
        {
            SoundLoop.Wind => "wind-ambience-loop",
            SoundLoop.Speed => "wind-speed-loop",
            SoundLoop.Groomed => "glide-groomed-loop",
            SoundLoop.Powder => "glide-powder-loop",
            SoundLoop.Ice => "glide-ice-loop",
            SoundLoop.Forest => "forest-ambience-loop",
            SoundLoop.Lift => "lift-ambience-loop",
            SoundLoop.Snowcat => "snowcat-idle-loop",
            _ => throw new ArgumentOutOfRangeException(nameof(loop)),
        };
    }

    /// <summary>Where on the mountain something is always heard: the lifts' stations, the parked snowcat, the woods. Mountain units.</summary>
    public sealed class SoundPlaces
    {
        /// <summary>How far (units) a lift's machinery and the snowcat's engine carry: about 50 m and 40 m.</summary>
        public const double LiftReach = 3.8, CatReach = 3;
        /// <summary>Trees in a square of <see cref="Wood"/> units (about 20 m) and its neighbours that make a wood.</summary>
        const double Wood = 1.5;
        const int Thick = 40;

        readonly List<(double x, double z)> lifts = new();
        readonly Dictionary<long, int> woods = new();
        (double x, double z)? cat;

        public SoundPlaces(WorldResult world)
        {
            if (world == null) return;
            Stations(world.Routes);
            Stations(world.Added);
            Stations(world.Country?.Lifts);
            if (world.Trees != null) foreach (var t in world.Trees) Plant(t.X, t.Z);
            if (world.Country != null) foreach (var place in world.Country.Places) foreach (var t in place.Trees) Plant(t.x, t.z);
            if (world.Runs == null || world.Runs.Count == 0) return;
            // As Paint.Snowcat parks it.
            var at = world.Runs[0].At(world.Runs[0].Length - 1.1);
            cat = (at.X + at.Dz * (at.HalfWidth - .14), at.Z - at.Dx * (at.HalfWidth - .14));
        }

        void Stations(List<List<LiftPoint>> routes)
        {
            if (routes == null) return;
            foreach (var r in routes)
            {
                if (r == null || r.Count == 0) continue;
                lifts.Add((r[0].X, r[0].Z));
                lifts.Add((r[r.Count - 1].X, r[r.Count - 1].Z));
            }
        }

        static long Square(int i, int k) => ((long)i << 32) ^ (uint)k;

        void Plant(double x, double z)
        {
            var key = Square((int)Math.Floor(x / Wood), (int)Math.Floor(z / Wood));
            woods.TryGetValue(key, out var n);
            woods[key] = n + 1;
        }

        static double Near(double dx, double dz, double reach)
        {
            var k = Math.Max(0, 1 - Math.Sqrt(dx * dx + dz * dz) / reach);
            return k * k;
        }

        /// <summary>0..1: the loudest lift station at (x, z).</summary>
        public double Lift(double x, double z)
        {
            double most = 0;
            foreach (var (lx, lz) in lifts) most = Math.Max(most, Near(lx - x, lz - z, LiftReach));
            return most;
        }

        public double Snowcat(double x, double z) => cat is { } c ? Near(c.x - x, c.z - z, CatReach) : 0;

        /// <summary>0..1: how much of a wood (x, z) is in.</summary>
        public double Forest(double x, double z)
        {
            int i = (int)Math.Floor(x / Wood), k = (int)Math.Floor(z / Wood), n = 0;
            for (var a = -1; a <= 1; a++)
                for (var b = -1; b <= 1; b++)
                    if (woods.TryGetValue(Square(i + a, k + b), out var here)) n += here;
            return Math.Min(1, n / (double)Thick);
        }
    }

    /// <summary>
    /// What is heard of the ride (beyond the web game), beside what the hand feels (<see cref="RideTaps"/>): the snow under the
    /// skis by its kind and the speed, the air, each turn, skid, jump, landing, branch, gate and crash, and the places passed.
    /// The game plays what <see cref="Play"/> is given and holds the loops at <see cref="Level"/> and <see cref="Pitch"/>.
    /// Allocation-free, and it never touches the ride.
    /// </summary>
    public sealed class RideSounds
    {
        /// <summary>A sound, how loud (0..1) and at what pitch (1 as recorded).</summary>
        public Action<Sound, double, double> Play;
        /// <summary>Each loop's loudness (0..1) and pitch, by <see cref="SoundLoop"/>.</summary>
        public readonly double[] Level = new double[SoundBank.Loops], Pitch = new double[SoundBank.Loops];

        /// <summary>The speed (m/s) at which the air and the snow are at their loudest.</summary>
        public const double Fast = 26;
        /// <summary>Landings at these speeds into the snow (m/s) are a thump and a slam; under them a light one.</summary>
        public const double Thump = 2.6, Slam = 6;
        /// <summary>Loose snow (m) from which a landing throws some up, and at which skis run wholly in powder.</summary>
        public const double Loose = .1, Deep = .3;
        /// <summary>Seconds in the air after which even a soft landing is heard.</summary>
        public const double Flight = .4;
        const double SkidAgain = .42, RockAgain = .4, PlacesEvery = .2;

        readonly SoundPlaces places;
        readonly double[] goal = new double[SoundBank.Loops];
        int pops, landings, brushes, gates, poles, plants, rebounds, crashes, halves;
        double air, skid, skidAgain, rockAgain, setSide, look, lift, cat, forest;
        bool started, set, stopping, charging, charged, whooshed, atGate;
        RaceClock.Phase race;
        uint dice = 178;

        public RideSounds(SoundPlaces places = null)
        {
            this.places = places;
            for (var i = 0; i < Pitch.Length; i++) Pitch[i] = 1;
        }

        static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

        /// <summary>A little up or down each time, so that no two are quite the same.</summary>
        void Give(Sound sound, double loud, double pitch = 1, double vary = .06)
        {
            dice ^= dice << 13; dice ^= dice >> 17; dice ^= dice << 5;
            if (loud > .02) Play?.Invoke(sound, Clamp01(loud), pitch * (1 + vary * (dice / (double)uint.MaxValue * 2 - 1)));
        }

        /// <summary>The menu is up: only the mountain is heard.</summary>
        public void Pause(double dt)
        {
            Array.Clear(goal, 0, goal.Length);
            goal[(int)SoundLoop.Wind] = .5;
            goal[(int)SoundLoop.Forest] = .5 * forest;
            Ease(dt);
        }

        void Ease(double dt)
        {
            for (var i = 0; i < goal.Length; i++) Level[i] += (goal[i] - Level[i]) * (1 - Math.Exp(-dt / (goal[i] > Level[i] ? .1 : .16)));
        }

        /// <summary>Each frame, after the session's and the race clock's.</summary>
        public void Step(double dt, SkiSession session, RaceClock clock = null)
        {
            var s = session.S;
            var riding = !session.WipedOut;
            if (!started)
            {
                started = true;
                Seen(session);
                race = clock?.State ?? RaceClock.Phase.Ready;
            }
            Events(session, s, riding);
            if (clock != null && clock.State != race)
            {
                race = clock.State;
                if (race == RaceClock.Phase.Running) Give(Sound.RaceGo, .8, 1, 0);
                else if (race == RaceClock.Phase.Finished) Give(Sound.RaceFinish, 1, 1, 0);
            }
            if (riding && s.Grounded) OnSnow(dt, session, s);
            else { set = stopping = atGate = false; skid = skidAgain = rockAgain = 0; }
            if (riding && !s.Grounded) InAir(s);
            else { whooshed = false; halves = 0; air = 0; }
            Loops(dt, session, s, riding);
        }

        void Seen(SkiSession session) =>
            (pops, landings, brushes, gates, poles, plants, rebounds, crashes) =
            (session.Pops, session.Landings, session.Brushes, session.GateHits, session.Poles, session.Plants, session.Rebounds, session.Crashes);

        void Events(SkiSession session, RiderState s, bool riding)
        {
            var hit = session.GateHits != gates;
            if (session.Crashes != crashes)
            {
                var c = session.Crash;
                if (c is { Reason: "water" }) Give(Sound.Spray, 1, .75);
                else
                {
                    Give(s.Speed > 15 ? Sound.CrashHard : Sound.Crash, .6 + .4 * Math.Min(1, s.Speed / 18));
                    if (c is { Yardsale: true }) Give(Sound.Yardsale, .9);
                }
            }
            if (session.Pops != pops) Give(Sound.Launch, .4 + .6 * session.PopPower, 1.05 - .12 * session.PopPower);
            // However softly, a jump comes down; a bump skied over does not say so.
            if (session.Landings != landings && riding && (session.LandImpact >= 1 || air > Flight))
            {
                var hard = session.LandImpact;
                Give(hard >= Slam ? Sound.LandHard : hard >= Thump ? Sound.Land : Sound.LandLight, .35 + hard / 10);
                if (s.Snow.Depth > Loose || hard >= Slam) Give(Sound.Spray, (.25 + hard / 12) * Math.Min(1, .4 + s.Snow.Depth / Deep));
            }
            if (session.Brushes != brushes) Give(Sound.Branch, .4 + .5 * Math.Min(1, s.Speed / 16));
            if (hit) Give(Sound.GateHit, .6 + .4 * Math.Min(1, s.Speed / 18));
            if (session.Poles != poles) Give(Sound.PolePlant, .55);
            else if (session.Plants != plants) Give(Sound.PolePlant, .35);
            // Out of deep snow, the turn given back.
            if (session.Rebounds != rebounds) Give(Sound.Spray, .15 + .3 * session.ReboundPower, 1.1);
            Seen(session);

            // By a gate without touching it.
            var near = riding && s.Grounded && s.Speed > 6 && session.Gates != null && session.Gates.AheadOf(s, out _, .08);
            if (atGate && !near && !hit && riding) Give(Sound.GatePass, .3 + .5 * Math.Min(1, s.Speed / 20));
            atGate = near && !hit;

            if (riding && s.Charge > .06 && !charging) { charging = true; Give(Sound.Charge, .6); }
            if (riding && s.Charge >= 1 && !charged) { charged = true; Give(Sound.Charged, .7, 1, 0); }
            if (!riding || s.Charge <= 0) charging = charged = false;
        }

        void OnSnow(double dt, SkiSession session, RiderState s)
        {
            // A turn is heard as its edge bites, once: a flick when slow, a tear when fast.
            double edge = Math.Abs(s.Edge), side = Math.Sign(s.Edge), pace = Math.Min(1, s.Speed / 22);
            var soft = Clamp01(s.Snow.Depth / Deep);
            if (set && (edge < .3 || side != setSide)) set = false;
            if (!set && edge > .6 && s.Speed > 5)
            {
                (set, setSide) = (true, side);
                Give(s.Snow.Ice > .5 ? Sound.CarveIce : s.Speed < 12 ? Sound.CarveShort : Sound.Carve, (.25 + .6 * pace) * (1 - .6 * soft), .94 + .12 * pace);
            }

            if (s.Snow.Rock > .5 && s.Speed > 1)
            {
                rockAgain -= dt;
                if (rockAgain <= 0) { rockAgain = RockAgain; Give(Sound.Rock, .4 + .6 * pace); }
                skid = skidAgain = 0;
                stopping = false;
                return;
            }
            rockAgain = 0;

            var slide = Math.Max(s.Slide, s.Skid) * Math.Min(1, s.Speed / 12);
            if (slide < .35 || s.Speed < 2) { skid = skidAgain = 0; stopping = false; return; }
            skid += dt;
            skidAgain -= dt;
            // Held across the hill it is a stop, heard once; a slip is a scuff, again for as long as it lasts.
            if (!stopping && skid > .12 && s.Slide > .7) { stopping = true; skidAgain = 1; Give(Sound.SkidStop, (.4 + .6 * slide) * (1 - .4 * soft)); }
            else if (skidAgain <= 0) { skidAgain = SkidAgain; Give(Sound.SkidShort, (.2 + .5 * slide) * (1 - .5 * soft)); }
        }

        void InAir(RiderState s)
        {
            air = s.AirTime;
            if (!whooshed && s.AirTime > .3) { whooshed = true; Give(Sound.Whoosh, .25 + .5 * Math.Min(1, s.Speed / Fast)); }
            var now = (int)(Math.Max(Math.Abs(s.SpinTotal), Math.Abs(s.FlipTotal)) / Math.PI + .3);
            if (now > halves) Give(Sound.Spin, .6, 1 + .05 * Math.Min(4, now));
            halves = Math.Max(halves, now);
        }

        void Loops(double dt, SkiSession session, RiderState s, bool riding)
        {
            look -= dt;
            if (places != null && look <= 0)
            {
                look = PlacesEvery;
                var p = session.WorldPosition();
                (lift, cat, forest) = (places.Lift(p.X, p.Z), places.Snowcat(p.X, p.Z), places.Forest(p.X, p.Z));
            }
            double pace = riding ? Clamp01(s.Speed / Fast) : 0, snow = riding && s.Grounded && s.Snow.Rock < .5 ? Math.Pow(pace, .7) : 0;
            double deep = Clamp01(s.Snow.Depth / Deep), ice = Clamp01(s.Snow.Ice) * (1 - deep);
            goal[(int)SoundLoop.Wind] = .6;
            goal[(int)SoundLoop.Speed] = pace * pace;
            goal[(int)SoundLoop.Powder] = snow * Math.Sqrt(deep);
            goal[(int)SoundLoop.Ice] = snow * Math.Sqrt(ice);
            goal[(int)SoundLoop.Groomed] = snow * Math.Sqrt(Clamp01(1 - deep - ice));
            goal[(int)SoundLoop.Forest] = .8 * forest;
            goal[(int)SoundLoop.Lift] = lift;
            goal[(int)SoundLoop.Snowcat] = cat;
            Ease(dt);
            Pitch[(int)SoundLoop.Speed] = .85 + .3 * pace;
            Pitch[(int)SoundLoop.Groomed] = Pitch[(int)SoundLoop.Powder] = Pitch[(int)SoundLoop.Ice] = .85 + .35 * pace;
        }
    }
}
