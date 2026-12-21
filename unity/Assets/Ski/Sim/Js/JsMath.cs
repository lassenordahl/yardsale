using System;
using System.Globalization;
using System.Numerics;

namespace Ski.Sim
{
    /// <summary>
    /// JavaScript number semantics the ported code leans on, so C# results match the JS goldens bit for bit where the
    /// maths allows. <c>Math.hypot</c> follows V8's Kahan-summed algorithm, <c>Math.round</c> rounds halves up,
    /// <c>Math.log1p</c> is fdlibm's (as in V8). Transcendentals that both runtimes compute to within an ulp
    /// (exp, sin, cos, pow, atan2, tanh) go to System.Math; goldens allow for that ulp.
    /// </summary>
    public static class JsMath
    {
        public const double PI = Math.PI;

        /// <summary>ToInt32 of a JS number: modulo 2^32 into the signed range.</summary>
        public static int ToInt32(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return 0;
            if (value >= int.MinValue && value <= int.MaxValue) return (int)value;
            var m = Math.Truncate(value) % 4294967296.0;
            if (m < 0) m += 4294967296.0;
            return unchecked((int)(uint)m);
        }

        public static int Imul(int a, int b) => unchecked(a * b);

        /// <summary>V8's Math.hypot for two arguments: scale by the larger magnitude, Kahan-sum the squares.</summary>
        public static double Hypot(double x, double y)
        {
            if (double.IsInfinity(x) || double.IsInfinity(y)) return double.PositiveInfinity;
            if (double.IsNaN(x) || double.IsNaN(y)) return double.NaN;
            double ax = Math.Abs(x), ay = Math.Abs(y);
            var max = ax > ay ? ax : ay;
            if (max == 0) return 0;
            double sum = 0, compensation = 0;
            var n = ax / max;
            var summand = n * n - compensation;
            var preliminary = sum + summand;
            compensation = preliminary - sum - summand;
            sum = preliminary;
            n = ay / max;
            summand = n * n - compensation;
            preliminary = sum + summand;
            sum = preliminary;
            return Math.Sqrt(sum) * max;
        }

        /// <summary>V8's Math.hypot for three arguments.</summary>
        public static double Hypot(double x, double y, double z)
        {
            if (double.IsInfinity(x) || double.IsInfinity(y) || double.IsInfinity(z)) return double.PositiveInfinity;
            if (double.IsNaN(x) || double.IsNaN(y) || double.IsNaN(z)) return double.NaN;
            double ax = Math.Abs(x), ay = Math.Abs(y), az = Math.Abs(z);
            var max = ax;
            if (ay > max) max = ay;
            if (az > max) max = az;
            if (max == 0) return 0;
            double sum = 0, compensation = 0;
            Kahan(ax / max, ref sum, ref compensation);
            Kahan(ay / max, ref sum, ref compensation);
            Kahan(az / max, ref sum, ref compensation);
            return Math.Sqrt(sum) * max;
        }

        static void Kahan(double n, ref double sum, ref double compensation)
        {
            var summand = n * n - compensation;
            var preliminary = sum + summand;
            compensation = preliminary - sum - summand;
            sum = preliminary;
        }

        /// <summary>JS Math.round: halves round toward +infinity.</summary>
        public static double Round(double x)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) return x;
            var r = Math.Ceiling(x);
            if (r - 0.5 > x) r -= 1;
            return r == 0 && x < 0 ? -0.0 : r;
        }

        public static double Fround(double x) => (float)x;

        public static double Sign(double x) => double.IsNaN(x) ? double.NaN : x > 0 ? 1 : x < 0 ? -1 : x;

        public static double Exp(double x) => Math.Exp(x);
        public static double Sin(double x) => Math.Sin(x);
        public static double Cos(double x) => Math.Cos(x);
        public static double Tanh(double x) => Math.Tanh(x);
        public static double Atan2(double y, double x) => Math.Atan2(y, x);
        public static double Pow(double x, double y) => Math.Pow(x, y);
        public static double Max(double a, double b)
        {
            if (double.IsNaN(a) || double.IsNaN(b)) return double.NaN;
            if (a > b) return a;
            if (b > a) return b;
            return double.IsNegative(a) ? b : a;
        }

        public static double Min(double a, double b)
        {
            if (double.IsNaN(a) || double.IsNaN(b)) return double.NaN;
            if (a < b) return a;
            if (b < a) return b;
            return double.IsNegative(a) ? a : b;
        }

        /// <summary>fdlibm s_log1p.c, as V8's ieee754::log1p.</summary>
        public static double Log1p(double x)
        {
            const double ln2_hi = 6.93147180369123816490e-01, ln2_lo = 1.90821492927058770002e-10, two54 = 1.80143985094819840000e+16;
            const double Lp1 = 6.666666666666735130e-01, Lp2 = 3.999999999940941908e-01, Lp3 = 2.857142874366239149e-01,
                Lp4 = 2.222219843214978396e-01, Lp5 = 1.818357216161805012e-01, Lp6 = 1.531383769920937332e-01,
                Lp7 = 1.479819860511658591e-01;
            double hfsq, f = 0, c = 0, s, z, R, u;
            int k, hx, hu = 0, ax;
            hx = High(x);
            ax = hx & 0x7fffffff;
            k = 1;
            if (hx < 0x3FDA827A)
            {
                if (ax >= 0x3ff00000)
                {
                    if (x == -1.0) return double.NegativeInfinity;
                    return double.NaN;
                }
                if (ax < 0x3e200000)
                {
                    if (two54 + x > 0 && ax < 0x3c900000) return x;
                    return x - x * x * 0.5;
                }
                if (hx > 0 || hx <= unchecked((int)0xbfd2bec4))
                {
                    k = 0;
                    f = x;
                    hu = 1;
                }
            }
            if (hx >= 0x7ff00000) return x + x;
            if (k != 0)
            {
                if (hx < 0x43400000)
                {
                    u = 1.0 + x;
                    hu = High(u);
                    k = (hu >> 20) - 1023;
                    c = k > 0 ? 1.0 - (u - x) : x - (u - 1.0);
                    c /= u;
                }
                else
                {
                    u = x;
                    hu = High(u);
                    k = (hu >> 20) - 1023;
                    c = 0;
                }
                hu &= 0x000fffff;
                if (hu < 0x6a09e)
                {
                    u = WithHigh(u, hu | 0x3ff00000);
                }
                else
                {
                    k += 1;
                    u = WithHigh(u, hu | 0x3fe00000);
                    hu = (0x00100000 - hu) >> 2;
                }
                f = u - 1.0;
            }
            hfsq = 0.5 * f * f;
            if (hu == 0)
            {
                if (f == 0)
                {
                    if (k == 0) return 0;
                    c += k * ln2_lo;
                    return k * ln2_hi + c;
                }
                R = hfsq * (1.0 - 0.66666666666666666 * f);
                if (k == 0) return f - R;
                return k * ln2_hi - (R - (k * ln2_lo + c) - f);
            }
            s = f / (2.0 + f);
            z = s * s;
            R = z * (Lp1 + z * (Lp2 + z * (Lp3 + z * (Lp4 + z * (Lp5 + z * (Lp6 + z * Lp7))))));
            if (k == 0) return f - (hfsq - s * (hfsq + R));
            return k * ln2_hi - (hfsq - (s * (hfsq + R) + (k * ln2_lo + c)) - f);
        }

        static int High(double x) => (int)(BitConverter.DoubleToInt64Bits(x) >> 32);

        static double WithHigh(double x, int high)
        {
            var low = BitConverter.DoubleToInt64Bits(x) & 0xffffffffL;
            return BitConverter.Int64BitsToDouble(((long)high << 32) | low);
        }

        /// <summary>
        /// <c>Number(x.toFixed(digits))</c>: rounds the exact binary value of x to <paramref name="digits"/> decimals,
        /// halves away from zero (ECMA-262 Number.prototype.toFixed), then reads the decimal back as a double.
        /// </summary>
        public static double ToFixed(double x, int digits)
        {
            if (double.IsNaN(x) || double.IsInfinity(x) || Math.Abs(x) >= 1e21) return x;
            var negative = x < 0;
            var bits = BitConverter.DoubleToInt64Bits(Math.Abs(x));
            var exponent = (int)((bits >> 52) & 0x7ff);
            var mantissa = bits & 0xfffffffffffffL;
            if (exponent == 0) exponent = 1; else mantissa |= 1L << 52;
            exponent -= 1075; // |x| = mantissa * 2^exponent exactly
            // n = round(|x| * 10^digits), with the halves going up.
            var scaled = new BigInteger(mantissa) * BigInteger.Pow(10, digits);
            BigInteger n;
            if (exponent >= 0) n = scaled << exponent;
            else
            {
                var divisor = BigInteger.One << -exponent;
                n = BigInteger.DivRem(scaled, divisor, out var rest);
                if (rest * 2 >= divisor) n += 1;
            }
            var text = n.ToString(CultureInfo.InvariantCulture).PadLeft(digits + 1, '0');
            if (digits > 0) text = text.Substring(0, text.Length - digits) + "." + text.Substring(text.Length - digits);
            var value = double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
            return negative ? -value : value;
        }

        /// <summary>JS <c>String(number)</c> for the plain range: the shortest decimal that reads back the same.</summary>
        public static string NumberToString(double x)
        {
            if (x == 0) return "0";
            return x.ToString("R", CultureInfo.InvariantCulture);
        }
    }
}
