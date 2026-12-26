namespace Ski.Sim.Ride
{
    /// <summary>rider.mjs terrain.snow(x, z): loose depth (m), firm 0..1 groomed, ice 0|1, rough 0..1 old ruts, rock 0..1.</summary>
    public struct SnowAt
    {
        public double Depth, Firm, Ice, Rough, Rock;
        public SnowAt(double depth, double firm, double ice = 0, double rough = 0, double rock = 0)
        {
            Depth = depth; Firm = firm; Ice = ice; Rough = rough; Rock = rock;
        }
    }

    /// <summary>rider.mjs terrain.collide(p, r): something solid. Soft ones are skied through, keeping Keep of the speed.</summary>
    public struct SolidHit
    {
        public string Kind;
        public double Nx, Nz, Depth;
        public bool Soft;
        /// <summary><c>hit.keep ?? 1</c>.</summary>
        public double Keep;
        /// <summary>How far its top stands over the skier's feet (metres); 0 when it is not known (as tall as they are).</summary>
        public double Top;
    }

    /// <summary>The rider's terrain interface (rider.mjs header). Metres, +y up, the mountain's x and z.</summary>
    public interface IRideTerrain
    {
        double Height(double x, double z);
        /// <summary>The height at a point looked at from afar: near enough, and cheap.</summary>
        double Rough(double x, double z) => Height(x, z);
        V3 Normal(double x, double z);
        SnowAt Snow(double x, double z);
        /// <summary>False when the terrain has no solids at all (<c>!terrain.collide</c>).</summary>
        bool HasSolids { get; }
        bool Collide(V3 p, double r, out SolidHit hit);
    }
}
