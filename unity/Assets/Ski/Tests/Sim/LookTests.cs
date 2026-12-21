using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Look;
using Ski.Sim.Paint;
using Ski.Sim.Ride;

namespace Ski.Tests.Sim
{
    /// <summary>
    /// The light through a day and snow in the air against the web (reference/scripts/golden-spray.mjs, which runs
    /// spray.mjs and skier.mjs's own "snow in the air" code with the same seeded random numbers), and the rules of the
    /// time of day, the skier's shadow and the chevrons.
    /// </summary>
    public sealed class LookTests
    {
        const double M = Units.Metre;
        static Dictionary<string, object> golden;
        static Dictionary<string, object> Golden => golden ??= Json.Obj(Goldens.Json("spray.json"));

        [Test]
        public void LightThroughTheDayMatchesTheJs()
        {
            foreach (var row in Json.Arr(Golden["lights"]).Select(Json.Obj))
            {
                var h = Json.Num(row, "h");
                var (r, g, b, lamps) = Lights.LightAt(h);
                Assert.That(Math.Abs(r - Json.Num(row, "r")) + Math.Abs(g - Json.Num(row, "g")) + Math.Abs(b - Json.Num(row, "b")) + Math.Abs(lamps - Json.Num(row, "lamps")),
                    Is.LessThan(1e-12), $"lightAt({h})");
                Assert.AreEqual(Json.Str(row, "name"), Lights.HourName(h), $"hourName({h})");
            }
        }

        static float[] Floats(object o) => Json.Arr(o).Select(v => (float)Json.Num(v)).ToArray();

        /// <summary>Every slot of a pool as the web left it. Float32 storage: the same numbers bit for bit unless an ulp of
        /// sin/cos between V8 and .NET rounds a float the other way, so 1e-6 of a unit (a 75th of a micron... per unit) is allowed.</summary>
        static void SamePool(Spray got, Dictionary<string, object> want, string what)
        {
            Assert.AreEqual((int)Json.Num(want, "live"), got.Count, $"{what}: live puffs");
            foreach (var (name, arr) in new[] { ("pos", got.Pos), ("info", got.Info), ("tint", got.Tint) })
            {
                var w = Floats(want[name]);
                Assert.AreEqual(w.Length, arr.Length, $"{what} {name} length");
                double worst = 0;
                var at = -1;
                for (var i = 0; i < w.Length; i++)
                {
                    var d = Math.Abs(w[i] - arr[i]) / Math.Max(1, Math.Abs(w[i]));
                    if (d > worst) { worst = d; at = i; }
                }
                Console.WriteLine($"{what} {name}: worst {worst:E1} at {at}");
                Assert.That(worst, Is.LessThan(1e-6), $"{what} {name}[{at}]: {(at >= 0 ? w[at] : 0)} expected, {(at >= 0 ? arr[at] : 0)} got");
            }
        }

        [Test]
        public void KindsOfSprayFlyAsOnTheWeb()
        {
            var want = Json.Obj(Golden["kinds"]);
            var random = new SprayRandom(178);
            var spray = new Spray(M, random, 400);
            var frames = Json.Arr(want["frames"]).Select(v => (int)Json.Num(v)).ToArray();
            double[] dts = { 1 / 60.0, 1 / 45.0, 1 / 120.0, 1 / 30.0 };
            for (var f = 0; f < frames.Length; f++)
            {
                var dt = dts[f % 4];
                if (f == 0) spray.Emit(1, 2, 3, .4, .1, -.2, 30, 4.5, 1, SprayLook.Burst);
                if (f == 5) spray.Emit(1.2, 2, 3.1, .3, .105, -.1, 40, 6, .34, SprayLook.Chips);
                if (f == 10) spray.Emit(.9, 2.1, 2.9, .2, .045, -.15, 12, 2.4, 1, SprayLook.Plume);
                if (f == 12) spray.Emit(.95, 2.05, 2.95, .25, .045, -.1, 6, 2.4, 1, SprayLook.Edge);
                if (f == 20) spray.Emit(1, 2, 3, .1, .045, -.05, 10, 3, 1, SprayLook.Cloud);
                if (f == 40) spray.Emit(1, 2, 3, .2, .1, .2, 50, 7, 1, SprayLook.Default);
                spray.Step(dt);
                Assert.AreEqual(frames[f], spray.Count, $"live puffs at frame {f}");
            }
            Assert.AreEqual((long)Json.Num(want, "draws"), random.Draws, "random draws");
            SamePool(spray, want, "kinds");
        }

        static double GoldenSurface(double x, double z) => .3 * Math.Sin(x * .7) + .2 * Math.Cos(z * 1.3) - .05 * x;

        static readonly (string name, double slip, double @out, double speed, double edge, double load, double sink, double skid, double slide, double yaw, SnowAt snow)[] Scenarios =
        {
            ("carve", .08, 1, 14, .9, 1.6, .01, .05, 0, .4, new SnowAt(.02, 1)),
            ("carve-hard", .1, -1, 16, 1, 2.2, .012, .02, 0, -.3, new SnowAt(.06, .9)),
            ("skid", .7, -1, 8, .4, 1.2, .02, .6, .8, 1.1, new SnowAt(.03, 1)),
            ("ice", .4, 1, 10, .7, 1, 0, .3, .2, .2, new SnowAt(0, 1, ice: 1)),
            ("powder", .3, 1, 9, .6, 1.3, .3, .2, .1, -.6, new SnowAt(.6, .2)),
            ("rock", .1, 1, 5, .2, 1, 0, .1, 0, .1, new SnowAt(0, 1, rock: 1)),
        };

        static IEnumerable<string> ScenarioNames => Scenarios.Select(s => s.name);

        [TestCaseSource(nameof(ScenarioNames))]
        public void RideThrowsTheWebsSnow(string name)
        {
            var k = Array.FindIndex(Scenarios, s => s.name == name);
            var sc = Scenarios[k];
            var want = Json.Arr(Golden["ride"]).Select(Json.Obj).First(r => Json.Str(r, "name") == name);
            var frames = Json.Arr(want["frames"]).Select(Json.Obj).ToList();
            var spray = new SkierSpray(M, (uint)(1000 + k), 1200, 400);
            var nl = Math.Sqrt(.12 * .12 + .97 * .97 + .2 * .2);
            var s = new RiderState
            {
                Speed = sc.speed, Edge = sc.edge, Load = sc.load, Sink = sc.sink, Skid = sc.skid, Slide = sc.slide, Yaw = sc.yaw, Snow = sc.snow,
                P = new V3(0, 0, 0), N = new V3(.12 / nl, .97 / nl, -.2 / nl),
            };
            double[] dts = { 1 / 60.0, 1 / 45.0, 1 / 120.0, 1 / 30.0, 1 / 60.0 };
            Func<double, double, double> surface = GoldenSurface;
            for (var f = 0; f < frames.Count; f++)
            {
                var dt = dts[f % 5];
                var yaw = sc.yaw + .3 * Math.Sin(f * .05);
                double fx = Math.Sin(yaw), fz = Math.Cos(yaw), lx = Math.Cos(yaw), lz = -Math.Sin(yaw);
                var side = sc.slip * sc.speed * (f % 40 < 20 ? 1 : -1);
                s.Yaw = yaw;
                s.V = new V3(fx * sc.speed + lx * side * .5, -.6, fz * sc.speed + lz * side * .5);
                s.P = new V3(s.P.X + s.V.X * dt, s.P.Y + s.V.Y * dt, s.P.Z + s.V.Z * dt);
                var @out = f % 60 < 30 ? sc.@out : -sc.@out;
                SkierSpray.SkiLine Ski(double o)
                {
                    double cx = (s.P.X + lx * o) * M, cz = (s.P.Z + lz * o) * M;
                    return new SkierSpray.SkiLine(cx - fx * .8 * M, cz - fz * .8 * M, cx + fx * .85 * M, cz + fz * .85 * M);
                }
                spray.Ride(dt, s, sc.slip, @out, Ski(.12), Ski(-.12), s.P.X * M, s.P.Z * M, surface);
                spray.Step(dt);
                var w = frames[f];
                Assert.AreEqual((long)Json.Num(w, "draws"), spray.Rng.Draws, $"{name}: random draws by frame {f}");
                Assert.AreEqual((int)Json.Num(w, "spray"), spray.Spray.Count, $"{name}: puffs at frame {f}");
                Assert.AreEqual((int)Json.Num(w, "shade"), spray.Shade.Count, $"{name}: shade at frame {f}");
                Assert.AreEqual(Json.Num(w, "debt"), spray.EmitDebt, 1e-12, $"{name}: emit debt at frame {f}");
            }
            SamePool(spray.Spray, Json.Obj(want["spray"]), name + " spray");
            SamePool(spray.Shade, Json.Obj(want["shade"]), name + " shade");
        }

        [Test]
        public void SprayStepsWithoutGarbage()
        {
            var spray = new SkierSpray(M, 7);
            var s = new RiderState { Speed = 9, Edge = .6, Load = 1.3, Sink = .3, Yaw = .2, V = new V3(2, -.5, 8), N = V3.Up, Snow = new SnowAt(.6, .2) };
            Func<double, double, double> surface = GoldenSurface;
            var ski = new SkierSpray.SkiLine(0, 0, .1, .1);
            for (var i = 0; i < 20; i++) { spray.Ride(1 / 60.0, s, .3, 1, ski, ski, 0, 0, surface); spray.Emit(0, 0, 0, 0, .1, 0, 10, 4.5, 1, SprayLook.Burst); spray.Step(1 / 60.0); }
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 600; i++)
            {
                spray.Ride(1 / 60.0, s, .3, 1, ski, ski, 0, 0, surface);
                spray.Emit(0, 0, 0, 0, .1, 0, 10, 4.5, 1, SprayLook.Burst);
                spray.Step(1 / 60.0);
            }
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before; // read before Assert boxes anything
            Assert.AreEqual(0L, allocated, "bytes allocated over 600 frames of powder spray");
            Assert.That(spray.Spray.Count, Is.GreaterThan(100), "the powder turn throws snow");
        }

        [Test]
        public void ARunThrowsSnowThroughTheHookWithoutGarbage()
        {
            var ground = new Ski.Sim.Mountain.SkierGround(Ski.Sim.Mountain.CoreGrid.FromBytes(System.IO.File.ReadAllBytes(Goldens.Web("static/tools/ski/winter.bin"))));
            var session = new Ski.Sim.Play.SkiSession(ground);
            session.Body = new Ski.Sim.Play.SkierBody(session, PoseParityTests.Library(), Ski.Sim.Pose.SkiMeshes.Parse(System.IO.File.ReadAllText(Goldens.Path_("ski-meshes.json"))));
            session.Spray = new SkierSpray(M, 5) { Surface = ground.SurfaceY };
            session.Drop("Summit");
            var most = 0;
            for (var frame = 0; frame < 900; frame++)
            {
                var keys = new Ski.Sim.Play.HeldKeys { Left = (frame / 90) % 2 == 0, Right = (frame / 90) % 2 == 1 };
                session.Frame(1 / 60.0, keys, 0, 0);
                session.Spray.Step(1 / 60.0);
                most = Math.Max(most, session.Spray.Spray.Count);
            }
            Assert.That(most, Is.GreaterThan(50), "linked turns down from the summit throw snow");
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 300; i++) { session.Spray.Ride(1 / 60.0, session.S, .3, 1, default, default, session.WorldPosition()); session.Spray.Step(1 / 60.0); }
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0L, allocated, "the hook allocates nothing");
        }

        [Test]
        public void ThePoolWrapsAndEverythingComesDown()
        {
            var spray = new Spray(M, new SprayRandom(3), 64);
            spray.Emit(0, 1, 0, 0, 0, 0, 200, 3.4, 1, SprayLook.Burst);
            Assert.AreEqual(64, spray.Used, "a full pool reuses its oldest slots");
            for (var i = 0; i < 300; i++) spray.Step(1 / 60.0);
            Assert.AreEqual(0, spray.Count, "after five seconds every puff of a burst has gone");
            for (var i = 0; i < 64; i++) Assert.AreEqual(-9999, spray.Pos[i * 3 + 1], $"slot {i} is hidden");
        }

        [Test]
        public void TheDayStartsAtSunriseAndNTogglesNight()
        {
            var t = new TimeOfDay();
            Assert.AreEqual(TimeOfDay.Sunrise, t.Hour);
            Assert.AreEqual("sunrise", t.Name);
            Assert.AreEqual("06:45 · sunrise", t.Label());
            t.Choose(15);
            t.ToggleNight();
            Assert.AreEqual(22, t.Hour, "N goes to night");
            Assert.AreEqual(1, t.Lamps, 1e-12, "the lamps are full up at night");
            Assert.That(t.B, Is.GreaterThan(t.R), "night is washed blue");
            t.ToggleNight();
            Assert.AreEqual(15, t.Hour, "and back to the hour chosen");
            Assert.AreEqual(0, t.Lamps);
            Assert.IsFalse(t.NightShows, "mid-afternoon has no wash and no lamps");
            t.Choose(20.5);
            t.ToggleNight();
            Assert.AreEqual(15, t.Hour, "a night hour chosen on the slider is not remembered as the day");
            Assert.IsTrue(new TimeOfDay(18.2).NightShows, "dusk is washed");
        }

        [Test]
        public void TheShadowLandsDownTheSunOnTheSnow()
        {
            Func<double, double, double> surface = GoldenSurface;
            var (lx, ly, lz) = SkierShadow.Light;
            foreach (var (x, z, above) in new[] { (.3, .4, 0.0), (1.5, -2, .2), (-3, 1, .9) })
            {
                var y = surface(x, z) + above;
                var (gx, gz) = SkierShadow.Lands(x, y, z, surface);
                var t = (x - gx) / lx;
                Assert.AreEqual(t, (z - gz) / lz, 1e-9, "along the light");
                var miss = y - ly * t - surface(gx, gz);
                Assert.That(Math.Abs(miss), Is.LessThan(.02 + .02 * above), $"lands on the snow from {above} units up (miss {miss})");
                if (above == 0) Assert.AreEqual(0, t, 1e-12, "a skier on the snow is on their shadow");
            }
            var (b0, s0) = SkierShadow.Softness(0);
            var (b1, s1) = SkierShadow.Softness(30);
            Assert.That(b1, Is.GreaterThan(b0), "softer from higher");
            Assert.That(s1, Is.LessThan(s0), "fainter from higher");
            Assert.AreEqual(0.62 - 0.14, s1, 1e-12, "and no fainter past 12 m");
        }

        [Test]
        public void ChevronsFollowTheSkiersTravel()
        {
            var fast = Chevrons.Rider(2, 3, 3, 4, 1.0, false);
            Assert.AreEqual((2.0, 3.0, .6, .8), fast, "moving: the way they are going");
            var slow = Chevrons.Rider(2, 3, .3, .4, Math.PI / 2, false);
            Assert.AreEqual(1, slow.dx, 1e-12, "nearly stopped: the way they face");
            Assert.AreEqual((0.0, 0.0, 0.0, 0.0), Chevrons.Rider(2, 3, 3, 4, 1, true), "down: none");
        }

        [Test]
        public void PoolsDrapeUnderEveryLamp()
        {
            var lamps = new List<Lamp> { new() { X = 0, Y = .5, Z = 0, Tx = .3, Ty = .1, Tz = .1 }, new() { Dim = true, X = 2, Y = .1, Z = 2, Tx = 2.3, Ty = .1, Tz = 2.3 } };
            var pools = NightLights.BuildPools(lamps, (x, z) => .1);
            const int perLamp = 1 + NightLights.Rings * NightLights.Sectors;
            Assert.AreEqual(2 * perLamp * 3, pools.Pos.Count);
            Assert.AreEqual(2 * (NightLights.Sectors * 3 + (NightLights.Rings - 1) * NightLights.Sectors * 6), pools.Index.Count);
            Assert.That(pools.Index.All(i => i >= 0 && i < 2 * perLamp));
            Assert.AreEqual(1, pools.Fall[0]);
            Assert.AreEqual(0, pools.Fall[perLamp - 1], 1e-7, "the rim falls to nothing");
            var (heads, haze) = NightLights.Glows(lamps);
            Assert.AreEqual(1, heads.Count, "a dim cabin lamp has no head glow");
            Assert.AreEqual(2, haze.Count);
        }
    }
}
