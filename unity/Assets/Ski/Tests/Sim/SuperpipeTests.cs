using System;
using System.Collections.Generic;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using Ski.Sim.World;
using static Ski.Sim.Ride.Strips;

namespace Ski.Tests.Sim
{
    /// <summary>The superpipe (beyond the web game): its profile, its surface, a ride up a wall and the lock-in, and where seed 178 puts it.</summary>
    public sealed class SuperpipeTests
    {
        const double M = Units.Metre, DEG = Math.PI / 180;

        [Test]
        public void TheProfileIsACompetitionSuperpipe()
        {
            Assert.AreEqual(0, Superpipe.Profile(0));
            Assert.AreEqual(Superpipe.WallM, Superpipe.Profile(Superpipe.LipHalf), 1e-9, "the coping is 6.7 m over the flat");
            Assert.AreEqual(20, 2 * Superpipe.LipHalf, 1e-12, "20 m lip to lip");
            Assert.That(Superpipe.FlatHalf * 2, Is.InRange(4.0, 8.0), "a flat bottom between the walls");
            Assert.That(Superpipe.TransitionM, Is.InRange(6.0, 7.5), "a transition about as wide as the wall is high");
            Assert.AreEqual(Superpipe.MaxWallDeg, Math.Atan(Superpipe.ProfileSlope(Superpipe.LipHalf - 1e-6)) / DEG, 1e-6, "80° at the coping");
            double last = -1, lastSlope = -1;
            for (var w = 0.0; w <= Superpipe.LipHalf; w += 0.01)
            {
                var h = Superpipe.Profile(w);
                Assert.That(h >= last - 1e-12, $"rising at {w:0.00} m");
                var slope = Superpipe.ProfileSlope(w);
                Assert.That(slope >= lastSlope - 1e-9, $"steepening at {w:0.00} m (no kink back)");
                if (w > 0.01 && w < Superpipe.LipHalf - 0.01)
                    Assert.AreEqual(slope, (Superpipe.Profile(w + 1e-5) - Superpipe.Profile(w - 1e-5)) / 2e-5, 1e-3 + 1e-3 * slope, $"slope at {w:0.00} m");
                last = h;
                lastSlope = slope;
            }
            Assert.AreEqual(Superpipe.WallM, Superpipe.Profile(Superpipe.LipHalf + 1), 1e-12, "a level deck past the coping");
            Assert.AreEqual(Superpipe.WallM, Superpipe.Profile(Superpipe.LipHalf + Superpipe.DeckM), 1e-12, "out to the deck's edge");
        }

        /// <summary>Straight down an 18° plane, dug into it.</summary>
        static Superpipe Straight() => new(0, 0, 0, 1, 0, 18 * DEG, (_, z) => -Math.Tan(18 * DEG) * z);

        [Test]
        public void TheSurfaceGradientIsTheSurfacesSlope()
        {
            var p = Straight();
            var rng = new Random(7);
            for (var i = 0; i < 2000; i++)
            {
                double u = (rng.NextDouble() * 2 - 1) * 28, v = rng.NextDouble() * 210 - 20;
                // Keep off the profile's corners, where a difference straddles a kink.
                var t = Math.Abs(Math.Abs(u) - Superpipe.FlatHalf);
                if (t < .05 || Math.Abs(Math.Abs(u) - Superpipe.LipHalf) < .05 || Math.Abs(Math.Abs(u) - Superpipe.LipHalf - Superpipe.DeckM) < .05) continue;
                if (Math.Abs(v + Superpipe.BehindM) < .05 || Math.Abs(v) < .05 || Math.Abs(v - Superpipe.LengthM) < .05) continue;
                var (x, z) = p.World(u, v);
                if (!p.InFootprint(u, v)) { Assert.That(!p.Surface(x, z, out _, out _, out _), "nothing outside the footprint"); continue; }
                Assert.That(p.Surface(x, z, out _, out var gx, out var gz));
                // The banks' slope is by differences; on the pipe proper it is exact.
                var bank = Math.Abs(u) > Superpipe.Edge || v < 0 || v > Superpipe.LengthM;
                var tol = bank ? 2e-2 : 1e-4;
                const double e = 1e-6;
                p.Surface(x + e, z, out var ax, out _, out _);
                p.Surface(x - e, z, out var bx, out _, out _);
                p.Surface(x, z + e, out var az, out _, out _);
                p.Surface(x, z - e, out var bz, out _, out _);
                Assert.AreEqual((ax - bx) / (2 * e), gx, tol * (1 + Math.Abs(gx)), $"d/dx at u {u:0.00} v {v:0.0}");
                Assert.AreEqual((az - bz) / (2 * e), gz, tol * (1 + Math.Abs(gz)), $"d/dz at u {u:0.00} v {v:0.0}");
            }
            // Along the middle the floor falls at the pitch, and the walls stand full height between the entry and exit.
            p.Surface(0, 50 * M, out var y50, out _, out _);
            p.Surface(0, 100 * M, out var y100, out _, out _);
            Assert.AreEqual(Math.Tan(18 * DEG), (y50 - y100) / (50 * M), 1e-9);
            p.Surface(Superpipe.LipHalf * M, 80 * M, out var lip, out _, out _);
            p.Surface(0, 80 * M, out var floor, out _, out _);
            Assert.AreEqual(Superpipe.WallM, (lip - floor) / M, 1e-6);
        }

        /// <summary>An 18° slope with the pipe dug into it, as the skier's ground takes it (the pipe is the snow in its footprint, with its own normal).</summary>
        sealed class PipeOnPlane : IRideTerrain, IAirGuide
        {
            public readonly Superpipe Pipe = Straight();
            static double Plane(double mz) => -Math.Tan(18 * DEG) * mz - 0.3 * M;

            double Y(double mx, double mz, out bool onPipe, out double gx, out double gz)
            {
                var snow = Plane(mz);
                onPipe = Pipe.Surface(mx, mz, out var y, out gx, out gz);
                if (onPipe) return y;
                gx = 0;
                gz = -Math.Tan(18 * DEG);
                return snow;
            }

            public double Height(double x, double z) => Y(x * M, z * M, out _, out _, out _) / M;
            public V3 Normal(double x, double z) { Y(x * M, z * M, out _, out var gx, out var gz); return V3.Unit(new V3(-gx, 1, -gz)); }
            public SnowAt Snow(double x, double z) => Groomed;
            public bool HasSolids => false;
            public bool Collide(V3 p, double r, out SolidHit hit) { hit = default; return false; }
            public bool Launch(RiderState s, V3 v) => Pipe.Launch(s, v);
            public void GuideAir(RiderState s, double h) => Pipe.GuideAir(s, h);
        }

        sealed class Flight
        {
            public double TakeoffU = double.NaN, MaxAirU, LandU = double.NaN, LandV, AirTime, PeakAboveLip = double.NegativeInfinity;
            public int Side, Airs;
            public string Landing;
            public RiderState End;
            public RideEvent Crash;
        }

        /// <summary>Into the pipe at <paramref name="speed"/> m/s, <paramref name="angleDeg"/> off its line toward the right wall, nothing held.</summary>
        static Flight RideIntoTheWall(double speed, double angleDeg, double seconds = 6, InputFn input = null)
        {
            var t = new PipeOnPlane();
            var f = new Flight();
            var wasAir = false;
            Run(t, new RunOptions
            {
                Seconds = seconds, X = 0, Z = 30, Yaw = angleDeg * DEG, Speed = speed, Input = input,
                Frame = (rider, log) =>
                {
                    var s = rider.State;
                    t.Pipe.Local(s.P.X * M, s.P.Z * M, out var u, out var v);
                    if (!s.Grounded)
                    {
                        if (!wasAir) { f.Airs++; if (f.Airs == 1) f.TakeoffU = u; }
                        if (f.Airs == 1)
                        {
                            f.MaxAirU = Math.Max(f.MaxAirU, Math.Abs(u));
                            f.Side = s.PipeSide;
                            t.Pipe.Surface(t.Pipe.World(Superpipe.LipHalf * Math.Sign(u), v).x, t.Pipe.World(Superpipe.LipHalf * Math.Sign(u), v).z, out var lipY, out _, out _);
                            f.PeakAboveLip = Math.Max(f.PeakAboveLip, s.P.Y - lipY / M);
                        }
                    }
                    else if (wasAir && f.Airs == 1 && double.IsNaN(f.LandU))
                    {
                        f.LandU = u;
                        f.LandV = v;
                        f.AirTime = s.AirTime;
                        var land = log.Events.FindLast(e => e.Type == RideEvent.Land);
                        f.Landing = land?.Quality ?? "micro";
                    }
                    wasAir = !s.Grounded;
                    f.End = s;
                    f.Crash = log.Find(RideEvent.Crash);
                },
            });
            return f;
        }

        [Test]
        public void ALaunchOffAWallIsHeldInThePipeAndLandsBackOnTheSameWall()
        {
            var f = RideIntoTheWall(18, 50);
            Assert.That(f.Airs >= 1, "the skier left the wall");
            Assert.That(Math.Abs(f.TakeoffU), Is.GreaterThan(Superpipe.LipHalf - 0.5), $"at the coping ({f.TakeoffU:0.00} m across)");
            Assert.That(f.PeakAboveLip, Is.GreaterThan(0.5), $"out above the coping ({f.PeakAboveLip:0.0} m)");
            Assert.AreEqual(1, f.Side, "held to the right wall it left");
            Assert.That(f.MaxAirU, Is.LessThan(Superpipe.LipHalf + 0.4), $"never drifting out over the deck ({f.MaxAirU:0.00} m across, coping at {Superpipe.LipHalf})");
            Assert.That(f.LandU, Is.GreaterThan(Superpipe.FlatHalf + 2).And.LessThan(Superpipe.LipHalf), $"back down on the same wall ({f.LandU:0.00} m across)");
            Assert.That(f.Landing, Is.Not.EqualTo("sideways").And.Not.EqualTo("backslap").And.Not.EqualTo("faceplant").And.Not.EqualTo("slam"), $"facing down it ({f.Landing})");
            Assert.That(f.Crash, Is.Null, $"and riding on: {f.Crash}");
        }

        [Test]
        public void WithoutTheLockTheSameLaunchDriftsOutOverTheDeck()
        {
            // The same ride on a terrain that does not guide: the flight leaves the pipe (what the lock-in fixes).
            var t = new PipeOnPlane();
            var unguided = new Profileless(t);
            double maxU = 0;
            var aired = false;
            Run(unguided, new RunOptions
            {
                Seconds = 4, X = 0, Z = 30, Yaw = 50 * DEG, Speed = 18,
                Frame = (rider, log) =>
                {
                    var s = rider.State;
                    t.Pipe.Local(s.P.X * M, s.P.Z * M, out var u, out _);
                    if (!s.Grounded) aired = true;
                    maxU = Math.Max(maxU, Math.Abs(u));
                },
            });
            Assert.That(maxU > Superpipe.LipHalf + 0.5, $"unguided the skier ends up out at {maxU:0.0} m across (aired {aired})");
        }

        /// <summary>The pipe's ground without its <see cref="IAirGuide"/>.</summary>
        sealed class Profileless : IRideTerrain
        {
            readonly IRideTerrain t;
            public Profileless(IRideTerrain t) => this.t = t;
            public double Height(double x, double z) => t.Height(x, z);
            public V3 Normal(double x, double z) => t.Normal(x, z);
            public SnowAt Snow(double x, double z) => t.Snow(x, z);
            public bool HasSolids => false;
            public bool Collide(V3 p, double r, out SolidHit hit) { hit = default; return false; }
        }

        [Test]
        public void ASpinThrownInTheAirIsLeftToTheRiderButTheLineIsStillHeld()
        {
            // Holding a side in the air spins (the rider's trick): the guide leaves the yaw alone, not the line.
            var f = RideIntoTheWall(18, 50, 4, (_, s) => s.Grounded ? default : new RideInput { Steer = s.AirTime > 0.1 ? 1 : 0 });
            Assert.That(f.Airs >= 1);
            Assert.That(f.MaxAirU, Is.LessThan(Superpipe.LipHalf + 0.4), $"held in the pipe ({f.MaxAirU:0.00} m across)");
        }

        [Test]
        public void TheBottomRunsOutOntoTheSlope()
        {
            // Straight down the middle from the top: out of the bottom and on down the snow below, still on the skis.
            var t = new PipeOnPlane();
            var r = Run(t, new RunOptions { Seconds = 20, X = 0, Z = 5, Yaw = 0, Speed = 6, Input = (_, s) => new RideInput { Slide = s.Speed > 18 ? 1 : 0 } });
            t.Pipe.Local(r.S.P.X * M, r.S.P.Z * M, out var u, out var v);
            Assert.That(v, Is.GreaterThan(Superpipe.LengthM + 15), $"out of the bottom ({v:0} m along)");
            Assert.That(Math.Abs(u), Is.LessThan(Superpipe.FlatHalf), "down the middle");
            Assert.That(r.Log.Find(RideEvent.Crash), Is.Null, $"{r.Log.Find(RideEvent.Crash)}");
        }

        [Test]
        public void Seed178PutsItsPipeOnOpenSnowAndRidesIt()
        {
            var world = WorldParityTests.Build(178, out _);
            var pipe = world.Pipe;
            Assert.That(pipe, Is.Not.Null, "seed 178 has a superpipe");
            Assert.That(pipe.Pitch / DEG, Is.InRange(Superpipe.PitchMinDeg, Superpipe.PitchMaxDeg));
            Assert.That(world.Landmarks.ContainsKey("Pipe"));
            // Straight down the mountain, and sunk into it: neither deck stands out of the slope, and the floor is well under it.
            double Before(double u, double v) => pipe.SnowBefore(u, v) / M;
            double down = Before(0, 40) - Before(0, 120), side = Before(-40, 80) - Before(40, 80);
            var off = Math.Atan2(Math.Abs(side), down) / DEG;
            double most = 0, floor = double.PositiveInfinity;
            for (var v = Superpipe.EntryM; v <= Superpipe.LengthM - Superpipe.ExitM; v += 5)
            {
                double At(double u) { var (x, z) = pipe.World(u, v); pipe.Surface(x, z, out var y, out _, out _); return y / M; }
                foreach (var u in new[] { -Superpipe.Edge + .01, Superpipe.Edge - .01 }) most = Math.Max(most, At(u) - Before(u, v));
                floor = Math.Min(floor, (Before(-Superpipe.Edge, v) + Before(Superpipe.Edge, v)) / 2 - At(0)); // under the snow to either side: a gully may run down the middle
            }
            Console.WriteLine($"pipe at ({pipe.X:0.0}, {pipe.Z:0.0}), {Math.Atan2(pipe.Dx, pipe.Dz) / DEG:0}°, {Math.Atan2(pipe.X, pipe.Z) / DEG:0}° round, pitch {pipe.Pitch / DEG:0}°, {off:0}° off downhill, decks at most {most:0.0} m out of the snow, floor at least {floor:0.0} m under the snow beside it");
            Assert.That(off, Is.LessThan(20), "down the fall line");
            Assert.That(most, Is.LessThan(3), "its decks lie in the slope");
            Assert.That(floor, Is.GreaterThan(5), "its floor is dug into it");
            foreach (var tree in world.Trees) Assert.That(!pipe.Covers(tree.X, tree.Z), $"a tree at ({tree.X:0.00}, {tree.Z:0.00}) under the pipe");
            foreach (var lamp in world.Lamps)
            {
                pipe.Local(lamp.X, lamp.Z, out var lu, out var lv);
                Assert.That(!pipe.Covers(lamp.X, lamp.Z) || (Math.Abs(lu) > Superpipe.Edge + 2 && pipe.Surface(lamp.X, lamp.Z, out var y, out _, out _) && y < pipe.SnowBefore(lu, lv) + 1.1 * M),
                    $"a floodlight at ({lamp.X:0.00}, {lamp.Z:0.00}) in the pipe, or buried by its bank");
            }
            for (var v = 0.0; v <= Superpipe.LengthM; v += 5)
                for (var u = -Superpipe.LipHalf; u <= Superpipe.LipHalf; u += 2.5)
                {
                    var (x, z) = pipe.World(u, v);
                    Assert.That(!world.Excluded(x, z, 0), $"on a run at u {u} v {v}");
                    Assert.That(!world.NearLift(x, z, 0), $"under a lift at u {u} v {v}");
                }
            // The drawn ground is carved under the pipe, so it never shows through.
            var position = world.Mesh.Position;
            var under = 0;
            for (var i = 0; i < world.Mesh.Count; i++)
            {
                pipe.Local(position[3 * i], position[3 * i + 2], out var u, out var v);
                if (Math.Abs(u) > Superpipe.Edge || v < 0 || v > Superpipe.LengthM) continue;
                pipe.Surface(position[3 * i], position[3 * i + 2], out var top, out _, out _);
                Assert.That(position[3 * i + 1], Is.LessThan(top - .4 * M), $"the ground shows through at u {u:0.0} v {v:0.0}");
                under++;
            }
            Assert.That(under, Is.GreaterThan(1000), "the ground under the pipe");
            // And between its vertices: no ground triangle's face stands out through the walls (their chords across the
            // steep, concave transition would, if only the vertices were lowered).
            var idx = world.Mesh.Index;
            var faces = 0;
            for (var t = 0; t < idx.Length; t += 3)
            {
                int a = idx[t], b = idx[t + 1], c = idx[t + 2];
                pipe.Local(position[3 * a], position[3 * a + 2], out var ua, out var va);
                if (Math.Abs(ua) > Superpipe.Edge || va < 0 || va > Superpipe.LengthM) continue;
                faces++;
                foreach (var (wa, wb, wc) in new[] { (1 / 3.0, 1 / 3.0, 1 / 3.0), (.5, .5, 0), (0, .5, .5), (.5, 0, .5) })
                {
                    double x = wa * position[3 * a] + wb * position[3 * b] + wc * position[3 * c];
                    double y = wa * position[3 * a + 1] + wb * position[3 * b + 1] + wc * position[3 * c + 1];
                    double z = wa * position[3 * a + 2] + wb * position[3 * b + 2] + wc * position[3 * c + 2];
                    if (!pipe.Surface(x, z, out var top, out _, out _)) continue;
                    Assert.That(y, Is.LessThan(top - .1 * M), $"a ground face shows through at ({x:0.000}, {z:0.000})");
                }
            }
            Assert.That(faces, Is.GreaterThan(1000));
            // The skier's ground is the pipe inside it: the wall stands 6.7 m over the flat all along its middle.
            var axis = CoreGrid.FromBytes(System.IO.File.ReadAllBytes(Goldens.Web("static/tools/ski/winter.bin"))).AxisCopy();
            var g = new SkierGround(world, axis);
            for (var v = 30.0; v <= 130; v += 20)
            {
                var (fx, fz) = pipe.World(0, v);
                var (lx, lz) = pipe.World(Superpipe.LipHalf - 1e-6, v);
                Assert.AreEqual(Superpipe.WallM, (g.SurfaceY(lx, lz) - g.SurfaceY(fx, fz)) / M, 1e-3, $"wall at {v} m");
                Assert.AreEqual(1, g.SnowAtMountain(fx, fz).Firm, 1e-9, "packed snow on the floor");
            }
            // A session dropped at the Pipe landmark rides into the pipe, and a launch off a wall stays in it.
            var session = new SkiSession(g);
            Assert.That(new List<(string name, double x, double z, double distance)>(session.Views).Exists(q => q.name == "Pipe"), "a Pipe drop");
            session.Drop("Pipe");
            var (sx, sz) = pipe.World(0, 30);
            session.Spawn(sx, sz, Math.Atan2(pipe.Dx, pipe.Dz) + 50 * DEG * Math.Sign(Math.Sin(0)) + Math.Atan2(Math.Sin(50 * DEG), Math.Cos(50 * DEG)) * 0, 0);
            var rider = session.Rider;
            var heading = Math.Atan2(pipe.Dx, pipe.Dz);
            // Toward the right wall (+u): u runs along (Dz, -Dx).
            var across = Math.Atan2(pipe.Dz, -pipe.Dx);
            var toward = Math.Atan2(Math.Sin(heading) * Math.Cos(50 * DEG) + Math.Sin(across) * Math.Sin(50 * DEG), Math.Cos(heading) * Math.Cos(50 * DEG) + Math.Cos(across) * Math.Sin(50 * DEG));
            rider.Reset(sx / M, sz / M, toward, 18);
            double maxU = 0;
            var aired = false;
            for (var i = 0; i < 240 && !session.WipedOut; i++)
            {
                session.Frame(1 / 60.0, default, 0, 0);
                var s = session.S;
                pipe.Local(s.P.X * M, s.P.Z * M, out var u, out _);
                if (!s.Grounded) { aired = true; maxU = Math.Max(maxU, Math.Abs(u)); }
            }
            Assert.That(aired, "the skier aired off the wall");
            Assert.That(maxU, Is.LessThan(Superpipe.LipHalf + 0.4), $"and stayed in the pipe ({maxU:0.00} m across)");
            Assert.That(!session.WipedOut, $"and rode on ({session.Crash?.Reason})");
        }
    }
}
