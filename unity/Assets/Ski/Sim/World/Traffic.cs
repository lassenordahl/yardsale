using System;
using System.Collections.Generic;

namespace Ski.Sim.World
{
    /// <summary>
    /// Asked for by the owner: cars that leave the main village's car park, take the road out through the forest and are
    /// gone, others that arrive, and a few going round the mountain. Where each is depends only on the time.
    /// </summary>
    public sealed class Traffic
    {
        const double M = Units.Metre, Speed = 11.5 * M, PullOut = 4.5;

        public struct Pose
        {
            /// <summary>Where its wheels stand (units), which way it drives, and how much of it is there (0 as it comes and goes).</summary>
            public double X, Y, Z, Dx, Dy, Dz, Size;
        }

        sealed class Way
        {
            public (double x, double y, double z)[] At;
            public double[] S;
            public double Length => S[^1];
            /// <summary>Round and round, or from the car park out.</summary>
            public bool Loop;
        }

        struct Car { public int Way, Model; public double Start; public bool Back; }

        readonly List<Way> ways = new();
        readonly List<Car> cars = new();
        public int Count => cars.Count;
        public const int Models = 6;
        public int ModelOf(int k) => cars[k].Model;

        public Traffic(Country country)
        {
            var out_ = new List<(double, double, double)>();
            var home = country.Bases[0];
            // Up the village's own street first, from between its two car parks.
            for (var s = 50.0; s < Country.ToRoad - 4; s += 8) { var (x, z) = home.At(s, 0); out_.Add((x, home.Y, z)); }
            foreach (var p in country.Away.Line) out_.Add((p.X, p.Y, p.Z));
            Add(out_, false);
            var ring = new List<(double, double, double)>();
            foreach (var p in country.Trails.List[0].Line) ring.Add((p.X, p.Y, p.Z));
            Add(ring, true);
            for (var k = 0; k < 26; k++) cars.Add(new Car { Way = 0, Model = Pick(k), Back = k % 2 == 1, Start = (k + .37 * ((k * 7) % 5) / 5) / 26 });
            for (var k = 0; k < 44; k++) cars.Add(new Car { Way = 1, Model = Pick(k + 3), Back = k % 2 == 1, Start = (k + .6 * ((k * 3) % 7) / 7) / 44 });
        }

        static int Pick(int k) => k % 13 == 6 ? 5 : k * 7 % 5; // a bus now and then

        void Add(List<(double x, double y, double z)> at, bool loop)
        {
            var w = new Way { At = at.ToArray(), S = new double[at.Count], Loop = loop };
            for (var k = 1; k < at.Count; k++) w.S[k] = w.S[k - 1] + JsMath.Hypot(at[k].x - at[k - 1].x, at[k].z - at[k - 1].z);
            ways.Add(w);
        }

        /// <summary>Where car <paramref name="k"/> is after <paramref name="seconds"/>.</summary>
        public Pose At(int k, double seconds)
        {
            var car = cars[k];
            var way = ways[car.Way];
            double d, size = 1;
            if (way.Loop)
            {
                d = seconds * Speed / way.Length + car.Start;
                d = (d - Math.Floor(d)) * way.Length;
                if (car.Back) d = way.Length - d;
            }
            else
            {
                // From a stand, up to speed; arriving, the same the other way round.
                var whole = way.Length / Speed + PullOut;
                var t = seconds / whole + car.Start;
                t = (t - Math.Floor(t)) * whole;
                if (car.Back) t = whole - t;
                d = Math.Min(way.Length, Speed * (t - PullOut * (1 - Math.Exp(-t / PullOut))));
                size = Math.Max(0, Math.Min(1, Math.Min(t / 1.2, (whole - t) / 3)));
            }
            int lo = 0, hi = way.S.Length - 1;
            while (hi - lo > 1) { var mid = (lo + hi) / 2; if (way.S[mid] <= d) lo = mid; else hi = mid; }
            var (a, b) = (way.At[lo], way.At[hi]);
            double l = way.S[hi] - way.S[lo], u = l > 0 ? (d - way.S[lo]) / l : 0;
            // Turning between one stretch and the next, not at the corner.
            var (p, q) = (way.At[Math.Max(0, lo - 1)], way.At[Math.Min(way.At.Length - 1, hi + 1)]);
            double dx = (b.x - p.x) * (1 - u) + (q.x - a.x) * u, dz = (b.z - p.z) * (1 - u) + (q.z - a.z) * u, n = Math.Max(1e-9, JsMath.Hypot(dx, dz)), turn = car.Back ? -1 : 1;
            dx *= turn / n; dz *= turn / n;
            // On the right.
            const double lane = 1.9 * M;
            return new Pose { X = a.x + (b.x - a.x) * u - dz * lane, Y = a.y + (b.y - a.y) * u + .13 * M, Z = a.z + (b.z - a.z) * u + dx * lane, Dx = dx, Dy = l > 0 ? turn * (b.y - a.y) / l : 0, Dz = dz, Size = size };
        }
    }
}
