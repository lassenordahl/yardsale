// Generated from reference/web/src/skier/ride/feel.mjs by reference/scripts/gen-feel-cs.mjs. Do not edit by hand.
// Every number that decides how the skier feels, in one table (feel.mjs FEEL). Units are the character's metres and
// seconds; the mountain draws a metre as Units.Metre.
using System;

namespace Ski.Sim.Ride
{
    /// <summary>One entry of the feel table: its key in feel.mjs, default, panel range and tooltip.</summary>
    public sealed class FeelDef
    {
        public readonly string Key, Group, About;
        public readonly double V, Min, Max, Step;
        public readonly Func<Feel, double> Get;
        public readonly Action<Feel, double> Set;

        public FeelDef(string key, double v, double min, double max, double step, string group, string about, Func<Feel, double> get, Action<Feel, double> set)
        {
            Key = key; V = v; Min = min; Max = max; Step = step; Group = group; About = about; Get = get; Set = set;
        }
    }

    /// <summary>The feel numbers the rider reads (feel.mjs feelDefaults()).</summary>
    public sealed class Feel
    {
        public double Gravity = 13.0;
        public double GlideMu = 0.035;
        public double DragUpright = 0.0128;
        public double DragTuck = 0.0067;
        public double PowderDrag = 0.55;
        public double HudScale = 1.0;
        public double SkateSpeed = 8.0;
        public double SkatePush = 6.0;
        public double FallLineSeek = 1.6;
        public double ClimbEase = 0.55;
        public double HikeSpeed = 2.6;
        public double PolePush = 2.6;
        public double PoleSpeed = 10.0;
        public double MomentumKeep = 1.0;
        public double RadiusScale = 1.0;
        public double EdgeMaxDeg = 50.0;
        public double SkimSpeed = 9.0;
        public double Tumble = 1.0;
        public double EdgeCross = 0.1;
        public double Rails = 1.0;
        public double PowderBounce = 0.8;
        public double EdgeIn = 0.22;
        public double EdgeOut = 0.16;
        public double PivotRate = 2.2;
        public double PivotFade = 5.0;
        public double Swing = 0.13;
        public double RidgeEase = 0.09;
        public double AlignRate = 3.2;
        public double GripCarve = 34.0;
        public double GripFlat = 8.0;
        public double GripTau = 0.07;
        public double SlideAngleDeg = 72.0;
        public double SlideRate = 9.0;
        public double SlideBrake = 12.0;
        public double CarveDrive = 1.2;
        public double StableSpeed = 30.0;
        public double WobbleGain = 0.55;
        public double WobbleRecover = 0.9;
        public double SpinOutDeg = 105.0;
        public double Absorb = 0.6;
        public double AirGravity = 8.4;
        public double DropGravity = 24.0;
        public double AirDrag = 0.1;
        public double OneLegPop = 0.8;
        public double FlickSpin = 4.2;
        public double PopSpeed = 4.3;
        public double PopCharge = 0.32;
        public double Stick = 3.0;
        public double SpinRate = 6.0;
        public double FlipRate = 5.2;
        public double SpinCarry = 0.3;
        public double SpinStop = 0.3;
        public double SpinTau = 0.22;
        public double AssistDeg = 28.0;
        public double AssistRate = 7.0;
        public double SketchyYawDeg = 26.0;
        public double CrashYawDeg = 52.0;
        public double SketchyPitchDeg = 38.0;
        public double CrashPitchDeg = 68.0;
        public double CrashImpact = 13.0;
        public double LandKeep = 0.5;
        public double LandSave = 0.4;
        public double BackseatTime = 0.55;
        public double StumbleTime = 0.75;
        public double RockCrash = 5.0;
        public double TreeCrash = 6.0;
        public double RagdollGravity = 7.0;
        public double Yardsale = 19.0;
        public double FloatMax = 0.78;
        public double PlaneSpeed = 18.0;
        public double RutPull = 0.5;

        public static readonly FeelDef[] Table =
        {
            new FeelDef("gravity", 13.0, 2.0, 25.0, 0.1, "Speed",
                "Pull down the slope while on snow (m/s²). Lower builds speed more slowly.",
                f => f.Gravity, (f, v) => f.Gravity = v),
            new FeelDef("glideMu", 0.035, 0.0, 0.15, 0.005, "Speed",
                "Sliding friction of a flat ski on groomed snow.",
                f => f.GlideMu, (f, v) => f.GlideMu = v),
            new FeelDef("dragUpright", 0.0128, 0.002, 0.05, 0.0005, "Speed",
                "Air drag standing tall. Sets the top speed without a tuck.",
                f => f.DragUpright, (f, v) => f.DragUpright = v),
            new FeelDef("dragTuck", 0.0067, 0.002, 0.05, 0.0005, "Speed",
                "Air drag in a tuck. Sets the top speed in a tuck.",
                f => f.DragTuck, (f, v) => f.DragTuck = v),
            new FeelDef("powderDrag", 0.55, 0.0, 2.0, 0.05, "Speed",
                "Drag per metre the skis sit under the snow, per m/s.",
                f => f.PowderDrag, (f, v) => f.PowderDrag = v),
            new FeelDef("hudScale", 1.0, 1.0, 4.0, 0.1, "Speed",
                "The speed readout is the model speed times this.",
                f => f.HudScale, (f, v) => f.HudScale = v),
            new FeelDef("skateSpeed", 8.0, 0.0, 8.0, 0.1, "Flats",
                "Below this speed on flat or uphill ground the skier skates.",
                f => f.SkateSpeed, (f, v) => f.SkateSpeed = v),
            new FeelDef("skatePush", 6.0, 0.0, 8.0, 0.1, "Flats",
                "Strength of the skate push (m/s²). Above gravity × slope it climbs.",
                f => f.SkatePush, (f, v) => f.SkatePush = v),
            new FeelDef("fallLineSeek", 1.6, 0.0, 6.0, 0.1, "Flats",
                "How fast idle skis swing downhill when nearly stopped.",
                f => f.FallLineSeek, (f, v) => f.FallLineSeek = v),
            new FeelDef("climbEase", 0.55, 0.2, 1.0, 0.05, "Flats",
                "Share of gravity felt while travelling uphill. Lower carries more speed over rollers; 1 is honest.",
                f => f.ClimbEase, (f, v) => f.ClimbEase = v),
            new FeelDef("hikeSpeed", 2.6, 0.5, 6.0, 0.1, "Flats",
                "Walking pace of a held hike up the hill (m/s). Deep snow is slower.",
                f => f.HikeSpeed, (f, v) => f.HikeSpeed = v),
            new FeelDef("polePush", 2.6, 0.0, 6.0, 0.1, "Flats",
                "Speed one double-pole push adds from a standstill (m/s).",
                f => f.PolePush, (f, v) => f.PolePush = v),
            new FeelDef("poleSpeed", 10.0, 2.0, 20.0, 0.5, "Flats",
                "Speed at which poling stops helping (m/s).",
                f => f.PoleSpeed, (f, v) => f.PoleSpeed = v),
            new FeelDef("momentumKeep", 1.0, 0.0, 1.0, 0.05, "Flats",
                "Speed kept through a dip or up a roller. 1 loses only what gravity takes.",
                f => f.MomentumKeep, (f, v) => f.MomentumKeep = v),
            new FeelDef("radiusScale", 1.0, 0.3, 3.0, 0.05, "Turn",
                "Multiplies every ski's sidecut radius.",
                f => f.RadiusScale, (f, v) => f.RadiusScale = v),
            new FeelDef("edgeMaxDeg", 50.0, 20.0, 80.0, 1.0, "Turn",
                "Edge angle of a fully held carve. The arc tightens with its cosine.",
                f => f.EdgeMaxDeg, (f, v) => f.EdgeMaxDeg = v),
            new FeelDef("skimSpeed", 9.0, 3.0, 25.0, 0.5, "Snow",
                "Speed (m/s) needed to plane across open water on flat skis. Slower, or on an edge, and the skier goes in.",
                f => f.SkimSpeed, (f, v) => f.SkimSpeed = v),
            new FeelDef("tumble", 1.0, 0.0, 2.0, 0.05, "Crash",
                "How readily a fast fall goes end over end down the hill. 0 is a plain slide.",
                f => f.Tumble, (f, v) => f.Tumble = v),
            new FeelDef("edgeCross", 0.1, 0.03, 0.6, 0.01, "Turn",
                "Seconds to throw the skis from one edge to the other on packed snow. Lower links turns faster.",
                f => f.EdgeCross, (f, v) => f.EdgeCross = v),
            new FeelDef("rails", 1.0, 0.0, 1.0, 0.05, "Turn",
                "How locked onto its arc a carving ski is on groomed snow. 0 is the looser old feel.",
                f => f.Rails, (f, v) => f.Rails = v),
            new FeelDef("powderBounce", 0.8, 0.0, 1.0, 0.05, "Snow",
                "How springy deep snow is: the skis sink in a turn and rebound to the surface between turns.",
                f => f.PowderBounce, (f, v) => f.PowderBounce = v),
            new FeelDef("edgeIn", 0.22, 0.05, 1.5, 0.01, "Turn",
                "Seconds for a held turn to roll onto full edge.",
                f => f.EdgeIn, (f, v) => f.EdgeIn = v),
            new FeelDef("edgeOut", 0.16, 0.03, 1.0, 0.01, "Turn",
                "Seconds to come off the edge when released.",
                f => f.EdgeOut, (f, v) => f.EdgeOut = v),
            new FeelDef("pivotRate", 2.2, 0.0, 8.0, 0.1, "Turn",
                "Foot steering at a standstill (rad/s). Fades with speed.",
                f => f.PivotRate, (f, v) => f.PivotRate = v),
            new FeelDef("pivotFade", 5.0, 1.0, 20.0, 0.5, "Turn",
                "Speed at which foot steering has dropped to half.",
                f => f.PivotFade, (f, v) => f.PivotFade = v),
            new FeelDef("swing", 0.13, 0.02, 0.6, 0.01, "Turn",
                "Seconds the skis take to pick up a new rate of turn. Higher is swingier.",
                f => f.Swing, (f, v) => f.Swing = v),
            new FeelDef("ridgeEase", 0.09, 0.0, 0.4, 0.01, "Turn",
                "Seconds the skis take to roll onto a new pitch when the slope changes under them, as over a ridge. 0 follows every crease at once.",
                f => f.RidgeEase, (f, v) => f.RidgeEase = v),
            new FeelDef("alignRate", 3.2, 0.0, 12.0, 0.1, "Turn",
                "How fast idle skis line up with the direction of travel.",
                f => f.AlignRate, (f, v) => f.AlignRate = v),
            new FeelDef("gripCarve", 34.0, 3.0, 60.0, 0.5, "Turn",
                "Sideways hold of an edged ski (m/s²). Ask for more and it drifts.",
                f => f.GripCarve, (f, v) => f.GripCarve = v),
            new FeelDef("gripFlat", 8.0, 0.5, 20.0, 0.1, "Turn",
                "Sideways hold of a flat ski (m/s²).",
                f => f.GripFlat, (f, v) => f.GripFlat = v),
            new FeelDef("gripTau", 0.07, 0.02, 0.4, 0.01, "Turn",
                "Seconds for a gripping ski to pull travel back in line.",
                f => f.GripTau, (f, v) => f.GripTau = v),
            new FeelDef("slideAngleDeg", 72.0, 30.0, 90.0, 1.0, "Slide",
                "How far across the direction of travel a full slide throws the skis.",
                f => f.SlideAngleDeg, (f, v) => f.SlideAngleDeg = v),
            new FeelDef("slideRate", 9.0, 2.0, 20.0, 0.5, "Slide",
                "How hard the skis are thrown sideways.",
                f => f.SlideRate, (f, v) => f.SlideRate = v),
            new FeelDef("slideBrake", 12.0, 1.0, 25.0, 0.25, "Slide",
                "Braking of sideways skis on groomed snow (m/s²).",
                f => f.SlideBrake, (f, v) => f.SlideBrake = v),
            new FeelDef("carveDrive", 1.2, 0.0, 5.0, 0.1, "Turn",
                "Push forward from a clean, loaded carve (m/s² at full edge). 0 is no pump.",
                f => f.CarveDrive, (f, v) => f.CarveDrive = v),
            new FeelDef("stableSpeed", 30.0, 6.0, 45.0, 0.5, "Control",
                "Speed above which the skis start to chatter (all-mountain ski).",
                f => f.StableSpeed, (f, v) => f.StableSpeed = v),
            new FeelDef("wobbleGain", 0.55, 0.0, 3.0, 0.05, "Control",
                "How fast chatter builds per unit of overspeed. At full chatter you fall.",
                f => f.WobbleGain, (f, v) => f.WobbleGain = v),
            new FeelDef("wobbleRecover", 0.9, 0.1, 4.0, 0.05, "Control",
                "How fast chatter settles below the stable speed.",
                f => f.WobbleRecover, (f, v) => f.WobbleRecover = v),
            new FeelDef("spinOutDeg", 105.0, 60.0, 170.0, 5.0, "Control",
                "Skis this far off the direction of travel at speed throw you.",
                f => f.SpinOutDeg, (f, v) => f.SpinOutDeg = v),
            new FeelDef("absorb", 0.6, 0.0, 1.2, 0.02, "Air",
                "How far the ground may fall away (m) before the skis leave it. Higher stays glued over rolls; lips and drops still launch.",
                f => f.Absorb, (f, v) => f.Absorb = v),
            new FeelDef("airGravity", 8.4, 2.0, 9.81, 0.1, "Air",
                "Gravity while airborne. Lower floats longer.",
                f => f.AirGravity, (f, v) => f.AirGravity = v),
            new FeelDef("dropGravity", 24.0, 4.0, 40.0, 0.5, "Air",
                "Gravity when you roll off a drop without popping (m/s²). Higher gets back on the snow sooner.",
                f => f.DropGravity, (f, v) => f.DropGravity = v),
            new FeelDef("airDrag", 0.1, 0.0, 1.0, 0.01, "Air",
                "Share of forward speed shed per second in the air.",
                f => f.AirDrag, (f, v) => f.AirDrag = v),
            new FeelDef("oneLegPop", 0.8, 0.3, 1.0, 0.05, "Air",
                "Height of a one-legged flick jump, as a share of a two-legged one.",
                f => f.OneLegPop, (f, v) => f.OneLegPop = v),
            new FeelDef("flickSpin", 4.2, 0.0, 12.0, 0.1, "Air",
                "Spin a one-sided flick starts (rad/s). It keeps turning until the skis come round.",
                f => f.FlickSpin, (f, v) => f.FlickSpin = v),
            new FeelDef("popSpeed", 4.3, 0.0, 8.0, 0.1, "Air",
                "Lift-off speed of a fully charged pop (m/s).",
                f => f.PopSpeed, (f, v) => f.PopSpeed = v),
            new FeelDef("popCharge", 0.32, 0.05, 1.0, 0.01, "Air",
                "Seconds of crouch for a full pop.",
                f => f.PopCharge, (f, v) => f.PopCharge = v),
            new FeelDef("stick", 3.0, 1.0, 6.0, 0.05, "Air",
                "How strongly legs hold the snow over a crest. 1 leaves the ground at every roll.",
                f => f.Stick, (f, v) => f.Stick = v),
            new FeelDef("spinRate", 6.0, 1.0, 14.0, 0.1, "Air",
                "Held spin (rad/s). 6.3 is one turn a second.",
                f => f.SpinRate, (f, v) => f.SpinRate = v),
            new FeelDef("flipRate", 5.2, 1.0, 12.0, 0.1, "Air",
                "Held flip (rad/s).",
                f => f.FlipRate, (f, v) => f.FlipRate = v),
            new FeelDef("spinCarry", 0.3, 0.0, 1.5, 0.05, "Air",
                "Share of a carve's rotation carried off the lip.",
                f => f.SpinCarry, (f, v) => f.SpinCarry = v),
            new FeelDef("spinStop", 0.3, 0.05, 3.0, 0.05, "Air",
                "Seconds a spin or flip coasts on after you let go.",
                f => f.SpinStop, (f, v) => f.SpinStop = v),
            new FeelDef("spinTau", 0.22, 0.03, 1.0, 0.01, "Air",
                "Seconds to wind a spin or flip up and down.",
                f => f.SpinTau, (f, v) => f.SpinTau = v),
            new FeelDef("assistDeg", 28.0, 0.0, 60.0, 1.0, "Landing",
                "Within this of a straight landing the skier is pulled into line.",
                f => f.AssistDeg, (f, v) => f.AssistDeg = v),
            new FeelDef("assistRate", 7.0, 0.0, 20.0, 0.5, "Landing",
                "Strength of that pull.",
                f => f.AssistRate, (f, v) => f.AssistRate = v),
            new FeelDef("sketchyYawDeg", 26.0, 5.0, 80.0, 1.0, "Landing",
                "Skis further than this off the direction of travel land sketchy.",
                f => f.SketchyYawDeg, (f, v) => f.SketchyYawDeg = v),
            new FeelDef("crashYawDeg", 52.0, 10.0, 90.0, 1.0, "Landing",
                "Skis further than this off the direction of travel crash.",
                f => f.CrashYawDeg, (f, v) => f.CrashYawDeg = v),
            new FeelDef("sketchyPitchDeg", 38.0, 5.0, 90.0, 1.0, "Landing",
                "Back seat or over the tips by more than this lands sketchy.",
                f => f.SketchyPitchDeg, (f, v) => f.SketchyPitchDeg = v),
            new FeelDef("crashPitchDeg", 68.0, 20.0, 120.0, 1.0, "Landing",
                "Back seat or over the tips by more than this crashes.",
                f => f.CrashPitchDeg, (f, v) => f.CrashPitchDeg = v),
            new FeelDef("crashImpact", 13.0, 3.0, 25.0, 0.5, "Landing",
                "Speed straight into the snow that crashes (m/s). Flat landings from big air.",
                f => f.CrashImpact, (f, v) => f.CrashImpact = v),
            new FeelDef("landKeep", 0.5, 0.0, 1.0, 0.05, "Landing",
                "Share of the speed a landing would cost that is given back.",
                f => f.LandKeep, (f, v) => f.LandKeep = v),
            new FeelDef("landSave", 0.4, 0.0, 1.0, 0.05, "Landing",
                "How far past the crash limits a landing is still saved: thrown into the back seat, slowed, no steering for a moment. 0.4 saves up to 40% past (60% in deep snow). 0 crashes at the limits.",
                f => f.LandSave, (f, v) => f.LandSave = v),
            new FeelDef("backseatTime", 0.55, 0.0, 1.5, 0.05, "Landing",
                "Seconds with no steering at all after a landing saved from the back seat.",
                f => f.BackseatTime, (f, v) => f.BackseatTime = v),
            new FeelDef("stumbleTime", 0.75, 0.1, 2.0, 0.05, "Landing",
                "Seconds of reduced control after a sketchy landing.",
                f => f.StumbleTime, (f, v) => f.StumbleTime = v),
            new FeelDef("rockCrash", 5.0, 0.5, 15.0, 0.5, "Crash",
                "Speed over bare rock that throws you (m/s). Always a yardsale.",
                f => f.RockCrash, (f, v) => f.RockCrash = v),
            new FeelDef("treeCrash", 6.0, 0.5, 10.0, 0.1, "Crash",
                "Speed into something solid that crashes (m/s).",
                f => f.TreeCrash, (f, v) => f.TreeCrash = v),
            new FeelDef("ragdollGravity", 7.0, 3.0, 9.81, 0.1, "Crash",
                "Gravity on the tumbling body. Takes effect on the next stretch of slope.",
                f => f.RagdollGravity, (f, v) => f.RagdollGravity = v),
            new FeelDef("yardsale", 19.0, 2.0, 25.0, 0.5, "Crash",
                "Crash speed above which skis, poles and hat all come off.",
                f => f.Yardsale, (f, v) => f.Yardsale = v),
            new FeelDef("floatMax", 0.78, 0.3, 0.95, 0.01, "Snow",
                "Share of the snow depth the best-floating ski rides above at planing speed. Lower sinks everything deeper.",
                f => f.FloatMax, (f, v) => f.FloatMax = v),
            new FeelDef("planeSpeed", 18.0, 3.0, 30.0, 0.5, "Snow",
                "Speed at which a full-float ski rides on top of deep snow.",
                f => f.PlaneSpeed, (f, v) => f.PlaneSpeed = v),
            new FeelDef("rutPull", 0.5, 0.0, 3.0, 0.05, "Snow",
                "How much an old track steers and jolts skis that cross it.",
                f => f.RutPull, (f, v) => f.RutPull = v),
        };

        public static readonly string[] Groups = { "Speed", "Flats", "Turn", "Snow", "Crash", "Slide", "Control", "Air", "Landing" };

        public static Feel Defaults() => new Feel();

        public Feel Clone() => (Feel)MemberwiseClone();

        public static FeelDef Find(string key)
        {
            foreach (var d in Table)
                if (d.Key == key) return d;
            return null;
        }

        /// <summary>A copy with some numbers replaced by key, as <c>{ ...feelDefaults(), ...feel }</c>.</summary>
        public Feel With(params (string key, double value)[] changes)
        {
            var f = Clone();
            foreach (var (key, value) in changes)
                (Find(key) ?? throw new ArgumentException("No feel number " + key)).Set(f, value);
            return f;
        }
    }
}
