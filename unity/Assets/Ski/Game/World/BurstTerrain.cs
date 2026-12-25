using System;
using Ski.BurstTerrain;
using Ski.Sim.Mountain;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;

namespace Ski.Game
{
    /// <summary>
    /// One <see cref="WinterCache"/> per job thread, made the first time that thread samples (Burst may allocate), kept
    /// until disposed. Caches are per seed: a cache meeting another seed empties itself.
    /// </summary>
    public unsafe struct TerrainCaches : IDisposable
    {
        [NativeDisableUnsafePtrRestriction] IntPtr* slots;
        int count, knots;

        public bool IsCreated => slots != null;

        public static TerrainCaches Create(int knots = WinterCache.KnotCapacity)
        {
            var count = JobsUtility.ThreadIndexCount;
            var caches = new TerrainCaches
            {
                count = count, knots = knots,
                slots = (IntPtr*)UnsafeUtility.Malloc(sizeof(IntPtr) * count, 16, Allocator.Persistent),
            };
            UnsafeUtility.MemClear(caches.slots, sizeof(IntPtr) * count);
            return caches;
        }

        /// <summary>The cache of job thread <paramref name="thread"/>, ready for <paramref name="seed"/>.</summary>
        public WinterCache* For(int thread, double seed)
        {
            var cache = (WinterCache*)slots[thread];
            if (cache == null)
            {
                cache = WinterCache.Create(UnsafeUtility.Malloc(WinterCache.Bytes(knots), 64, Allocator.Persistent), knots);
                slots[thread] = (IntPtr)cache;
            }
            cache->Prepare(seed);
            return cache;
        }

        public void Dispose()
        {
            if (slots == null) return;
            for (var i = 0; i < count; i++)
                if (slots[i] != IntPtr.Zero) UnsafeUtility.Free((void*)slots[i], Allocator.Persistent);
            UnsafeUtility.Free(slots, Allocator.Persistent);
            slots = null;
        }
    }

    /// <summary>
    /// The buffers of one tile's ground in flight: its axes, the window's knots and cells, and the job's outputs.
    /// Sized for the largest tile once and reused.
    /// </summary>
    public unsafe sealed class TileGroundBuffers : IDisposable
    {
        public const int MostStrip = 64, MostKnots = 96 * 96, MostCells = 64;
        public NativeArray<float> Xs, Zs, Height, Snow, Rim;
        public NativeArray<double> Knots;
        public NativeArray<Feature> Cells;
        public NativeArray<TileWindow> Window;
        public int Nx, Nz;

        public TileGroundBuffers()
        {
            Xs = new NativeArray<float>(MostStrip, Allocator.Persistent);
            Zs = new NativeArray<float>(MostStrip, Allocator.Persistent);
            Height = new NativeArray<float>(MostStrip * MostStrip, Allocator.Persistent);
            Snow = new NativeArray<float>(MostStrip * MostStrip, Allocator.Persistent);
            Rim = new NativeArray<float>(3 * MostStrip * MostStrip, Allocator.Persistent);
            Knots = new NativeArray<double>(MostKnots, Allocator.Persistent);
            Cells = new NativeArray<Feature>(MostCells, Allocator.Persistent);
            Window = new NativeArray<TileWindow>(1, Allocator.Persistent);
        }

        /// <summary>
        /// Schedules a tile on axes <paramref name="xs"/> × <paramref name="zs"/>: its knots and wild cells first (each
        /// once, in parallel), then its vertices reading them.
        /// </summary>
        public JobHandle Schedule(in WinterB winter, TerrainCaches caches, float[] xs, float[] zs)
        {
            Nx = xs.Length;
            Nz = zs.Length;
            NativeArray<float>.Copy(xs, Xs, Nx);
            NativeArray<float>.Copy(zs, Zs, Nz);
            var window = TileWindow.For(xs[0], xs[Nx - 1], zs[0], zs[Nz - 1]);
            if (window.KnotCount > MostKnots || window.CellCount > MostCells || Nx > MostStrip || Nz > MostStrip)
                throw new ArgumentException($"tile too large for its buffers: {Nx}x{Nz}, {window.KnotCount} knots, {window.CellCount} cells");
            window.Knots = (double*)Knots.GetUnsafePtr();
            window.Cells = (Feature*)Cells.GetUnsafePtr();
            Window[0] = window;
            var w = (TileWindow*)Window.GetUnsafePtr();
            var knots = new TileKnotsJob { Winter = winter, Caches = caches, Window = w }.Schedule(window.KnotCount, 32);
            var cells = new TileCellsJob { Winter = winter, Caches = caches, Window = w }.Schedule(window.CellCount, 1);
            return new TileGroundJob
            {
                Winter = winter, Caches = caches, Window = w, Nx = Nx, Nz = Nz,
                Xs = (float*)Xs.GetUnsafePtr(), Zs = (float*)Zs.GetUnsafePtr(),
                Height = (float*)Height.GetUnsafePtr(), Snow = (float*)Snow.GetUnsafePtr(), Rim = (float*)Rim.GetUnsafePtr(),
            }.Schedule(Nx * Nz, 8, JobHandle.CombineDependencies(knots, cells));
        }

        public void Dispose()
        {
            Xs.Dispose(); Zs.Dispose(); Height.Dispose(); Snow.Dispose(); Rim.Dispose(); Knots.Dispose(); Cells.Dispose(); Window.Dispose();
        }
    }

    /// <summary>A tile window's knots (the bed under the snow envelope), each once.</summary>
    [BurstCompile(FloatPrecision.High, FloatMode.Strict, CompileSynchronously = true)]
    public unsafe struct TileKnotsJob : IJobParallelFor
    {
        public WinterB Winter;
        public TerrainCaches Caches;
        [NativeDisableUnsafePtrRestriction] public TileWindow* Window;
        [NativeSetThreadIndex] int thread;

        public void Execute(int k) => Window->FillKnot(ref Winter, k, ref *Caches.For(thread, Winter.WorldSeed));
    }

    /// <summary>A tile window's wild cells, each once.</summary>
    [BurstCompile(FloatPrecision.High, FloatMode.Strict, CompileSynchronously = true)]
    public unsafe struct TileCellsJob : IJobParallelFor
    {
        public WinterB Winter;
        public TerrainCaches Caches;
        [NativeDisableUnsafePtrRestriction] public TileWindow* Window;
        [NativeSetThreadIndex] int thread;

        public void Execute(int k) => Window->FillCell(ref Winter, k, ref *Caches.For(thread, Winter.WorldSeed));
    }

    /// <summary>
    /// One outer tile's ground (tiles.mjs generate plus the worker's wild lift and rim normals), a vertex an index:
    /// heights and snow everywhere, the rim normal on the border (zero inside), through the tile's filled window.
    /// </summary>
    [BurstCompile(FloatPrecision.High, FloatMode.Strict, CompileSynchronously = true)]
    public unsafe struct TileGroundJob : IJobParallelFor
    {
        public WinterB Winter;
        public TerrainCaches Caches;
        [NativeDisableUnsafePtrRestriction] public TileWindow* Window;
        public int Nx, Nz;
        [NativeDisableUnsafePtrRestriction] public float* Xs, Zs, Height, Snow, Rim;
        [NativeSetThreadIndex] int thread;

        public void Execute(int v) =>
            TileWindow.Vertex(ref Winter, ref *Caches.For(thread, Winter.WorldSeed), Window, Xs, Nx, Zs, Nz, v, Height, Snow, Rim);
    }

    /// <summary>terrain.mjs regenerate over the core grid, a row an index (rows write their own corners and centres).</summary>
    [BurstCompile(FloatPrecision.High, FloatMode.Strict, CompileSynchronously = true)]
    public unsafe struct RegenerateJob : IJobParallelFor
    {
        public WinterB Winter;
        public TerrainCaches Caches;
        public int N;
        [NativeDisableParallelForRestriction] public NativeArray<float> Data;
        [NativeSetThreadIndex] int thread;

        public void Execute(int j)
        {
            ref var cache = ref *Caches.For(thread, Winter.WorldSeed);
            Winter.RegenerateRow((float*)Data.GetUnsafePtr(), N, j, ref cache);
        }

        /// <summary>Regenerates <paramref name="data"/> (winter.bin layout, axis filled) for a seed on the job threads.</summary>
        public static JobHandle Schedule(double seed, NativeArray<float> data, TerrainCaches caches, bool ridges = false) =>
            new RegenerateJob { Winter = WinterB.Create(seed, ridges), Caches = caches, N = CoreGrid.N, Data = data }.Schedule(CoreGrid.N, 4);
    }

    /// <summary>Burst-compiled entry points for managed callers (direct calls, any thread).</summary>
    [BurstCompile(FloatPrecision.High, FloatMode.Strict)]
    public static unsafe class TerrainCalls
    {
        [BurstCompile(FloatPrecision.High, FloatMode.Strict)]
        public static double Surface(ref WinterB winter, WinterCache* cache, double x, double z) => winter.Surface(x, z, ref *cache);

        [BurstCompile(FloatPrecision.High, FloatMode.Strict)]
        public static void LayersAt(ref WinterB winter, WinterCache* cache, double x, double z, out Layers layers) =>
            layers = winter.LayersAt(x, z, ref *cache);

        /// <summary>A stand-in that only runs when Burst did not compile the caller: tests use it to see Burst is on.</summary>
        [BurstDiscard]
        public static void Managed(ref int flag) => flag = 1;
    }

    /// <summary>
    /// The Burst sampler for one managed thread at a time (a tile worker's groom and wild checks, the core's rim
    /// normals): <see cref="Surface"/> and <see cref="LayersAt"/> as delegates made once.
    /// </summary>
    public sealed unsafe class BurstSampler : IDisposable
    {
        WinterB winter;
        WinterCache* cache;
        public readonly double Seed;
        public readonly Func<double, double, double> Surface;
        public readonly Func<double, double, Layers> LayersAt;

        public BurstSampler(double seed, bool ridges = true)
        {
            Seed = seed;
            winter = WinterB.Create(seed, ridges);
            cache = WinterCache.Create(UnsafeUtility.Malloc(WinterCache.Bytes(), 64, Allocator.Persistent));
            cache->Prepare(seed);
            Surface = SurfaceAt;
            LayersAt = Layers;
        }

        double SurfaceAt(double x, double z) => TerrainCalls.Surface(ref winter, cache, x, z);

        Layers Layers(double x, double z)
        {
            TerrainCalls.LayersAt(ref winter, cache, x, z, out var l);
            return l;
        }

        public void Dispose()
        {
            if (cache != null) UnsafeUtility.Free(cache, Allocator.Persistent);
            cache = null;
        }
    }
}
