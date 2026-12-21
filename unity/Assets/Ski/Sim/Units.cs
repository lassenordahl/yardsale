namespace Ski.Sim
{
    /// <summary>
    /// The one place mountain units meet the Unity scene. The simulation runs in the web game's mountain units
    /// (<c>METRE = 0.075</c>: one metre is 0.075 units), in doubles, in three.js's right-handed frame (y up). The Unity
    /// scene is in metres and left-handed, so z is mirrored: scene = (x, y, -z) / METRE. Headings mirror with it, and
    /// so does triangle winding: reverse every triangle that crosses over (Ski.Game.GroundMeshes.Flip).
    /// Convert here and only here.
    /// </summary>
    public static class Units
    {
        /// <summary>Mountain units per metre (winter.mjs / view.js METRE).</summary>
        public const double Metre = 0.075;

        public static double ToMetres(double units) => units / Metre;
        public static double ToUnits(double metres) => metres * Metre;

        public static float SceneX(double x) => (float)(x / Metre);
        public static float SceneY(double y) => (float)(y / Metre);
        public static float SceneZ(double z) => (float)(-z / Metre);

        public static double FromSceneX(float x) => x * Metre;
        public static double FromSceneY(float y) => y * Metre;
        public static double FromSceneZ(float z) => -z * Metre;

        /// <summary>A direction or normal's z (no scaling, just the mirror).</summary>
        public static float SceneDirZ(double z) => (float)-z;

        /// <summary>A yaw about +y in the sim frame becomes the opposite yaw in the scene (radians).</summary>
        public static double SceneYaw(double yaw) => -yaw;
    }
}
