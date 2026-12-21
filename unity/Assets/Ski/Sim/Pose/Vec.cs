using System;

namespace Ski.Sim.Pose
{
    /// <summary>three.js Vector3 as a value type, with its arithmetic (length is the square root of the sum).</summary>
    public struct Vec
    {
        public double X, Y, Z;
        public Vec(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static readonly Vec Zero = new(0, 0, 0), UnitX = new(1, 0, 0), UnitY = new(0, 1, 0), UnitZ = new(0, 0, 1);

        public static Vec operator +(Vec a, Vec b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec operator -(Vec a, Vec b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec operator -(Vec a) => new(-a.X, -a.Y, -a.Z);
        public static Vec operator *(Vec a, double s) => new(a.X * s, a.Y * s, a.Z * s);
        public static Vec operator *(double s, Vec a) => new(a.X * s, a.Y * s, a.Z * s);

        public double Dot(Vec b) => X * b.X + Y * b.Y + Z * b.Z;
        public Vec Cross(Vec b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
        public double LengthSq => X * X + Y * Y + Z * Z;
        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
        /// <summary>three normalize: divided by the length, or by 1 when it is 0.</summary>
        public Vec Normalized { get { var l = Length; if (l == 0) l = 1; return new Vec(X / l, Y / l, Z / l); } }
        /// <summary>a.addScaledVector(b, s).</summary>
        public Vec AddScaled(Vec b, double s) => new(X + b.X * s, Y + b.Y * s, Z + b.Z * s);
        /// <summary>The part across unit n.</summary>
        public Vec Across(Vec n) => AddScaled(n, -Dot(n));
        public double DistanceTo(Vec b) => (this - b).Length;
        public double AngleTo(Vec b)
        {
            var d = Math.Sqrt(LengthSq * b.LengthSq);
            if (d == 0) return Math.PI / 2;
            var t = Dot(b) / d;
            return Math.Acos(Math.Max(-1, Math.Min(1, t)));
        }
        public override string ToString() => $"({X}, {Y}, {Z})";
    }

    /// <summary>three.js Quaternion as a value type: multiply, invert (conjugate), slerp, setFromRotationMatrix.</summary>
    public struct Quat
    {
        public double X, Y, Z, W;
        public Quat(double x, double y, double z, double w) { X = x; Y = y; Z = z; W = w; }
        public static readonly Quat Identity = new(0, 0, 0, 1);

        /// <summary>a.multiply(b): a then b in three's order (a * b).</summary>
        public static Quat operator *(Quat a, Quat b) => new(
            a.X * b.W + a.W * b.X + a.Y * b.Z - a.Z * b.Y,
            a.Y * b.W + a.W * b.Y + a.Z * b.X - a.X * b.Z,
            a.Z * b.W + a.W * b.Z + a.X * b.Y - a.Y * b.X,
            a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

        public Quat Inverse => new(-X, -Y, -Z, W);
        public double Dot(Quat b) => X * b.X + Y * b.Y + Z * b.Z + W * b.W;

        public Quat Normalized
        {
            get
            {
                var l = Math.Sqrt(X * X + Y * Y + Z * Z + W * W);
                if (l == 0) return Identity;
                l = 1 / l;
                return new Quat(X * l, Y * l, Z * l, W * l);
            }
        }

        /// <summary>three slerp: the short way, lerp and normalise near 0.</summary>
        public Quat Slerp(Quat b, double t)
        {
            if (t <= 0) return this;
            if (t >= 1) return b;
            double x = b.X, y = b.Y, z = b.Z, w = b.W;
            var dot = Dot(b);
            if (dot < 0) { x = -x; y = -y; z = -z; w = -w; dot = -dot; }
            var s = 1 - t;
            if (dot < 0.9995)
            {
                var theta = Math.Acos(dot);
                var sin = Math.Sin(theta);
                s = Math.Sin(s * theta) / sin;
                t = Math.Sin(t * theta) / sin;
                return new Quat(X * s + x * t, Y * s + y * t, Z * s + z * t, W * s + w * t);
            }
            return new Quat(X * s + x * t, Y * s + y * t, Z * s + z * t, W * s + w * t).Normalized;
        }

        /// <summary>v.applyQuaternion(q).</summary>
        public Vec Rotate(Vec v)
        {
            double tx = 2 * (Y * v.Z - Z * v.Y), ty = 2 * (Z * v.X - X * v.Z), tz = 2 * (X * v.Y - Y * v.X);
            return new Vec(v.X + W * tx + Y * tz - Z * ty, v.Y + W * ty + Z * tx - X * tz, v.Z + W * tz + X * ty - Y * tx);
        }

        /// <summary>setFromRotationMatrix(makeBasis(x, y, z)): columns x, y, z.</summary>
        public static Quat FromBasis(Vec x, Vec y, Vec z)
        {
            double m11 = x.X, m12 = y.X, m13 = z.X, m21 = x.Y, m22 = y.Y, m23 = z.Y, m31 = x.Z, m32 = y.Z, m33 = z.Z;
            var trace = m11 + m22 + m33;
            if (trace > 0)
            {
                var s = 0.5 / Math.Sqrt(trace + 1.0);
                return new Quat((m32 - m23) * s, (m13 - m31) * s, (m21 - m12) * s, 0.25 / s);
            }
            if (m11 > m22 && m11 > m33)
            {
                var s = 2.0 * Math.Sqrt(1.0 + m11 - m22 - m33);
                return new Quat(0.25 * s, (m12 + m21) / s, (m13 + m31) / s, (m32 - m23) / s);
            }
            if (m22 > m33)
            {
                var s = 2.0 * Math.Sqrt(1.0 + m22 - m11 - m33);
                return new Quat((m12 + m21) / s, 0.25 * s, (m23 + m32) / s, (m13 - m31) / s);
            }
            {
                var s = 2.0 * Math.Sqrt(1.0 + m33 - m11 - m22);
                return new Quat((m13 + m31) / s, (m23 + m32) / s, 0.25 * s, (m21 - m12) / s);
            }
        }
    }
}
