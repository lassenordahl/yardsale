using System;
using Ski.Sim.Ride;

namespace Ski.Sim.Play
{
    /// <summary>The kinds of tap a phone can give: a click, a soft push, a hard knock, a thump.</summary>
    public enum Tap { Tick, Soft, Rigid, Heavy }

    /// <summary>
    /// What the hand feels of the ride (beyond the web game): the edge biting as a turn sets, the pushes of a skid and the
    /// knocks of rock for as long as they last, the charge filling, the launch, the landing, a branch, a gate, a pole
    /// plant, and the tumble of a crash. Gliding straight is quiet, so the rest is noticed. Allocation-free.
    /// </summary>
    public sealed class RideTaps
    {
        public Action<Tap, double> Send;
        /// <summary>The pressure of a turn, in steps: each is a firm click as the edge loads past it (of <see cref="RiderState.Press"/>),
        /// and how hard. Clicks and pushes only: one long buzz was tried here and did not feel smooth.</summary>
        static readonly (double at, double strength)[] Loads = { (.3, .45), (.55, .7), (.8, 1) };
        /// <summary>A race ski's: stiff on hard snow, so sooner, one more of them, and harder (playtest 15).</summary>
        static readonly (double at, double strength)[] RaceLoads = { (.2, .6), (.4, .75), (.6, .9), (.8, 1) };
        double loaded;
        int load, turned, plants, rebounds;
        bool race;

        void Feel(double dt, RiderState s, bool riding)
        {
            if (!riding) { loaded = 0; load = turned = 0; return; }
            if (s.Grounded)
            {
                turned = 0;
                var steps = race ? RaceLoads : Loads;
                if (load < steps.Length && s.Press >= steps[load].at && since >= Apart) Give(Tap.Rigid, steps[load++].strength);
                // Let go of: what was built up comes back as a push, as the skis spring off the edge.
                loaded = Math.Max(s.Press, loaded - dt * .8);
                if (loaded > .45 && s.Press < .4 * loaded && since >= Apart) { Give(Tap.Soft, .25 + .7 * loaded); loaded = 0; }
                if (s.Press < .15) load = 0;
                return;
            }
            loaded = 0;
            load = 0;
            // Each quarter of a turn clicks by, and a whole one knocks.
            var quarter = (int)(Math.Max(Math.Abs(s.SpinTotal), Math.Abs(s.FlipTotal)) / (Math.PI / 2) + .12);
            if (quarter > turned) Give(quarter % 4 == 0 ? Tap.Rigid : Tap.Tick, quarter % 4 == 0 ? .9 : 1);
            turned = Math.Max(turned, quarter);
        }

        const int Ticks = 4;
        /// <summary>Seconds between the pushes of a skid and the knocks of rock: far enough apart to be felt one by one (at .085 they ran
        /// together into a buzz).</summary>
        public const double SkidEvery = .19, RockEvery = .12;
        /// <summary>A crash after its first thump: when (s) and how hard; a yardsale has them all.</summary>
        static readonly (double at, double strength)[] Tumble = { (.12, .7), (.28, .45), (.46, .6), (.68, .35), (.95, .25) };

        double off;
        bool near;
        int pops, landings, brushes, gates, poles, crashes, ticked, tumbled = Tumble.Length, tumbles;
        double rasp, fell;
        bool set;
        double setSide;

        /// <summary>Seconds a skid's push waits after any other tap, so that the other is felt.</summary>
        const double Room = .13;
        /// <summary>And what a turn is made of waits this long for the tap before it: one by one, never run together.</summary>
        const double Apart = .1;
        double since = 1;

        void Give(Tap tap, double strength)
        {
            since = 0;
            Send?.Invoke(tap, Math.Min(1, Math.Max(0, strength)));
        }

        /// <summary>Each frame, after the session's.</summary>
        public void Step(double dt, SkiSession session)
        {
            var s = session.S;
            since += dt;
            if (session.Crashes != crashes)
            {
                crashes = session.Crashes;
                Give(Tap.Heavy, 1);
                fell = tumbled = 0;
                tumbles = session.Crash is { Yardsale: true } ? Tumble.Length : 2;
            }
            if (tumbled < tumbles)
            {
                fell += dt;
                if (fell >= Tumble[tumbled].at) Give(Tap.Rigid, Tumble[tumbled++].strength);
            }
            var riding = !session.WipedOut;
            race = session.Rider.Ski.Id == "race" && s.Snow.Firm > .5;
            // Out of deep snow: a push up as it gives the turn back, and the pole going in.
            if (session.Rebounds != rebounds) Give(Tap.Soft, .35 + .65 * session.ReboundPower);
            else if (session.Plants != plants && since >= Apart) Give(Tap.Tick, .8);
            (rebounds, plants) = (session.Rebounds, session.Plants);
            var tick = riding ? (int)(s.Charge * Ticks) : 0;
            if (tick > ticked) Give(tick == Ticks ? Tap.Rigid : Tap.Tick, 1);
            ticked = tick;
            // One foot off, a click; the other is the launch. Both at once are one.
            if (s.FirstOff != 0 && off == 0) Give(Tap.Rigid, .9);
            off = s.FirstOff;
            // The snow is coming: a soft push to be ready for it.
            if (riding && s.Landing > .4 && !near && s.AirTime > .6) Give(Tap.Soft, .55);
            near = s.Landing > .4;
            if (session.Pops != pops) Give(Tap.Heavy, .35 + .5 * session.PopPower);
            if (session.Landings != landings && riding && session.LandImpact >= 1) Give(Tap.Heavy, .2 + session.LandImpact / 8);
            if (session.Brushes != brushes) Give(Tap.Soft, .8);
            if (session.GateHits != gates) Give(Tap.Rigid, .6);
            if (session.Poles != poles) Give(Tap.Soft, .5);
            (pops, landings, brushes, gates, poles) = (session.Pops, session.Landings, session.Brushes, session.GateHits, session.Poles);
            Feel(dt, s, riding);
            if (!riding || !s.Grounded || s.Speed < 2) { set = false; rasp = 0; return; }

            // The edge bites once a turn, harder the faster.
            double edge = Math.Abs(s.Edge), side = Math.Sign(s.Edge);
            if (set && (edge < .3 || side != setSide)) set = false;
            if (!set && edge > .6 && s.Speed > 5 && since >= Apart)
            {
                (set, setSide) = (true, side);
                Give(race ? Tap.Rigid : Tap.Soft, (race ? .45 : .3) + .5 * Math.Min(1, s.Speed / 22));
            }

            var rock = s.Snow.Rock > .5;
            var skid = Math.Max(s.Slide, s.Skid) * Math.Min(1, s.Speed / 12);
            if (!rock && skid < .35) { rasp = 0; return; }
            rasp -= dt;
            if (rasp > 0 || !rock && since < Room) return;
            rasp = rock ? RockEvery : SkidEvery;
            if (rock) Give(Tap.Rigid, .35 + .3 * Math.Min(1, s.Speed / 15));
            else Give(Tap.Soft, .25 + .5 * skid);
        }
    }
}
