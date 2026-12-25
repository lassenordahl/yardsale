using System;
using Ski.Sim.Ride;

namespace Ski.Sim.Play
{
    /// <summary>The kinds of tap a phone can give: a click, a soft push, a hard knock, a thump.</summary>
    public enum Tap { Tick, Soft, Rigid, Heavy }

    /// <summary>
    /// What the hand feels of the ride (beyond the web game): the edge biting as a turn sets, the rasp of a skid and the
    /// rattle of rock for as long as they last, the charge filling, the launch, the landing, a branch, a gate, a pole
    /// plant, and the tumble of a crash. Gliding straight is quiet, so the rest is noticed. Allocation-free.
    /// </summary>
    public sealed class RideTaps
    {
        public Action<Tap, double> Send;
        /// <summary>The hum under the hand (playtest 14): how strong (0 stops it) and how fine its grain, 0 deep to 1 crisp. On the snow
        /// it is the turn's pressure: it swells while an edge holds an arc, more the faster and the harder pulled, and lets go
        /// with it. In the air it is only wind: thin, crisp and fluttering, gone at the top and rising on the way down.</summary>
        public Action<double, double> Hum;
        /// <summary>The hum is sent again when it has changed this much, or gone quiet.</summary>
        const double HumStep = .015;
        double humSent, grainSent, loaded, flutter;
        int turned;

        void Sound(double strength, double grain)
        {
            strength = strength < .03 ? 0 : Math.Min(1, strength);
            if (strength == 0 ? humSent == 0 : Math.Abs(strength - humSent) < HumStep && Math.Abs(grain - grainSent) < 3 * HumStep) return;
            (humSent, grainSent) = (strength, grain);
            Hum?.Invoke(strength, grain);
        }

        /// <summary>The game is stopped (a menu): nothing hums.</summary>
        public void Quiet() => Sound(0, 0);

        /// <summary>How strong the pressure of a turn hums, 0..1 of <see cref="RiderState.Press"/>.</summary>
        public static double Pressure(double press) => press < .08 ? 0 : .08 + .82 * Math.Pow(press, 1.35);

        void Feel(double dt, RiderState s, bool riding)
        {
            if (!riding) { Sound(0, 0); loaded = 0; turned = 0; return; }
            if (s.Grounded)
            {
                turned = 0;
                // Let go of: what was built up comes back as a push, as the skis spring off the edge.
                loaded = Math.Max(s.Press, loaded - dt * .8);
                if (loaded > .45 && s.Press < .4 * loaded) { Give(Tap.Soft, .25 + .7 * loaded); loaded = 0; }
                Sound(Pressure(s.Press), .08 + .35 * s.Press);
                return;
            }
            loaded = 0;
            flutter += dt;
            var wind = Math.Min(1, Math.Abs(s.V.Y) / 9);
            Sound(s.AirTime < .12 ? 0 : wind * (.13 + .07 * Math.Sin(flutter * 47)), 1);
            // Each quarter of a turn clicks by, and a whole one knocks.
            var quarter = (int)(Math.Max(Math.Abs(s.SpinTotal), Math.Abs(s.FlipTotal)) / (Math.PI / 2) + .12);
            if (quarter > turned) Give(quarter % 4 == 0 ? Tap.Rigid : Tap.Tick, quarter % 4 == 0 ? .9 : 1);
            turned = Math.Max(turned, quarter);
        }
        const int Ticks = 4;
        /// <summary>Seconds between the taps of a skid and of rock.</summary>
        public const double SkidEvery = .085, RockEvery = .065;
        /// <summary>A crash after its first thump: when (s) and how hard; a yardsale has them all.</summary>
        static readonly (double at, double strength)[] Tumble = { (.12, .7), (.28, .45), (.46, .6), (.68, .35), (.95, .25) };

        int pops, landings, brushes, gates, poles, crashes, ticked, tumbled = Tumble.Length, tumbles;
        double rasp, fell;
        bool set;
        double setSide;

        void Give(Tap tap, double strength) => Send?.Invoke(tap, Math.Min(1, Math.Max(0, strength)));

        /// <summary>Each frame, after the session's.</summary>
        public void Step(double dt, SkiSession session)
        {
            var s = session.S;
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
            var tick = riding ? (int)(s.Charge * Ticks) : 0;
            if (tick > ticked) Give(tick == Ticks ? Tap.Rigid : Tap.Tick, 1);
            ticked = tick;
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
            if (!set && edge > .6 && s.Speed > 5)
            {
                (set, setSide) = (true, side);
                Give(Tap.Soft, .3 + .5 * Math.Min(1, s.Speed / 22));
            }

            var rock = s.Snow.Rock > .5;
            var skid = Math.Max(s.Slide, s.Skid) * Math.Min(1, s.Speed / 12);
            if (!rock && skid < .25) { rasp = 0; return; }
            rasp -= dt;
            if (rasp > 0) return;
            rasp = rock ? RockEvery : SkidEvery;
            if (rock) Give(Tap.Rigid, .35 + .3 * Math.Min(1, s.Speed / 15));
            else Give(Tap.Soft, .15 + .5 * skid);
        }
    }
}
