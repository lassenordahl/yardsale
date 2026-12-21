namespace Ski.Sim.Look
{
    /// <summary>
    /// The random numbers snow in the air is thrown with: the web uses Math.random, here a seeded LCG (the one
    /// reference/scripts/golden-spray.mjs puts in Math.random's place), so a test sees the same puffs every run.
    /// </summary>
    public sealed class SprayRandom
    {
        uint seed;
        public long Draws { get; private set; }

        public SprayRandom(uint seed = 1) => Reseed(seed);

        public void Reseed(uint s)
        {
            seed = s;
            Draws = 0;
        }

        /// <summary>Math.random: [0, 1).</summary>
        public double Next()
        {
            Draws++;
            seed = unchecked(seed * 1664525u + 1013904223u);
            return seed / 4294967296.0;
        }

        /// <summary>skier.mjs / spray.mjs rnd(a, b).</summary>
        public double Range(double a, double b) => a + Next() * (b - a);
    }
}
