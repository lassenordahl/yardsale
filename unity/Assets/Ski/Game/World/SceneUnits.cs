using Ski.Sim;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>Vector3 views of <see cref="Units"/>; every formula lives there.</summary>
    public static class SceneUnits
    {
        public static Vector3 Point(double x, double y, double z) => new(Units.SceneX(x), Units.SceneY(y), Units.SceneZ(z));
        public static Vector3 Direction(double x, double y, double z) => new((float)x, (float)y, Units.SceneDirZ(z));
        public static (double x, double y, double z) ToSim(Vector3 p) => (Units.FromSceneX(p.x), Units.FromSceneY(p.y), Units.FromSceneZ(p.z));
    }
}
