using System.Collections.Generic;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.Sim.Play;
using Ski.Sim.Pose;
using Ski.Sim.Ride;
using Unity.Jobs;
using Unity.Profiling;
using UnityEngine;
using SimV = Ski.Sim.Pose.Vec;
using SimQ = Ski.Sim.Pose.Quat;
using Tree = Ski.Sim.World.Tree;

namespace Ski.Game
{
    /// <summary>
    /// The crash ragdoll in PhysX (the Jolt body of skier/physics/body/ and the crash half of mountain/skier.mjs). The
    /// rules — the parts, joints, muscles, seeding, tumble and the snow under the body — are in <see cref="Ragdoll"/>;
    /// this builds them as rigidbodies and ConfigurableJoints, steps them at 1/480 s while the skier is down, and
    /// writes the 17 joints back into the <see cref="SkierBody"/> for the rig to draw.
    ///
    /// The body is built once, in its rest pose (joints keep the frame they were made in), and parked kinematic far
    /// below the mountain between crashes. Scene space is the rider's metres with z mirrored: points (x, y, -z),
    /// rotations (-x, -y, z, w), spins (-x, -y, z).
    /// </summary>
    public sealed class RagdollBody : MonoBehaviour, SkiSession.ICrashBody
    {
        static readonly ProfilerMarker StepMarker = new("Ski.Ragdoll");
        const double M = Units.Metre;
        const int MaxSubsteps = 24;
        const int MaxTrees = 320, MaxBuilt = 400;
        static readonly Vector3 Parked = new(0, -5000, 0);

        SkiSession session;
        SkierView view;
        readonly Rigidbody[] bodies = new Rigidbody[Ragdoll.Count];
        readonly ConfigurableJoint[] joints = new ConfigurableJoint[Ragdoll.Joints.Length];
        readonly FixedJoint[] bindings = new FixedJoint[2];
        readonly bool[] released = new bool[2];
        // What each binding feels, eased over its spring; when it is let go anyway in a yardsale; and what is still in hand.
        readonly double[] strain = new double[2];
        bool yardsale, polesGone, hatGone;
        double downFor;
        readonly List<(BoxCollider box, Vector3 at)> sagged = new();
        readonly Rigidbody[] gear = new Rigidbody[Ragdoll.Yardsale.Length];
        readonly Transform[] gearView = new Transform[Ragdoll.Yardsale.Length];
        readonly Ragdoll.BodyState[] state = new Ragdoll.BodyState[Ragdoll.Count];
        readonly V3[] rigJoints = new V3[Skeleton.JointCount];
        readonly string[] dentKeys = new string[Ragdoll.Count + Ragdoll.Yardsale.Length];

        PhysicsMaterial bodyMat, skiMat, groundMat;
        MeshCollider ground;
        Mesh groundMesh;
        readonly Vector3[] groundVerts = new Vector3[RagdollPatch.N * RagdollPatch.N];
        readonly List<CapsuleCollider> trees = new();
        readonly List<BoxCollider> built = new();
        readonly List<(Tree t, double d2)> nearby = new();

        // The patch the body lies on, and the one being sampled ahead of where it will be needed.
        RagdollPatch live = new(), next = new();
        bool sampling, liveBuilt;
        double blend, simAccum;
        System.Random fling;
        readonly bool trace = Ski.Game.LaunchArgs.Has("-ski-ragdoll-trace");
        int stepsLogged;
        int traceFrame;

        public bool Holding { get; private set; }
        public V3 Pelvis { get; private set; }

        public static RagdollBody Create(SkiSession session, SkierView view)
        {
            var go = new GameObject("Ragdoll");
            var r = go.AddComponent<RagdollBody>();
            r.session = session;
            r.view = view;
            r.Build();
            session.CrashBody = r;
            return r;
        }

        // --- conversions between the rider's frame and the scene ---

        static Vector3 S(SimV v) => new((float)v.X, (float)v.Y, (float)-v.Z);
        static Vector3 Spin(SimV w) => new((float)-w.X, (float)-w.Y, (float)w.Z);
        static Quaternion S(SimQ q) => new((float)-q.X, (float)-q.Y, (float)q.Z, (float)q.W);
        static SimV R(Vector3 v) => new(v.x, v.y, -v.z);
        static SimV RSpin(Vector3 w) => new(-w.x, -w.y, w.z);
        static SimQ R(Quaternion q) => new(-q.x, -q.y, q.z, q.w);

        void Build()
        {
            Physics.simulationMode = SimulationMode.Script;
            bodyMat = new PhysicsMaterial("Ragdoll body") { dynamicFriction = 0.4f, staticFriction = 0.4f, bounciness = 0.05f,
                frictionCombine = PhysicsMaterialCombine.Average, bounceCombine = PhysicsMaterialCombine.Maximum };
            // An attached ski glides along its length; PhysX has no grain to friction, so it glides every way (a
            // departure: the web runs the full snow model on attached skis).
            skiMat = new PhysicsMaterial("Ragdoll ski") { dynamicFriction = 0.08f, staticFriction = 0.1f, bounciness = 0.05f,
                frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Maximum };
            groundMat = new PhysicsMaterial("Ragdoll ground") { dynamicFriction = 0.4f, staticFriction = 0.4f, bounciness = 0.05f,
                frictionCombine = PhysicsMaterialCombine.Average, bounceCombine = PhysicsMaterialCombine.Maximum };

            for (var i = 0; i < Ragdoll.Count; i++)
            {
                var seg = Ragdoll.Segments[i];
                var go = new GameObject("Rag " + seg.Name);
                go.transform.SetParent(transform, false);
                go.transform.SetPositionAndRotation(Parked + S(seg.RestPos), Quaternion.identity);
                Collider c;
                switch (seg.Shape)
                {
                    case Ragdoll.Shape.Box:
                        var box = go.AddComponent<BoxCollider>();
                        box.center = S(seg.At);
                        box.size = new Vector3((float)seg.Size.X * 2, (float)seg.Size.Y * 2, (float)seg.Size.Z * 2);
                        c = box;
                        break;
                    case Ragdoll.Shape.Sphere:
                        var sphere = go.AddComponent<SphereCollider>();
                        sphere.center = S(seg.At);
                        sphere.radius = (float)seg.Size.X;
                        c = sphere;
                        break;
                    default:
                        var cap = go.AddComponent<CapsuleCollider>();
                        cap.center = S(seg.At);
                        cap.radius = (float)seg.Size.X;
                        cap.height = (float)(2 * (seg.Size.Y + seg.Size.X));
                        cap.direction = 1;
                        c = cap;
                        break;
                }
                c.sharedMaterial = seg.IsSki ? skiMat : bodyMat;
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = (float)seg.Mass;
                rb.centerOfMass = S(seg.Com);
                rb.inertiaTensor = new Vector3((float)seg.Inertia.X, (float)seg.Inertia.Y, (float)seg.Inertia.Z);
                rb.inertiaTensorRotation = Quaternion.identity;
                rb.maxAngularVelocity = 40;
                rb.maxLinearVelocity = 80;
                // The body starts where the skier's pose had it, a little into the snow or the trunk it hit. PhysX would
                // push it out at up to 10 m/s, a launch the crash never had (Jolt's recovery is gentler): ease it out.
                rb.maxDepenetrationVelocity = 0.8f;
                rb.solverIterations = 8;
                rb.solverVelocityIterations = 4;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                rb.interpolation = RigidbodyInterpolation.None;
                rb.isKinematic = true;
                bodies[i] = rb;
                dentKeys[i] = seg.Name;
            }
            for (var g = 0; g < Ragdoll.Yardsale.Length; g++) dentKeys[Ragdoll.Count + g] = Ragdoll.Yardsale[g].Name;

            // Jointed neighbours, and attached skis against the body, pass through each other (index.mjs disablePair).
            Ignore(Ragdoll.Pelvis, Ragdoll.Torso);
            Ignore(Ragdoll.Torso, Ragdoll.Head);
            Ignore(Ragdoll.Pelvis, Ragdoll.LThigh);
            Ignore(Ragdoll.Pelvis, Ragdoll.RThigh);
            Ignore(Ragdoll.LThigh, Ragdoll.RThigh);
            Ignore(Ragdoll.Torso, Ragdoll.LUpperArm);
            Ignore(Ragdoll.Torso, Ragdoll.RUpperArm);
            foreach (var o in new[] { Ragdoll.LUpperArm, Ragdoll.RUpperArm })
            {
                Ignore(o, o + 1);
                Ignore(o + 2, o + 3);
                Ignore(o + 3, o + 4);
            }
            SkisTouchBody(false);
            Ignore(Ragdoll.LSki, Ragdoll.RSki, false);

            for (var k = 0; k < Ragdoll.Joints.Length; k++) joints[k] = MakeJoint(Ragdoll.Joints[k]);

            for (var g = 0; g < Ragdoll.Yardsale.Length; g++)
            {
                var def = Ragdoll.Yardsale[g];
                var go = new GameObject("Rag " + def.Name);
                go.transform.SetParent(transform, false);
                go.transform.position = Parked + new Vector3(3 + g, 0, 0);
                var box = go.AddComponent<BoxCollider>();
                box.size = new Vector3((float)def.Half.X * 2, (float)def.Half.Y * 2, (float)def.Half.Z * 2);
                box.sharedMaterial = new PhysicsMaterial(def.Name) { dynamicFriction = 0.5f, staticFriction = 0.5f, bounciness = 0.2f };
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = (float)def.Mass;
                rb.linearDamping = 0.15f;
                rb.angularDamping = 0.4f;
                rb.isKinematic = true;
                gear[g] = rb;
                gearView[g] = view.GearPiece(def.Name, def.Hat, box.size);
                gearView[g].gameObject.SetActive(false);
            }

            var groundGo = new GameObject("Rag ground");
            groundGo.transform.SetParent(transform, false);
            groundMesh = new Mesh { name = "Ragdoll patch" };
            groundMesh.MarkDynamic();
            spareMesh = new Mesh { name = "Ragdoll patch, next" };
            spareMesh.MarkDynamic();
            ground = groundGo.AddComponent<MeshCollider>();
            ground.sharedMaterial = groundMat;
            ground.enabled = false;
            fling = new System.Random(178);
        }

        void Ignore(int a, int b, bool ignore = true)
        {
            foreach (var ca in bodies[a].GetComponents<Collider>())
                foreach (var cb in bodies[b].GetComponents<Collider>())
                    Physics.IgnoreCollision(ca, cb, ignore);
        }

        void SkisTouchBody(bool touch)
        {
            for (var side = 0; side < 2; side++) SkiTouchesBody(side, touch);
        }

        void SkiTouchesBody(int side, bool touch)
        {
            var ski = side == 0 ? Ragdoll.LSki : Ragdoll.RSki;
            for (var i = 0; i < Ragdoll.Count; i++)
                if (!Ragdoll.Segments[i].IsSki) Ignore(ski, i, !touch);
        }

        ConfigurableJoint MakeJoint(Ragdoll.Joint def)
        {
            var j = bodies[def.Child].gameObject.AddComponent<ConfigurableJoint>();
            j.connectedBody = bodies[def.Parent];
            j.autoConfigureConnectedAnchor = false;
            j.anchor = Vector3.zero;
            j.connectedAnchor = S(def.Anchor);
            j.axis = Vector3.right;
            j.secondaryAxis = Vector3.up;
            j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Locked;
            j.angularXMotion = ConfigurableJointMotion.Limited;
            j.angularYMotion = def.Hinge ? ConfigurableJointMotion.Locked : ConfigurableJointMotion.Limited;
            j.angularZMotion = def.Hinge ? ConfigurableJointMotion.Locked : ConfigurableJointMotion.Limited;
            // Mirroring z turns a turn about x the other way: the rider's [min, max] flex is [-max, -min] here.
            j.lowAngularXLimit = new SoftJointLimit { limit = (float)(-def.FlexMax * Mathf.Rad2Deg) };
            j.highAngularXLimit = new SoftJointLimit { limit = (float)(-def.FlexMin * Mathf.Rad2Deg) };
            j.angularYLimit = new SoftJointLimit { limit = (float)(def.Twist * Mathf.Rad2Deg) };
            j.angularZLimit = new SoftJointLimit { limit = (float)(def.SideBend * Mathf.Rad2Deg) };
            j.rotationDriveMode = RotationDriveMode.Slerp;
            j.enableCollision = false;
            j.enablePreprocessing = false;
            j.projectionMode = JointProjectionMode.None;
            return j;
        }

        /// <summary>applyMotorGains and the protective pose: arms forward, chin tucked, a slight curl, going limp at t.</summary>
        void SetMuscles(double t)
        {
            for (var k = 0; k < joints.Length; k++)
            {
                var def = Ragdoll.Joints[k];
                var g = Ragdoll.GainsAt(def.Gain, t);
                joints[k].slerpDrive = new JointDrive { positionSpring = (float)g.K, positionDamper = (float)g.C, maximumForce = (float)g.Cap };
            }
        }

        void SetProtectiveTargets()
        {
            // The drive's target is the parent-to-child turn, inverted, in the joint's frame (the body's own here).
            for (var k = 0; k < joints.Length; k++) joints[k].targetRotation = Quaternion.Inverse(S(Ragdoll.ProtectiveTarget(Ragdoll.Joints[k])));
        }

        // --- the ground (skier.mjs ensurePatch, buildPatch) ---

        /// <summary>Keep a patch sampled ahead of the skier while they ride, a slice a frame.</summary>
        void KeepPatchAhead()
        {
            var ground = session.Ground;
            if (!sampling)
            {
                var s = session.S;
                var at = liveBuilt ? live : null;
                if (at != null && JsMath.Hypot(s.P.X - at.OX / M, s.P.Z - at.OZ / M) < RagdollPatch.RecenterDist) return;
                // Centre it a little ahead, where a crash would carry the skier.
                var vh = JsMath.Hypot(s.V.X, s.V.Z);
                if (vh == 0) vh = 1;
                var lead = System.Math.Min(14, vh);
                next.Begin(ground, (s.P.X + s.V.X / vh * lead) * M, (s.P.Z + s.V.Z / vh * lead) * M);
                sampling = true;
            }
            if (!SampleSlice(1.0)) return;
            // Cooking its collider takes PhysX longer than a frame has: a worker does it, and what stands on it follows a frame at a time.
            if (stage == 0) { FillGround(next, spareMesh); baking = new Bake { Id = spareMesh.GetInstanceID() }.Schedule(); JobHandle.ScheduleBatchedJobs(); stage = 1; return; }
            if (stage == 1) { if (!baking.IsCompleted) return; baking.Complete(); LayGround(); stage = 2; return; }
            if (stage == 2) { PlaceTrees(); stage = 3; return; }
            if (stage == 3) { gathering = (session.Ground.Built as Ski.Sim.World.SolidGrid)?.NearSoon(live.OX, live.OZ, RagdollPatch.Half * M, MaxBuilt); stage = 4; return; }
            if (gathering != null && !gathering.IsCompleted) return;
            PlaceBuilt(gathering?.Result);
            stage = 0;
            sampling = false;
        }
        System.Threading.Tasks.Task<List<Ski.Sim.World.SolidGrid.Cell>> gathering;

        struct Bake : IJob { public int Id; public void Execute() => Physics.BakeMesh(Id, false); }
        JobHandle baking;
        int stage; // of a sampled patch: 0 to be cooked, 1 cooking, 2 its trees to stand, 3 and 4 what is built
        Mesh spareMesh;

        /// <summary>A crash cannot wait: whatever is left of a patch being got ready, now.</summary>
        void Finish()
        {
            if (stage == 1) { baking.Complete(); LayGround(); stage = 2; }
            if (stage == 2) { PlaceTrees(); stage = 3; }
            if (stage >= 3) { PlaceBuilt(); stage = 0; sampling = false; }
        }

        /// <summary>The sampled patch becomes the one under the skier.</summary>
        void LayGround()
        {
            (live, next) = (next, live);
            (groundMesh, spareMesh) = (spareMesh, groundMesh);
            ground.transform.position = new Vector3((float)(live.OX / M), (float)(live.OY / M), (float)(-live.OZ / M));
            ground.sharedMesh = groundMesh;
            ground.enabled = true;
            liveBuilt = true;
        }

        bool SampleSlice(double budgetMs)
        {
            var start = Time.realtimeSinceStartupAsDouble;
            while (!next.Ready && (Time.realtimeSinceStartupAsDouble - start) * 1000 < budgetMs) next.SampleOne(session.Ground);
            return next.Ready;
        }

        void Swap()
        {
            FillGround(next, spareMesh);
            LayGround();
            PlaceTrees();
            PlaceBuilt();
            sampling = false;
        }

        void FillGround(RagdollPatch patch, Mesh mesh)
        {
            const int n = RagdollPatch.N;
            var half = (float)RagdollPatch.Half;
            var step = (float)RagdollPatch.Step;
            for (var iz = 0; iz < n; iz++)
                for (var ix = 0; ix < n; ix++)
                    groundVerts[iz * n + ix] = new Vector3(-half + ix * step, patch.Height[iz * n + ix], -(-half + iz * step));
            if (mesh.vertexCount != groundVerts.Length)
            {
                mesh.Clear();
                mesh.vertices = groundVerts;
                var tris = new int[(n - 1) * (n - 1) * 6];
                var t = 0;
                for (var iz = 0; iz < n - 1; iz++)
                    for (var ix = 0; ix < n - 1; ix++)
                    {
                        int a = iz * n + ix, b = a + 1, c = a + n, d = c + 1;
                        // z is mirrored: rows of growing iz run toward -z, so this winding faces up.
                        tris[t++] = a; tris[t++] = b; tris[t++] = c;
                        tris[t++] = b; tris[t++] = d; tris[t++] = c;
                    }
                mesh.triangles = tris;
            }
            else mesh.vertices = groundVerts;
            mesh.RecalculateBounds();
        }

        void PlaceTrees()
        {
            var g = session.Ground.Groves;
            var pad = RagdollPatch.Half * M + 0.1;
            nearby.Clear();
            if (g != null)
                foreach (var group in g.Map.Values)
                    for (var n = 0; n < group.Length; n++)
                    {
                        ref readonly var t = ref group[n];
                        double dx = t.X - live.OX, dz = t.Z - live.OZ;
                        if (System.Math.Abs(dx) > pad || System.Math.Abs(dz) > pad || t.Debris || t.H < 3.4 * M) continue;
                        nearby.Add((t, dx * dx + dz * dz));
                    }
            if (nearby.Count > MaxTrees)
            {
                nearby.Sort((a, b) => a.d2.CompareTo(b.d2));
                nearby.RemoveRange(MaxTrees, nearby.Count - MaxTrees);
            }
            for (var i = 0; i < System.Math.Max(nearby.Count, trees.Count); i++)
            {
                if (i >= trees.Count)
                {
                    var go = new GameObject("Rag tree");
                    go.transform.SetParent(transform, false);
                    var cap = go.AddComponent<CapsuleCollider>();
                    cap.sharedMaterial = new PhysicsMaterial("Trunk") { dynamicFriction = 0.4f, staticFriction = 0.4f, bounciness = 0.15f };
                    trees.Add(cap);
                }
                var c = trees[i];
                if (i >= nearby.Count) { c.enabled = false; continue; }
                var tr = nearby[i].t;
                var hM = System.Math.Max(2.5, tr.H / M * 0.55);
                var radiusM = System.Math.Min(0.5, System.Math.Max(0.16, tr.H * 0.065 / M));
                var halfH = System.Math.Max(0.8, hM * 0.5 - radiusM);
                c.radius = (float)radiusM;
                c.height = (float)(2 * (halfH + radiusM));
                c.transform.position = new Vector3((float)(tr.X / M), (float)(tr.Y / M + halfH + radiusM * 0.3), (float)(-tr.Z / M));
                c.enabled = true;
            }
        }

        void PlaceBuilt(List<Ski.Sim.World.SolidGrid.Cell> cells = null)
        {
            sagged.Clear(); // they are all put back below
            var grid = session.Ground.Built as Ski.Sim.World.SolidGrid;
            cells ??= grid?.Near(live.OX, live.OZ, RagdollPatch.Half * M, MaxBuilt);
            var count = cells?.Count ?? 0;
            for (var i = 0; i < System.Math.Max(count, built.Count); i++)
            {
                if (i >= built.Count)
                {
                    var go = new GameObject("Rag built");
                    go.transform.SetParent(transform, false);
                    var b = go.AddComponent<BoxCollider>();
                    b.sharedMaterial = new PhysicsMaterial("Built") { dynamicFriction = 0.5f, staticFriction = 0.5f, bounciness = 0.1f };
                    built.Add(b);
                }
                var box = built[i];
                if (i >= count) { box.enabled = false; continue; }
                var c = cells[i];
                var half = grid.Size / M / 2;
                double lo = c.Lo / M - 0.5, hi = c.Hi / M;
                box.size = new Vector3((float)(half * 2), (float)System.Math.Max(0.2, hi - lo), (float)(half * 2));
                box.transform.position = new Vector3((float)(c.X / M), (float)((lo + hi) / 2), (float)(-c.Z / M));
                box.enabled = true;
            }
        }

        // --- the crash ---

        /// <summary>The game's frame, after the session's: hand a crash to the ragdoll, step it, or keep the ground ready.</summary>
        public void Frame(double dt)
        {
            using var _ = StepMarker.Auto();
            if (!session.WipedOut)
            {
                if (Holding) End();
                KeepPatchAhead();
                return;
            }
            if (!Holding)
            {
                // skier.mjs 'falling': the ground under the crash must be there first.
                Finish();
                var p = session.S.P;
                if (!(liveBuilt && live.Holds(p.X, p.Z, 8)))
                {
                    if (!sampling || !(JsMath.Hypot(p.X - next.OX / M, p.Z - next.OZ / M) < RagdollPatch.Half - 8))
                    {
                        next.Begin(session.Ground, p.X * M, p.Z * M);
                        sampling = true;
                    }
                    if (!SampleSlice(1e9)) return;
                    Swap();
                }
                Begin();
            }
            Step(dt);
        }

        void Begin()
        {
            var crash = session.Crash;
            Ragdoll.Seed(session.Body.Joints, session.S, crash, session.Rider.Feel.Tumble, state);
            Physics.gravity = new Vector3(0, (float)-session.Rider.Feel.RagdollGravity, 0);
            for (var i = 0; i < Ragdoll.Count; i++)
            {
                var rb = bodies[i];
                rb.isKinematic = false;
                var pos = S(state[i].Pos);
                var rot = S(state[i].Rot);
                rb.transform.SetPositionAndRotation(pos, rot);
                rb.position = pos;
                rb.rotation = rot;
                rb.linearVelocity = S(state[i].Vel);
                rb.angularVelocity = Spin(state[i].AngVel);
            }
            if (trace)
                for (var k = 0; k < joints.Length; k++)
                {
                    var def = Ragdoll.Joints[k];
                    var q = Quaternion.Inverse(bodies[def.Parent].rotation) * bodies[def.Child].rotation;
                    var e = q.eulerAngles;
                    float W(float a) => a > 180 ? a - 360 : a;
                    Debug.Log($"[Ski] Ragdoll joint {Ragdoll.Segments[def.Child].Name}: rel ({W(e.x):0}, {W(e.y):0}, {W(e.z):0}) deg, x limits [{joints[k].lowAngularXLimit.limit:0}, {joints[k].highAngularXLimit.limit:0}], y ±{joints[k].angularYLimit.limit:0}, z ±{joints[k].angularZLimit.limit:0}, hinge {def.Hinge}");
                }
            softT = 0;
            SoftLimits(0);
            if (trace) Debug.Log($"[Ski] Ragdoll seed: pelvis v {bodies[Ragdoll.Pelvis].linearVelocity}, w {bodies[Ragdoll.Pelvis].angularVelocity}, rider v ({session.S.V.X:0.00}, {session.S.V.Y:0.00}, {session.S.V.Z:0.00}), reason {session.Crash?.Reason}");
            Physics.SyncTransforms();
            // The bindings hold the skis where the boots have them now, until they are let go (Bindings).
            for (var side = 0; side < 2; side++)
            {
                released[side] = false;
                var ski = bodies[side == 0 ? Ragdoll.LSki : Ragdoll.RSki];
                bindings[side] = ski.gameObject.AddComponent<FixedJoint>();
                bindings[side].connectedBody = bodies[side == 0 ? Ragdoll.LFoot : Ragdoll.RFoot];
                bindings[side].enableCollision = false;
            }
            SkisTouchBody(false);
            Ignore(Ragdoll.LSki, Ragdoll.RSki, false);
            blend = 0;
            SetMuscles(0);
            SetProtectiveTargets();
            simAccum = 0;

            yardsale = crash != null && crash.Yardsale;
            strain[0] = strain[1] = 0;
            polesGone = hatGone = false;
            downFor = 0;
            view.ShowGear(true, true);
            view.SkisFree = true;
            if (Ragdoll.Trips(crash)) Sag();
            Holding = true;
            ReadBack();
        }

        /// <summary>A fence gives under a body: where it was hit it sags to the shin, so the skier goes over it and not back off it.</summary>
        void Sag()
        {
            var p = session.S.P;
            foreach (var box in built)
            {
                if (!box.enabled) continue;
                var at = box.transform.position;
                if (JsMath.Hypot(at.x - p.X, -at.z - p.Z) > 2.2) continue;
                var top = at.y + box.size.y / 2 - (p.Y + 0.3);
                if (top <= 0 || top > Ragdoll.Chest) continue;
                sagged.Add((box, at));
                box.transform.position = at - new Vector3(0, (float)top, 0);
            }
            Physics.SyncTransforms();
        }

        /// <summary>The gear in hand flies on from where it is: the poles (g 0, 1) or the hat (2).</summary>
        void Loose(int g)
        {
            var J = session.Body.Joints;
            var up = Dir(J[Skeleton.Neck], J[Skeleton.Pelvis]);
            var arm = g == 0 ? Ragdoll.LForeArm : g == 1 ? Ragdoll.RForeArm : Ragdoll.Head;
            var at = g == 2 ? V(J[Skeleton.HeadJ]) + Dir(J[Skeleton.HeadJ], J[Skeleton.Neck]) * 0.14 : V(J[g == 0 ? Skeleton.LWrist : Skeleton.RWrist]) - up * 0.5;
            var rb = gear[g];
            rb.isKinematic = false;
            var rot = bodies[arm].rotation;
            rb.transform.SetPositionAndRotation(S(at), rot);
            rb.position = S(at);
            rb.rotation = rot;
            // As fast as the hand or the head it leaves, with a little of its own.
            rb.linearVelocity = bodies[arm].linearVelocity * 0.9f + S(Fling(g == 2 ? 1.6 : 1.8));
            rb.angularVelocity = bodies[arm].angularVelocity * 0.6f + Spin(new SimV(Rand(8), Rand(6), Rand(8)));
            gearView[g].gameObject.SetActive(true);
        }

        /// <summary>
        /// The bindings, as real ones: each lets its ski go when the boot twists, leans or pulls on it harder than it is set
        /// for, and the ski flies on with what it had, brake down. The poles go with the first ski lost at speed, the hat at
        /// a hard knock on the head or in a yardsale, where everything comes off within the first tumble.
        /// </summary>
        void Bindings(double dt)
        {
            downFor += dt;
            if (downFor < 0.015) return; // the first steps settle the pose onto the joints
            var speed = bodies[Ragdoll.Pelvis].linearVelocity.magnitude;
            for (var side = 0; side < 2; side++)
            {
                if (released[side]) continue;
                var j = bindings[side];
                var now = System.Math.Min(4, Ragdoll.Strain(j.currentTorque.magnitude, j.currentForce.magnitude, yardsale));
                strain[side] += (now - strain[side]) * System.Math.Min(1, dt / Ragdoll.ReleaseHold);
                if (strain[side] < 1 && !(yardsale && downFor > 0.35 + 0.25 * side)) continue;
                Release(side);
                var ski = bodies[side == 0 ? Ragdoll.LSki : Ragdoll.RSki];
                ski.linearVelocity += ski.transform.up * 1.4f; // the heel piece kicks it off
                ski.angularVelocity += Spin(new SimV(Rand(5), Rand(7), Rand(5)));
                if (trace) Debug.Log($"[Ski] Ragdoll binding: {(side == 0 ? "left" : "right")} ski off at {downFor:0.000} s, strain {strain[side]:0.0}, going {speed:0.0} m/s");
                if (!polesGone && speed > 5)
                {
                    polesGone = true;
                    Loose(0);
                    Loose(1);
                    view.ShowGear(false, !hatGone);
                }
            }
            var head = bodies[Ragdoll.Head].linearVelocity;
            if (!hatGone && downFor > 0.03 && ((head - headWas).magnitude > (yardsale ? 1.2f : 3.5f) || (yardsale && downFor > 0.7)))
            {
                hatGone = true;
                Loose(2);
                view.ShowGear(!polesGone, false);
            }
        }

        Vector3 headWas;

        static SimV V(V3 a) => new(a.X, a.Y, a.Z);
        static SimV Dir(V3 a, V3 b) => (V(a) - V(b)).Normalized;
        double Rand(double k) => (fling.NextDouble() - 0.5) * k;
        SimV Fling(double k) => new(Rand(k), fling.NextDouble() * k * 0.8 + 1, Rand(k));

        void Release(int side)
        {
            if (released[side]) return;
            released[side] = true;
            if (bindings[side] != null) Destroy(bindings[side]);
            bindings[side] = null;
            var ski = bodies[side == 0 ? Ragdoll.LSki : Ragdoll.RSki];
            foreach (var c in ski.GetComponents<Collider>()) c.sharedMaterial = groundMat; // the ski brake
            SkiTouchesBody(side, true);
            Ignore(Ragdoll.LSki, Ragdoll.RSki, false);
        }

        void End()
        {
            Holding = false;
            foreach (var (box, at) in sagged) box.transform.position = at;
            sagged.Clear();
            for (var side = 0; side < 2; side++)
            {
                if (bindings[side] != null) DestroyImmediate(bindings[side]);
                bindings[side] = null;
                foreach (var c in bodies[side == 0 ? Ragdoll.LSki : Ragdoll.RSki].GetComponents<Collider>()) c.sharedMaterial = skiMat;
            }
            // Park in the rest pose, so the joints sit where they were made.
            for (var i = 0; i < Ragdoll.Count; i++)
            {
                var rb = bodies[i];
                rb.linearVelocity = rb.angularVelocity = Vector3.zero;
                rb.isKinematic = true;
                var at = Parked + S(Ragdoll.Segments[i].RestPos);
                rb.transform.SetPositionAndRotation(at, Quaternion.identity);
                rb.position = at;
                rb.rotation = Quaternion.identity;
            }
            for (var g = 0; g < gear.Length; g++)
            {
                gear[g].isKinematic = true;
                gear[g].transform.position = Parked + new Vector3(3 + g, 0, 0);
                gearView[g].gameObject.SetActive(false);
            }
            Physics.SyncTransforms();
            view.SkisFree = false;
            view.ShowGear(true, true);
        }

        void Step(double dt)
        {
            simAccum += System.Math.Min(dt, 0.05);
            var n = 0;
            while (simAccum >= Ragdoll.DtSub && n++ < MaxSubsteps)
            {
                Substep(Ragdoll.DtSub);
                simAccum -= Ragdoll.DtSub;
            }
            if (n >= MaxSubsteps) simAccum = 0;
            Tumble(dt);
            ReadBack();
            if (trace && (traceFrame++ % 6) == 0)
            {
                var pv = bodies[Ragdoll.Pelvis];
                var gy = session.Ground.SurfaceY(Pelvis.X, Pelvis.Z) / M;
                Debug.Log($"[Ski] Ragdoll t {traceFrame}: above {Pelvis.Y / M - gy:0.00} m, patch base {live.OY / M + live.HeightAt(Pelvis.X / M - live.OX / M, Pelvis.Z / M - live.OZ / M) - gy:0.00}, v {pv.linearVelocity}, w {pv.angularVelocity.magnitude:0.0}");
            }
            Stamp();
            // The body has rolled toward the edge of its ground: sample fresh ground around it, a slice a frame.
            var p = bodies[Ragdoll.Pelvis].position;
            if (JsMath.Hypot(p.x - live.OX / M, -p.z - live.OZ / M) > RagdollPatch.Half - 14)
            {
                if (!sampling) { next.Begin(session.Ground, p.x * M, -p.z * M); sampling = true; }
                if (SampleSlice(4)) Swap();
            }
        }

        /// <summary>
        /// The skier's pose is not the ragdoll's: knees and elbows come in bent a little off their one axis, a hip past its
        /// side limit. Hard limits snap them back in the first step and the legs, straightening, throw the body into the
        /// air (Jolt's softer correction never did); hard limits put back later snap whatever is left. So the limits are
        /// springs, sized by each part's own inertia, that start gentle and stiffen over <see cref="StiffenFor"/> s to
        /// near-hard, and stay that way: a knee keeps to its one axis and its range, and is never yanked there.
        /// </summary>
        void SoftLimits(double t)
        {
            // Critically damped, turning back at w rad/s: from 25 (about a tenth of a second) to 90.
            var w = (float)(25 + (90 - 25) * System.Math.Min(1, t / StiffenFor));
            for (var k = 0; k < joints.Length; k++)
            {
                var def = Ragdoll.Joints[k];
                var j = joints[k];
                var inertia = Ragdoll.Segments[def.Child].Inertia;
                var i = (float)System.Math.Max(inertia.X, System.Math.Max(inertia.Y, inertia.Z));
                var spring = new SoftJointLimitSpring { spring = i * w * w, damper = 2 * i * w };
                j.angularXLimitSpring = spring;
                j.angularYZLimitSpring = spring;
                if (def.Hinge) j.angularYMotion = j.angularZMotion = ConfigurableJointMotion.Limited;
            }
        }

        const double StiffenFor = 0.4;
        double softT = double.MaxValue;

        void Substep(double dt)
        {
            if (softT < StiffenFor)
            {
                softT += dt;
                SoftLimits(softT);
            }
            if (blend < 1)
            {
                blend = System.Math.Min(1, blend + dt / 0.06);
                SetMuscles(blend);
            }
            var torsoSpeed = bodies[Ragdoll.Torso].linearVelocity.magnitude;
            var mu = (float)Ragdoll.ClothingFriction(torsoSpeed);
            groundMat.dynamicFriction = groundMat.staticFriction = mu;
            double ox = live.OX / M, oy = live.OY / M, oz = live.OZ / M;
            for (var i = 0; i < Ragdoll.Count; i++)
            {
                var seg = Ragdoll.Segments[i];
                var rb = bodies[i];
                var vel = R(rb.linearVelocity);
                var drag = Ragdoll.Drag(seg, vel);
                // The soft layer: bearing and plough on the body, and on skis that have come off.
                var side = seg.Side > 0 ? 0 : 1;
                if (!seg.IsSki || released[side])
                {
                    var c = R(rb.worldCenterOfMass);
                    double lx = c.X - ox, lz = c.Z - oz;
                    var snow = live.SnowAt(lx, lz);
                    if (snow.Soft)
                    {
                        var attachedFoot = (i == Ragdoll.LFoot || i == Ragdoll.RFoot) && !released[side];
                        drag += Ragdoll.BodyInSnow(snow, oy + live.HeightAt(lx, lz), live.NormalAt(lx, lz), c, vel, seg.DragArea, attachedFoot, seg.Mass, dt);
                    }
                }
                // Open water (playtest 2): the patch's bottom is under it, and the water slows the body as it goes in.
                {
                    var c = R(rb.worldCenterOfMass);
                    var wy = live.WaterAt(c.X - ox, c.Z - oz);
                    if (!double.IsNaN(wy)) drag += Ragdoll.InWater(oy + wy - c.Y, vel, seg.Mass, session.Rider.Feel.RagdollGravity);
                }
                if (drag.LengthSq > 0) rb.AddForce(S(drag), ForceMode.Force);
            }
            headWas = bodies[Ragdoll.Head].linearVelocity;
            Physics.Simulate((float)dt);
            Bindings(dt);
            if (trace && stepsLogged++ < 8) Debug.Log($"[Ski] Ragdoll substep: pelvis v {bodies[Ragdoll.Pelvis].linearVelocity}, torso v {bodies[Ragdoll.Torso].linearVelocity}");
        }

        void Tumble(double dt)
        {
            var pelvis = bodies[Ragdoll.Pelvis];
            var c = R(pelvis.position);
            var groundY = session.Ground.SurfaceY(c.X * M, c.Z * M) / M;
            var dw = Ragdoll.TumbleKick(c, R(pelvis.linearVelocity), RSpin(pelvis.angularVelocity), groundY, dt, session.Rider.Feel.Tumble, session.Crash?.Reason == "water");
            if (dw.LengthSq == 0) return;
            var w = Spin(dw);
            var pc = pelvis.position;
            foreach (var rb in bodies)
            {
                rb.linearVelocity += Vector3.Cross(w, rb.position - pc);
                rb.angularVelocity += w;
            }
        }

        void ReadBack()
        {
            for (var i = 0; i < Ragdoll.Count; i++)
            {
                state[i].Pos = R(bodies[i].position);
                state[i].Rot = R(bodies[i].rotation);
            }
            Ragdoll.RigJoints(state, rigJoints);
            System.Array.Copy(rigJoints, session.Body.Joints, rigJoints.Length);
            var p = state[Ragdoll.Pelvis].Pos;
            Pelvis = new V3(p.X * M, p.Y * M, p.Z * M);
            for (var side = 0; side < 2; side++)
            {
                var s = state[side == 0 ? Ragdoll.LSki : Ragdoll.RSki];
                var ahead = s.Rot.Rotate(SimV.UnitZ);
                var up = s.Rot.Rotate(SimV.UnitY);
                view.PlaceSki(side, new V3(s.Pos.X, s.Pos.Y, s.Pos.Z), new V3(ahead.X, ahead.Y, ahead.Z), new V3(up.X, up.Y, up.Z));
            }
            for (var g = 0; g < gear.Length; g++)
                if (gearView[g].gameObject.activeSelf) gearView[g].SetPositionAndRotation(gear[g].position, gear[g].rotation);
        }

        /// <summary>stampRagdoll: each part pressed into the snow where it touches.</summary>
        void Stamp()
        {
            var field = session.Snowfield;
            field.Recenter(Pelvis.X, Pelvis.Z);
            foreach (var (seg, radius) in Ragdoll.Dents) Dent(dentKeys[seg], bodies[seg], radius);
            Dent(dentKeys[Ragdoll.LSki], bodies[Ragdoll.LSki], released[0] ? 0.16 : 0.1);
            Dent(dentKeys[Ragdoll.RSki], bodies[Ragdoll.RSki], released[1] ? 0.16 : 0.1);
            for (var g = 0; g < gear.Length; g++)
                if (!gear[g].isKinematic) Dent(dentKeys[Ragdoll.Count + g], gear[g], Ragdoll.Yardsale[g].Radius);
        }

        void Dent(string key, Rigidbody body, double radiusM)
        {
            var c = body.worldCenterOfMass;
            double mx = c.x * M, mz = -c.z * M;
            // Gone into open water: nothing to dent.
            if (session.Ground.WaterAt(mx, mz, out _) == Ski.Sim.World.Ponds.Water.Open) return;
            var depthM = (session.Ground.SurfaceY(mx, mz) - c.y * M) / M + radiusM;
            session.Snowfield.StampBody(key, mx, mz, radiusM * 1.1, System.Math.Min(depthM, radiusM * 1.6), depthM > 0.01);
            var spray = session.Spray;
            if (depthM > 0.03 && spray != null)
            {
                var v = body.linearVelocity;
                var sp = JsMath.Hypot(v.x, v.z);
                if (sp > 2.5 && spray.Rng.Next() < 0.25)
                    spray.Emit(mx, session.Ground.SurfaceY(mx, mz) + 0.004, mz, v.x * 0.25 * M, (0.6 + sp * 0.08) * M, -v.z * 0.25 * M, 2, 2.4, 1,
                        session.Ground.SnowAtMountain(mx, mz).Depth > 0.2 ? Ski.Sim.Look.SprayLook.Plume : Ski.Sim.Look.SprayLook.Edge);
            }
        }
    }
}
