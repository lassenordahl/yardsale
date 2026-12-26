using System.Collections.Generic;
using System.IO;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.Sim.Paint;
using Ski.Sim.World;

namespace Ski.Tests.Sim
{
    /// <summary>The mountain the game is played on: the ridges, with all that stands on them, built once for every test.</summary>
    public static class RangeWorld
    {
        static WorldResult world;
        static Country country;
        static List<List<LiftPoint>> express;
        static Winter winter;

        /// <summary>The land's own height function, for tests on one thread at a time.</summary>
        public static Winter Snow => winter ??= new Winter(178, ridges: true);

        public static CoreGrid Grid() => CoreGrid.FromBytes(File.ReadAllBytes(Path.Combine(Goldens.Root, "unity/Assets/StreamingAssets/ski/range.bin")));

        static List<List<LiftPoint>> Express => express ??= Ski.Sim.World.Country.SummitLines(Snow.Surface, Snow.Land, 178);

        public static Country Country() => country ??= Ski.Sim.World.Country.Plan(Snow.Surface, 178, Snow.Land, Express);

        static bool coursed;

        /// <summary>The country's race courses laid out on <paramref name="ground"/> (<see cref="Ground"/> with the country), the once.</summary>
        public static void Coursed(SkierGround ground)
        {
            if (!coursed) Country().SetCourses(ground.Bare);
            coursed = true;
        }

        public static WorldResult World()
        {
            if (world != null) return world;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var w = Ski.Sim.World.World.Prepare(GroundMesh.FromGrid(Grid()), 178, _ => throw new System.InvalidOperationException("authored"), ridges: true, express: Express,
                mark: m => System.Console.WriteLine($"  {watch.ElapsedMilliseconds} ms {m}"));
            Ski.Sim.World.World.Furnish(w, m => System.Console.WriteLine($"  {watch.ElapsedMilliseconds} ms {m}"));
            Country().Starts(w); // as the game does: the starts below the resort are starts too
            return world = w;
        }

        /// <summary>A skier's ground on it, with or without what is below the resort, and its crags and rails to run into.</summary>
        public static SkierGround Ground(bool withCountry)
        {
            var w = World();
            var axis = Grid().AxisCopy();
            if (w.Crags == null) Ski.Sim.World.World.PlaceCrags(w, (x, z) => SkierGround.CoverAt(axis, w.Mesh.Snow, Snow, x, z));
            var columns = new List<Crags.Column>();
            Crags.Build(w.Crags, w.Surface, new Crags.Mesh(), columns);
            var solids = new List<(Painted, bool)> { (w.LiftPaint.Solid.Mesh, false), (w.LiftPaint.Fence.Mesh, true), (w.Edging.Mesh, false) };
            var grid = SolidGrid.Build(solids, w.Surface, .4 * Units.Metre, 1.7 * Units.Metre, columns);
            var had = w.Country;
            w.Country = withCountry ? Country() : null;
            // The world is every test's: the country is only lent to it while the ground is made.
            try { return new SkierGround(w, axis) { Built = grid }; }
            finally { w.Country = had; }
        }
    }
}
