using System;

namespace Ski.Sim.Look
{
    /// <summary>
    /// spray.mjs createSpray: snow in the air as a fixed pool of puffs, each with a character as well as a size, life,
    /// growth, weight and drag. Positions and speeds are mountain units; sizes are given in metres. The pool is float32
    /// like the web's typed arrays (and the same numbers, given the same random draws); the arrays are what the GPU
    /// draws: <see cref="Pos"/> (xyz, y = -9999 when dead), <see cref="Info"/> (size in units, life left 0..1, seed,
    /// opacity) and <see cref="Tint"/> (1 snow, below 1 a rock grey, 2 a shade on the snow; soft).
    /// Allocation-free after construction.
    /// </summary>
    public sealed class Spray
    {
        public readonly int Max;
        public readonly double Metre;
        public readonly float[] Pos, Info, Tint;
        readonly float[] vel, life, span, size0, grow, weight, drag;
        readonly SprayRandom random;
        int cursor, live;

        /// <summary>One past the highest slot ever thrown into: what has to be drawn.</summary>
        public int Used { get; private set; }
        /// <summary>Bumped whenever the arrays change, for an adapter that uploads them.</summary>
        public int Version { get; private set; }

        public Spray(double metre, SprayRandom random, int max = 5200)
        {
            Metre = metre;
            Max = max;
            this.random = random;
            Pos = new float[max * 3];
            vel = new float[max * 3];
            Info = new float[max * 4];
            Tint = new float[max * 2];
            life = new float[max];
            span = new float[max];
            size0 = new float[max];
            grow = new float[max];
            weight = new float[max];
            drag = new float[max];
            for (var i = 0; i < max; i++) Pos[i * 3 + 1] = -9999;
        }

        /// <summary>How many puffs are in the air (as of the last step; at least 1 straight after a throw).</summary>
        public int Count => live;

        /// <summary>
        /// Throw <paramref name="count"/> puffs from (x, y, z) with velocity (vx, vy, vz), units and units/s.
        /// spread: random speed added (m/s). grey: below 1 for rock, 2 for a shade on the snow.
        /// </summary>
        public void Emit(double x, double y, double z, double vx, double vy, double vz, int count, double spread, double grey, in SprayLook look)
        {
            var metre = Metre;
            for (var k = 0; k < count; k++)
            {
                var i = cursor;
                cursor = (cursor + 1) % Max;
                if (i + 1 > Used) Used = i + 1;
                Pos[i * 3] = (float)(x + (random.Next() - 0.5) * look.Jitter * metre);
                Pos[i * 3 + 1] = (float)(y + random.Next() * 0.6 * look.Jitter * metre);
                Pos[i * 3 + 2] = (float)(z + (random.Next() - 0.5) * look.Jitter * metre);
                // One throw leaves at a range of speeds, which is what draws it out into a sheet or a fan.
                var f = random.Range(look.VaryMin, look.VaryMax);
                vel[i * 3] = (float)(vx * f + (random.Next() - 0.5) * spread * metre);
                vel[i * 3 + 1] = (float)(vy * f + random.Range(look.UpMin, look.UpMax) * metre);
                vel[i * 3 + 2] = (float)(vz * f + (random.Next() - 0.5) * spread * metre);
                life[i] = span[i] = (float)random.Range(look.LifeMin, look.LifeMax);
                size0[i] = (float)(random.Range(look.SizeMin, look.SizeMax) * metre);
                grow[i] = (float)look.Grow;
                weight[i] = (float)look.Weight;
                drag[i] = (float)look.Drag;
                Info[i * 4] = size0[i];
                Info[i * 4 + 1] = 1;
                Info[i * 4 + 2] = (float)random.Next();
                Info[i * 4 + 3] = (float)(look.Alpha * random.Range(0.75, 1));
                Tint[i * 2] = (float)(grey >= 1 ? grey : grey * random.Range(0.7, 1.3));
                Tint[i * 2 + 1] = (float)look.Soft;
            }
            live = Math.Max(live, 1);
            Version++;
        }

        /// <summary>Fly every puff on by dt seconds: drag, its share of gravity, swelling as it thins.</summary>
        public void Step(double dt)
        {
            if (live == 0) return;
            live = 0;
            var g = 7 * Metre * dt;
            for (var i = 0; i < Used; i++)
            {
                if (life[i] <= 0) continue;
                life[i] = (float)(life[i] - dt);
                if (life[i] <= 0)
                {
                    Pos[i * 3 + 1] = -9999;
                    Info[i * 4 + 1] = 0;
                    continue;
                }
                live++;
                var k = Math.Max(0, 1 - drag[i] * dt);
                vel[i * 3] = (float)(vel[i * 3] * k);
                vel[i * 3 + 1] = (float)(vel[i * 3 + 1] * (1 - 0.5 * drag[i] * dt) - g * weight[i]);
                vel[i * 3 + 2] = (float)(vel[i * 3 + 2] * k);
                Pos[i * 3] = (float)(Pos[i * 3] + vel[i * 3] * dt);
                Pos[i * 3 + 1] = (float)(Pos[i * 3 + 1] + vel[i * 3 + 1] * dt);
                Pos[i * 3 + 2] = (float)(Pos[i * 3 + 2] + vel[i * 3 + 2] * dt);
                var t = (double)life[i] / span[i];
                Info[i * 4] = (float)(size0[i] * (1 + grow[i] * (1 - t)));
                Info[i * 4 + 1] = (float)t;
            }
            Version++;
        }

        public void Clear()
        {
            Array.Clear(life, 0, Max);
            for (var i = 0; i < Max; i++)
            {
                Pos[i * 3 + 1] = -9999;
                Info[i * 4 + 1] = 0;
            }
            live = 0;
            Version++;
        }
    }
}
