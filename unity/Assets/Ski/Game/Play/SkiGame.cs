using System;
using System.Collections;
using System.Collections.Generic;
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
    /// The game in ski mode: reads the input adapter, steps the <see cref="SkiSession"/>, follows the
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
        /// <summary>Everyone's tracks, or null when there are none and none will come.</summary>
        public SharedTracksView Shared { get; private set; }
        /// <summary>Everyone's tracks round the skier are all on the snow, or there are none to wait for.</summary>
        public bool SharedSettled => Shared == null || Shared.Settled;
        /// <summary>A capture shot's fixed camera instead of the chase (eye and target, mountain units), or null.</summary>
        public (Ski.Sim.Ride.V3 eye, Ski.Sim.Ride.V3 target)? ShotCamera;
        public bool Ready { get; private set; }
        public int Frames { get; private set; }

        SkierView rig;
        public RagdollBody Ragdoll { get; private set; }
        Transform beaconMark;
        SkiHud hud;
        public SkiHud Hud => hud; // M9 shell
        /// <summary>The time trial on the race courses, and its clock on the HUD.</summary>
        public RaceClock Race { get; private set; }
        HudRace hudRace;
        /// <summary>What is heard, or null in a silent capture.</summary>
        public SoundView Sound { get; private set; }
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
            Chase = new ChaseCam(SkiPrefs.LoadCamera()) { Hill = Session };
            Session.OnDropped += () => Chase.Snap(Session.WorldPosition());
            rig = SkierView.Create(Session.Body, skiMeshes);
            Ragdoll = RagdollBody.Create(Session, rig);
            Session.OnBeaconChanged += PutUpBeacon;
            PutUpBeacon(Session.Beacon);
            hud = gameObject.AddComponent<SkiHud>();
            hud.Game = this;
            Session.OnNote += hud.Note;
            // Bouncier gates, and a clock from the first gate to the finish line.
            if (Session.Gates != null) Session.Gates.Spring = GateSpring.Bouncy;
            Race = new RaceClock(world.AllCourses, world.AllRuns);
            hudRace = new HudRace(hud.TopLeft, Race, "G", MobileTier.Phone);
            Session.Drop("Summit");
            Sound = SoundView.Create(transform, Session);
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

        /// <summary>The sign that marks the skier's spot, made anew where it is left.</summary>
        void PutUpBeacon(V3? at)
        {
            if (beaconMark != null)
            {
                foreach (var f in beaconMark.GetComponentsInChildren<MeshFilter>(true)) Destroy(f.sharedMesh);
                Destroy(beaconMark.gameObject);
                beaconMark = null;
            }
            if (at is not { } b) return;
            beaconMark = new GameObject("Beacon").transform;
            const double M = Units.Metre;
            var h = Session.Ground.DownhillHeadingAt(b.X, b.Z);
            double dx = Math.Sin(h), dz = Math.Cos(h), x = b.X + dz * Ski.Sim.Paint.BeaconPaint.Aside * M, z = b.Z - dx * Ski.Sim.Paint.BeaconPaint.Aside * M;
            var y = Session.Ground.SurfaceY(x, z);
            var batch = new PaintedMeshes.Batch { Name = "Beacon sign" };
            batch.Add(Ski.Sim.Paint.BeaconPaint.Paint(x, y, z, dx, dz));
            PaintedMeshes.Spawn(beaconMark, PaintedMeshes.Upload(batch));
            NightView.Create(beaconMark, new List<Ski.Sim.Paint.Lamp>(), new List<(double, double, double)> { (x, y + Ski.Sim.Paint.BeaconPaint.Lantern * M, z) }, new List<Ski.Sim.Look.NightLights.Lit>());
        }

        void Update()
        {
            if (!Ready) return;
            var dt = FixedDt > 0 ? FixedDt : Math.Min(0.04, Math.Max(0.001, Time.unscaledDeltaTime));
            using var _ = StepMarker.Auto();
            Commands();
            // The phone's menu (and its settings) stop the game: the skier, the ragdoll and the race clock wait.
            if (hud.Paused) { if (Sound != null) Sound.Frame(dt, Session, Race, true); return; }
            if (Input is DeviceSkiInput device && TouchSkiInput.Present)
                device.Touch.Touch.Airborne = !Session.S.Grounded && !Session.WipedOut;
            var held = Input.Held();
            Session.Frame(dt, held, Chase.Angle, Chase.Cam.Orbit);
            jump.Frame(Session, Chase);
            taps.Step(dt, Session);
            Ragdoll.Frame(dt);
            Race.Step(dt, Session.S.P.X * Units.Metre, Session.S.P.Z * Units.Metre);
            if (Sound != null) Sound.Frame(dt, Session, Race, false);
            hudRace.Update();
            rig.Lead = Session.ViewLead();
            rig.Plant = Session.WipedOut || Session.S.PlantT <= 0 ? 0 : System.Math.Sin(System.Math.PI * (1 - Session.S.PlantT / Rider.PlantFor));
            rig.PlantSide = Session.S.PlantSide;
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
            if (Input.Pressed(SkiCommand.Ski4)) hud.PickSki(3);
            if (Input.Pressed(SkiCommand.Feel)) hud.ToggleFeel();
            if (Input.Pressed(SkiCommand.CameraPanel)) hud.CameraPanel = !hud.CameraPanel;
            if (Input.Pressed(SkiCommand.Sound)) { SoundView.Volume = SoundView.Volume > 0 ? 0 : 1; hud.Note(SoundView.Volume > 0 ? "Sound on" : "Sound off"); }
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
        }

        public void SaveCamera() => SkiPrefs.SaveCamera(Chase.Cam);
    }
}
