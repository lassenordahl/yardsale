namespace Ski.Sim
{
    /// <summary>
    /// The one place mountain units meet metres. The simulation runs in the web game's mountain units
    /// (<c>METRE = 0.075</c>: one metre is 0.075 units), in doubles, so it matches the JS goldens. The Unity scene is in
    /// metres. Convert here and only here.
    /// </summary>
    public static class Units
    {
        /// <summary>Mountain units per metre (winter.mjs / view.js METRE).</summary>
        public const double Metre = 0.075;

        public static double ToMetres(double units) => units / Metre;
        public static double ToUnits(double metres) => metres * Metre;
        public static float ToMetresF(double units) => (float)(units / Metre);
    }
}
