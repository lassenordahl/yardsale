using Ski.Sim.Play;
using Ski.Sim.Ride;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>
    /// The placeholder skier: boxes for skis, legs, body and arms and a ball for the head, posed from the rider's frame
    /// (<see cref="SkiSession.BodyFrame"/>): it leans with the edge, folds with the tuck and lies down when wiped out.
    /// Milestone 6 replaces it with the pose-library rig and the painted skis.
    /// </summary>
    public sealed class BoxRig : MonoBehaviour
    {
        Transform body, hips, skiL, skiR;

        public static BoxRig Create()
        {
            var rig = new GameObject("Skier").AddComponent<BoxRig>();
            rig.Build();
            return rig;
        }

        Transform Box(Transform parent, string name, Vector3 size, Vector3 at, Color color, PrimitiveType type = PrimitiveType.Cube)
        {
            var go = SolidMaterials.Primitive(type, color, name, parent);
            go.transform.localScale = size;
            go.transform.localPosition = at;
            return go.transform;
        }

        void Build()
        {
            var jacket = new Color(0.86f, 0.2f, 0.16f);
            var pants = new Color(0.12f, 0.13f, 0.16f);
            var skiColour = new Color(0.95f, 0.55f, 0.1f);
            // The root sits at the ankles (O); skis are SKI_BASE below them.
            skiL = Box(transform, "Ski L", new Vector3(0.1f, 0.025f, 1.79f), new Vector3(-0.12f, -0.1125f, 0), skiColour);
            skiR = Box(transform, "Ski R", new Vector3(0.1f, 0.025f, 1.79f), new Vector3(0.12f, -0.1125f, 0), skiColour);
            hips = new GameObject("Hips").transform;
            hips.SetParent(transform, false);
            Box(hips, "Leg L", new Vector3(0.14f, 0.78f, 0.16f), new Vector3(-0.12f, 0.39f, 0), pants);
            Box(hips, "Leg R", new Vector3(0.14f, 0.78f, 0.16f), new Vector3(0.12f, 0.39f, 0), pants);
            body = new GameObject("Body").transform;
            body.SetParent(hips, false);
            body.localPosition = new Vector3(0, 0.78f, 0);
            Box(body, "Torso", new Vector3(0.38f, 0.6f, 0.24f), new Vector3(0, 0.3f, 0), jacket);
            Box(body, "Arm L", new Vector3(0.1f, 0.55f, 0.1f), new Vector3(-0.26f, 0.3f, 0.08f), jacket);
            Box(body, "Arm R", new Vector3(0.1f, 0.55f, 0.1f), new Vector3(0.26f, 0.3f, 0.08f), jacket);
            Box(body, "Head", new Vector3(0.22f, 0.22f, 0.22f), new Vector3(0, 0.75f, 0), new Color(0.95f, 0.8f, 0.65f), PrimitiveType.Sphere);
        }

        /// <summary>Pose from the session (rider metres, sim frame) into the scene.</summary>
        public void Pose(SkiSession session)
        {
            session.BodyFrame(out var o, out _, out var y, out var z);
            transform.position = SceneUnits.Point(o.X * Ski.Sim.Units.Metre, o.Y * Ski.Sim.Units.Metre, o.Z * Ski.Sim.Units.Metre);
            var up = SceneUnits.Direction(y.X, y.Y, y.Z);
            var forward = SceneUnits.Direction(z.X, z.Y, z.Z);
            transform.rotation = Quaternion.LookRotation(forward, up);
            var s = session.S;
            if (session.WipedOut)
            {
                // Down: lying on the snow beside the skis.
                hips.localRotation = Quaternion.Euler(80, 0, 0);
                hips.localPosition = new Vector3(0, -0.05f, -0.2f);
                return;
            }
            // Lean into the turn with the edge (+ edge is a right turn), fold for the tuck and the crouch.
            var crouch = (float)System.Math.Max(s.Tuck, System.Math.Min(1, s.CrouchTime / 0.32));
            hips.localPosition = new Vector3(0, -0.25f * crouch, 0);
            hips.localRotation = Quaternion.Euler(0, 0, (float)(-s.Edge * 35));
            body.localRotation = Quaternion.Euler(20 + 45 * crouch, 0, 0);
            var splay = (float)(s.Pushing * 12 * System.Math.Sin(s.SkatePhase));
            skiL.localRotation = Quaternion.Euler(0, -splay, 0);
            skiR.localRotation = Quaternion.Euler(0, splay, 0);
        }
    }
}
