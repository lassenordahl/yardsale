using System.Collections.Generic;
using Ski.Sim;
using Ski.Sim.Play;
using Ski.Sim.Pose;
using Ski.Sim.Ride;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>
    /// The skier drawn (skier/rig.mjs createSkier, in segments mode, with mountain/skier.mjs's painted skis): a rounded
    /// box per bone, boxes on the elbows and knees, boots, poles and a hat, each placed from the joints the
    /// <see cref="SkierBody"/> stood on the mountain, all painted with the toon paint (skier/paint.mjs).
    /// Joints are rider metres in the sim frame; the scene is metres with z mirrored, so each part's rotation is the
    /// rig's basis seen through that mirror.
    /// </summary>
    public sealed class SkierView : MonoBehaviour
    {
        const double M = Units.Metre;
        const float Round = 0.25f;

        // rig.mjs LIMBS: from joint, to joint, width, depth, colour. Shaped since playtest 14: each narrows toward its far end (t).
        static readonly (int a, int b, float w, float d, string c, float t)[] Limbs =
        {
            (Skeleton.LShoulder, Skeleton.LElbow, 0.13f, 0.13f, "jacket", .82f), (Skeleton.RShoulder, Skeleton.RElbow, 0.13f, 0.13f, "jacket", .82f),
            (Skeleton.LElbow, Skeleton.LWrist, 0.108f, 0.108f, "jacket", .8f), (Skeleton.RElbow, Skeleton.RWrist, 0.108f, 0.108f, "jacket", .8f),
            (Skeleton.LHip, Skeleton.LKnee, 0.19f, 0.2f, "pants", .76f), (Skeleton.RHip, Skeleton.RKnee, 0.19f, 0.2f, "pants", .76f),
            (Skeleton.LKnee, Skeleton.LAnkle, 0.14f, 0.15f, "pants", 1.1f), (Skeleton.RKnee, Skeleton.RAnkle, 0.14f, 0.15f, "pants", 1.1f),
        };
        // rig.mjs JOINTS: the joint, the joint above it, size, colour. The web marks left and right in yellow; here they are the sleeve
        // and the trouser going round the bend, and a glove on each hand.
        static readonly (int j, int above, float size, string c)[] JointBoxes =
        {
            (Skeleton.LElbow, Skeleton.LShoulder, 0.112f, "jacket"), (Skeleton.RElbow, Skeleton.RShoulder, 0.112f, "jacket"),
            (Skeleton.LKnee, Skeleton.LHip, 0.155f, "pants"), (Skeleton.RKnee, Skeleton.RHip, 0.155f, "pants"),
            (Skeleton.LWrist, Skeleton.LElbow, 0.11f, "boot"), (Skeleton.RWrist, Skeleton.RElbow, 0.11f, "boot"),
        };
        const double FootBack = 0.08, FootAhead = 0.22, FootWidth = 0.11, FootHeight = 0.1, SkiThick = 0.025, PoleLength = 1.15, PoleThick = 0.02;
        static readonly double[] SkiBand = { 0, 96 / 320.0, 96 / 320.0, 192 / 320.0, 192 / 320.0, 288 / 320.0 };
        const double SkiSide = (3 * 96 + 16) / 320.0;

        sealed class Part
        {
            public Transform T;
            public MeshFilter F;
            public float W, L, D, Taper = 1;
            public bool Sized;
        }

        SkierBody body;
        readonly Dictionary<string, Material> paints = new();
        readonly Dictionary<string, (Mesh l, Mesh r, Material m)> skiArt = new();
        Part torso, hips, head, hat;
        readonly Part[] limbs = new Part[8], joints = new Part[6], feet = new Part[2], poles = new Part[2];
        Transform skiL, skiR;
        MeshFilter skiLF, skiRF;
        MeshRenderer skiLR, skiRR;
        string skiShown;

        public static SkierView Create(SkierBody body, Dictionary<string, SkiMesh> skiMeshes)
        {
            var view = new GameObject("Skier").AddComponent<SkierView>();
            view.body = body;
            view.Build(skiMeshes);
            return view;
        }

        Material Paint(string colour)
        {
            if (paints.TryGetValue(colour, out var m)) return m;
            m = new Material(Resources.Load<Shader>("Shaders/Toon")) { name = "Skier " + colour, enableInstancing = true, renderQueue = SkierShadowView.FigureQueue };
            m.mainTexture = Resources.Load<Texture2D>("Textures/Skier/paint-" + colour);
            return paints[colour] = m;
        }

        Part Make(string name, string colour)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var f = go.AddComponent<MeshFilter>();
            go.AddComponent<MeshRenderer>().sharedMaterial = Paint(colour);
            return new Part { T = go.transform, F = f };
        }

        void Build(Dictionary<string, SkiMesh> skiMeshes)
        {
            torso = Make("Torso", "jacket");
            hips = Make("Hips", "pants");
            torso.Taper = 1.38f;
            hips.Taper = .9f;
            head = Make("Head", "helmet");
            for (var i = 0; i < Limbs.Length; i++) { limbs[i] = Make("Limb " + i, Limbs[i].c); limbs[i].Taper = Limbs[i].t; }
            for (var i = 0; i < JointBoxes.Length; i++) joints[i] = Make("Joint " + i, JointBoxes[i].c);
            feet[0] = Make("Boot L", "boot");
            feet[1] = Make("Boot R", "boot");
            poles[0] = Make("Pole L", "pole");
            poles[1] = Make("Pole R", "pole");
            hat = Make("Hat", "hat");
            foreach (var pair in skiMeshes)
            {
                var m = new Material(Resources.Load<Shader>("Shaders/Toon")) { name = "Ski " + pair.Key, renderQueue = SkierShadowView.FigureQueue };
                m.mainTexture = Resources.Load<Texture2D>("Textures/Skier/ski-" + pair.Key);
                skiArt[pair.Key] = (SkiMeshWithArt(pair.Value, 0, pair.Key), SkiMeshWithArt(pair.Value, 1, pair.Key), m);
            }
            (skiL, skiLF, skiLR) = SkiObject("Ski L");
            (skiR, skiRF, skiRR) = SkiObject("Ski R");
        }

        (Transform, MeshFilter, MeshRenderer) SkiObject(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            return (go.transform, go.AddComponent<MeshFilter>(), go.AddComponent<MeshRenderer>());
        }

        /// <summary>paint.mjs skiWithArt: the ski mesh with texture coordinates for one side, mirrored into the scene.</summary>
        static Mesh SkiMeshWithArt(SkiMesh s, int side, string id)
        {
            var n = s.Positions.Length / 3;
            var verts = new Vector3[n];
            var norms = new Vector3[n];
            var uv = new Vector2[n];
            const double inset = 0.004;
            for (var i = 0; i < n; i++)
            {
                float x = s.Positions[3 * i], y = s.Positions[3 * i + 1], z = s.Positions[3 * i + 2];
                verts[i] = new Vector3(x, y, -z);
                norms[i] = new Vector3(s.Normals[3 * i], s.Normals[3 * i + 1], -s.Normals[3 * i + 2]);
                var u = (x - s.MinX) / (s.MaxX - s.MinX);
                var across = (z - s.MinZ) / (s.MaxZ - s.MinZ);
                var ny = s.Normals[3 * i + 1];
                double v;
                if (ny > 0.5) v = SkiBand[side * 2] + inset + across * (SkiBand[side * 2 + 1] - SkiBand[side * 2] - 2 * inset);
                else if (ny < -0.5) v = SkiBand[4] + inset + across * (SkiBand[5] - SkiBand[4] - 2 * inset);
                else v = SkiSide;
                // The canvas is laid out with v down the picture (flipY off); a Unity texture's v runs up it.
                uv[i] = new Vector2((float)System.Math.Min(0.998, System.Math.Max(0.002, u)), (float)(1 - v));
            }
            // three winds front faces anticlockwise, Unity clockwise; mirroring z turns one into the other, so the indices stay.
            var tris = s.Indices;
            var mesh = new Mesh { name = $"Ski {id} {(side == 0 ? "L" : "R")}", vertices = verts, normals = norms, uv = uv, triangles = tris };
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        /// <summary>Metres to carry the whole figure on by (the session's view lead), set each frame before it is drawn.</summary>
        public V3 Lead;

        Vector3 P(V3 v) => SceneUnits.Point((v.X + Lead.X) * M, (v.Y + Lead.Y) * M, (v.Z + Lead.Z) * M);
        static Vector3 D(V3 v) => SceneUnits.Direction(v.X, v.Y, v.Z);
        static V3 Sub(V3 a, V3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        static V3 Add(V3 a, V3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        static V3 Scale(V3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);
        static V3 AddScaled(V3 a, V3 b, double s) => new(a.X + b.X * s, a.Y + b.Y * s, a.Z + b.Z * s);
        static V3 Norm(V3 a) { var l = System.Math.Sqrt(a.X * a.X + a.Y * a.Y + a.Z * a.Z); if (l == 0) l = 1; return Scale(a, 1 / l); }

        /// <summary>rig.mjs place: a box from `from` to `to` (its y), x leaning toward `across`.</summary>
        void Place(Part part, V3 from, V3 to, double width, double depth, V3 across)
        {
            var y = Sub(to, from);
            var length = System.Math.Sqrt(V3.Dot(y, y));
            if (length == 0) length = 1e-4;
            y = Scale(y, 1 / length);
            var x = AddScaled(across, y, -V3.Dot(across, y));
            if (V3.Dot(x, x) < 1e-6) x = AddScaled(new V3(0, 0, 1), y, -y.Z);
            x = Norm(x);
            var z = V3.Cross(x, y);
            if (!part.Sized)
            {
                part.W = (float)width; part.L = (float)length; part.D = (float)depth;
                part.F.sharedMesh = RoundedBox.Get(part.W, part.L, part.D, 3, Round * Mathf.Min(part.W, Mathf.Min(part.L, part.D)), part.Taper);
                part.Sized = true;
            }
            part.T.SetPositionAndRotation(P(Scale(Add(from, to), 0.5)), Quaternion.LookRotation(-D(z), D(y)));
            part.T.localScale = new Vector3((float)(width / part.W), (float)(length / part.L), (float)(depth / part.D));
        }

        void LateUpdate()
        {
            if (body == null || !body.Posed) return;
            Pose(body.Joints);
        }

        public void SetSki(string id)
        {
            if (id == skiShown || !skiArt.TryGetValue(id, out var art)) return;
            skiShown = id;
            skiLF.sharedMesh = art.l;
            skiRF.sharedMesh = art.r;
            skiLR.sharedMaterial = skiRR.sharedMaterial = art.m;
        }

        /// <summary>rig.pose(joints, {settled: true}) and placeSkisFromJoints.</summary>
        public void Pose(V3[] J)
        {
            var shoulders = Sub(J[Skeleton.RShoulder], J[Skeleton.LShoulder]);
            var hipsAxis = Sub(J[Skeleton.RHip], J[Skeleton.LHip]);
            V3 pelvis = J[Skeleton.Pelvis], neck = J[Skeleton.Neck];
            var up = Norm(Sub(neck, pelvis));
            Place(torso, AddScaled(pelvis, up, 0.04), AddScaled(neck, up, 0.03), 0.31, 0.19, shoulders);
            Place(hips, AddScaled(pelvis, up, -0.08), AddScaled(pelvis, up, 0.09), 0.34, 0.22, hipsAxis);
            var h = J[Skeleton.HeadJ];
            var headUp = Norm(Sub(h, neck));
            Place(head, AddScaled(h, headUp, -0.12), AddScaled(h, headUp, 0.12), 0.22, 0.24, shoulders);
            Place(hat, AddScaled(h, headUp, 0.07), AddScaled(h, headUp, 0.2), 0.25, 0.27, shoulders);
            for (var i = 0; i < Limbs.Length; i++) Place(limbs[i], J[Limbs[i].a], J[Limbs[i].b], Limbs[i].w, Limbs[i].d, shoulders);
            for (var i = 0; i < JointBoxes.Length; i++)
            {
                var (j, above, size, _) = JointBoxes[i];
                var c = J[j];
                var along = Norm(Sub(c, J[above]));
                Place(joints[i], AddScaled(c, along, -size / 2), AddScaled(c, along, size / 2), size, size, shoulders);
            }
            var down = Norm(Sub(Scale(Add(J[Skeleton.LAnkle], J[Skeleton.RAnkle]), 0.5), neck));
            for (var i = 0; i < 2; i++)
            {
                V3 ankle = J[i == 0 ? Skeleton.LAnkle : Skeleton.RAnkle], knee = J[i == 0 ? Skeleton.LKnee : Skeleton.RKnee];
                var toe = J[i == 0 ? Skeleton.LToe : Skeleton.RToe];
                var ahead = Norm(Sub(toe, ankle));
                var shin = Norm(Sub(knee, ankle));
                shin = Norm(AddScaled(shin, ahead, -V3.Dot(shin, ahead)));
                var side = V3.Cross(ahead, shin);
                var foot = AddScaled(ankle, shin, -0.1 + SkiThick / 2 + FootHeight / 2);
                Place(feet[i], AddScaled(foot, ahead, -FootBack), AddScaled(foot, ahead, FootAhead), FootWidth, FootHeight, side);

                V3 wrist = J[i == 0 ? Skeleton.LWrist : Skeleton.RWrist], elbow = J[i == 0 ? Skeleton.LElbow : Skeleton.RElbow];
                var fore = Norm(Sub(wrist, elbow));
                // Carried swept back along the skier's sides, as they are at speed.
                var dir = Norm(AddScaled(Add(Scale(fore, 0.15), down), ahead, -1.05));
                // Planted: straight down into the snow, a little ahead.
                if (Plant > 0 && (i == 0) == (PlantSide < 0)) dir = Norm(Add(Scale(dir, 1 - Plant), Scale(Norm(AddScaled(new V3(0, -1, 0), ahead, .3)), 1.6 * Plant)));
                Place(poles[i], AddScaled(wrist, dir, -0.08), AddScaled(wrist, dir, PoleLength), PoleThick, PoleThick, shoulders);

                // placeSkisFromJoints: the ski frame is (ahead, shin, right) at the base under the boot.
                var right = V3.Cross(ahead, shin);
                var at = AddScaled(AddScaled(ankle, shin, -SkierBody.SkiBase), ahead, SkierBody.BootAhead);
                if (SkisFree) continue;
                var t = i == 0 ? skiL : skiR;
                t.SetPositionAndRotation(P(at), Quaternion.LookRotation(-D(right), D(shin)));
            }
        }

        /// <summary>While the ragdoll has them, the skis go where its ski bodies are, not under the boots.</summary>
        public bool SkisFree;
        /// <summary>A pole going in for a turn (0..1), and the hand it is in (+1 the skier's right).</summary>
        public double Plant, PlantSide;

        /// <summary>skier.mjs syncRagdoll: a ski at its body (rider metres), pointing along ahead with its top up.</summary>
        public void PlaceSki(int side, V3 at, V3 ahead, V3 up)
        {
            var right = V3.Cross(ahead, up);
            (side == 0 ? skiL : skiR).SetPositionAndRotation(P(at), Quaternion.LookRotation(-D(right), D(up)));
        }

        /// <summary>A loose pole or hat after a yardsale: a painted box the ragdoll moves.</summary>
        public Transform GearPiece(string name, bool isHat, Vector3 size)
        {
            var go = new GameObject("Loose " + name);
            go.AddComponent<MeshFilter>().sharedMesh = RoundedBox.Get(size.x, size.y, size.z, 2, Round * Mathf.Min(size.x, Mathf.Min(size.y, size.z)));
            go.AddComponent<MeshRenderer>().sharedMaterial = Paint(isHat ? "hat" : "pole");
            return go.transform;
        }

        public void ShowGear(bool poles_, bool hat_)
        {
            poles[0].T.gameObject.SetActive(poles_);
            poles[1].T.gameObject.SetActive(poles_);
            hat.T.gameObject.SetActive(hat_);
        }

        public void ShowSkis(bool left, bool right)
        {
            skiL.gameObject.SetActive(left);
            skiR.gameObject.SetActive(right);
        }

        public void ShowBody(bool on)
        {
            foreach (Transform child in transform) child.gameObject.SetActive(on);
        }
    }
}
