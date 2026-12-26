using System;
using System.Collections.Generic;

namespace Ski.Sim.Snow
{
    /// <summary>
    /// snowfield.mjs: the snow the skier has moved. One field, and everything writes to it: skis, boots, a tumbling
    /// body. Each texel holds how far the surface now sits above or below where it fell (R, signed, 128 untouched),
    /// how packed it is (G) and how disturbed (B). Sparse 128-texel tiles over the whole mountain, made when first
    /// written. A window of tiles round the skier is what the GPU sees; the game uploads <see cref="Dirty"/> tiles'
    /// changed rows (or whole tiles new to the window) into a texture that wraps, a tile always in the same slot.
    /// </summary>
    public sealed class Snowfield
    {
        public const int Tile = 128;
        public const double RangeM = 0.6;
        const int Zero = 128;
        const int MaxTiles = 2500;

        public sealed class TileData
        {
            public long Key;
            public byte[] Data;
            public int Tx, Tz, Y0 = Tile, Y1 = -1;
        }

        public readonly double Metre, TexelM, TexelU;
        public readonly int W;
        public int Size => W * Tile;
        readonly double half;
        static readonly byte[] BlankData = MakeBlank();
        public static byte[] Blank => BlankData;

        readonly Dictionary<long, TileData> tiles = new(2600); // all it will ever hold: growing it mid-run is garbage
        readonly long[] slotOwner;
        int wtx, wtz;
        public bool WindowMoved { get; private set; } = true;
        /// <summary>Tiles written since the last <see cref="Flush"/>.</summary>
        public readonly HashSet<TileData> Dirty = new();
        readonly Dictionary<string, (double x, double z)> prevBodyPts = new();
        TileData lastTile;

        /// <summary>(window centre x, z, window half-width, units per texel): the shader's frame.</summary>
        public double FrameX, FrameZ, FrameHalf, FrameTexel;

        public Snowfield(double metre, double texelM = 0.04, int windowTiles = 24)
        {
            Metre = metre;
            TexelM = texelM;
            TexelU = texelM * metre;
            W = windowTiles;
            half = W / 2.0 * Tile * TexelU;
            slotOwner = new long[W * W];
            Array.Fill(slotOwner, -1);
            FrameHalf = half;
            FrameTexel = TexelU;
        }

        static byte[] MakeBlank()
        {
            var b = new byte[Tile * Tile * 4];
            for (var i = 0; i < b.Length; i += 4) b[i] = Zero;
            return b;
        }

        static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
        static long KeyOf(long tx, long tz) => (tx + 32768) * 65536 + (tz + 32768);
        int Mod(int a) => ((a % W) + W) % W;
        public int SlotOf(int tx, int tz) => Mod(tz) * W + Mod(tx);
        public bool InWindow(int tx, int tz) => tx >= wtx - W / 2 && tx < wtx + W / 2 && tz >= wtz - W / 2 && tz < wtz + W / 2;
        public int TileCount => tiles.Count;

        TileData TileAt(int tx, int tz, bool make)
        {
            if (lastTile != null && lastTile.Tx == tx && lastTile.Tz == tz) return lastTile;
            var key = KeyOf(tx, tz);
            if (!tiles.TryGetValue(key, out var t))
            {
                if (!make) return null;
                if (spare.Count > 0)
                {
                    t = spare.Pop();
                    Buffer.BlockCopy(BlankData, 0, t.Data, 0, BlankData.Length);
                    t.Key = key; t.Tx = tx; t.Tz = tz; t.Y0 = Tile; t.Y1 = -1;
                }
                else t = new TileData { Key = key, Data = (byte[])BlankData.Clone(), Tx = tx, Tz = tz };
                tiles[key] = t;
                if (tiles.Count > MaxTiles) Evict();
            }
            lastTile = t;
            return t;
        }

        readonly List<long> evicting = new();
        readonly Stack<TileData> spare = new();
        void Evict()
        {
            evicting.Clear();
            var left = tiles.Count;
            foreach (var t in tiles.Values)
            {
                if (InWindow(t.Tx, t.Tz)) continue;
                evicting.Add(t.Key);
                Dirty.Remove(t);
                if (lastTile == t) lastTile = null;
                if (--left <= MaxTiles - 50) break;
            }
            foreach (var k in evicting) { spare.Push(tiles[k]); tiles.Remove(k); }
        }

        void Touch(TileData t, int ly)
        {
            if (ly < t.Y0) t.Y0 = ly;
            if (ly > t.Y1) t.Y1 = ly;
            Dirty.Add(t);
        }

        // The texels within reach of a segment, in texel coords: Sweep in snowfield.mjs, inlined into Press and Pile below
        // (a visitor delegate there was a closure, and a closure per stroke is garbage every frame).
        struct Span2
        {
            public int X0, X1, Z0, Z1;
            public double Ax, Az, Dx, Dz, L2;
            public bool Ok;
            public Span2(double ax, double az, double bx, double bz, double reach)
            {
                X0 = (int)Math.Floor(Math.Min(ax, bx) - reach); X1 = (int)Math.Ceiling(Math.Max(ax, bx) + reach);
                Z0 = (int)Math.Floor(Math.Min(az, bz) - reach); Z1 = (int)Math.Ceiling(Math.Max(az, bz) + reach);
                Ok = (double)(X1 - X0) * (Z1 - Z0) <= 400000; // a teleport, not a stroke
                Ax = ax; Az = az; Dx = bx - ax; Dz = bz - az; L2 = Dx * Dx + Dz * Dz;
            }
            public double Distance(int gx, int gz, out double along)
            {
                double px = gx + 0.5 - Ax, pz = gz + 0.5 - Az;
                along = L2 > 1e-9 ? (px * Dx + pz * Dz) / L2 : 0;
                var t = Clamp(along, 0, 1);
                return JsMath.Hypot(px - Dx * t, pz - Dz * t);
            }
        }

        /// <summary>Press the snow down under a footprint swept from (x0, z0) to (x1, z1), mountain units.</summary>
        public void Press(double x0, double z0, double x1, double z1, double halfU, double depthM, double compaction = 0.6, double rough = 1)
        {
            var rad = Math.Max(0.8, halfU / TexelU);
            var wall = Math.Min(1.6, 0.5 + rad * 0.35);
            var floor = Zero - Clamp(depthM, 0, RangeM) / RangeM * 127;
            double gByte = compaction * 255, bByte = rough * 255;
            var reach = rad + wall;
            var sp = new Span2(x0 / TexelU, z0 / TexelU, x1 / TexelU, z1 / TexelU, reach);
            if (!sp.Ok) return;
            for (var gz = sp.Z0; gz <= sp.Z1; gz++)
            for (var gx = sp.X0; gx <= sp.X1; gx++)
            {
                var d = sp.Distance(gx, gz, out _);
                if (d >= reach) continue;
                var w = Clamp((rad + wall - d) / (2 * wall), 0, 1);
                w = w * w * (3 - 2 * w);
                var t = TileAt(gx >> 7, gz >> 7, true);
                int ly = gz & 127, i = (ly * Tile + (gx & 127)) * 4;
                var data = t.Data;
                int cur = data[i];
                var target = floor * w + (cur > Zero ? cur : Zero) * (1 - w);
                var changed = false;
                if (target < cur - 0.5) { data[i] = (byte)JsMath.Round(target); changed = true; }
                double g = gByte * w, b = bByte * w;
                if (g > data[i + 1] + 0.5) { data[i + 1] = (byte)g; changed = true; }
                if (b > data[i + 2] + 0.5) { data[i + 2] = (byte)b; changed = true; }
                if (changed) Touch(t, ly);
            }
        }

        /// <summary>Pile snow along the path: one pass adds heightM at the middle of the pile.</summary>
        public void Pile(double x0, double z0, double x1, double z1, double halfU, double heightM, double capM = RangeM)
        {
            var rad = Math.Max(1.3, halfU / TexelU);
            var add = heightM / RangeM * 127;
            var cap = Zero + Clamp(capM, 0, RangeM) / RangeM * 127;
            if (add < 0.5 || JsMath.Hypot(x1 - x0, z1 - z0) < 1e-7) return;
            var sp = new Span2(x0 / TexelU, z0 / TexelU, x1 / TexelU, z1 / TexelU, rad);
            if (!sp.Ok) return;
            for (var gz = sp.Z0; gz <= sp.Z1; gz++)
            for (var gx = sp.X0; gx <= sp.X1; gx++)
            {
                var d = sp.Distance(gx, gz, out var along);
                if (d >= rad || along < 0 || along >= 1) continue;
                var q = 1 - d / rad * (d / rad);
                var t = TileAt(gx >> 7, gz >> 7, true);
                int ly = gz & 127, i = (ly * Tile + (gx & 127)) * 4;
                var data = t.Data;
                var next = Math.Min(cap, JsMath.Round(data[i] + add * q * q));
                if (next > data[i])
                {
                    data[i] = (byte)next;
                    if (data[i + 2] < 150 * q) data[i + 2] = (byte)(150 * q);
                    Touch(t, ly);
                }
            }
        }

        /// <summary>A trench with the snow from it thrown to one side (or both).</summary>
        public void StampSegment(double x0, double z0, double x1, double z1, double radiusU = 0.018, double trenchM = 0.14, double bermM = 0.06,
            double bermCapM = RangeM, double bermDirX = 0, double bermDirZ = 0, bool bermSymmetric = false, double compaction = 0.65, double disturb = 0.9)
        {
            Press(x0, z0, x1, z1, radiusU, trenchM, compaction, disturb);
            if (bermM < 0.005 || JsMath.Hypot(bermDirX, bermDirZ) < 0.1) return;
            var halfU = Math.Max(radiusU * 1.1, 1.6 * TexelU);
            var off = radiusU + halfU * 0.9;
            Pile(x0 + bermDirX * off, z0 + bermDirZ * off, x1 + bermDirX * off, z1 + bermDirZ * off, halfU, bermM, bermCapM);
            if (bermSymmetric) Pile(x0 - bermDirX * off, z0 - bermDirZ * off, x1 - bermDirX * off, z1 - bermDirZ * off, halfU, bermM * 0.7, bermCapM);
        }

        /// <summary>The dent a body part or a loose object leaves: as wide as the thing, as deep as it sits.</summary>
        public void StampBody(string key, double mx, double mz, double radiusM, double depthM, bool active = true)
        {
            if (!active || depthM <= 0.01) { prevBodyPts.Remove(key); return; }
            var prev = prevBodyPts.TryGetValue(key, out var p) ? p : (x: mx, z: mz);
            double dx = mx - prev.x, dz = mz - prev.z, d = JsMath.Hypot(dx, dz);
            StampSegment(prev.x, prev.z, mx, mz, Math.Max(TexelU, radiusM * Metre), Clamp(depthM, 0.02, RangeM), Clamp(depthM * 0.45, 0.01, 0.3),
                Clamp(depthM * 0.6, 0.03, 0.3), d > 1e-5 ? -dz / d : 1, d > 1e-5 ? dx / d : 0, true, Clamp(0.5 + depthM, 0.5, 1), 1);
            prevBodyPts[key] = (mx, mz);
        }

        public struct Sample { public double HeightM, TrenchM, BermM, Compaction, Disturbed; }

        /// <summary>What the snow at (mx, mz) is like now.</summary>
        public Sample At(double mx, double mz)
        {
            int gx = (int)Math.Floor(mx / TexelU), gz = (int)Math.Floor(mz / TexelU);
            var t = TileAt(gx >> 7, gz >> 7, false);
            if (t == null) return default;
            var i = ((gz & 127) * Tile + (gx & 127)) * 4;
            var h = (t.Data[i] - Zero) / 127.0 * RangeM;
            return new Sample { HeightM = h, TrenchM = Math.Max(0, -h), BermM = Math.Max(0, h), Compaction = t.Data[i + 1] / 255.0, Disturbed = t.Data[i + 2] / 255.0 };
        }

        /// <summary>Keep the GPU window around (mx, mz). True when it moved.</summary>
        public bool Recenter(double mx, double mz, bool force = false)
        {
            int tx = (int)Math.Floor(mx / (TexelU * Tile)), tz = (int)Math.Floor(mz / (TexelU * Tile));
            if (!force && Math.Abs(tx - wtx) < 3 && Math.Abs(tz - wtz) < 3) return false;
            wtx = tx;
            wtz = tz;
            FrameX = (wtx + 0.5) * Tile * TexelU;
            FrameZ = (wtz + 0.5) * Tile * TexelU;
            FrameHalf = half - 0.5 * Tile * TexelU;
            FrameTexel = TexelU;
            WindowMoved = true;
            return true;
        }

        public void Clear()
        {
            // Keep the buffers: a fresh run fills the same number of tiles again.
            foreach (var t in tiles.Values) spare.Push(t);
            tiles.Clear();
            Dirty.Clear();
            lastTile = null;
            prevBodyPts.Clear();
            WindowMoved = true;
        }

        public void ResetStrokes() => prevBodyPts.Clear();

        /// <summary>Beyond the web game: everyone's tracks, drawn under the skier's own. <see cref="At"/> never reads them.</summary>
        public SharedTracks Shared { get; private set; }
        byte[] mixed;

        public void Attach(SharedTracks shared)
        {
            // Another's: every slot anew, whoever's it was.
            if (Shared != null) Array.Fill(slotOwner, Replaced);
            Shared = shared;
            mixed ??= new byte[BlankData.Length];
            WindowMoved = true;
        }

        void Put(Upload upload, int slot, byte[] own, int y0, int rows)
        {
            var under = Shared?.Shown(slot);
            if (under != null) { SharedTracks.Over(own, under, mixed, y0, rows); own = mixed; }
            upload(slot, own, y0, rows);
        }

        /// <summary>One upload for the GPU: a tile's rows y0..y0+rows into slot, or the blank tile when data is null.</summary>
        public delegate void Upload(int slot, byte[] data, int y0, int rows);

        /// <summary>A slot's owner when it shows everyone's tracks and none of the skier's.</summary>
        const long OnlyShared = -2;
        /// <summary>A slot that still shows tracks no longer attached.</summary>
        const long Replaced = -3;

        /// <summary>A few of the tiles of everyone's tracks painted since the last frame, nearest first.</summary>
        void FlushShared(Upload upload)
        {
            for (int n = 0, most = Shared.Now; n < most && Shared.Take(out var slot, out var tx, out var tz); n++)
            {
                // The window has moved off it: the pass below puts what belongs there.
                if (!InWindow(tx, tz)) continue;
                tiles.TryGetValue(KeyOf(tx, tz), out var t);
                Put(upload, slot, t?.Data, 0, Tile);
                slotOwner[slot] = t?.Key ?? OnlyShared;
                if (t != null) { t.Y0 = Tile; t.Y1 = -1; Dirty.Remove(t); }
            }
        }

        /// <summary>flush: what changed, as uploads: the rows written since last time, and any tile new to the window.</summary>
        public void Flush(Upload upload)
        {
            if (Shared != null) FlushShared(upload);
            if (!WindowMoved && Dirty.Count == 0) return;
            if (WindowMoved)
            {
                Shared?.Centre(wtx, wtz);
                for (var tz = wtz - W / 2; tz < wtz + W / 2; tz++)
                    for (var tx = wtx - W / 2; tx < wtx + W / 2; tx++)
                    {
                        var slot = SlotOf(tx, tz);
                        tiles.TryGetValue(KeyOf(tx, tz), out var t);
                        Shared?.Want(slot, tx, tz);
                        var want = t?.Key ?? (Shared?.Shown(slot) != null ? OnlyShared : -1);
                        if (slotOwner[slot] == want) continue;
                        Put(upload, slot, t?.Data, 0, Tile);
                        slotOwner[slot] = want;
                        if (t != null) { t.Y0 = Tile; t.Y1 = -1; Dirty.Remove(t); }
                    }
                WindowMoved = false;
            }
            foreach (var t in Dirty)
            {
                if (InWindow(t.Tx, t.Tz))
                {
                    var slot = SlotOf(t.Tx, t.Tz);
                    if (slotOwner[slot] != t.Key) { Put(upload, slot, t.Data, 0, Tile); slotOwner[slot] = t.Key; }
                    else if (t.Y1 >= t.Y0) Put(upload, slot, t.Data, t.Y0, t.Y1 - t.Y0 + 1);
                }
                t.Y0 = Tile;
                t.Y1 = -1;
            }
            Dirty.Clear();
        }
    }
}
