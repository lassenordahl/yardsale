using System;
using Ski.Sim;
using Ski.Sim.Look;
using Ski.Sim.Play;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>
    /// The skier's light and effects, hung off the game: snow in the air (the session's <see cref="SkierSpray"/>, which
    /// the ride and the landings throw into, stepped here and drawn by two <see cref="SprayView"/>s), the skier's own
    /// shadow along the sun, the uphill chevrons' rider uniform, and N for night and back.
    /// </summary>
    public sealed class EffectsView : MonoBehaviour
    {
        static readonly int RiderId = Shader.PropertyToID("_SkiRider"), RiderTimeId = Shader.PropertyToID("_SkiRiderTime");
        const double M = Units.Metre;

        SkiGame game;
        SkierSpray spray;

        /// <summary>Hang the effects off a ready game: gives its session a spray to throw into.</summary>
        public static EffectsView Attach(SkiGame game, Transform rig)
        {
            var view = game.gameObject.AddComponent<EffectsView>();
            view.game = game;
            var session = game.Session;
            var ground = session.Ground;
            view.spray = new SkierSpray(M, (uint)(game.Seed * 7919)) { Surface = ground.SurfaceY, Trail = 1 };
            session.Spray = view.spray;
            session.OnDropped += view.spray.Clear;
            // The shade a cloud of snow lays on the ground under it: its own layer, drawn beneath the snow in the air.
            SprayView.Create(game.transform, view.spray.Shade, 3000, "Spray shade");
            SprayView.Create(game.transform, view.spray.Spray, 3001, "Spray");
            Func<double, double, double> surface = ground.SurfaceY, snow = ground.Height; // in the mountain's units, and in metres
            SkierShadowView.Create(rig, surface, () =>
            {
                var s = session.S;
                var wp = session.ViewPosition();
                var body = session.Body;
                if (body == null || !body.Posed) return (wp, 0, false, false);
                var lead = session.ViewLead();
                var gap = body.Clearance(snow, lead);
                return (wp, gap, s.Grounded && !session.WipedOut, true);
            }).transform.SetParent(game.transform, false);
            JumpRingView.Create(game);
            return view;
        }

        void Update()
        {
            if (game.Input.Pressed(SkiCommand.Night)) Stage.ToggleNight();
            var dt = game.FixedDt > 0 ? game.FixedDt : Math.Min(0.04, Math.Max(0.001, Time.unscaledDeltaTime));
            spray.Step(dt);
            // For the uphill chevrons on the snow: where the skier is and which way they are going.
            var session = game.Session;
            var s = session.S;
            var wp = session.WorldPosition();
            var (x, z, dx, dz) = Chevrons.Rider(wp.X, wp.Z, s.V.X, s.V.Z, s.Yaw, session.WipedOut);
            Shader.SetGlobalVector(RiderId, new Vector4((float)x, (float)z, (float)dx, (float)dz));
            Shader.SetGlobalFloat(RiderTimeId, (float)Chevrons.Time(Time.realtimeSinceStartupAsDouble));
        }
    }
}
