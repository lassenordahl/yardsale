using System;

namespace Ski.Sim.World
{
    /// <summary>wind-lip.mjs: the natural kicker on site 11, shaped into the core mesh.</summary>
    public static class WindLip
    {
        /// <summary>The site 11 values the frozen seed-178 mesh was shaped with (winterLip).</summary>
        public struct LipSite
        {
            public double Seed, X, Z, S, C, Tilt, Size;
        }

        public static readonly LipSite Winter178 = new()
        {
            Seed = 2318848842, X = -6.992370718264008, Z = -3.5852717943127512, S = -0.8733301652324341,
            C = -0.48712875350885343, Tilt = -0.10376470588235293, Size = 0.47,
        };

        static double Ease(double x)
        {
            var u = JsMath.Min(1, JsMath.Max(0, x));
            return u * u * (3 - 2 * u);
        }

        /// <summary>Rise relative to the descending approach, not the horizon.</summary>
        public static double LiftDegrees(LipSite site) => 6.5 + 3 * ((uint)JsMath.ToInt32(site.Seed) / 4294967296.0);

        const double Metre = .03, Gravity = 9.81;

        public static void Shape(GroundMesh g, Func<double, double, double> height, LipSite site)
        {
            double x = site.X, z = site.Z, s = site.S, c = site.C, tilt = site.Tilt;
            var p = g.Position;
            var snow = g.Snow;
            var start = height(x - s, z - c);
            const double grade = -.73;
            var exit = Math.Tan(Math.Atan(grade) + LiftDegrees(site) * Math.PI / 180);
            const double length = 17, straight = 5;
            var crown = grade / Metre + (exit - grade) * (length / 2 + straight);
            var v2 = JsMath.Pow(10, 2) - 2 * Gravity * crown;
            var fall = Gravity * (1 + JsMath.Pow(exit, 2)) / (2 * v2);
            double Profile(double d)
            {
                if (d < -straight)
                {
                    var u = JsMath.Max(0, 1 + (d + straight) / length);
                    return grade * (d + 1 / Metre) + (exit - grade) * length * JsMath.Pow(u, 3) * (1 - u / 2);
                }
                if (d < 0) return crown + exit * d;
                var arc = crown + exit * d - fall * d * d;
                var gap = .15 * (d - 29) * Ease(d / 4.5);
                const double match = 27;
                var slope = exit - 2 * fall * match + .20;
                var target = crown + exit * match - fall * match * match + slope * (d - match);
                return arc + gap + Ease((d - 8) / 8) * (target - arc - gap);
            }
            for (var i = 0; i < snow.Length; i++)
            {
                double dx = (p[3 * i] - x) / Metre, dz = (p[3 * i + 2] - z) / Metre;
                if (Math.Abs(dx) > 60 || Math.Abs(dz) > 60 || snow[i] < .035) continue;
                double q = dx * c - dz * s, t = dx * s + dz * c;
                var edge = Ease((Math.Abs(q) - 10) / 14);
                var d = t + (.02 * q * q - tilt * q) * edge;
                var w = (1 - edge) * Ease((d + 36) / 10) * Ease((45 - d) / 15);
                if (w == 0) continue;
                var shoulder = q * q * Ease((Math.Abs(q) - 2) / 10);
                var y = start + Metre * (Profile(d) - shoulder * (.009 + (.004 + .0015 * Ease((Math.Abs(q) - 6) / 4)) * Math.Exp(-(d * d) / 180) +
                                                                   .013 * Math.Exp(-JsMath.Pow(d - 12, 2) / 42)));
                var change = w * JsMath.Max(.035 - snow[i], y - p[3 * i + 1]);
                p[3 * i + 1] = (float)(p[3 * i + 1] + change);
                snow[i] = (float)(snow[i] + change);
            }
        }
    }
}
