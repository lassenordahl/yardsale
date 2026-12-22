using System;
using System.Collections.Generic;
using Ski.Sim.Ride;

namespace Ski.Sim.World
{
    /// <summary>
    /// A competition superpipe cut into the open mountain, beyond the web game (the owner's ask): FIS-like, 6.7 m walls,
    /// 20 m lip to lip, about 18° of pitch, 160 m long, a quarter-pipe transition of 6.7 m radius steepened to 80° at the
    /// coping (the rider rides a height field, so the wall stops short of vertical), a deck along each wall. The core is
    /// steep (most of it 30–50°), so the pipe runs across the fall line where it must, cut into the slope and built up
    /// out of it: inside its footprint the pipe is the snow, its banks blend back to the snow as it was, and
    /// <see cref="Carve"/> lowers the core's ground under it so the drawn ground never shows through.
    ///
    /// Launched off a wall, the flight is held in the pipe's vertical plane (<see cref="GuideAir"/>): no drift out over
    /// the deck, back onto the same wall, facing down it. The bottom runs out onto the slope.
    ///
    /// Mountain units outside (x, z, heights); metres inside the profile (u across, v along, from the top's middle).
    /// </summary>
    public sealed class Superpipe
    {
        const double M = Units.Metre;
        const double DEG = Math.PI / 180;

        // --- the shape, metres ---
        public const double WallM = 6.7, LipToLipM = 20, RadiusM = 6.7, MaxWallDeg = 80, LengthM = 160;
        public const double DeckM = 3.5, EntryM = 12, ExitM = 14;
        /// <summary>How far the banks run from the decks' edge, the top and the bottom back to the snow as it was (metres).</summary>
        public const double BankM = 10, BehindM = 10, RunOutM = 20;
        public const double PitchMinDeg = 16, PitchMaxDeg = 20;
        /// <summary>Half the lip-to-lip width, metres.</summary>
        public const double LipHalf = LipToLipM / 2;
        /// <summary>Half the width out to the decks' outer edge, metres.</summary>
        public const double Edge = LipHalf + DeckM;
        /// <summary>How far inside the coping a held flight comes down (metres): high on the wall, where it is steep.</summary>
        public const double LandIn = 0.7;
        /// <summary>How far the core's ground is pushed under the pipe (metres), so it never shows through.</summary>
        public const double Under = 0.5;
        /// <summary>How far round a ground vertex the pipe is looked at when carving (metres): the core mesh's largest triangle.</summary>
        const double Reach = 2.5;

        static readonly double ArcW = RadiusM * Math.Sin(MaxWallDeg * DEG);
        static readonly double ArcH = RadiusM * (1 - Math.Cos(MaxWallDeg * DEG));
        static readonly double Steep = Math.Tan(MaxWallDeg * DEG);
        /// <summary>The transition's width from the flat to the coping, metres.</summary>
        public static readonly double TransitionM = ArcW + (WallM - ArcH) / Steep;
        /// <summary>Half the flat bottom's width, metres.</summary>
        public static readonly double FlatHalf = LipHalf - TransitionM;

        // --- the site ---
        /// <summary>The middle of the top of the floor (mountain units), the way down the pipe (unit, horizontal).</summary>
        public readonly double X, Z, Dx, Dz;
        /// <summary>The floor's height at the top (mountain units).</summary>
        public readonly double Y0;
        /// <summary>The pitch, radians.</summary>
        public readonly double Pitch;
        readonly double tanPitch;
        /// <summary>The bounding box of the footprint, banks included (mountain units).</summary>
        public readonly double MinX, MaxX, MinZ, MaxZ;
        /// <summary>The snow as it was before the pipe, every metre over the footprint and a metre round it (mountain units), u fastest; null for a flat site.</summary>
        readonly float[] snow;
        readonly int nu, nv;
        const double U0 = -(Edge + BankM + 1), V0 = -BehindM - 1;

        /// <param name="snowAt">The snow before the pipe (mountain units), sampled once over the footprint; null when only
        /// the pipe proper is wanted (ranking sites).</param>
        public Superpipe(double x, double z, double dx, double dz, double y0, double pitch, Func<double, double, double> snowAt)
        {
            var l = Math.Sqrt(dx * dx + dz * dz);
            X = x; Z = z; Dx = dx / l; Dz = dz / l; Y0 = y0; Pitch = pitch;
            tanPitch = Math.Tan(pitch);
            MinX = MinZ = double.PositiveInfinity;
            MaxX = MaxZ = double.NegativeInfinity;
            foreach (var (u, v) in new[] { (U0, V0), (-U0, V0), (U0, LengthM + RunOutM), (-U0, LengthM + RunOutM) })
            {
                var (cx, cz) = World(u, v);
                MinX = Math.Min(MinX, cx); MaxX = Math.Max(MaxX, cx); MinZ = Math.Min(MinZ, cz); MaxZ = Math.Max(MaxZ, cz);
            }
            if (snowAt == null) return;
            nu = (int)Math.Ceiling(-2 * U0) + 1;
            nv = (int)Math.Ceiling(LengthM + RunOutM + 1 - V0) + 1;
            snow = new float[nu * nv];
            for (var j = 0; j < nv; j++)
                for (var i = 0; i < nu; i++)
                {
                    var (sx, sz) = World(U0 + i, V0 + j);
                    snow[j * nu + i] = (float)snowAt(sx, sz);
                }
        }

        /// <summary>Across (+u, to the right looking down the pipe) and along (v, down the pipe), metres from the top's middle.</summary>
        public void Local(double mx, double mz, out double u, out double v)
        {
            double rx = mx - X, rz = mz - Z;
            u = (rx * Dz - rz * Dx) / M;
            v = (rx * Dx + rz * Dz) / M;
        }

        /// <summary>The world point (mountain units) at (u, v) metres.</summary>
        public (double x, double z) World(double u, double v) => (X + (Dz * u + Dx * v) * M, Z + (-Dx * u + Dz * v) * M);

        // --- the profile, metres ---

        /// <summary>The wall's height above the floor at |u| = w metres from the middle (the deck's height past the coping).</summary>
        public static double Profile(double w)
        {
            w = Math.Abs(w);
            var t = w - FlatHalf;
            if (t <= 0) return 0;
            if (t <= ArcW) return RadiusM - Math.Sqrt(RadiusM * RadiusM - t * t);
            if (t <= TransitionM) return ArcH + (t - ArcW) * Steep;
            return WallM;
        }

        /// <summary>d<see cref="Profile"/>/dw at w metres (w ≥ 0).</summary>
        public static double ProfileSlope(double w)
        {
            w = Math.Abs(w);
            var t = w - FlatHalf;
            if (t <= 0) return 0;
            if (t <= ArcW) return t / Math.Sqrt(RadiusM * RadiusM - t * t);
            if (t <= TransitionM) return Steep;
            return 0;
        }

        static double Smooth(double t) { t = Math.Max(0, Math.Min(1, t)); return t * t * (3 - 2 * t); }
        static double SmoothD(double t) => t <= 0 || t >= 1 ? 0 : 6 * t * (1 - t);

        /// <summary>How much of the wall stands at v metres along: rising over the entry, falling over the exit.</summary>
        public static double WallScale(double v) => Smooth(v / EntryM) * Smooth((LengthM - v) / ExitM);

        static double WallScaleD(double v) =>
            SmoothD(v / EntryM) / EntryM * Smooth((LengthM - v) / ExitM) - Smooth(v / EntryM) * SmoothD((LengthM - v) / ExitM) / ExitM;

        /// <summary>Whether (u, v) metres is inside the footprint, banks included.</summary>
        public static bool InFootprint(double u, double v) => Math.Abs(u) < Edge + BankM && v > -BehindM && v < LengthM + RunOutM;

        /// <summary>The snow before the pipe at (u, v) metres (mountain units).</summary>
        public double SnowBefore(double u, double v)
        {
            if (snow == null) return Y0;
            double fu = Math.Max(0, Math.Min(nu - 1.000001, u - U0)), fv = Math.Max(0, Math.Min(nv - 1.000001, v - V0));
            int i = (int)fu, j = (int)fv;
            double a = fu - i, b = fv - j;
            var k = j * nu + i;
            return (snow[k] * (1 - a) + snow[k + 1] * a) * (1 - b) + (snow[k + nu] * (1 - a) + snow[k + nu + 1] * a) * b;
        }

        /// <summary>
        /// The pipe proper at (u, v) metres, above <see cref="Y0"/> in metres: the floor plane (carried on past the top
        /// and the bottom), the walls, the decks level out to the footprint's edge; and its slope along u and v.
        /// </summary>
        double Built(double u, double v, out double du, out double dv)
        {
            var floor = -v * tanPitch;
            var inside = v >= 0 && v <= LengthM;
            var scale = inside ? WallScale(v) : 0;
            var scaleD = inside ? WallScaleD(v) : 0;
            var w = Math.Min(Math.Abs(u), Edge);
            var wall = Profile(w);
            du = Math.Abs(u) < Edge ? scale * ProfileSlope(w) * Math.Sign(u) : 0;
            dv = -tanPitch + scaleD * wall;
            return floor + scale * wall;
        }

        /// <summary>0 on the pipe proper, rising to 1 where the banks meet the snow as it was.</summary>
        static double Blend(double u, double v)
        {
            var side = Smooth((Math.Abs(u) - Edge) / BankM);
            var top = v < 0 ? Smooth(-v / BehindM) : 0;
            var bottom = v > LengthM ? Smooth((v - LengthM) / RunOutM) : 0;
            return Math.Max(side, Math.Max(top, bottom));
        }

        /// <summary>The surface at (u, v) metres (mountain units), and how much of it is the snow as it was.</summary>
        double HeightAt(double u, double v, out double blend)
        {
            var built = Y0 + Built(u, v, out _, out _) * M;
            blend = Blend(u, v);
            return blend <= 0 ? built : built + (SnowBefore(u, v) - built) * blend;
        }

        /// <summary>
        /// The surface at (mx, mz) (mountain units) and its gradient (rise per run, both horizontal axes), or false outside
        /// the footprint. Inside it this is the snow: the pipe, and its banks back to the snow as it was.
        /// </summary>
        public bool Surface(double mx, double mz, out double y, out double gx, out double gz)
        {
            y = gx = gz = 0;
            if (mx < MinX || mx > MaxX || mz < MinZ || mz > MaxZ) return false;
            Local(mx, mz, out var u, out var v);
            if (!InFootprint(u, v)) return false;
            double du, dv;
            if (Blend(u, v) <= 0)
            {
                y = Y0 + Built(u, v, out du, out dv) * M;
            }
            else
            {
                // On the banks: the blend's slope by differences (a gentle, smooth thing), rise per metre.
                const double e = 0.05;
                y = HeightAt(u, v, out _);
                du = (HeightAt(u + e, v, out _) - HeightAt(u - e, v, out _)) / (2 * e * M);
                dv = (HeightAt(u, v + e, out _) - HeightAt(u, v - e, out _)) / (2 * e * M);
            }
            // u runs along (Dz, -Dx), v along (Dx, Dz): back to x and z (rise per run, so the metres cancel).
            gx = du * Dz + dv * Dx;
            gz = -du * Dx + dv * Dz;
            return true;
        }

        /// <summary>Whether (x, z) is in the pipe's footprint, banks included, with a pad (mountain units).</summary>
        public bool Covers(double x, double z, double pad = 0)
        {
            Local(x, z, out var u, out var v);
            var p = pad / M;
            return Math.Abs(u) <= Edge + BankM + p && v >= -BehindM - p && v <= LengthM + RunOutM + p;
        }

        /// <summary>
        /// Lower the core's ground under the pipe (positions only; the caller works its normals out after): every vertex
        /// in the footprint goes at least <see cref="Under"/> below the lowest of the pipe's surface within <see cref="Reach"/>
        /// of it, less toward the footprint's edge.
        /// What moved is kept (<see cref="Uncarve"/>). Returns how many vertices moved.
        /// </summary>
        public int Carve(GroundMesh mesh)
        {
            var p = mesh.Position;
            var index = new List<int>();
            var was = new List<float>();
            for (var i = 0; i < mesh.Count; i++)
            {
                double x = p[3 * i], z = p[3 * i + 2];
                if (x < MinX || x > MaxX || z < MinZ || z > MaxZ) continue;
                Local(x, z, out var u, out var v);
                if (!InFootprint(u, v)) continue;
                // Under the lowest of the pipe round it: a ground triangle (up to about 2.4 m across) spans a lot of the
                // steep transition, and its chord across that concave arc would stand out through the wall.
                HeightAt(u, v, out var blend);
                var low = double.PositiveInfinity;
                for (var dv = -Reach; dv <= Reach; dv += Reach)
                    for (var du = -Reach; du <= Reach + 1e-9; du += .25)
                        if (InFootprint(u + du, v + dv)) low = Math.Min(low, HeightAt(u + du, v + dv, out _));
                var top = low - Under * M * (1 - blend);
                if (p[3 * i + 1] <= top) continue;
                index.Add(i);
                was.Add(p[3 * i + 1]);
                p[3 * i + 1] = (float)top;
            }
            carved = index.ToArray();
            carvedFrom = was.ToArray();
            return carved.Length;
        }

        int[] carved = Array.Empty<int>();
        float[] carvedFrom = Array.Empty<float>();

        /// <summary>Put the heights <see cref="Carve"/> lowered back into <paramref name="position"/> (a copy of the mesh's): the web's ground, for parity.</summary>
        public void Uncarve(float[] position)
        {
            for (var k = 0; k < carved.Length; k++) position[3 * carved[k] + 1] = carvedFrom[k];
        }

        // --- the rider ---

        /// <summary>
        /// Whether a grounded rider at the coping moving up and out leaves the wall here (the height field's 80° wall
        /// would otherwise roll them out onto the deck). <paramref name="v"/> is their velocity, metres a second.
        /// </summary>
        public bool Launch(RiderState s, V3 v)
        {
            Local(s.P.X * M, s.P.Z * M, out var u, out var along);
            if (along < 0 || along > LengthM || WallScale(along) < 0.8) return false;
            if (Math.Abs(u) < LipHalf - 0.25 || Math.Abs(u) > LipHalf + 0.6) return false;
            var outward = (v.X * Dz - v.Z * Dx) * Math.Sign(u);
            return v.Y > 0.3 && outward > -0.2;
        }

        /// <summary>
        /// The lock-in: a flight that left a wall is held to the pipe's vertical plane (its velocity across the pipe is
        /// eased toward coming down <see cref="LandIn"/> inside the coping it left) and, unless the rider throws a trick,
        /// the skis are turned to face down the wall where they will land. Let go once the flight leaves the pipe's length.
        /// </summary>
        public void GuideAir(RiderState s, double h)
        {
            Local(s.P.X * M, s.P.Z * M, out var u, out var v);
            if (s.PipeSide == 0)
            {
                // Only a flight that starts on a wall (its first sub-step in the air) is held.
                if (s.AirTime > 1.5 * h || v < 0 || v > LengthM || WallScale(v) < 0.8) return;
                var w = Math.Abs(u);
                if (w < FlatHalf + 1 || w > LipHalf + 1.5) return;
                s.PipeSide = u > 0 ? 1 : -1;
            }
            if (v < -5 || v > LengthM + 5) { s.PipeSide = 0; return; }
            int side = s.PipeSide;
            double ax = Dz, az = -Dx; // across, +u
            var vu = s.V.X * ax + s.V.Z * az;
            var target = side * (LipHalf - LandIn);
            var want = Math.Max(-2.5, Math.Min(2.5, (target - u) * 2.5));
            var next = vu + (want - vu) * (1 - Math.Exp(-h / 0.06));
            s.V = new V3(s.V.X + ax * (next - vu), s.V.Y, s.V.Z + az * (next - vu));
            if (s.Tricked) return;
            // The wall where the flight comes down: its normal leans into the pipe by the wall's angle there.
            var angle = Math.Atan(ProfileSlope(LipHalf - LandIn));
            double into = -side, sn = Math.Sin(angle), cs = Math.Cos(angle);
            var n = new V3(ax * into * sn, cs, az * into * sn);
            var vn = V3.Dot(s.V, n);
            double tx = s.V.X - n.X * vn, tz = s.V.Z - n.Z * vn;
            var heading = JsMath.Hypot(tx, tz) > 0.3 ? Math.Atan2(tx, tz) : Math.Atan2(ax * into, az * into);
            var err = Math.Atan2(Math.Sin(heading - s.Yaw), Math.Cos(heading - s.Yaw));
            var rate = Math.Max(-9, Math.Min(9, err * 8));
            var yaw = s.Yaw + rate * h;
            s.Yaw = Math.Atan2(Math.Sin(yaw), Math.Cos(yaw));
            s.SpinRate = rate;
        }

        // --- where it goes ---

        /// <summary>
        /// Build the pipe with its top's middle at (x, z) heading down (dx, dz), fitted to the snow there: the pitch the
        /// snow has along its middle (within <see cref="PitchMinDeg"/>..<see cref="PitchMaxDeg"/>), the floor set so it
        /// is cut into the snow as deep as it is built up out of it. <paramref name="earth"/> is that depth (metres): the
        /// most snow moved at any place between the decks' edges. <paramref name="step"/> samples the snow (metres):
        /// coarse to rank sites (over 2 m the pipe it returns has no banks), fine to build one.
        /// </summary>
        public static Superpipe Fit(Func<double, double, double> surface, double x, double z, double dx, double dz, out double earth, double step = 5)
        {
            var l = Math.Sqrt(dx * dx + dz * dz);
            dx /= l; dz /= l;
            var top = surface(x, z);
            double Snow(double u, double v) => (surface(x + (dz * u + dx * v) * M, z + (-dx * u + dz * v) * M) - top) / M;
            var pitch = Math.Max(PitchMinDeg * DEG, Math.Min(PitchMaxDeg * DEG, Math.Atan2(-Snow(0, LengthM), LengthM)));
            var t = Math.Tan(pitch);
            double hi = double.NegativeInfinity, lo = double.PositiveInfinity;
            var across = Math.Max(1, Math.Round(Edge / step));
            for (var v = 0.0; v <= LengthM + 1e-9; v += step)
                for (var k = -across; k <= across; k++)
                {
                    var u = k * Edge / across;
                    var off = Snow(u, v) - (-v * t + WallScale(v) * Profile(u));
                    hi = Math.Max(hi, off);
                    lo = Math.Min(lo, off);
                }
            earth = (hi - lo) / 2;
            return new Superpipe(x, z, dx, dz, top + (hi + lo) / 2 * M, pitch, step > 2 ? null : surface);
        }

        /// <summary>
        /// Where the prepared world puts its pipe: on the open core (no runs, lifts, buildings, water, ice, kickers or
        /// trees in its footprint), at a superpipe's pitch, across the fall line where the slope is steeper,
        /// where the least snow has to be moved. Deterministic; null when nothing fits.
        /// </summary>
        public static Superpipe Place(WorldResult w, double reach = 24, double most = 20)
        {
            var surface = w.Surface;
            var trees = w.Trees ?? new List<Tree>();
            // Rank every site and heading on a coarse fit, then fit the best few finely until one is clear.
            var ranked = new List<(double score, double x, double z, double dx, double dz)>();
            for (var cz = -reach; cz <= reach; cz += 1)
                for (var cx = -reach; cx <= reach; cx += 1)
                {
                    var r = JsMath.Hypot(cx, cz);
                    if (r < 4 || r > reach) continue;
                    const double e = .6;
                    double gx = surface(cx - e, cz) - surface(cx + e, cz), gz = surface(cx, cz - e) - surface(cx, cz + e);
                    var g = JsMath.Hypot(gx, gz);
                    if (g < 1e-6) continue;
                    var slope = g / (2 * e);
                    var fall = Math.Atan2(gx, gz);
                    for (var off = -70; off <= 70; off += 10)
                    {
                        // Across the fall line by off degrees, the slope's pitch along the pipe is about this.
                        var along = Math.Atan(slope * Math.Cos(off * DEG)) / DEG;
                        if (along < PitchMinDeg - 4 || along > PitchMaxDeg + 4) continue;
                        double heading = fall + off * DEG, dx = Math.Sin(heading), dz = Math.Cos(heading), half = LengthM / 2 * M;
                        Fit(surface, cx - dx * half, cz - dz * half, dx, dz, out var earth, 10);
                        if (earth <= most) ranked.Add((earth, cx - dx * half, cz - dz * half, dx, dz));
                    }
                }
            ranked.Sort((a, b) => a.score != b.score ? a.score.CompareTo(b.score) : a.x != b.x ? a.x.CompareTo(b.x) : a.z.CompareTo(b.z));
            // Of the first dozen clear sites, the one that moves the least snow on a fine fit.
            (double earth, int at) best = (double.PositiveInfinity, -1);
            for (int i = 0, clear = 0; i < ranked.Count && clear < 12; i++)
            {
                var c = ranked[i];
                if (!Clear(w, new Superpipe(c.x, c.z, c.dx, c.dz, 0, PitchMinDeg * DEG, null), trees)) continue;
                clear++;
                Fit(surface, c.x, c.z, c.dx, c.dz, out var earth, 4);
                if (earth < best.earth) best = (earth, i);
            }
            if (best.at < 0 || best.earth > most) return null;
            var site = ranked[best.at];
            return Fit(surface, site.x, site.z, site.dx, site.dz, out _, 1);
            return null;
        }

        /// <summary>
        /// Whether the footprint, banks included, is open core: nothing built, no run (or its netting), lift, floodlight,
        /// ice, kicker or tree on it.
        /// Bare rock may go under it (the pipe is cut through it and packed snow laid on).
        /// </summary>
        static bool Clear(WorldResult w, Superpipe p, List<Tree> trees)
        {
            const double half = Edge + BankM;
            for (var v = -BehindM; v <= LengthM + RunOutM; v += 4)
                for (var k = -4; k <= 4; k++)
                {
                    var (x, z) = p.World(k * half / 4, v);
                    if (Math.Max(Math.Abs(x), Math.Abs(z)) > 28) return false; // on the core, where the world's surface is the snow
                    if (w.Occupied != null && w.Occupied(x, z, .05)) return false;
                    if (w.Excluded != null && w.Excluded(x, z, .22)) return false; // the piste's netting and masts stand just outside it
                    if (w.NearLift != null && w.NearLift(x, z, .3)) return false;
                    if (Chute.InIce(x, z, w.Chute) || (w.Ramps != null && global::Ski.Sim.World.World.OnDeck(w, x, z))) return false;
                }
            if (w.Lamps != null)
                foreach (var l in w.Lamps)
                    if (p.Covers(l.X, l.Z, .1)) return false;
            foreach (var t in trees)
                if (t.X >= p.MinX && t.X <= p.MaxX && t.Z >= p.MinZ && t.Z <= p.MaxZ && p.Covers(t.X, t.Z, .08)) return false;
            return true;
        }
    }
}
