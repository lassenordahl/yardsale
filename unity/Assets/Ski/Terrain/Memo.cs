using System;
using System.Runtime.InteropServices;

namespace Ski.BurstTerrain
{
    /// <summary>
    /// A fixed-size open-addressing memo over memory someone else owns: long keys, unmanaged values, linear probing.
    /// Once half full it is emptied, like <see cref="Ski.Sim.Mountain.Winter.TrimCaches"/>; it only memoizes, so nothing
    /// sampled changes. No allocation, no managed references: Burst compiles it.
    /// </summary>
    public unsafe struct Memo<T> where T : unmanaged
    {
        public const long Empty = long.MinValue;
        long* keys;
        T* values;
        int mask, count, limit;

        public int Count => count;

        public static long Bytes(int capacity) => (long)capacity * (sizeof(long) + sizeof(T));

        /// <summary>Lays the memo out at <paramref name="memory"/> (<see cref="Bytes"/> of it); capacity a power of two.</summary>
        public byte* Init(byte* memory, int capacity)
        {
            keys = (long*)memory;
            values = (T*)(memory + (long)capacity * sizeof(long));
            mask = capacity - 1;
            limit = capacity / 2;
            Clear();
            return memory + Bytes(capacity);
        }

        public void Clear()
        {
            for (var i = 0; i <= mask; i++) keys[i] = Empty;
            count = 0;
        }

        static int Slot(long key, int mask)
        {
            unchecked
            {
                var h = (ulong)key * 0x9E3779B97F4A7C15UL;
                return (int)((h ^ (h >> 29)) & (ulong)(uint)mask);
            }
        }

        public bool TryGet(long key, out T value)
        {
            var i = Slot(key, mask);
            while (true)
            {
                var k = keys[i];
                if (k == key) { value = values[i]; return true; }
                if (k == Empty) { value = default; return false; }
                i = (i + 1) & mask;
            }
        }

        public void Set(long key, in T value)
        {
            if (count >= limit) Clear();
            var i = Slot(key, mask);
            while (true)
            {
                var k = keys[i];
                if (k == key) { values[i] = value; return; }
                if (k == Empty) { keys[i] = key; values[i] = value; count++; return; }
                i = (i + 1) & mask;
            }
        }
    }

    /// <summary>
    /// One thread's memo caches for <see cref="WinterB"/>: the sites, the knots, the shelves' foundation grids, the
    /// powder knots, the crowns and the wild cells. Laid out in one block of <see cref="Bytes"/> bytes, this struct
    /// first. Caches belong to a seed; <see cref="Prepare"/> empties them when the seed changes.
    /// </summary>
    public unsafe struct WinterCache
    {
        public const int SiteCapacity = 1024, KnotCapacity = 16384, FoundationCapacity = 8192, PowderCapacity = 1024,
            CrownCapacity = 64, CellCapacity = 1024;

        public Memo<SiteB> Sites;
        public Memo<double> Knots, Foundation, Powder;
        public Memo<CrownSet> Crowns;
        public Memo<Feature> Cells;
        public double Seed;
        public int Ready;
        /// <summary>The tile being sampled, if any: its knots and cells are read from here before the memos.</summary>
        public TileWindow* Window;

        /// <summary>Knot room for a whole row of the 512² core (regenerating a seed walks rows end to end).</summary>
        public const int RowKnotCapacity = 131072;

        /// <summary>The bytes of a cache with room for <paramref name="knots"/> knots (a power of two).</summary>
        public static long Bytes(int knots = KnotCapacity) =>
            sizeof(WinterCache) + 64 + Memo<SiteB>.Bytes(SiteCapacity) + Memo<double>.Bytes(knots) +
            Memo<double>.Bytes(FoundationCapacity) + Memo<double>.Bytes(PowderCapacity) +
            Memo<CrownSet>.Bytes(CrownCapacity) + Memo<Feature>.Bytes(CellCapacity);

        /// <summary>Lays a cache out in a block of <see cref="Bytes"/>(<paramref name="knots"/>) bytes and returns it.</summary>
        public static WinterCache* Create(void* block, int knots = KnotCapacity)
        {
            var cache = (WinterCache*)block;
            var p = (byte*)block + ((sizeof(WinterCache) + 63) & ~63);
            p = cache->Sites.Init(p, SiteCapacity);
            p = cache->Knots.Init(p, knots);
            p = cache->Foundation.Init(p, FoundationCapacity);
            p = cache->Powder.Init(p, PowderCapacity);
            p = cache->Crowns.Init(p, CrownCapacity);
            cache->Cells.Init(p, CellCapacity);
            cache->Seed = double.NaN;
            cache->Ready = 1;
            cache->Window = null;
            return cache;
        }

        /// <summary>Empties the caches if they were filled for another seed.</summary>
        public void Prepare(double seed)
        {
            if (Seed == seed) return;
            Sites.Clear(); Knots.Clear(); Foundation.Clear(); Powder.Clear(); Crowns.Clear(); Cells.Clear();
            Seed = seed;
        }

        public int Entries => Sites.Count + Knots.Count + Foundation.Count + Powder.Count + Crowns.Count + Cells.Count;
    }

    /// <summary>
    /// A <see cref="WinterB"/> and one cache of its own in unmanaged memory, for managed callers on one thread at a time
    /// (tests, the tile workers' groom and tree checks). Dispose it.
    /// </summary>
    public sealed unsafe class WinterSampler : IDisposable
    {
        public WinterB Winter;
        IntPtr block;
        public WinterCache* Cache => (WinterCache*)block;

        public WinterSampler(double seed, int knots = WinterCache.KnotCapacity, bool ridges = false)
        {
            Winter = WinterB.Create(seed, ridges);
            block = Marshal.AllocHGlobal((IntPtr)WinterCache.Bytes(knots));
            WinterCache.Create((void*)block, knots)->Prepare(seed);
        }

        public Ski.Sim.Mountain.Layers LayersAt(double x, double z) => Winter.LayersAt(x, z, ref *Cache);
        public Ski.Sim.Mountain.Layers RawLayers(double x, double z) => Winter.RawLayers(x, z, ref *Cache);
        public double Surface(double x, double z) => Winter.Surface(x, z, ref *Cache);
        public double Grade(double x, double z) => Winter.Grade(x, z, ref *Cache);
        public double Lift(double x, double z) => Winter.Lift(x, z, ref *Cache);

        public void Dispose()
        {
            if (block != IntPtr.Zero) Marshal.FreeHGlobal(block);
            block = IntPtr.Zero;
            GC.SuppressFinalize(this);
        }

        ~WinterSampler() { if (block != IntPtr.Zero) Marshal.FreeHGlobal(block); }
    }
}
