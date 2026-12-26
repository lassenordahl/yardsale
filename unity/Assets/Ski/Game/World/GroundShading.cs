using System;
using System.Threading.Tasks;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.Sim.Paint;
using Ski.Sim.Play;
using Ski.Sim.World;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Ski.Game
{
    /// <summary>
    /// world.mjs build() for the ground shader: once the core is ready, the engine-free bakes (<see cref="GroundBake"/>,
    /// tree contacts, gate shadows, the windrow) run on a worker and go up as textures; the horizon march runs once on
    /// the GPU as the web runs it; once the resort stands, its structures (and the ramps and outcrops) are drawn once
    /// from the sun into the two depth maps. With a skier (<see cref="Follow"/>): the powder map, and each frame where
    /// the skier is for the uphill chevrons. Everything is a shader global (<see cref="GroundMaterial"/>).
    /// </summary>
    public sealed class GroundShading : MonoBehaviour
    {
        const int BakeSize = 2048, HorizonSize = 1024;

        public Mountain Mountain;
        Task<Baked> work;
        bool uploaded, sunBaked;
        RenderTexture horizon, occ, relief, shade;
        Vector2 coreFrame;
        static SkiSession session;

        /// <summary>The hook Mountain.Build calls.</summary>
        public static GroundShading Attach(Mountain mountain)
        {
            var shading = mountain.gameObject.AddComponent<GroundShading>();
            shading.Mountain = mountain;
            _ = GroundMaterial.Shared; // the defaults, before the first frame draws the ground
            return shading;
        }

        /// <summary>The hook SkiGame calls once the skier exists (skier.mjs: powderMap, powderFrame; view.js: rider).</summary>
        public static void Follow(SkiSession skiing)
        {
            session = skiing;
            var powder = skiing.Ground.Powder;
            var map = new Texture2D(Powder.Size, Powder.Size, GraphicsFormat.R8_UNorm, TextureCreationFlags.None)
            {
                name = "Powder", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
            };
            map.SetPixelData(powder.Data, 0);
            map.Apply(false, true);
            Shader.SetGlobalTexture(GroundMaterial.PowderMap, map);
            Shader.SetGlobalVector(GroundMaterial.PowderFrame, new Vector4((float)powder.Min, (float)powder.Min, (float)(1 / powder.Span), 1f / Powder.Size));
        }

        sealed class Baked
        {
            public float[] Axis;
            public GroundBake.Piece[] Pieces;
            public float[] Heights;
            public (float[] grid, int w, int h) Cover;
            public byte[] CoverBytes, Roots;
            public (byte[] pixels, int w, int h, double x0, double z0, double width, double height) Gates;
            public (byte[] data, int nx, int nz, double[] frame, double[] info) Berms;
            public System.Collections.Generic.List<Catwalks.Arc> Arcs;
            public System.Collections.Generic.List<GroundBake.Course> Courses;
        }

        static Baked Bake(WorldResult w, float[] axis)
        {
            var winter = new Winter(w.Seed, ridges: w.Country != null);
            var b = new Baked { Axis = axis, Pieces = GroundBake.AxisPieces(axis) };
            b.Heights = GroundBake.HorizonHeights(w.Mesh.Position, axis, (x, z) => { var l = winter.LayersAt(x, z); return l.Bed + l.Depth; });
            b.Cover = GroundBake.ApronCover(w.Mesh.Snow, axis, axis, (x, z) => winter.LayersAt(x, z).Depth);
            b.CoverBytes = GroundBake.CoverBytes(b.Cover.grid);
            b.Roots = Trees.Contacts(w.Trees);
            b.Gates = RaceCourse.Shadows(w.Courses);
            if (w.Berms != null) b.Berms = GroundBake.BermTexture(w.Berms);
            b.Arcs = Catwalks.TurnArcs(w.Links, w.Runs);
            b.Courses = GroundBake.RacePaint(w.Runs, w.Surface);
            return b;
        }

        static Texture2D Bytes(byte[] data, int w, int h, string name, FilterMode filter, bool mips)
        {
            var t = new Texture2D(w, h, GraphicsFormat.R8_UNorm, mips ? TextureCreationFlags.MipChain : TextureCreationFlags.None)
            {
                name = name, filterMode = filter, wrapMode = TextureWrapMode.Clamp, anisoLevel = mips ? 4 : 1,
            };
            t.SetPixelData(data, 0);
            t.Apply(mips, true);
            return t;
        }

        void LateUpdate()
        {
            var core = Mountain.Core;
            if (work == null && core.Ready)
            {
                var world = core.World;
                var axis = core.Axis;
                work = Task.Run(() => Bake(world, axis));
            }
            if (work != null && !uploaded && work.IsCompleted)
            {
                uploaded = true;
                if (work.IsFaulted) Debug.LogError("[Ski] Ground bake failed: " + work.Exception?.GetBaseException());
                else Upload(work.Result);
            }
            if (uploaded && !sunBaked && Mountain.Resort != null)
            {
                sunBaked = true;
                BakeSun();
                BakeShade();
            }
            if (uploaded) TileContacts();
            if (session != null)
            {
                // view.js: where the skier is and which way they are going; nothing while wiped out.
                var s = session.S;
                var vh = Math.Sqrt(s.V.X * s.V.X + s.V.Z * s.V.Z);
                double dx = vh > 1.2 ? s.V.X / vh : Math.Sin(s.Yaw), dz = vh > 1.2 ? s.V.Z / vh : Math.Cos(s.Yaw);
                var wp = session.WorldPosition();
                Shader.SetGlobalVector(GroundMaterial.Rider, session.WipedOut ? Vector4.zero : new Vector4((float)wp.X, (float)wp.Z, (float)dx, (float)dz));
                Shader.SetGlobalFloat(GroundMaterial.RiderTime, (float)(session.Clock % 1000));
                if (Mountain.Forest != null) Mountain.Forest.Skier = wp; // the trees in front of them turn see-through
            }
        }

        // --- The tiles' tree contacts: one window of trees.mjs contacts round the focus (stream.mjs refreshContacts) ---
        const int WindowPixels = 2048; // 1/64 unit a pixel: 32 units across
        Task windowWork;
        byte[] windowPixels;
        Texture2D window;
        double windowX = double.NaN, windowZ, nextX, nextZ;
        int windowVersion = -1;
        float windowAt;

        void TileContacts()
        {
            var focus = Mountain.Focus ?? (Stage.Camera != null ? Stage.Camera.transform.position : (Vector3?)null);
            if (focus == null) return;
            if (windowWork != null)
            {
                if (!windowWork.IsCompleted) return;
                if (windowWork.IsFaulted) Debug.LogError("[Ski] Tile contacts failed: " + windowWork.Exception?.GetBaseException());
                else
                {
                    window.SetPixelData(windowPixels, 0);
                    window.Apply(true, false);
                    windowX = nextX; windowZ = nextZ;
                    Shader.SetGlobalVector(GroundMaterial.TileRootFrame, new Vector4((float)windowX, (float)windowZ, WindowPixels / 64f, 0));
                }
                windowWork = null;
            }
            var (x, _, z) = SceneUnits.ToSim(focus.Value);
            var moved = double.IsNaN(windowX) || Math.Max(Math.Abs(x - windowX), Math.Abs(z - windowZ)) > 6;
            // New stands arrive a few a second while tiles stream in: catch up with them at most once a second.
            if (!moved && (windowVersion == Mountain.Groves.Version || Time.realtimeSinceStartup < windowAt + 1)) return;
            windowAt = Time.realtimeSinceStartup;
            windowVersion = Mountain.Groves.Version;
            // Centred on a 1/64 grid point so the texels keep their place as the window moves.
            nextX = Math.Round(x * 64) / 64; nextZ = Math.Round(z * 64) / 64;
            var trees = new System.Collections.Generic.List<Ski.Sim.World.Tree>();
            foreach (var (key, group) in Mountain.Groves.Map)
                if (key != "core" && key != "tips") trees.AddRange(group);
            if (window == null)
            {
                windowPixels = new byte[WindowPixels * WindowPixels];
                window = new Texture2D(WindowPixels, WindowPixels, GraphicsFormat.R8_UNorm, TextureCreationFlags.MipChain)
                {
                    name = "Tile tree contacts", filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = 4,
                };
                Shader.SetGlobalTexture(GroundMaterial.TileRoots, window);
            }
            double cx = nextX, cz = nextZ;
            var pixels = windowPixels;
            windowWork = Task.Run(() =>
            {
                Array.Clear(pixels, 0, pixels.Length);
                Trees.Contacts(trees, WindowPixels, cx, cz, pixels);
            });
        }

        void Upload(Baked b)
        {
            var pieces = new Vector4[GroundMaterial.MaxAxisPieces];
            for (var k = 0; k < b.Pieces.Length && k < pieces.Length; k++) pieces[k] = new Vector4((float)b.Pieces[k].I, (float)b.Pieces[k].X, (float)b.Pieces[k].D, 0);
            Shader.SetGlobalVectorArray(GroundMaterial.Axis, pieces);
            Shader.SetGlobalFloat(GroundMaterial.AxisCount, Math.Min(b.Pieces.Length, pieces.Length));
            var axis = b.Axis;
            var frame = new Vector4(axis[0], axis[axis.Length - 1], 0, 0);
            Shader.SetGlobalVector(GroundMaterial.HorizonFrame, frame);
            coreFrame = new Vector2(frame.x, frame.y);

            // core.mjs coverTexture over apronCover; axisMapping for the core: an index offset of -1.
            Shader.SetGlobalTexture(GroundMaterial.CoverMap, Bytes(b.CoverBytes, b.Cover.w, b.Cover.h, "Ground cover", FilterMode.Point, false));
            Shader.SetGlobalVector(GroundMaterial.CoverSize, new Vector4(b.Cover.w, b.Cover.h, 0, 0));
            Shader.SetGlobalVector(GroundMaterial.CoverX, new Vector4(1, -1, 0, 0));
            Shader.SetGlobalVector(GroundMaterial.CoverZ, new Vector4(1, -1, 0, 0));
            Shader.SetGlobalFloat(GroundMaterial.CoverOn, 1);

            Shader.SetGlobalTexture(GroundMaterial.Roots, Bytes(b.Roots, 4096, 4096, "Tree contacts", FilterMode.Trilinear, true));
            Shader.SetGlobalVector(GroundMaterial.RootFrame, new Vector4(0, 0, 64, 0));
            var g = b.Gates;
            Shader.SetGlobalTexture(GroundMaterial.GateShade, Bytes(g.pixels, g.w, g.h, "Gate shadows", FilterMode.Trilinear, true));
            Shader.SetGlobalVector(GroundMaterial.GateFrame, new Vector4((float)g.x0, (float)g.z0, (float)g.width, (float)g.height));
            if (b.Berms.data != null)
            {
                var m = b.Berms;
                Shader.SetGlobalTexture(GroundMaterial.BermMap, Bytes(m.data, m.nx, m.nz, "Windrow", FilterMode.Bilinear, false));
                Shader.SetGlobalVector(GroundMaterial.BermFrame, new Vector4((float)m.frame[0], (float)m.frame[1], (float)m.frame[2], (float)m.frame[3]));
                Shader.SetGlobalVector(GroundMaterial.BermInfo, new Vector4((float)m.info[0], (float)m.info[1], (float)m.info[2], (float)m.info[3]));
            }

            var arcA = new Vector4[GroundMaterial.MaxArcs];
            var arcB = new Vector4[GroundMaterial.MaxArcs];
            var arcs = Math.Min(b.Arcs.Count, GroundMaterial.MaxArcs);
            if (b.Arcs.Count > arcs) Debug.LogWarning($"[Ski] {b.Arcs.Count} catwalk turns; the ground draws the first {arcs}.");
            for (var k = 0; k < arcs; k++)
            {
                var a = b.Arcs[k];
                arcA[k] = new Vector4((float)a.Cx, (float)a.Cz, (float)a.Radius, (float)a.Turn);
                arcB[k] = new Vector4((float)a.Ax, (float)a.Az, (float)a.Sweep, 0);
            }
            Shader.SetGlobalVectorArray(GroundMaterial.ArcA, arcA);
            Shader.SetGlobalVectorArray(GroundMaterial.ArcB, arcB);
            Shader.SetGlobalFloat(GroundMaterial.ArcCount, arcs);

            var courseA = new Vector4[GroundMaterial.MaxCourses];
            var courseB = new Vector4[GroundMaterial.MaxCourses];
            var courses = Math.Min(b.Courses.Count, GroundMaterial.MaxCourses);
            for (var k = 0; k < courses; k++)
            {
                var c = b.Courses[k];
                courseA[k] = new Vector4((float)c.End, (float)c.First, (float)c.Second, c.Id);
                courseB[k] = new Vector4((float)c.Swing, (float)c.Ladder, (float)c.Rhythm, 0);
            }
            Shader.SetGlobalVectorArray(GroundMaterial.CourseA, courseA);
            Shader.SetGlobalVectorArray(GroundMaterial.CourseB, courseB);
            Shader.SetGlobalFloat(GroundMaterial.CourseCount, courses);

            horizon = HorizonMarch(b.Heights, b.Axis.Length + 2);
            Shader.SetGlobalTexture(GroundMaterial.Horizon, horizon);
            CheckHorizon(b);
        }

        // --- Self-checks: the GPU bakes against their engine-free references, once, in the player (the test Editor
        // has no graphics device). A mismatch is an error in the log, which `verify startup` refuses. ---

        void CheckHorizon(Baked b)
        {
            var w = b.Axis.Length + 2;
            var axis = b.Axis;
            AsyncGPUReadback.Request(horizon, 0, request =>
            {
                if (request.hasError) { Debug.LogError("[Ski] Ground check: the horizon map could not be read back."); return; }
                var data = request.GetData<byte>();
                double worst = 0;
                string where = "";
                int shaded = 0, size = horizon.width;
                for (var j = 7; j < size; j += 31)
                    for (var i = 5; i < size; i += 29)
                    {
                        double qx = axis[0] + (axis[axis.Length - 1] - axis[0]) * (i + .5) / size;
                        double qz = axis[0] + (axis[axis.Length - 1] - axis[0]) * (j + .5) / size;
                        var want = GroundBake.HorizonAt(b.Heights, w, b.Pieces, qx, qz);
                        var got = data[4 * (j * size + i)] / 255.0;
                        if (want > .5) shaded++;
                        var err = Math.Abs(got - want);
                        if (err > worst) { worst = err; where = $"({qx:0.00}, {qz:0.00}): gpu {got:0.000}, reference {want:0.000}"; }
                    }
                // An 8-bit target (the web's), float32 maths on the GPU.
                if (worst > .03) Debug.LogError($"[Ski] Ground check: the horizon march departs from GroundBake.HorizonAt by {worst:0.000} at {where}.");
                else Debug.Log($"[Ski] Ground check: horizon march matches its reference (worst {worst:0.000}, {shaded} of the samples in shadow).");
            });
        }

        /// <summary>
        /// A flat square 0.4 units a side at mountain (6, 1, -5), drawn into a small map from the structures' sun camera,
        /// must be found at the uv the ground shader computes for it (to within the depth across one of its texels), and
        /// not where a flip or mirror would put it.
        /// </summary>
        static void CheckSunMap()
        {
            const double cx = 6, cy = 1, cz = -5, half = .2;
            var mesh = new Mesh { name = "Sun map probe" };
            mesh.SetVertices(new[]
            {
                SceneUnits.Point(cx - half, cy, cz - half), SceneUnits.Point(cx + half, cy, cz - half),
                SceneUnits.Point(cx + half, cy, cz + half), SceneUnits.Point(cx - half, cy, cz + half),
            });
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            var view = GroundBake.StructureView();
            const int size = 256;
            var rt = SunDepth("Sun map probe", view, new System.Collections.Generic.List<(Mesh, Matrix4x4)> { (mesh, Matrix4x4.identity) }, size);
            double U(int row) => (view[4 * row] * cx + view[4 * row + 1] * cy + view[4 * row + 2] * cz + view[4 * row + 3]) * .5 + .5;
            double u = U(0), v = U(1), z = U(2);
            AsyncGPUReadback.Request(rt, 0, request =>
            {
                Dispose(mesh);
                rt.Release();
                if (request.hasError) { Debug.LogError("[Ski] Ground check: the sun map probe could not be read back."); return; }
                var data = request.GetData<float>();
                float At(double uu, double vv) => data[(int)(vv * size) * size + (int)(uu * size)];
                if (Math.Abs(At(u, v) - z) > 2e-3 || At(u, 1 - v) != 1 || At(1 - u, v) != 1)
                    Debug.LogError($"[Ski] Ground check: the sun map is not where the ground reads it: at ({u:0.000}, {v:0.000}) {At(u, v)} for {z:0.0000}, flipped {At(u, 1 - v)}, mirrored {At(1 - u, v)}.");
                else Debug.Log("[Ski] Ground check: sun depth maps land where the ground reads them.");
            });
        }

        /// <summary>horizonShadow: the march over the core, drawn once into an 8-bit target with linear filtering.</summary>
        public static RenderTexture HorizonMarch(float[] heights, int w, int size = HorizonSize)
        {
            var tex = new Texture2D(w, w, GraphicsFormat.R32_SFloat, TextureCreationFlags.None) { name = "Horizon heights", filterMode = FilterMode.Point };
            tex.SetPixelData(heights, 0);
            tex.Apply(false, false);
            var target = new RenderTexture(size, size, GraphicsFormat.R8G8B8A8_UNorm, GraphicsFormat.None)
            {
                name = "Horizon", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
            };
            target.Create();
            var material = new Material(Resources.Load<Shader>("Shaders/GroundHorizon"));
            material.SetTexture("_Heights", tex);
            material.SetFloat("_HeightsSize", w);
            Graphics.Blit(null, target, material);
            Dispose(material);
            Dispose(tex);
            return target;
        }

        static Matrix4x4 ToMatrix(double[] m)
        {
            var r = new Matrix4x4();
            for (var i = 0; i < 4; i++)
                for (var j = 0; j < 4; j++) r[i, j] = (float)m[4 * i + j];
            return r;
        }

        /// <summary>Scene metres to the mountain frame: (x, y, -z) · METRE.</summary>
        static Matrix4x4 SceneToMountain => Matrix4x4.Scale(new Vector3((float)Units.Metre, (float)Units.Metre, (float)-Units.Metre));

        /// <summary>
        /// world.mjs bake(): the casters drawn once from the sun camera into an RFloat depth map holding three's depth
        /// value. occ: the fixed structures (no chairs, kickers, lakes or tracks), relief: the kickers and the outcrops.
        /// </summary>
        void BakeSun()
        {
            var structures = new System.Collections.Generic.List<(Mesh, Matrix4x4)>();
            var reliefs = new System.Collections.Generic.List<(Mesh, Matrix4x4)>();
            foreach (var r in Mountain.Resort.GetComponentsInChildren<MeshRenderer>())
            {
                var mesh = r.GetComponent<MeshFilter>()?.sharedMesh;
                var shader = r.sharedMaterial != null ? r.sharedMaterial.shader.name : "";
                if (mesh == null) continue;
                if (shader == "Ski/Ramp") reliefs.Add((mesh, r.localToWorldMatrix));
                else if (shader == "Ski/Painted" || shader == "Ski/Banner") structures.Add((mesh, r.localToWorldMatrix));
            }
            var outcrops = Mountain.Core.transform.Find(GroundMeshes.Outcrops);
            if (outcrops != null) reliefs.Add((outcrops.GetComponent<MeshFilter>().sharedMesh, outcrops.localToWorldMatrix));
            var light = GroundBake.StructureView();
            var sun = GroundBake.ReliefView();
            occ = SunDepth("Structure depth", light, structures);
            relief = SunDepth("Relief depth", sun, reliefs);
            Shader.SetGlobalTexture(GroundMaterial.Occ, occ);
            Shader.SetGlobalTexture(GroundMaterial.Relief, relief);
            Shader.SetGlobalMatrix(GroundMaterial.Light, ToMatrix(light));
            Shader.SetGlobalMatrix(GroundMaterial.Sun, ToMatrix(sun));
            CheckSunMap();
            Debug.Log($"[Ski] Ground sun maps: {structures.Count} structure batches, {reliefs.Count} relief casters.");
        }

        public static RenderTexture SunDepth(string name, double[] view, System.Collections.Generic.List<(Mesh mesh, Matrix4x4 matrix)> casters, int size = BakeSize)
        {
            var target = new RenderTexture(size, size, GraphicsFormat.R32_SFloat, GraphicsFormat.D32_SFloat)
            {
                name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
            };
            target.Create();
            var material = new Material(Resources.Load<Shader>("Shaders/GroundDepth"));
            var mountainClip = ToMatrix(view);
            var cmd = new CommandBuffer { name = name };
            cmd.SetRenderTarget(target);
            cmd.ClearRenderTarget(true, true, new Color(1, 0, 0, 1));
            cmd.SetGlobalMatrix("_GroundBakeClip", GL.GetGPUProjectionMatrix(mountainClip * SceneToMountain, true));
            cmd.SetGlobalMatrix("_GroundBakeView", mountainClip);
            foreach (var (mesh, matrix) in casters)
                for (var s = 0; s < mesh.subMeshCount; s++) cmd.DrawMesh(mesh, matrix, material, s, 0);
            Graphics.ExecuteCommandBuffer(cmd);
            cmd.Release();
            Dispose(material);
            return target;
        }

        /// <summary>Texels across the shade bake: about 0.2 m each over the core (0.4 m on a phone).</summary>
        static readonly int ShadeSize = Ski.Sim.Play.MobileBudget.ShadeBakeSize(MobileTier.Active);

        /// <summary>
        /// The ground's shading that never moves (structure contact, terrain shadows and the horizon, the cover spline)
        /// drawn once from above over the core by the ground shader's ShadeBake pass, so each pixel of the core
        /// reads one texel instead of 33 taps and a 16-tap spline. Outcrops and the tiles still work it out per pixel.
        /// </summary>
        void BakeShade()
        {
            float x0 = coreFrame.x, size = coreFrame.y - coreFrame.x;
            if (!(size > 0)) return;
            shade = new RenderTexture(ShadeSize, ShadeSize, GraphicsFormat.R8G8B8A8_UNorm, GraphicsFormat.None)
            {
                name = "Ground shade", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
            };
            shade.Create();
            var material = new Material(GroundMaterial.Shared.shader) { name = "Ground shade bake" };
            var pass = material.FindPass("ShadeBake");
            if (pass < 0)
            {
                Debug.LogWarning("[Ski] Ground shade bake: Ski/Ground has no ShadeBake pass; the ground works it out per pixel.");
                Dispose(material);
                return;
            }
            // Mountain (x, y, z) to the bake's clip square: x across, z up, depth fixed.
            var toClip = new Matrix4x4(
                new Vector4(2 / size, 0, 0, 0), new Vector4(0, 0, 0, 0), new Vector4(0, 2 / size, 0, 0),
                new Vector4(-2 * x0 / size - 1, -2 * x0 / size - 1, .5f, 1));
            var cmd = new CommandBuffer { name = "Ground shade" };
            cmd.SetRenderTarget(shade);
            cmd.ClearRenderTarget(false, true, new Color(0, 0, 1, 1));
            cmd.SetGlobalMatrix(GroundMaterial.ShadeClip, GL.GetGPUProjectionMatrix(toClip * SceneToMountain, true));
            var drawn = 0;
            foreach (var r in Mountain.Core.GetComponentsInChildren<MeshRenderer>())
            {
                var mesh = r.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null || r.sharedMaterial == null || r.sharedMaterial.shader != material.shader || r.name == GroundMeshes.Outcrops) continue;
                for (var s = 0; s < mesh.subMeshCount; s++) cmd.DrawMesh(mesh, r.localToWorldMatrix, material, s, pass);
                drawn++;
            }
            Graphics.ExecuteCommandBuffer(cmd);
            cmd.Release();
            Dispose(material);
            Shader.SetGlobalTexture(GroundMaterial.ShadeBake, shade);
            Shader.SetGlobalVector(GroundMaterial.ShadeFrame, new Vector4(x0, x0, 1 / size, drawn > 0 ? 1 : 0));
            if (LaunchArgs.Has("-ski-shade-dump"))
            {
                var was = RenderTexture.active;
                RenderTexture.active = shade;
                var read = new Texture2D(ShadeSize, ShadeSize, TextureFormat.RGBA32, false);
                read.ReadPixels(new Rect(0, 0, ShadeSize, ShadeSize), 0, 0);
                RenderTexture.active = was;
                var path = System.IO.Path.Combine(Application.temporaryCachePath, "ground-shade.png");
                System.IO.File.WriteAllBytes(path, read.EncodeToPNG());
                Debug.Log("[Ski] Ground shade dump: " + path);
            }
            Debug.Log($"[Ski] Ground shade bake: {drawn} chunks, {ShadeSize}² over {size:0.#} units.");
        }

        static void Dispose(UnityEngine.Object o)
        {
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }

        void OnDestroy()
        {
            if (horizon != null) horizon.Release();
            if (occ != null) occ.Release();
            if (relief != null) relief.Release();
            if (shade != null) shade.Release();
        }
    }
}
