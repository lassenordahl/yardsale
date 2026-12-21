using System.Collections.Generic;

namespace Ski.Sim.Pose
{
    /// <summary>
    /// ski/mesh.mjs meshData for each ski, baked by reference/scripts/golden-pose.mjs (ski-meshes.json): positions,
    /// normals and indices in the ski frame (x forward from the boot centre, y up from the base, z right), metres.
    /// </summary>
    public sealed class SkiMesh
    {
        public string Preset;
        public float[] Positions, Normals;
        public int[] Indices;
        public double MinX, MaxX, MinZ, MaxZ;
    }

    public static class SkiMeshes
    {
        public static Dictionary<string, SkiMesh> Parse(string json)
        {
            var all = new Dictionary<string, SkiMesh>();
            foreach (var pair in Json.Obj(Json.Parse(json)))
            {
                var o = Json.Obj(pair.Value);
                var min = (List<object>)o["min"];
                var max = (List<object>)o["max"];
                all[pair.Key] = new SkiMesh
                {
                    Preset = (string)o["preset"],
                    Positions = Floats((List<object>)o["positions"]),
                    Normals = Floats((List<object>)o["normals"]),
                    Indices = Ints((List<object>)o["indices"]),
                    MinX = (double)min[0], MaxX = (double)max[0], MinZ = (double)min[2], MaxZ = (double)max[2],
                };
            }
            return all;
        }

        static float[] Floats(List<object> a) { var r = new float[a.Count]; for (var i = 0; i < r.Length; i++) r[i] = (float)(double)a[i]; return r; }
        static int[] Ints(List<object> a) { var r = new int[a.Count]; for (var i = 0; i < r.Length; i++) r[i] = (int)(double)a[i]; return r; }
    }
}
