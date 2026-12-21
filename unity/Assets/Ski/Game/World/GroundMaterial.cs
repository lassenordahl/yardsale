using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Ski.Game
{
    /// <summary>
    /// The one ground material (Resources/Shaders/Ground.shader), shared by the core chunks and the tiles, and the
    /// globals it reads (world.mjs build's uniforms). Until <see cref="GroundShading"/> has baked them, each is set to
    /// what the web starts with: nothing in shadow, no cover map, no powder, windrow, gates or tracks.
    /// </summary>
    public static class GroundMaterial
    {
        public static readonly int
            Occ = Shader.PropertyToID("_GroundOcc"), Relief = Shader.PropertyToID("_GroundRelief"),
            Light = Shader.PropertyToID("_GroundLight"), Sun = Shader.PropertyToID("_GroundSun"),
            ShadeBake = Shader.PropertyToID("_GroundShadeBake"), ShadeFrame = Shader.PropertyToID("_GroundShadeFrame"), ShadeClip = Shader.PropertyToID("_GroundShadeClip"),
            Horizon = Shader.PropertyToID("_GroundHorizon"), HorizonFrame = Shader.PropertyToID("_GroundHorizonFrame"),
            Roots = Shader.PropertyToID("_GroundRoots"), RootFrame = Shader.PropertyToID("_GroundRootFrame"),
            TileRoots = Shader.PropertyToID("_GroundTileRoots"), TileRootFrame = Shader.PropertyToID("_GroundTileRootFrame"),
            GateShade = Shader.PropertyToID("_GroundGateShade"), GateFrame = Shader.PropertyToID("_GroundGateFrame"),
            BermMap = Shader.PropertyToID("_GroundBermMap"), BermFrame = Shader.PropertyToID("_GroundBermFrame"), BermInfo = Shader.PropertyToID("_GroundBermInfo"),
            PowderMap = Shader.PropertyToID("_GroundPowderMap"), PowderFrame = Shader.PropertyToID("_GroundPowderFrame"),
            CoverMap = Shader.PropertyToID("_GroundCoverMap"), CoverSize = Shader.PropertyToID("_GroundCoverSize"),
            CoverX = Shader.PropertyToID("_GroundCoverX"), CoverZ = Shader.PropertyToID("_GroundCoverZ"), CoverOn = Shader.PropertyToID("_GroundCoverOn"),
            Axis = Shader.PropertyToID("_GroundAxis"), AxisCount = Shader.PropertyToID("_GroundAxisCount"),
            ArcA = Shader.PropertyToID("_GroundArcA"), ArcB = Shader.PropertyToID("_GroundArcB"), ArcCount = Shader.PropertyToID("_GroundArcCount"),
            CourseA = Shader.PropertyToID("_GroundCourseA"), CourseB = Shader.PropertyToID("_GroundCourseB"), CourseCount = Shader.PropertyToID("_GroundCourseCount"),
            Rider = Shader.PropertyToID("_SkiRider"), RiderTime = Shader.PropertyToID("_SkiRiderTime"),
            TrackMap = Shader.PropertyToID("_TrackMap"), TrackFrame = Shader.PropertyToID("_TrackFrame"), TrackInfo = Shader.PropertyToID("_TrackInfo");

        public const int MaxAxisPieces = 8, MaxArcs = 16, MaxCourses = 2;

        static Material material;

        public static Material Shared
        {
            get
            {
                if (material != null) return material;
                var shader = Resources.Load<Shader>("Shaders/Ground");
                if (shader == null) Debug.LogError("[Ski] Missing shader Resources/Shaders/Ground.");
                material = new Material(shader) { name = "Ground", enableInstancing = false };
                Defaults();
                return material;
            }
        }

        /// <summary>A 1×1 R8 texture of one value (the web's empty DataTextures).</summary>
        public static Texture2D Single(byte value, string name)
        {
            var t = new Texture2D(1, 1, GraphicsFormat.R8_UNorm, TextureCreationFlags.None) { name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            t.SetPixelData(new[] { value }, 0);
            t.Apply(false, true);
            return t;
        }

        static Texture2D far;

        /// <summary>Far depth for the sun maps (no caster), the depth a sun-camera depth texture is cleared to.</summary>
        public static Texture2D Far
        {
            get
            {
                if (far != null) return far;
                far = new Texture2D(1, 1, GraphicsFormat.R32_SFloat, TextureCreationFlags.None) { name = "Ground far", filterMode = FilterMode.Point };
                far.SetPixelData(new[] { 1f }, 0);
                far.Apply(false, true);
                return far;
            }
        }

        /// <summary>world.mjs build's starting uniforms.</summary>
        public static void Defaults()
        {
            var zero = Single(0, "Ground empty");
            Shader.SetGlobalTexture(Occ, Far);
            Shader.SetGlobalTexture(Relief, Far);
            Shader.SetGlobalMatrix(Light, Matrix4x4.zero);
            Shader.SetGlobalMatrix(Sun, Matrix4x4.zero);
            Shader.SetGlobalTexture(ShadeBake, Texture2D.blackTexture);
            Shader.SetGlobalVector(ShadeFrame, Vector4.zero);
            Shader.SetGlobalTexture(Horizon, zero);
            Shader.SetGlobalVector(HorizonFrame, new Vector4(0, 1, 0, 0));
            Shader.SetGlobalTexture(Roots, zero);
            Shader.SetGlobalVector(RootFrame, new Vector4(0, 0, 64, 0));
            Shader.SetGlobalTexture(TileRoots, zero);
            Shader.SetGlobalVector(TileRootFrame, Vector4.zero);
            Shader.SetGlobalTexture(GateShade, zero);
            Shader.SetGlobalVector(GateFrame, Vector4.zero);
            Shader.SetGlobalTexture(BermMap, zero);
            Shader.SetGlobalVector(BermFrame, Vector4.zero);
            Shader.SetGlobalVector(BermInfo, new Vector4(1, 1, 0, 1));
            Shader.SetGlobalTexture(PowderMap, zero);
            Shader.SetGlobalVector(PowderFrame, new Vector4(0, 0, 0, 1));
            Shader.SetGlobalTexture(CoverMap, zero);
            Shader.SetGlobalVector(CoverSize, new Vector4(1, 1, 0, 0));
            Shader.SetGlobalVector(CoverX, new Vector4(1, -1, 0, 0));
            Shader.SetGlobalVector(CoverZ, new Vector4(1, -1, 0, 0));
            Shader.SetGlobalFloat(CoverOn, 0);
            // One stretch, unit spacing, so coreIndex is defined before the axis is known.
            Shader.SetGlobalVectorArray(Axis, Fill(new Vector4(0, 0, 1, 0), MaxAxisPieces));
            Shader.SetGlobalFloat(AxisCount, 1);
            Shader.SetGlobalVectorArray(ArcA, Fill(Vector4.zero, MaxArcs));
            Shader.SetGlobalVectorArray(ArcB, Fill(Vector4.zero, MaxArcs));
            Shader.SetGlobalFloat(ArcCount, 0);
            Shader.SetGlobalVectorArray(CourseA, Fill(Vector4.zero, MaxCourses));
            Shader.SetGlobalVectorArray(CourseB, Fill(Vector4.zero, MaxCourses));
            Shader.SetGlobalFloat(CourseCount, 0);
            Shader.SetGlobalVector(Rider, Vector4.zero);
            Shader.SetGlobalFloat(RiderTime, 0);
            // snowfield.mjs: untouched snow until the skier attaches its field.
            if (Shader.GetGlobalTexture(TrackMap) == null)
            {
                Shader.SetGlobalTexture(TrackMap, Single(128, "Ground untouched"));
                Shader.SetGlobalVector(TrackFrame, new Vector4(0, 0, 0, 1));
                Shader.SetGlobalVector(TrackInfo, new Vector4(1, 1, 0, 0));
            }
        }

        static Vector4[] Fill(Vector4 v, int n)
        {
            var a = new Vector4[n];
            for (var i = 0; i < n; i++) a[i] = v;
            return a;
        }
    }
}
