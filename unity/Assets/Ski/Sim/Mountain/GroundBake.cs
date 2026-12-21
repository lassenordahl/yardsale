using System;
using System.Collections.Generic;
using Ski.Sim.Paint;
using Ski.Sim.World;

namespace Ski.Sim.Mountain
{
    /// <summary>
    /// What world.mjs build() prepares for the ground shader, engine-free: the core axis as piecewise-uniform pieces
    /// (core.mjs axisIndex), the padded cover grid (apronCover / coverTexture), the padded height grid the horizon march
    /// reads (horizonShadow) and that march itself, the two baked shadow views (bake's orthographic sun camera), the
    /// windrow texture (berms.mjs bermTexture) and the race dye's per-course constants (race.mjs racePaint).
    /// </summary>
    public static class GroundBake
    {
        public const double CoverScale = .08;
        /// <summary>world.mjs: the sun the ground is lit by, normalize(.90, .81, -.44).</summary>
        public static readonly (double x, double y, double z) Ld = Norm(.9, .81, -.44);

        static (double, double, double) Norm(double x, double y, double z)
        {
            var l = Math.Sqrt(x * x + y * y + z * z);
            return (x / l, y / l, z / l);
        }

        /// <summary>One uniform stretch of the core axis: from vertex index I at X, D apart (core.mjs axisIndex).</summary>
        public readonly struct Piece
        {
            public readonly double I, X, D;
            public Piece(double i, double x, double d) { I = i; X = x; D = d; }
        }

        /// <summary>core.mjs axisIndex: the axis cut where its spacing changes by more than 1e-4.</summary>
        public static Piece[] AxisPieces(float[] axis)
        {
            var pieces = new List<Piece>();
            for (var i = 1; i < axis.Length; i++)
            {
                var d = (double)axis[i] - axis[i - 1];
                if (pieces.Count == 0 || Math.Abs(d - pieces[pieces.Count - 1].D) > 1e-4) pieces.Add(new Piece(i - 1, axis[i - 1], d));
            }
            return pieces.ToArray();
        }

        /// <summary>coreIndex(x): a world coordinate as a fractional core vertex index.</summary>
        public static double CoreIndex(Piece[] pieces, double x)
        {
            for (var k = 1; k < pieces.Length; k++)
                if (x < pieces[k].X) return pieces[k - 1].I + (x - pieces[k - 1].X) / pieces[k - 1].D;
            var last = pieces[pieces.Length - 1];
            return last.I + (x - last.X) / last.D;
        }

        /// <summary>
        /// core.mjs apronCover: a grid of cover padded with one ring of true samples (depthAt beyond the edge), so the
        /// smooth lookup on either side of a shared edge sees the same neighbours. Returns (grid, w, h).
        /// </summary>
        public static (float[] grid, int w, int h) ApronCover(float[] snow, float[] xs, float[] zs, Func<double, double, double> depthAt)
        {
            int nx = xs.Length, nz = zs.Length, w = nx + 2, h = nz + 2;
            double X(int i) => i < 0 ? 2.0 * xs[0] - xs[1] : i >= nx ? 2.0 * xs[nx - 1] - xs[nx - 2] : xs[i];
            double Z(int j) => j < 0 ? 2.0 * zs[0] - zs[1] : j >= nz ? 2.0 * zs[nz - 1] - zs[nz - 2] : zs[j];
            var grid = new float[w * h];
            for (var j = -1; j <= nz; j++)
                for (var i = -1; i <= nx; i++)
                {
                    var inside = i >= 0 && j >= 0 && i < nx && j < nz;
                    grid[(j + 1) * w + i + 1] = inside ? snow[j * nx + i] : (float)depthAt(X(i), Z(j));
                }
            return (grid, w, h);
        }

        /// <summary>core.mjs coverTexture: cover / coverScale as bytes (red channel, nearest).</summary>
        public static byte[] CoverBytes(float[] grid)
        {
            var data = new byte[grid.Length];
            for (var i = 0; i < grid.Length; i++) data[i] = (byte)JsMath.Round(255 * Math.Min(1, Math.Max(0, grid[i] / CoverScale)));
            return data;
        }

        /// <summary>
        /// horizonShadow's height texture: the core's corner heights padded with one ring of the height function
        /// (bed + depth) beyond the edge. w = axis.Length + 2 a side.
        /// </summary>
        public static float[] HorizonHeights(float[] position, float[] axis, Func<double, double, double> outer)
        {
            int n = axis.Length, w = n + 2;
            double X(int i) => i < 0 ? 2.0 * axis[0] - axis[1] : i >= n ? 2.0 * axis[n - 1] - axis[n - 2] : axis[i];
            var heights = new float[w * w];
            for (var j = -1; j <= n; j++)
                for (var i = -1; i <= n; i++)
                    heights[(j + 1) * w + i + 1] = i >= 0 && j >= 0 && i < n && j < n ? position[3 * (j * n + i) + 1] : (float)outer(X(i), X(j));
            return heights;
        }

        /// <summary>horizonShadow height(q): bilinear over the padded grid, nearest texels as the web's NearestFilter.</summary>
        public static double HorizonHeight(float[] heights, int w, Piece[] pieces, double qx, double qz)
        {
            double fx = CoreIndex(pieces, qx) + 1, fz = CoreIndex(pieces, qz) + 1;
            double ix = Math.Floor(fx), iz = Math.Floor(fz), tx = fx - ix, tz = fz - iz;
            int cx = (int)Math.Min(Math.Max(ix, 0), w - 2), cz = (int)Math.Min(Math.Max(iz, 0), w - 2);
            double a = heights[cz * w + cx], b = heights[cz * w + cx + 1], d = heights[(cz + 1) * w + cx], e = heights[(cz + 1) * w + cx + 1];
            return Mix(Mix(a, b, tx), Mix(d, e, tx), tz);
        }

        static double Mix(double a, double b, double t) => a + (b - a) * t;
        static double Smoothstep(double e0, double e1, double x) { var t = Math.Min(1, Math.Max(0, (x - e0) / (e1 - e0))); return t * t * (3 - 2 * t); }

        /// <summary>
        /// The horizon march at one point (world.mjs horizonShadow main): how far the ground towards the sun rises over
        /// a ray from (qx, qz), widening a penumbra with distance. 0 lit, 1 in shadow. The game runs this on the GPU
        /// (Ski/GroundHorizon) as the web does; this is the reference it is tested against.
        /// </summary>
        public static double HorizonAt(float[] heights, int w, Piece[] pieces, double qx, double qz)
        {
            var dl = Math.Sqrt(Ld.x * Ld.x + Ld.z * Ld.z);
            double dx = Ld.x / dl, dz = Ld.z / dl, rise = Ld.y / dl;
            var y0 = HorizonHeight(heights, w, pieces, qx, qz);
            double shade = 0;
            for (var k = 0; k < 150; k++)
            {
                var d = .16 + .05 * k * (1 + .012 * k);
                var above = HorizonHeight(heights, w, pieces, qx + dx * d, qz + dz * d) - (y0 + d * rise);
                shade = Math.Max(shade, Smoothstep(-.015 - .02 * d, .015 + .03 * d, above));
            }
            return shade;
        }

        /// <summary>
        /// world.mjs bake: the orthographic sun camera (±width, near .1, far 150) at normalize(.9, slope, -.44)·74 looking
        /// at the origin, as three's projectionMatrix · matrixWorldInverse. Row-major: clip = M · (x, y, z, 1), mountain
        /// units, OpenGL clip z in [-1, 1].
        /// </summary>
        public static double[] SunView(double width, double slope)
        {
            var (ex, ey, ez) = Norm(.9, slope, -.44);
            ex *= 74; ey *= 74; ez *= 74;
            // three lookAt for a camera: z points from the target to the eye, x = up × z, y = z × x.
            var (zx, zy, zz) = Norm(ex, ey, ez);
            var (xx, xy, xz) = Norm(1 * zz - 0 * zy, 0 * zx - 0 * zz, 0 * zy - 1 * zx);
            double yx = zy * xz - zz * xy, yy = zz * xx - zx * xz, yz = zx * xy - zy * xx;
            double near = .1, far = 150;
            double sx = 1 / width, sy = 1 / width, sz = -2 / (far - near), tz = -(far + near) / (far - near);
            // view = [x y z]^T · (p - eye)
            double vx = -(xx * ex + xy * ey + xz * ez), vy = -(yx * ex + yy * ey + yz * ez), vz = -(zx * ex + zy * ey + zz * ez);
            return new[]
            {
                sx * xx, sx * xy, sx * xz, sx * vx,
                sy * yx, sy * yy, sy * yz, sy * vy,
                sz * zx, sz * zy, sz * zz, sz * vz + tz,
                0, 0, 0, 1,
            };
        }

        /// <summary>The structures' depth map (occ, `light`): width 13, slope 2.2.</summary>
        public static double[] StructureView() => SunView(13, 2.2);
        /// <summary>The ramps' and outcrops' depth map (relief, `sun`): width 28, slope .81.</summary>
        public static double[] ReliefView() => SunView(28, .81);

        /// <summary>berms.mjs bermTexture: bytes of the windrow's height over 1.15 × its height, with frame and info.</summary>
        public static (byte[] data, int nx, int nz, double[] frame, double[] info) BermTexture(Berms berms)
        {
            var top = Berms.Top;
            var data = new byte[berms.Nx * berms.Nz];
            for (var i = 0; i < data.Length; i++) data[i] = (byte)JsMath.Round(255 * Math.Min(1, berms.Field[i] / top));
            var cell = berms.Cell;
            return (data, berms.Nx, berms.Nz,
                new[] { berms.X0 - cell / 2, berms.Z0 - cell / 2, 1 / (berms.Nx * cell), 1 / (berms.Nz * cell) },
                new[] { 1.0 / berms.Nx, 1.0 / berms.Nz, top, cell });
        }

        /// <summary>race.mjs racePaint's constants for one course: where it ends, its two rolls, the dye's layout.</summary>
        public struct Course
        {
            public int Id;
            public double End, First, Second, Swing, Ladder, Rhythm;
        }

        /// <summary>racePaint: the dyed courses, on runs 0 and 1 where they hold a gate.</summary>
        public static List<Course> RacePaint(List<Run> runs, Func<double, double, double> heightAt)
        {
            var courses = new List<Course>();
            foreach (var run in runs)
            {
                if ((run.Id != 0 && run.Id != 1) || RaceCourse.Count(run) <= 0) continue;
                var (_, spacing, ladder, swing, _) = RaceCourse.Layout(run);
                var end = RaceCourse.Start + (RaceCourse.Count(run) - 1) * spacing;
                var (first, second) = RaceCourse.Rolls(run, heightAt, end);
                courses.Add(new Course { Id = run.Id, End = end, First = first, Second = second, Swing = swing, Ladder = ladder, Rhythm = Math.PI / spacing });
            }
            return courses;
        }
    }
}
