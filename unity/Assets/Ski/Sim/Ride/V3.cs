namespace Ski.Sim.Ride
{
    /// <summary>The rider's [x, y, z] arrays as a value type: doubles, component-wise in the JS order, no allocation.</summary>
    public struct V3
    {
        public double X, Y, Z;
        public V3(double x, double y, double z) { X = x; Y = y; Z = z; }

        public static readonly V3 Zero = new(0, 0, 0);
        public static readonly V3 Up = new(0, 1, 0);

        public double this[int i] => i == 0 ? X : i == 1 ? Y : Z;

        /// <summary>rider.mjs dot: a0*b0 + a1*b1 + a2*b2.</summary>
        public static double Dot(V3 a, V3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        /// <summary>rider.mjs len: Math.hypot of the three.</summary>
        public static double Len(V3 a) => JsMath.Hypot(a.X, a.Y, a.Z);
        public static V3 Cross(V3 a, V3 b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        /// <summary>rider.mjs unit: divided by len, or by 1 for a zero vector.</summary>
        public static V3 Unit(V3 a)
        {
            var l = Len(a);
            if (l == 0 || double.IsNaN(l)) l = 1;
            return new V3(a.X / l, a.Y / l, a.Z / l);
        }

        public override string ToString() => $"[{X}, {Y}, {Z}]";
    }
}
