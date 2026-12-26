using System;
using System.Collections;
using System.Threading.Tasks;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using Unity.Profiling;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>
    /// The game in ski mode (view.js draw): reads the input adapter, steps the <see cref="SkiSession"/>, follows the
    /// skier with the chase camera, keeps the tiles streaming round it, poses the rig and draws the HUD. It holds no
    /// rules: those are in the session.
    /// </summary>
    public sealed class SkiGame : MonoBehaviour
    {
        static readonly ProfilerMarker StepMarker = new("Ski.Step");
        static readonly ProfilerMarker FollowMarker = new("Ski.Follow");

        public double Seed = 178;
        public ISkiInput Input = new DeviceSkiInput(); // M9 shell: keyboard and touch
        /// <summary>Fixed step per frame (captures and play tests); 0 uses the real frame time.</summary>
        public double FixedDt;

        public Mountain Mountain { get; private set; }
        public SkiSession Session { get; private set; }
        public ChaseCam Chase { get; private set; }
        /// <summary>Everyone's tracks, when there is a file of them (a local test), or null.</summary>
        public SharedTracksView Shared { get; private set; }
        /// <summary>Everyone's tracks round the skier are all on the snow, or there are none to wait for.</summary>
        public bool SharedSettled => Shared == null || Shared.Tracks != null && Shared.Tracks.Open == 0 && Session.Snowfield.Shared != null;
        /// <summary>A capture shot's fixed camera instead of the chase (eye and target, mountain units), or null.</summary>
        public (Ski.Sim.Ride.V3 eye, Ski.Sim.Ride.V3 target)? ShotCamera;
        public bool Ready { get; private set; }
        public int Frames { get; private set; }

        SkierView rig;
        public RagdollBody Ragdoll { get; private set; }
        Transform beaconMark;
        SkiHud hud;
        public SkiHud Hud => hud; // M9 shell
        /// <summary>Beyond the web game: the time trial on the race courses, and its clock on the HUD.</summary>
        public RaceClock Race { get; private set; }
        HudRace hudRace;
        readonly JumpFeel jump = new();
        readonly RideTaps taps = new() { Send = Haptics.Give };

        public static SkiGame Create(double seed)
        {
            var game = new GameObject("Ski Game").AddComponent<SkiGame>();
            game.Seed = seed;
            return game;
        }

        IEnumerator Start()
        {
            Stage.Build();
            Mountain = Mountain.Build(Seed);
            while (!Mountain.Core.Ready)
            {
                if (Mountain.Core.Failure != null) yield break;
                yield return null;
            }
            // The mountain plants the core's trees first; the skier shares those groves.
            while (Mountain.Forest == null) yield return null;
            var world = Mountain.Core.World;
            var axis = Mountain.Core.Axis;
            var groves = Mountain.Groves;
            var solids = Mountain.Core.Resort.Grid;
            var powder = Mountain.Core.Powder;
            var work = Task.Run(() => new SkierGround(world, axis, groves, powder) { Built = solids });
            while (!work.IsCompleted) yield return null;
            if (work.IsFaulted)
            {
                Debug.LogError("[Ski] Skier ground failed: " + work.Exception?.GetBaseException());
                yield break;
            }
            Session = new SkiSession(work.Result);
            var data = System.IO.Path.Combine(Application.streamingAssetsPath, "ski");
            var library = Ski.Sim.Pose.PoseLibrary.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(data, "pose-library.json")));
            var skiMeshes = Ski.Sim.Pose.SkiMeshes.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(data, "ski-meshes.json")));
            Session.Body = new SkierBody(Session, library, skiMeshes);
            SnowfieldView.Create(transform, Session.Snowfield);
            Shared = SharedTracksView.Create(transform, Session, Seed);
            GroundShading.Follow(Session); // M8 ground: the powder map, and the skier for the uphill chevrons
            Session.RestoreBeacon(SkiPrefs.LoadBeacon(Seed));
            Session.OnBeaconChanged += b => SkiPrefs.SaveBeacon(Seed, b);
            Chase = new ChaseCam(SkiPrefs.LoadCamera());
            Session.OnDropped += () => Chase.Snap(Session.WorldPosition());
            rig = SkierView.Create(Session.Body, skiMeshes);
            Ragdoll = RagdollBody.Create(Session, rig);
            beaconMark = BeaconMark();
            hud = gameObject.AddComponent<SkiHud>();
            hud.Game = this;
            Session.OnNote += hud.Note;
            // Beyond the web game: bouncier gates, and a clock from the first gate to the finish line.
            if (Session.Gates != null) Session.Gates.Spring = GateSpring.Bouncy;
            Race = new RaceClock(world.Courses, world.Runs);
            hudRace = new HudRace(hud.TopLeft, Race, "G", MobileTier.Phone);
            Session.Drop("Summit");
            EffectsView.Attach(this, rig.transform); // M8-lights hook: spray, the skier's shadow, chevrons, N for night
            Ready = true;
        }

        /// <summary>G: just above the first gate of the course being run (or the nearest), the clock reset.</summary>
        public void RestartRace()
        {
            var p = Session.S.P;
            if (!Race.Restart(p.X * Units.Metre, p.Z * Units.Metre, out var x, out var z, out var heading)) return;
            Session.Spawn(x, z, heading, 1.5);
            Session.Controls.Reset();
            Chase.Snap(Session.WorldPosition());
        }

        static Transform BeaconMark()
        {
            var root = new GameObject("Beacon").transform;
            var pole = SolidMaterials.Primitive(PrimitiveType.Cylinder, new Color(0.2f, 0.2f, 0.22f), "Pole", root);
            pole.transform.localScale = new Vector3(0.05f, 1.1f, 0.05f);
            pole.transform.localPosition = new Vector3(0, 1.1f, 0);
            var flag = SolidMaterials.Primitive(PrimitiveType.Cube, new Color(1f, 0.42f, 0.1f), "Flag", root);
            flag.transform.localScale = new Vector3(0.6f, 0.4f, 0.02f);
            flag.transform.localPosition = new Vector3(0.3f, 2.0f, 0);
            root.gameObject.SetActive(false);
            return root;
        }

        void Update()
        {
            if (!Ready) return;
            var dt = FixedDt > 0 ? FixedDt : Math.Min(0.04, Math.Max(0.001, Time.unscaledDeltaTime));
            using var _ = StepMarker.Auto();
            Commands();
            // The phone's menu (and its settings) stop the game: the skier, the ragdoll and the race clock wait.
            if (hud.Paused) return;
            if (Input is DeviceSkiInput device && TouchSkiInput.Present)
            {
                device.Touch.Touch.Airborne = !Session.S.Grounded && !Session.WipedOut;
                Session.Controls.Buffer = SkiControls.PhoneBuffer;
            }
            var held = Input.Held();
            Session.Frame(dt, held, Chase.Angle, Chase.Cam.Orbit);
            jump.Frame(Session, Chase);
            taps.Step(dt, Session);
            Ragdoll.Frame(dt);
            Race.Step(dt, Session.S.P.X * Units.Metre, Session.S.P.Z * Units.Metre);
            hudRace.Update();
            rig.Lead = Session.ViewLead();
            Mountain.Resort?.Fold(Session.Gates);
            if (Input is ScriptedSkiInput scripted) scripted.Frame++;
            Frames++;
        }

        /// <summary>How long a fall is watched before a tap stands the skier up (s).</summary>
        public const float DownFor = .5f;
        float downAt;

        void Commands()
        {
            if (Input.Pressed(SkiCommand.Restart)) Session.Restart();
            if (Input.Pressed(SkiCommand.RaceRestart)) RestartRace();
            if (Input.Pressed(SkiCommand.Beacon)) Session.PlantBeacon();
            if (Input.Pressed(SkiCommand.ClearBeacon)) Session.ClearBeacon();
            if (Input.Pressed(SkiCommand.Summit)) Session.Summit();
            // A thumb already on its way down when the skier falls is steering, not asking to stand.
            var stand = Input.Pressed(SkiCommand.StandUp);
            if (!Session.WipedOut) downAt = Time.unscaledTime;
            else if (stand && (!MobileTier.Phone || Time.unscaledTime - downAt > DownFor)) Session.StandUp();
            // M9 shell: the picker keeps the ski with the feel; F opens the feel panel.
            if (Input.Pressed(SkiCommand.Ski1)) hud.PickSki(0);
            if (Input.Pressed(SkiCommand.Ski2)) hud.PickSki(1);
            if (Input.Pressed(SkiCommand.Ski3)) hud.PickSki(2);
            if (Input.Pressed(SkiCommand.Feel)) hud.ToggleFeel();
            if (Input.Pressed(SkiCommand.CameraPanel)) hud.CameraPanel = !hud.CameraPanel;
        }

        void LateUpdate()
        {
            if (!Ready) return;
            using var _ = FollowMarker.Auto();
            var camera = Stage.Camera;
            var dtMs = (FixedDt > 0 ? FixedDt : Time.unscaledDeltaTime) * 1000;
            var wp = Session.ViewPosition();
            Chase.Update(wp, Math.Min(40, Math.Max(1, dtMs)), camera.aspect);
            camera.fieldOfView = (float)Chase.Fov; // the lens; upright, the lens across the width
            camera.nearClipPlane = 0.5f;
            camera.transform.position = SceneUnits.Point(Chase.Eye.X, Chase.Eye.Y, Chase.Eye.Z);
            camera.transform.LookAt(SceneUnits.Point(Chase.Target.X, Chase.Target.Y, Chase.Target.Z));
            if (Chase.PitchDown != 0) camera.transform.Rotate((float)(Chase.PitchDown * 180 / Math.PI), 0, 0, Space.Self);
            if (ShotCamera is { } shot)
            {
                // A capture's own camera (mountain units: eye, then the point looked at).
                camera.transform.position = SceneUnits.Point(shot.eye.X, shot.eye.Y, shot.eye.Z);
                camera.transform.LookAt(SceneUnits.Point(shot.target.X, shot.target.Y, shot.target.Z));
            }
            Mountain.Focus = SceneUnits.Point(wp.X, wp.Y, wp.Z);
            Mountain.Radius = Chase.StreamRadius;
            rig.SetSki(Session.Rider.Ski.Id);
            beaconMark.gameObject.SetActive(Session.Beacon != null);
            if (Session.Beacon is { } b)
                beaconMark.position = SceneUnits.Point(b.X, Session.Ground.SurfaceY(b.X, b.Z), b.Z);
        }

        public void SaveCamera() => SkiPrefs.SaveCamera(Chase.Cam);
    }
}
