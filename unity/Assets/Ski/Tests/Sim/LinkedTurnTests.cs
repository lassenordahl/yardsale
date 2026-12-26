using System;
using NUnit.Framework;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using static Ski.Sim.Ride.Strips;

namespace Ski.Tests.Sim
{
    /// <summary>"I did 2 turns and then I would jump": linked turns on a groomed run keep the skis on it, and do not jerk.</summary>
    public sealed class LinkedTurnTests
    {
        /// <summary>Turns linked with the thumbs, each staying down <paramref name="overlap"/> into the next, every fourth let go of
        /// on its own: jumps in ten seconds, and the most the turn changes in a frame (rad/s).</summary>
        static (int jumps, double jerk) Link(string ski, double turn, double overlap)
        {
            var rider = new Rider(Plane(14, new SnowAt(.03, 1)), new Feel(), Skis.Get(ski)) { Tune = RideTuning.Owner() };
            rider.Reset(0, 0, 0, 13);
            var controls = new SkiControls { Settle = .17 };
            var touch = new ShellTouch { Sticks = true };
            int down = 0, jumps = 0;
            double jerk = 0;
            for (var i = 0; i < 600; i++)
            {
                double t = i / 60.0, into = t - Math.Floor(t / turn) * turn;
                int k = (int)(t / turn), now = k % 2 == 0 ? 1 : 2;
                void Hold(int id, bool on)
                {
                    if (on == ((down & id) != 0)) return;
                    if (on) touch.Begin(id, id == 1 ? 90 : 300, 500, 390, t); else touch.End(id);
                    down ^= id;
                }
                Hold(now, k % 4 != 3 || into < turn * .6);
                Hold(3 - now, k % 4 != 0 && into < overlap);
                var s = rider.State;
                touch.Airborne = !s.Grounded;
                bool was = s.Grounded;
                var rate = s.YawRate;
                rider.Step(controls.Read(touch.Held(t), s, false, 0, 0, 1 / 60.0), 1 / 60.0);
                if (was && !s.Grounded) jumps++;
                if (was && s.Grounded) jerk = Math.Max(jerk, Math.Abs(s.YawRate - rate));
            }
            return (jumps, jerk);
        }

        [Test]
        public void LinkedTurnsNeverJump()
        {
            foreach (var ski in new[] { "race", "downhill", "allMountain" })
            foreach (var turn in new[] { .45, .6, .8, 1.1 })
            foreach (var overlap in new[] { 0, .1, .18, .25, .32 })
            {
                if (overlap > turn * .6) continue; // the one let go of on its own would leave before the last
                var (jumps, jerk) = Link(ski, turn, overlap);
                Assert.That(jumps, Is.Zero, $"{ski}, {turn} s turns, thumbs overlapping {overlap} s");
                // Before: 2.4 rad/s in one frame, on slalom skis.
                Assert.That(jerk, Is.LessThan(.7), $"{ski}, {turn} s turns, thumbs overlapping {overlap} s");
            }
        }

        [Test]
        public void BothThumbsHeldInATurnStillJump()
        {
            var touch = new ShellTouch { Sticks = true };
            touch.Begin(1, 90, 500, 390, 0);
            touch.Held(0); touch.Held(.5);
            touch.Begin(2, 300, 500, 390, .5);
            Assert.That(touch.Held(.52).Space);
            Assert.That(touch.Held(1.2).Space);
            touch.End(1); touch.End(2);
            var k = touch.Held(1.22);
            Assert.That(!k.Space && !k.LetDown, "let go of together it is a jump");
        }
    }
}
