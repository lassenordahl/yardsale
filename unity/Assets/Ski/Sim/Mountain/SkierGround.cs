using System;
using Ski.Sim.Ride;

namespace Ski.Sim.Mountain
{
    /// <summary>
    /// skier.mjs createMountainSkier's ground: the snow surface the skier is drawn on (visualSurfaceAt), the softened
    /// surface the rider rides (rideHeight), its normal, the snow under the skis (snowAt) and the solids (collide).
    /// The rider works in metres; the mountain in its own units (<see cref="Units.Metre"/> to a metre): this is where
    /// the two meet for the rider.
    ///
    /// What the world adds arrives in later milestones and is marked so here: the groomed runs and catwalks
    /// (buildRunLookup, districtField), ramps and kicker decks, cliffs, the berm, the cover map's rock, the chute's ice,
    /// lakes and park boxes, the snowfield's ruts, trees and built things to hit. Until then the core is open powder
    /// and the outer mountain is Winter with the wild lift.
    /// </summary>
    public sealed class SkierGround : IRideTerrain
    {
        const double M = Units.Metre;
        public const double GroomedDepth = 0.03; // loose snow left on a groomed run, metres
        const double Soak = 1.8; // metres either side that the legs average over

        readonly Winter outer;
        readonly Func<double, double, double> wildLift;
        readonly CoreSurface core;
        readonly double axisMin, axisMax;
        public readonly Powder Powder;

        // outerAt: asked for the same point several times over (height, then pack, then the slope round it).
        // A small direct-mapped cache instead of the JS Map, so lookups do not allocate.
        const int MemoSize = 4096;
        readonly double[] memoX = new double[MemoSize], memoZ = new double[MemoSize], memoY = new double[MemoSize];
        readonly bool[] memoSet = new bool[MemoSize];

        public SkierGround(CoreGrid grid, double seed = 178, Powder powder = null)
        {
            outer = new Winter(seed);
            var axis = grid.AxisCopy();
            wildLift = new Wild(outer).Drawn(axis);
            core = new CoreSurface(grid);
            axisMin = axis[0];
            axisMax = axis[axis.Length - 1];
            Powder = powder ?? new Powder((x, z) => InCore(x, z) ? core.At(x, z) : outer.Surface(x, z), axisMin, axisMax, (int)seed);
        }

        public bool InCore(double mx, double mz) => mx >= axisMin && mx < axisMax && mz >= axisMin && mz < axisMax;

        /// <summary>outerAt(mx, mz).y: Winter plus the wild lift (districtField's cut and pack come with the runs).</summary>
        double OuterY(double mx, double mz)
        {
            var key = (int)(((ulong)BitConverter.DoubleToInt64Bits(mx * 7919.13 + mz) * 0x9E3779B97F4A7C15UL) >> 52) & (MemoSize - 1);
            if (memoSet[key] && memoX[key] == mx && memoZ[key] == mz) return memoY[key];
            var y = outer.Surface(mx, mz) + wildLift(mx, mz);
            memoSet[key] = true; memoX[key] = mx; memoZ[key] = mz; memoY[key] = y;
            return y;
        }

        /// <summary>Keep the outer generator's memo caches bounded on a long session (they are memoization only).</summary>
        public void TrimCaches() => outer.TrimCaches(60_000);

        /// <summary>visualSurfaceAt(mx, mz).y: the snow as drawn, in mountain units (ramps and the berm come later).</summary>
        public double SurfaceY(double mx, double mz) => InCore(mx, mz) ? core.At(mx, mz) : OuterY(mx, mz);

        /// <summary>height(x, z): the drawn surface in metres.</summary>
        public double Height(double x, double z) => SurfaceY(x * M, z * M) / M;

        /// <summary>rideHeight: the hill with its bumps rounded off over <see cref="Soak"/> metres, as legs take them.</summary>
        public double RideHeight(double x, double z)
        {
            var y = SurfaceY(x * M, z * M);
            return 0.3 * y / M + 0.175 * (Height(x - Soak, z) + Height(x + Soak, z) + Height(x, z - Soak) + Height(x, z + Soak));
        }

        double IRideTerrain.Height(double x, double z) => RideHeight(x, z);

        public V3 Normal(double x, double z)
        {
            const double e = 0.8;
            return V3.Unit(new V3((RideHeight(x - e, z) - RideHeight(x + e, z)) / (2 * e), 1, (RideHeight(x, z - e) - RideHeight(x, z + e)) / (2 * e)));
        }

        /// <summary>snowAt: depth (m), firm, ice, rock. Untouched powder until the runs, ice and rock come in.</summary>
        public SnowAt Snow(double x, double z)
        {
            double mx = x * M, mz = z * M;
            const double firm = 0; // groomWeightAt: no runs yet
            var depth = Lerp(Powder.DepthAt(mx, mz), GroomedDepth, firm);
            return new SnowAt(depth, firm);
        }

        public bool HasSolids => true;

        public bool Collide(V3 p, double r, out SolidHit hit)
        {
            hit = default; // trees and built things come with the world
            return false;
        }

        /// <summary>skier.mjs downhillHeadingAt: the yaw straight down the drawn snow at (mx, mz).</summary>
        public double DownhillHeadingAt(double mx, double mz)
        {
            const double e = 0.04;
            var gx = SurfaceY(mx - e, mz) - SurfaceY(mx + e, mz);
            var gz = SurfaceY(mx, mz - e) - SurfaceY(mx, mz + e);
            if (JsMath.Hypot(gx, gz) > 1e-4) return Math.Atan2(gx, gz);
            return Math.Atan2(mx, mz);
        }

        static double Lerp(double a, double b, double t) => a + (b - a) * t;
    }
}
