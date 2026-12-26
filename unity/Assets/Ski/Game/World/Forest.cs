using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Ski.Sim;
using Ski.Sim.Trees;
using Ski.Sim.World;
using Unity.Collections;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using Tree = Ski.Sim.World.Tree;

namespace Ski.Game
{
    /// <summary>
    /// The forest (trees.mjs plantBatches): six forms, each with a near and a far level, plus the snow pocket round
    /// every trunk. Every frame the trees in view are written into one GPU buffer per batch (no allocation) and each
    /// batch is one instanced draw that reads its trees from that buffer. The web tests every tree's crown sphere
    /// against the frustum; here the groves are first sorted into square cells of the mountain (rebuilt only when a
    /// grove comes or goes), and only the trees of cells whose box is in view are tested one by one.
    /// Beyond the web: a form comes in a few different trees (WildTrees), and the trees that hide the skier turn see-through
    /// (<see cref="TreeFade"/>): their bark stays in its batch and their foliage goes to a blended one.
    /// </summary>
    public sealed class Forest : MonoBehaviour
    {
        static readonly ProfilerMarker CullMarker = new("Ski.Forest");
        static readonly int TreesId = Shader.PropertyToID("_Trees");
        const int Capacity = 24000, Forms = 6, Kinds = WildTrees.Variants, Solid = 0, Far = 1, Fading = 2;
        /// <summary>The spray's queue is 3000: what flies behind a see-through tree is seen through it.</summary>
        const int FadingQueue = 3050;

        struct Instance { public float4 A, B; }

        /// <summary>A cell of the mountain: its trees are flat[Start..Start+Count), Box bounds their crowns in the scene.</summary>
        struct Cell { public int Start, Count; public Bounds Box; }
        const double CellSize = 1.5; // mountain units, about 110 m

        Tree[] flat = Array.Empty<Tree>();
        byte[] kinds = Array.Empty<byte>(); // which of its form's trees each of them is
        long[] keys = Array.Empty<long>();
        Cell[] cells = Array.Empty<Cell>();
        int cellCount, groveVersion = -1;

        sealed class Batch
        {
            public Mesh Mesh;
            public Material Material;
            public GraphicsBuffer Buffer;
            public NativeArray<Instance> Data;
            public int Count;
            public RenderParams Params;
        }

        /// <summary>Trees by group (the core, each tile): the skier's own groves, shared.</summary>
        public Groves Groves;
        /// <summary>Where the skier is (mountain units), if there is one.</summary>
        public Ski.Sim.Ride.V3? Skier;
        readonly TreeFade fade = new();
        /// <summary>By form, which tree of it, and level: near, far, and the near one's foliage see-through.</summary>
        readonly Batch[,,] batches = new Batch[Forms, Kinds, 3];
        int variants = 1;
        Batch pocket;
        readonly Plane[] planes = new Plane[6];
        bool ready;

        public static Forest Create(Transform parent, Groves groves)
        {
            var forest = new GameObject("Forest").AddComponent<Forest>();
            forest.transform.SetParent(parent, false);
            forest.Groves = groves;
            forest.Build();
            return forest;
        }

        /// <summary>How the forest is painted. Set it before the mountain is built, or <see cref="Restyle"/> after.</summary>
        public static TreeStyle Style = TreeOptions.Picked;
        int build, built;
        /// <summary>No repainting under way.</summary>
        public bool Settled => built == build;

        /// <summary>Repaint the forest where it stands: the old trees stay until the new ones are ready.</summary>
        public void Restyle(TreeStyle style)
        {
            if (style == Style) return;
            Style = style;
            Build();
        }

        async void Build()
        {
            var (style, mine) = (Style, ++build);
            var shapes = await Task.Run(() =>
            {
                var list = new (TreeShape near, TreeShape far, int[] ids)[Forms, Kinds];
                for (var f = 0; f < Forms; f++)
                    for (var v = 0; v < TreeOptions.VariantsOf(style, (TreeForm)f); v++)
                        list[f, v] = TreeShapes.DetailLevels(PaintedTrees.Form(style, (TreeForm)f, v), (TreeForm)f == TreeForm.Pine ? 19 : 29);
                return list;
            });
            if (this == null || mine != build) return; // gone, or another style asked for since
            foreach (var old in batches) Release(old);
            Array.Clear(batches, 0, batches.Length);
            Release(pocket);
            var canopy = Resources.Load<Shader>("Shaders/Canopy");
            for (var f = 0; f < Forms; f++)
            {
                var material = new Material(canopy) { name = "Canopy " + (TreeForm)f };
                material.SetFloat("_Larch", (TreeForm)f == TreeForm.Larch ? 1 : 0);
                var painted = style != TreeStyle.Web || (TreeForm)f == TreeForm.Aspen;
                material.SetFloat("_Painted", painted ? 1 : 0);
                material.SetFloat("_CullMode", painted ? 0 : 2);
                material.SetFloat("_Sway", style == TreeStyle.Wild ? 1 : 0);
                material.SetShaderPassEnabled("SRPDefaultUnlit", false);
                var fading = new Material(material) { name = material.name + " fading", renderQueue = FadingQueue };
                fading.SetFloat("_Fading", 1);
                fading.SetFloat("_Src", (float)BlendMode.SrcAlpha);
                fading.SetFloat("_Dst", (float)BlendMode.OneMinusSrcAlpha);
                fading.SetShaderPassEnabled("SRPDefaultUnlit", true);
                for (var v = 0; v < TreeOptions.VariantsOf(style, (TreeForm)f); v++)
                {
                    var (near, far, ids) = shapes[f, v];
                    var name = $"Tree {(TreeForm)f} {v}";
                    batches[f, v, Solid] = NewBatch(MeshOf(near, far, ids, name + " near"), material, true);
                    batches[f, v, Far] = NewBatch(MeshOf(far, far, null, name + " far"), material, true);
                    batches[f, v, Fading] = NewBatch(batches[f, v, Solid].Mesh, fading, false, 64);
                }
            }
            variants = TreeOptions.VariantsOf(style, TreeForm.Mature);
            pocket = NewBatch(PocketMesh(), new Material(Resources.Load<Shader>("Shaders/TreePocket")) { name = "Tree pocket" }, false);
            ready = true;
            built = mine;
        }

        static Batch NewBatch(Mesh mesh, Material material, bool shadows, int room = 2048)
        {
            var b = new Batch
            {
                Mesh = mesh, Material = material,
                Buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, room, 32),
                Data = new NativeArray<Instance>(room, Allocator.Persistent),
            };
            var block = new MaterialPropertyBlock();
            block.SetBuffer(TreesId, b.Buffer);
            b.Params = new RenderParams(material)
            {
                worldBounds = new Bounds(Vector3.zero, Vector3.one * 100000), matProps = block,
                shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = false,
            };
            return b;
        }

        /// <summary>A level's mesh; the near one carries the far level's values per vertex to morph toward.</summary>
        static Mesh MeshOf(TreeShape shape, TreeShape far, int[] ids, string name)
        {
            var n = shape.Count;
            var pos = new Vector3[n];
            var nor = new Vector3[n];
            var paint = new Vector3[n];
            var lowPos = new Vector3[n];
            var lowNor = new Vector3[n];
            var lowPaint = new Vector3[n];
            var extra = new Vector4[n];
            for (var i = 0; i < n; i++)
            {
                pos[i] = new Vector3(shape.Pos[3 * i], shape.Pos[3 * i + 1], shape.Pos[3 * i + 2]);
                nor[i] = new Vector3(shape.Normal[3 * i], shape.Normal[3 * i + 1], shape.Normal[3 * i + 2]);
                paint[i] = new Vector3(shape.Paint[3 * i], shape.Paint[3 * i + 1], shape.Paint[3 * i + 2]);
                var k = ids != null ? ids[i] : i;
                lowPos[i] = new Vector3(far.Pos[3 * k], far.Pos[3 * k + 1], far.Pos[3 * k + 2]);
                lowNor[i] = new Vector3(far.Normal[3 * k], far.Normal[3 * k + 1], far.Normal[3 * k + 2]);
                lowPaint[i] = new Vector3(far.Paint[3 * k], far.Paint[3 * k + 1], far.Paint[3 * k + 2]);
                if (shape.Extra != null) extra[i] = new Vector4(shape.Extra[4 * i], shape.Extra[4 * i + 1], shape.Extra[4 * i + 2], shape.Extra[4 * i + 3]);
            }
            var mesh = new Mesh { name = name, indexFormat = n > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(pos);
            mesh.SetNormals(nor);
            mesh.SetUVs(0, paint);
            mesh.SetUVs(1, lowPos);
            mesh.SetUVs(2, lowNor);
            mesh.SetUVs(3, lowPaint);
            mesh.SetUVs(4, extra);
            // The tree is drawn in the mountain's frame (the shader mirrors it into the scene), so three's winding stands.
            mesh.SetTriangles(shape.Idx, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000);
            mesh.UploadMeshData(true);
            return mesh;
        }

        /// <summary>trees.mjs pocket: four scalloped rings of 14.</summary>
        static Mesh PocketMesh()
        {
            var position = new List<Vector3>();
            var index = new List<int>();
            const int steps = 14;
            foreach (var (ring, rise) in new[] { (0.0, -.03), (.072, .022), (.134, .016), (.215, -.02) })
            {
                var first = position.Count;
                for (var i = 0; i < steps; i++)
                {
                    var a = 2 * Math.PI * i / steps;
                    var r = ring * (1 + .15 * Math.Sin(3 * a) + .08 * Math.Cos(5 * a));
                    position.Add(new Vector3((float)(r * Math.Cos(a)), (float)(rise + .009 * Math.Sin(4 * a) * ring / .15), (float)(r * Math.Sin(a))));
                    int u = first + i, v = first + (i + 1) % steps;
                    if (first > 0) index.AddRange(new[] { u - steps, v, u, v - steps, v, u - steps });
                }
            }
            var mesh = new Mesh { name = "Tree pocket" };
            mesh.SetVertices(position);
            mesh.SetTriangles(index, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000);
            return mesh;
        }

        void LateUpdate()
        {
            if (!ready || Groves == null) return;
            var camera = Stage.Camera;
            if (camera == null) return;
            using var _ = CullMarker.Auto();
            GeometryUtility.CalculateFrustumPlanes(camera, planes);
            var eye = camera.transform.position;
            var ex = Units.FromSceneX(eye.x);
            var ey = eye.y * Units.Metre;
            var ez = -eye.z * Units.Metre;
            foreach (var b in batches) if (b != null) b.Count = 0;
            pocket.Count = 0;
            fade.Begin(Time.deltaTime, new Ski.Sim.Ride.V3(ex, ey, ez), Skier);
            if (groveVersion != Groves.Version) Sort();
            for (var c = 0; c < cellCount; c++)
            {
                ref var cell = ref cells[c];
                if (!GeometryUtility.TestPlanesAABB(planes, cell.Box)) continue;
                for (var k = cell.Start; k < cell.Start + cell.Count; k++)
                {
                    ref var t = ref flat[k];
                    // trees.mjs: a sphere round the crown, in view, then which level by distance over height.
                    double cx = t.X, cy = t.Y + .45 * t.H, cz = t.Z, r = .7 * t.H;
                    var centre = new Vector3(Units.SceneX(cx), Units.SceneY(cy), Units.SceneZ(cz));
                    var radius = (float)(r / Units.Metre);
                    var visible = true;
                    for (var p = 0; p < 6; p++)
                        if (planes[p].GetDistanceToPoint(centre) < -radius) { visible = false; break; }
                    if (!visible || pocket.Count >= Capacity) continue;
                    var distance = Math.Sqrt((cx - ex) * (cx - ex) + (cy - ey) * (cy - ey) + (cz - ez) * (cz - ez)) / t.H;
                    var s = Math.Min(1, Math.Max(0, (distance - 10) / 8));
                    var blend = s * s * (3 - 2 * s);
                    int f = (int)t.Form, v = t.Form == TreeForm.Aspen || variants == 1 ? 0 : kinds[k];
                    Put(pocket, new Instance
                    {
                        A = new float4((float)t.X, (float)t.Y, (float)t.Z, (float)t.H), B = new float4((float)t.Yaw, (float)t.Dx, (float)t.Dz, (float)t.Light),
                    });
                    var tree = new Instance
                    {
                        A = new float4((float)t.X, (float)(t.Y - t.H * t.Sink), (float)t.Z, (float)t.H), B = new float4((float)t.Yaw, (float)t.Width, (float)t.Light, (float)blend),
                    };
                    var left = fade.Of(t);
                    if (left < 1)
                    {
                        // Canopy.shader: what is left of its foliage rides on the blend. The near tree, morphed, is the far one.
                        tree.B.w += 2 * (float)Math.Max(1, Math.Round(left * 255));
                        Put(batches[f, v, Fading], tree);
                    }
                    Put(batches[f, v, blend == 1 ? Far : Solid], tree);
                }
            }
            foreach (var b in batches) Draw(b);
            Draw(pocket);
        }

        /// <summary>One more in a batch; a batch that is full doubles (a few times in a run, and the memory is not the collector's).</summary>
        static void Put(Batch b, in Instance tree)
        {
            if (b.Count == b.Data.Length)
            {
                var more = new NativeArray<Instance>(2 * b.Count, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                NativeArray<Instance>.Copy(b.Data, more, b.Count);
                b.Data.Dispose();
                b.Data = more;
                b.Buffer.Release();
                b.Buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, more.Length, 32);
                b.Params.matProps.SetBuffer(TreesId, b.Buffer);
            }
            b.Data[b.Count++] = tree;
        }

        /// <summary>Every grove's trees into one array ordered by cell, and each cell's box round its crown spheres.</summary>
        void Sort()
        {
            groveVersion = Groves.Version;
            var n = 0;
            foreach (var group in Groves.Map.Values) n += group.Length;
            if (flat.Length < n)
            {
                flat = new Tree[n + n / 4 + 256];
                keys = new long[flat.Length];
                kinds = new byte[flat.Length];
            }
            var k = 0;
            foreach (var group in Groves.Map.Values)
                foreach (var t in group)
                {
                    flat[k] = t;
                    keys[k++] = ((long)Math.Floor(t.X / CellSize) << 32) | (uint)(int)Math.Floor(t.Z / CellSize);
                }
            Array.Sort(keys, flat, 0, n);
            for (var i = 0; i < n; i++) kinds[i] = (byte)WildTrees.VariantAt(flat[i].X, flat[i].Z);
            cellCount = 0;
            for (var i = 0; i < n;)
            {
                var start = i;
                Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
                for (; i < n && keys[i] == keys[start]; i++)
                {
                    ref var t = ref flat[i];
                    // The crown sphere the trees are culled by (below), as a box in the scene.
                    var centre = new Vector3(Units.SceneX(t.X), Units.SceneY(t.Y + .45 * t.H), Units.SceneZ(t.Z));
                    var r = Vector3.one * (float)(.7 * t.H / Units.Metre);
                    min = Vector3.Min(min, centre - r);
                    max = Vector3.Max(max, centre + r);
                }
                if (cellCount == cells.Length) Array.Resize(ref cells, Math.Max(64, 2 * cells.Length));
                var box = new Bounds();
                box.SetMinMax(min, max);
                cells[cellCount++] = new Cell { Start = start, Count = i - start, Box = box };
            }
        }

        static void Draw(Batch b)
        {
            if (b == null || b.Count == 0) return;
            b.Buffer.SetData(b.Data, 0, 0, b.Count);
            Graphics.RenderMeshPrimitives(b.Params, b.Mesh, 0, b.Count);
        }

        void OnDestroy()
        {
            foreach (var b in batches) Release(b);
            Release(pocket);
        }

        static void Release(Batch b)
        {
            if (b == null) return;
            b.Buffer?.Release();
            if (b.Data.IsCreated) b.Data.Dispose();
            Destroy(b.Mesh);
            Destroy(b.Material);
        }
    }
}
