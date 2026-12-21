using System;
using Ski.Sim.Ride;
using System.Collections.Generic;

namespace Ski.Sim.World
{
    /// <summary>
    /// three.js CatmullRomCurve3 (open, centripetal) with Curve's arc-length table (200 divisions), getPointAt and
    /// getTangentAt, in doubles as three computes them. The runs are drawn on it, so they must match exactly.
    /// </summary>
    public sealed class CatmullRom
    {
        public readonly V3[] Points;
        double[] lengths;
        const int Divisions = 200;

        public CatmullRom(IReadOnlyList<V3> points)
        {
            Points = new V3[points.Count];
            for (var i = 0; i < Points.Length; i++) Points[i] = points[i];
        }

        struct Poly
        {
            double c0, c1, c2, c3;

            public void Init(double x0, double x1, double t0, double t1)
            {
                c0 = x0;
                c1 = t0;
                c2 = -3 * x0 + 3 * x1 - 2 * t0 - t1;
                c3 = 2 * x0 - 2 * x1 + t0 + t1;
            }

            public void Nonuniform(double x0, double x1, double x2, double x3, double dt0, double dt1, double dt2)
            {
                var t1 = (x1 - x0) / dt0 - (x2 - x0) / (dt0 + dt1) + (x2 - x1) / dt1;
                var t2 = (x2 - x1) / dt1 - (x3 - x1) / (dt1 + dt2) + (x3 - x2) / dt2;
                t1 *= dt1;
                t2 *= dt1;
                Init(x1, x2, t1, t2);
            }

            public double Calc(double t)
            {
                var t2 = t * t;
                var t3 = t2 * t;
                return c0 + c1 * t + c2 * t2 + c3 * t3;
            }
        }

        static double DistanceSquared(V3 a, V3 b)
        {
            double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
            return dx * dx + dy * dy + dz * dz;
        }

        public V3 GetPoint(double t)
        {
            var points = Points;
            var l = points.Length;
            var p = (l - 1) * t;
            var intPoint = (int)Math.Floor(p);
            var weight = p - intPoint;
            if (weight == 0 && intPoint == l - 1)
            {
                intPoint = l - 2;
                weight = 1;
            }
            var p0 = intPoint > 0 ? points[(intPoint - 1) % l]
                : new V3(points[0].X - points[1].X + points[0].X, points[0].Y - points[1].Y + points[0].Y, points[0].Z - points[1].Z + points[0].Z);
            var p1 = points[intPoint % l];
            var p2 = points[(intPoint + 1) % l];
            var p3 = intPoint + 2 < l ? points[(intPoint + 2) % l]
                : new V3(points[l - 1].X - points[l - 2].X + points[l - 1].X, points[l - 1].Y - points[l - 2].Y + points[l - 1].Y,
                    points[l - 1].Z - points[l - 2].Z + points[l - 1].Z);
            var dt0 = Math.Pow(DistanceSquared(p0, p1), 0.25);
            var dt1 = Math.Pow(DistanceSquared(p1, p2), 0.25);
            var dt2 = Math.Pow(DistanceSquared(p2, p3), 0.25);
            if (dt1 < 1e-4) dt1 = 1.0;
            if (dt0 < 1e-4) dt0 = dt1;
            if (dt2 < 1e-4) dt2 = dt1;
            Poly px = default, py = default, pz = default;
            px.Nonuniform(p0.X, p1.X, p2.X, p3.X, dt0, dt1, dt2);
            py.Nonuniform(p0.Y, p1.Y, p2.Y, p3.Y, dt0, dt1, dt2);
            pz.Nonuniform(p0.Z, p1.Z, p2.Z, p3.Z, dt0, dt1, dt2);
            return new V3(px.Calc(weight), py.Calc(weight), pz.Calc(weight));
        }

        public double[] GetLengths()
        {
            if (lengths != null) return lengths;
            var cache = new double[Divisions + 1];
            var last = GetPoint(0);
            double sum = 0;
            for (var p = 1; p <= Divisions; p++)
            {
                var current = GetPoint((double)p / Divisions);
                sum += Math.Sqrt(DistanceSquared(current, last));
                cache[p] = sum;
                last = current;
            }
            return lengths = cache;
        }

        public double GetLength()
        {
            var l = GetLengths();
            return l[l.Length - 1];
        }

        public double GetUtoTmapping(double u)
        {
            var arcLengths = GetLengths();
            var il = arcLengths.Length;
            var targetArcLength = u * arcLengths[il - 1];
            int low = 0, high = il - 1, i = 0;
            while (low <= high)
            {
                i = (int)Math.Floor(low + (high - low) / 2.0);
                var comparison = arcLengths[i] - targetArcLength;
                if (comparison < 0) low = i + 1;
                else if (comparison > 0) high = i - 1;
                else { high = i; break; }
            }
            i = high;
            if (arcLengths[i] == targetArcLength) return (double)i / (il - 1);
            var lengthBefore = arcLengths[i];
            var lengthAfter = arcLengths[i + 1];
            var segmentLength = lengthAfter - lengthBefore;
            var segmentFraction = (targetArcLength - lengthBefore) / segmentLength;
            return (i + segmentFraction) / (il - 1);
        }

        public V3 GetPointAt(double u) => GetPoint(GetUtoTmapping(u));

        public V3 GetTangent(double t)
        {
            const double delta = 0.0001;
            var t1 = t - delta;
            var t2 = t + delta;
            if (t1 < 0) t1 = 0;
            if (t2 > 1) t2 = 1;
            var pt1 = GetPoint(t1);
            var pt2 = GetPoint(t2);
            double x = pt2.X - pt1.X, y = pt2.Y - pt1.Y, z = pt2.Z - pt1.Z;
            var length = Math.Sqrt(x * x + y * y + z * z);
            var s = 1 / (length != 0 ? length : 1);
            return new V3(x * s, y * s, z * s);
        }

        public V3 GetTangentAt(double u) => GetTangent(GetUtoTmapping(u));
    }
}
