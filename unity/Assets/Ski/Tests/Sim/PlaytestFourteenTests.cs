using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.Sim.Play;
using Ski.Sim.Pose;
using Ski.Sim.Ride;
using static Ski.Sim.Ride.Strips;

namespace Ski.Tests.Sim
{
    /// <summary>The owner's fourteenth playtest (2026-12-25): steep ridges that do not rattle the skier.</summary>
    public sealed class PlaytestFourteenTests
    {
        const double M = Units.Metre;

        /// <summary>Straight down the steep ground of the whole mountain from many places: hops a minute, and how hard the
        /// body is shaken (the root mean square of its acceleration off the snow's own line, m/s²).</summary>
        static (double hops, double shake, double seconds) Rattle(RideTuning tune)
        {
            var ground = RangeWorld.Ground(true);
            var hops = 0;
            double sum = 0, seconds = 0;
            var n = 0;
            for (var k = 0; k < 90; k++)
            {
                double a = k * 2.39996, r = 14 + 60 * Math.Sqrt((k + .5) / 90), x = r * Math.Sin(a), z = r * Math.Cos(a);
                var nn = ground.Normal(x / M, z / M);
                var steep = Math.Acos(Math.Min(1, nn.Y)) * 180 / Math.PI;
                if (steep < 24 || steep > 48 || ground.Snow(x / M, z / M).Rock > .3) continue;
                var session = new SkiSession(ground);
                session.Rider.Tune = tune;
                session.Spawn(x, z, Math.Atan2(nn.X, nn.Z), 13);
                double y1 = double.NaN, y2 = double.NaN;
                bool air = false, popped = false;
                for (var i = 0; i < 60 * 6 && !session.WipedOut; i++)
                {
                    session.Frame(1 / 60.0, default, Math.Atan2(session.WorldPosition().X, session.WorldPosition().Z), 0);
                    if (session.WipedOut) break;
                    var s = session.S;
                    if (air && s.Grounded && !popped) hops++;
                    air = !s.Grounded;
                    var y = session.ViewPosition().Y / M;
                    if (!double.IsNaN(y2) && s.Grounded) { var acc = (y - 2 * y1 + y2) * 3600; sum += acc * acc; n++; }
                    (y2, y1) = (y1, y);
                    seconds += 1 / 60.0;
                }
            }
            return (hops / seconds * 60, Math.Sqrt(sum / Math.Max(1, n)), seconds);
        }

        [Test]
        public void SteepRidgesDoNotRattleTheSkier()
        {
            var now = Rattle(RideTuning.Owner());
            Console.WriteLine($"now {now.hops:0.0} hops a minute, shaken {now.shake:0.0} m/s2 over {now.seconds:0} s");
            // Before: 6.9 hops a minute and 43.5 m/s2. What is left is landings, more of them stood up than before.
            Assert.That(now.hops, Is.LessThan(5));
            Assert.That(now.shake, Is.LessThan(34));
        }

        static ShellTouch Phone() => new() { FlickPx = ShellTouch.PhoneFlickPx, FlickHold = ShellTouch.PhoneFlickHold, Sticks = true, LetGo = ShellTouch.PhoneLetGo };

        [Test]
        public void PullingTheThumbOutTurnsHarder()
        {
            var touch = Phone();
            touch.Begin(1, 100, 400, 400, 0);
            var still = touch.Held(.2);
            Assert.That(still.Left && still.Hard == 0, "a plain hold is a plain turn");
            touch.Move(1, 30, 400, .3);
            var pulled = touch.Held(.3);
            Assert.That(pulled.Left && pulled.Hard > .95 && pulled.Slide == 0, "pulled out to its side");
            touch.Move(1, 170, 400, .4);
            Assert.AreEqual(0, touch.Held(.4).Hard, "pulled in: a plain turn");
            touch.Move(1, 100, 480, .5);
            Assert.That(touch.Held(.5).Slide, Is.GreaterThan(.8), "down still slows");

            double Round(double hard) => Run(Plane(14), new RunOptions
            {
                Seconds = 1.2, Speed = 13, Ski = "allMountain", Tune = RideTuning.Owner(),
                Input = (_, _) => new RideInput { Steer = 1, Hard = hard },
            }).Rider.State.Yaw * 180 / Math.PI;
            double plain = Math.Abs(Round(0)), hard_ = Math.Abs(Round(1));
            Console.WriteLine($"1.2 s of turn: {plain:0} degrees held, {hard_:0} pulled");
            Assert.That(hard_, Is.GreaterThan(plain * 1.2));
        }

        [Test]
        public void InTheAirOnlyPullingTurns()
        {
            var touch = Phone();
            touch.Begin(1, 100, 400, 400, 0);
            touch.Move(1, 40, 400, .1); // turning hard at the take-off
            touch.Held(.1);
            touch.Airborne = true;
            var t = .1;
            HeldKeys Wait(double seconds) { HeldKeys k = default; for (var to = t + seconds; t < to;) { t += Dt; k = touch.Held(t); } return k; }
            var still = Wait(.5);
            Assert.That(still.Stick && still.AirX == 0 && still.AirY == 0, "carried off the snow, a still thumb does nothing");
            touch.Move(1, 90, 400, t);
            Assert.That(touch.Held(t).AirX, Is.GreaterThan(.7), "pulled right, from wherever it is, spins right");
            Assert.That(Math.Abs(Wait(1).AirX), Is.LessThan(.01), "held there, it lets go");
            touch.Move(1, 90, 350, t);
            Assert.That(touch.Held(t).AirY, Is.LessThan(-.7), "pulled up");
            touch.Begin(2, 350, 400, 400, t);
            Assert.AreEqual(0, Phone_(touch, t).AirX, "a thumb that comes down and stays put does nothing either");
            touch.Airborne = false;
            Assert.AreEqual(0, touch.Held(t).Hard, "the pull is over with the landing");
        }

        static HeldKeys Phone_(ShellTouch touch, double t) => touch.Held(t);
        const double Dt = 1 / 60.0;

        /// <summary>A full jump, pulled for a while: how far round it went, what it was called, and its landing.</summary>
        static (double spin, string landing) Air(double pull, double from = .15, double x = 1)
        {
            double off = -1;
            double most = 0;
            var r = Run(Plane(25), new RunOptions
            {
                Seconds = 6, Tune = RideTuning.Owner(), Speed = 12, Ski = "allMountain",
                Input = (t, s) =>
                {
                    if (off < 0 && t < 1.2) return t < .5 ? default : new RideInput { Crouch = true };
                    if (!s.Grounded && off < 0) off = t;
                    return new RideInput { Stick = !s.Grounded, Steer = off >= 0 && t > off + from && t < off + from + pull ? x : 0 };
                },
                Frame = (rider, _) => most = Math.Max(most, Math.Abs(rider.State.SpinTotal) * 180 / Math.PI),
                Until = (_, lg) => lg.Has(RideEvent.Land) || lg.Has(RideEvent.Crash),
            });
            return (most, r.Log.Find(RideEvent.Land)?.Quality ?? r.Log.Find(RideEvent.Crash)?.Reason ?? "none");
        }

        [Test]
        public void APullLetGoSquaresUpToLand()
        {
            foreach (var pull in new[] { 0, .1, .3, .6, .9 })
            {
                var (spin, landing) = Air(pull);
                Console.WriteLine($"pulled {pull:0.0} s: {spin:0} degrees, {landing}");
                Assert.That(landing, Is.EqualTo("clean").Or.EqualTo("sketchy"));
                if (pull == 0) Assert.That(spin, Is.LessThan(5), "no pull, no turn");
                if (pull == .6) Assert.That(spin, Is.GreaterThan(250), "it turns while it is pulled");
            }
        }

        [Test]
        public void AFlickJustBeforeTheLandingJumpsOffIt()
        {
            var controls = new SkiControls { Buffer = SkiControls.PhoneBuffer };
            var s = new RiderState { Grounded = false };
            Assert.False(controls.Read(new HeldKeys { JumpPower = 1 }, s, false, 0, 0).Jump);
            s.Grounded = true;
            Assert.True(controls.Read(default, s, false, 0, 0).Jump, "kept for the landing");
            Assert.False(controls.Read(default, s, false, 0, 0).Jump, "once");
            s.Grounded = false;
            controls.Read(new HeldKeys { JumpPower = 1 }, s, false, 0, 0);
            for (var i = 0; i < 20; i++) controls.Read(default, s, false, 0, 0);
            s.Grounded = true;
            Assert.False(controls.Read(default, s, false, 0, 0).Jump, "not one from long before");
        }

        [Test]
        public void TheSkisStayNearTheTopOfDeepSnow()
        {
            double Deepest(RideTuning tune)
            {
                double most = 0;
                Run(PowderPlane(25), new RunOptions { Seconds = 6, Speed = 10, Tune = tune, Input = (t, _) => new RideInput { Steer = Math.Sin(t * 2) > 0 ? 1 : -1 }, Frame = (r, _) => most = Math.Max(most, r.State.Sink) });
                return most;
            }
            double now = Deepest(RideTuning.Owner()), web = Deepest(RideTuning.Web);
            Console.WriteLine($"deepest {now:0.00} m, the web's {web:0.00} m");
            Assert.That(now, Is.LessThanOrEqualTo(.42 + 1e-9));
        }

        [Test]
        public void TheBodyStaysWholeAndOutOfTheSnowInTurns()
        {
            var ground = RangeWorld.Ground(true);
            var session = new SkiSession(ground);
            session.Body = new SkierBody(session, PoseParityTests.Library(), SkiMeshes.Parse(System.IO.File.ReadAllText(Goldens.Path_("ski-meshes.json"))));
            session.Drop("Course");
            double low = 9, stretched = 0, raced = 0;
            var j = session.Body.Joints;
            double Bone(int a, int b) => Math.Sqrt(Math.Pow(j[a].X - j[b].X, 2) + Math.Pow(j[a].Y - j[b].Y, 2) + Math.Pow(j[a].Z - j[b].Z, 2));
            for (var i = 0; i < 60 * 14 && !session.WipedOut; i++)
            {
                var left = i / 50 % 2 == 0;
                session.Frame(Dt, new HeldKeys { Left = left, Right = !left, Hard = i / 100 % 2 }, session.S.Yaw, 0);
                if (!session.S.Grounded || i < 60) continue;
                foreach (var k in new[] { Skeleton.LKnee, Skeleton.RKnee, Skeleton.Pelvis, Skeleton.LWrist, Skeleton.RWrist, Skeleton.LShoulder, Skeleton.RShoulder })
                {
                    var over = j[k].Y - ground.SurfaceY(j[k].X * M, j[k].Z * M) / M;
                    low = Math.Min(low, over);
                }
                foreach (var (a, b, l) in new[] { (Skeleton.LHip, Skeleton.LKnee, Skeleton.Thigh), (Skeleton.RHip, Skeleton.RKnee, Skeleton.Thigh), (Skeleton.LKnee, Skeleton.LAnkle, Skeleton.Shin),
                    (Skeleton.RKnee, Skeleton.RAnkle, Skeleton.Shin), (Skeleton.LShoulder, Skeleton.LElbow, Skeleton.UpperArm), (Skeleton.RElbow, Skeleton.RWrist, Skeleton.ForeArm), (Skeleton.Pelvis, Skeleton.Neck, Skeleton.Spine) })
                {
                    var off = Math.Abs(Bone(a, b) / l - 1);
                    stretched = Math.Max(stretched, off);
                }
                raced = Math.Max(raced, session.S.Speed);
            }
            Console.WriteLine($"lowest joint {low:0.00} m over the snow, bones off by {stretched * 100:0}% at most, up to {raced:0.0} m/s");
            // Before: 24 cm under. A knee may brush the top of the deepest powder.
            Assert.That(low, Is.GreaterThan(-.04), "nothing but the feet goes under");
            Assert.That(stretched, Is.LessThan(.18));
        }

        /// <summary>
        /// Every start on the trail map, on the mountain the game is played on, with the hands off for four seconds and with
        /// linked turns, steering at nothing, for three (the canyon has walls): no rock and no water. (A start once dropped onto bare rock, and only the web's mountain was being checked.)
        /// </summary>
        [Test]
        public void EveryStartOnTheTrailMapSkisOff()
        {
            var session = new SkiSession(RangeWorld.Ground(true)) { SizePct = 100 };
            var bad = new System.Collections.Generic.List<string>();
            foreach (var v in session.Views)
                foreach (var linked in new[] { false, true })
                {
                    session.Drop(v.name);
                    var y0 = session.WorldPosition().Y;
                    var f = 0;
                    for (; f < 60 * 8 && !session.WipedOut; f++)
                    {
                        var right = f / 50 % 2 == 0;
                        session.Frame(1 / 60.0, new HeldKeys { Left = linked && !right, Right = linked && right }, 0, 0);
                    }
                    var line = $"{v.name} {(linked ? "linked" : "hands off")}: {f / 60.0:0.0} s {(session.WipedOut ? session.Crash?.Reason : "clean")}, {(y0 - session.WorldPosition().Y) / Units.Metre:0} m down, {session.S.Speed:0.0} m/s";
                    Console.WriteLine("  START " + line);
                    if (f < 60 * (linked ? 3 : 4) && session.Crash?.Reason is "rock" or "water") bad.Add(line);
                }
            Assert.That(session.Views.Count, Is.GreaterThanOrEqualTo(18));
            Assert.IsEmpty(bad, string.Join("\n", bad));
        }
    }
}
