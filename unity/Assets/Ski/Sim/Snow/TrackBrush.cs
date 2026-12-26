using System;

namespace Ski.Sim.Snow
{
    /// <summary>What a pair of skis leaves behind it, drawn on one tile: SkierBody.Stamp again, from a line.</summary>
    static class TrackBrush
    {
        const int Tile = Snowfield.Tile, Zero = 128;
        /// <summary>Between the middles of the skis, and how long they are (metres).</summary>
        const float Stance = .34f, SkiLength = 1.8f;
        const float HalfWidth = .055f, HalfWaist = .047f;

        /// <summary>How deep (m), how clean a carve (0..1), the lean on the edge (-1..1), the slip (radians).</summary>
        public struct Mark { public float Sink, Clean, Lean, Slip; }

        const int Pieces = 4;

        /// <summary>From (x, z) by (ex, ez), leaving along m0 and arriving along m1, in the tile's texels.</summary>
        public static void Step(byte[] data, float x, float z, float ex, float ez, float m0x, float m0z, float m1x, float m1z, in Mark from, in Mark to, float fade)
        {
            const float T = 1 / (float)RunTrack.TexelM;
            float px = x, pz = z, ptx = m0x, ptz = m0z;
            for (var i = 1; i <= Pieces; i++)
            {
                float t = i / (float)Pieces, t2 = t * t, t3 = t2 * t, mid = t - .5f / Pieces;
                float a = -2 * t3 + 3 * t2, b = t3 - 2 * t2 + t, c = t3 - t2;
                float qx = x + a * ex + b * m0x + c * m1x, qz = z + a * ez + b * m0z + c * m1z;
                float da = -6 * t2 + 6 * t, db = 3 * t2 - 4 * t + 1, dc = 3 * t2 - 2 * t;
                float qtx = da * ex + db * m0x + dc * m1x, qtz = da * ez + db * m0z + dc * m1z;
                // What SkierBody.Stamp makes of the ride, from what the key kept of it.
                float sink = Mix(from.Sink, to.Sink, mid), clean = Mix(from.Clean, to.Clean, mid);
                float lean = Mix(from.Lean, to.Lean, mid), slip = Mix(from.Slip, to.Slip, mid);
                float soft = Unit(sink / .3f), across = Math.Abs((float)Math.Sin(slip));
                float half = Mix(Mix(HalfWaist, HalfWidth + .009f, soft) * Mix(1, .4f, clean), .046f, clean) * T;
                half = Math.Max(half, .5f * SkiLength * across * T);
                float depth = (Math.Max(.012f, Math.Min(.58f, sink + .012f + .022f * Math.Abs(lean) * (1 - soft))) + .045f * clean) * fade;
                float pack = Math.Min(1, Math.Max(.25f, .3f + soft * .5f + .6f * clean)) * fade;
                float thrown = Math.Min(.34f, sink * (.3f + .55f * across) + .1f * across + .03f * Math.Abs(lean) * (1 - soft)) * (1 - clean) * fade;
                var side = slip != 0 && across > .1f ? Math.Sign(slip) : Math.Sign(lean);
                float pr = 1 / Math.Max(1e-3f, (float)Math.Sqrt(ptx * ptx + ptz * ptz)), qr = 1 / Math.Max(1e-3f, (float)Math.Sqrt(qtx * qtx + qtz * qtz));
                // To the right of the way it goes: (cos, -sin) of the heading.
                float prx = ptz * pr, prz = -ptx * pr, qrx = qtz * qr, qrz = -qtx * qr;
                for (var ski = -1; ski <= 1; ski += 2)
                {
                    // Turned across the line, the skis stand less far apart.
                    var o = ski * .5f * Stance * T * (float)Math.Cos(slip);
                    Press(data, px + prx * o, pz + prz * o, qx + qrx * o, qz + qrz * o, half, depth, pack, (1 - clean) * fade);
                    if (thrown <= .008f || side == 0) continue;
                    var pile = Math.Max(half * 1.4f, .07f * T);
                    if (across > .1f) pile = Math.Max(.07f * T, HalfWidth * 1.4f * T);
                    var out_ = half + pile * .9f;
                    Pile(data, px + prx * (o + side * out_), pz + prz * (o + side * out_), qx + qrx * (o + side * out_), qz + qrz * (o + side * out_), pile, thrown, .12f + thrown);
                    if (soft > .35f && across < .25f)
                        Pile(data, px + prx * (o - side * out_), pz + prz * (o - side * out_), qx + qrx * (o - side * out_), qz + qrz * (o - side * out_), pile, thrown * .7f, .12f + thrown);
                }
                if (sink > .2f)
                {
                    // Deep snow: the legs push a wide trough and heap its sides.
                    var deep = sink - .2f;
                    Press(data, px, pz, qx, qz, .34f * T, (.06f + deep * .9f) * fade, .25f * fade, fade);
                    for (var w = -1; w <= 1; w += 2)
                    {
                        var o = w * .62f * T;
                        Pile(data, px + prx * o, pz + prz * o, qx + qrx * o, qz + qrz * o, .2f * T, (.05f + deep * .5f) * (w == side ? 1 : .6f) * fade, .3f);
                    }
                }
                px = qx; pz = qz; ptx = qtx; ptz = qtz;
            }
        }

        static float Mix(float a, float b, float t) => a + (b - a) * t;
        static float Unit(float v) => v < 0 ? 0 : v > 1 ? 1 : v;

        /// <summary>Snowfield.Press on one tile, in its own texels and in floats.</summary>
        static void Press(byte[] data, float ax, float az, float bx, float bz, float rad, float depthM, float pack, float rough)
        {
            rad = Math.Max(.8f, rad);
            float wall = Math.Min(1.6f, .5f + rad * .35f), reach = rad + wall, floor = Zero - Math.Min(depthM / (float)Snowfield.RangeM, 1) * 127, g = pack * 255, r = rough * 255;
            if (!Box(ax, az, bx, bz, reach, out var i0, out var i1, out var j0, out var j1)) return;
            float dx = bx - ax, dz = bz - az, l2 = Math.Max(1e-9f, dx * dx + dz * dz), inner = Math.Max(0, rad - wall), inner2 = inner * inner, reach2 = reach * reach;
            for (var j = j0; j <= j1; j++)
                for (var i = i0; i <= i1; i++)
                {
                    float x = i + .5f - ax, z = j + .5f - az, t = Unit((x * dx + z * dz) / l2);
                    x -= dx * t; z -= dz * t;
                    var d2 = x * x + z * z;
                    if (d2 >= reach2) continue;
                    float w = 1;
                    if (d2 > inner2)
                    {
                        w = Unit((reach - (float)Math.Sqrt(d2)) / (2 * wall));
                        w = w * w * (3 - 2 * w);
                    }
                    var o = (j * Tile + i) * 4;
                    int cur = data[o];
                    var target = floor * w + Math.Max(cur, Zero) * (1 - w);
                    if (target < cur - .5f) data[o] = (byte)(target + .5f);
                    if (g * w > data[o + 1]) data[o + 1] = (byte)(g * w);
                    // A clean cut through churned snow is clean again.
                    var b = data[o + 2];
                    data[o + 2] = (byte)Math.Max(r * w, b * (1 - w) + Math.Min(b, r) * w);
                }
        }

        /// <summary>Snowfield.Pile on one tile.</summary>
        static void Pile(byte[] data, float ax, float az, float bx, float bz, float rad, float heightM, float capM)
        {
            float add = heightM / (float)Snowfield.RangeM * 127, cap = Zero + Math.Min(capM / (float)Snowfield.RangeM, 1) * 127, dx = bx - ax, dz = bz - az, l2 = dx * dx + dz * dz;
            if (add < .5f || l2 < 1e-4f || !Box(ax, az, bx, bz, rad, out var i0, out var i1, out var j0, out var j1)) return;
            for (var j = j0; j <= j1; j++)
                for (var i = i0; i <= i1; i++)
                {
                    float x = i + .5f - ax, z = j + .5f - az, t = (x * dx + z * dz) / l2;
                    if (t < 0 || t >= 1) continue;
                    x -= dx * t; z -= dz * t;
                    var q = 1 - (x * x + z * z) / (rad * rad);
                    if (q <= 0) continue;
                    var o = (j * Tile + i) * 4;
                    var next = Math.Min(cap, (float)Math.Floor(data[o] + add * q * q + .5f));
                    if (next <= data[o]) continue;
                    data[o] = (byte)next;
                    if (data[o + 2] < 150 * q) data[o + 2] = (byte)(150 * q);
                }
        }

        static bool Box(float ax, float az, float bx, float bz, float reach, out int i0, out int i1, out int j0, out int j1)
        {
            i0 = Math.Max(0, (int)Math.Floor(Math.Min(ax, bx) - reach)); i1 = Math.Min(Tile - 1, (int)Math.Ceiling(Math.Max(ax, bx) + reach));
            j0 = Math.Max(0, (int)Math.Floor(Math.Min(az, bz) - reach)); j1 = Math.Min(Tile - 1, (int)Math.Ceiling(Math.Max(az, bz) + reach));
            return i0 <= i1 && j0 <= j1;
        }
    }
}
