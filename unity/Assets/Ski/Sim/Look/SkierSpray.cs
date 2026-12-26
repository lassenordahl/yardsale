using System;
using Ski.Sim.Ride;

namespace Ski.Sim.Look
{
    /// <summary>
    /// The skier's snow in the air (mountain/skier.mjs): the spray pool, the shade a cloud of it lays on the snow (its
    /// own pool, drawn under the snow in the air), <see cref="Emit"/> (skier.mjs emitSpray) for landings, crashes, gate
    /// hits and the rest, and <see cref="Ride"/>, the "snow in the air" part of stampRide: what leaves the snow by what
    /// the snow is and what the skis are doing to it. Mountain units throughout. Allocation-free.
    /// </summary>
    public sealed class SkierSpray
    {
        public readonly double M;
        public readonly SprayRandom Rng;
        public readonly Spray Spray, Shade;
        double emitDebt;

        /// <summary>0 is the web's snow in the air. Up to 1 (playtest 3: "too hard to see, it should trail a bit more
        /// behind"), what the skis throw is left behind them instead of carried along, lasts longer, lays a clear shade
        /// on the snow, and a plume hangs in the air behind the tails at any speed.</summary>
        public double Trail;

        public SkierSpray(double metre, uint seed = 1, int max = 5200, int shadeMax = 1400)
        {
            M = metre;
            Rng = new SprayRandom(seed);
            Spray = new Spray(metre, Rng, max);
            Shade = new Spray(metre, Rng, shadeMax);
        }

        public double EmitDebt => emitDebt;

        /// <summary>The snow, surfaceY(x, z) in mountain units: set once (a delegate made per frame would be garbage).</summary>
        public Func<double, double, double> Surface;

        /// <summary>The ride hook: <see cref="Ride(double, RiderState, double, double, in SkiLine, in SkiLine, double, double, Func{double, double, double})"/>
        /// over <see cref="Surface"/>, from the skier's world position.</summary>
        public void Ride(double dt, RiderState state, double slip, double @out, in SkiLine l, in SkiLine r, in V3 wp)
        {
            if (Surface != null) Ride(dt, state, slip, @out, l, r, wp.X, wp.Z, Surface);
        }

        /// <summary>skier.mjs emitSpray: throw <paramref name="count"/> puffs from a point (mountain units) with a velocity (units/s).</summary>
        public void Emit(double x, double y, double z, double vx, double vy, double vz, int count, double spread, double grey, in SprayLook look) =>
            Spray.Emit(x, y, z, vx, vy, vz, count, spread, grey, look);

        public void Emit(double x, double y, double z, double vx, double vy, double vz, int count, double spread = 3.4, double grey = 1) =>
            Spray.Emit(x, y, z, vx, vy, vz, count, spread, grey, SprayLook.Default);

        public void Step(double dt)
        {
            Spray.Step(dt);
            Shade.Step(dt);
        }

        public void Clear()
        {
            Spray.Clear();
            Shade.Clear();
        }

        /// <summary>Where a ski is on the snow this frame, mountain units: its tail and its tip.</summary>
        public struct SkiLine
        {
            public double TailX, TailZ, TipX, TipZ;
            public SkiLine(double tailX, double tailZ, double tipX, double tipZ) { TailX = tailX; TailZ = tailZ; TipX = tipX; TipZ = tipZ; }
        }

        // The frame's inputs, held for ThrowFrom.
        RiderState s;
        SkiLine left, right;
        Func<double, double, double> surfaceY;
        double sx, sz, fx, fz;

        static double Clamp(double x, double lo, double hi) => Math.Min(hi, Math.Max(lo, x));
        static double Lerp(double a, double b, double t) => a + (b - a) * t;
        static double Sign(double x) => x > 0 ? 1 : x < 0 ? -1 : x;
        int Some(double x) => (int)Math.Floor(x + Rng.Next());

        /// <summary>
        /// stampRide's snow in the air, for a grounded skier. slip and out are stampRide's (how far across their travel
        /// the skis are, and which side is the outside); left and right where the skis are now; wpX, wpZ the skier's
        /// world position; surfaceY(x, z) the snow. Counts are per 1/60 s, so a slow frame throws as much as a fast one.
        /// </summary>
        public void Ride(double dt, RiderState state, double slip, double @out, in SkiLine l, in SkiLine r, double wpX, double wpZ,
            Func<double, double, double> surface)
        {
            s = state;
            left = l;
            right = r;
            surfaceY = surface;
            emitDebt = Math.Min(3, emitDebt + dt * 60);
            var ticks = (int)Math.Floor(emitDebt);
            emitDebt -= ticks;
            sx = Math.Cos(s.Yaw);
            sz = -Math.Sin(s.Yaw); // the skier's left
            var vh = JsMath.Hypot(s.V.X, s.V.Z);
            if (vh == 0 || double.IsNaN(vh)) vh = 1;
            fx = s.V.X / vh;
            fz = s.V.Z / vh;
            var pace = Clamp(s.Speed / 9, 0, 1.4);
            var deep = Clamp(s.Sink / 0.32, 0, 1);
            double edge = Math.Abs(s.Edge), load = Clamp(s.Load, 0, 2);
            var ice = s.Snow.Ice != 0 ? 1 : 0;
            var rock = s.Snow.Rock > 0.5;
            // Hard snow under the ski: none where there is deep loose snow, whether or not the ski has sunk into it.
            var firm = rock ? 0 : (1 - Math.Max(deep, Clamp((s.Snow.Depth - 0.05) / 0.2, 0, 1))) * (1 - ice);
            var loose = Clamp(s.Snow.Depth / 0.05, 0.6, 1); // how much there is lying on the hard snow to throw
            // Sideways speed of the skis over the snow, and which way: a skid throws snow where the skis are going.
            var vLeft = s.V.X * sx + s.V.Z * sz;
            var vlat = Math.Max(Math.Max(Math.Abs(vLeft), s.Speed * slip), s.Skid * 2);
            var skidSign = Math.Abs(vLeft) > 0.6 ? Sign(vLeft) : @out;
            bool outLeft = @out > 0, inLeft = !outLeft;
            var M = this.M;
            for (var tick = 0; tick < ticks; tick++)
            {
                if (Trail > 0 && s.Speed > 2.5 && !rock)
                {
                    // The plume: a puff off each tail, left where it was made, so it strings out into the line just skied.
                    // A clean carve on hard snow cuts two lines, and they are to be seen: most of it stays down.
                    var clean = firm * Clamp((edge - 0.35) / 0.4, 0, 1) * (1 - Clamp(s.Skid * 3, 0, 1)) * (1 - s.Slide);
                    var plume = Trail * (1 - 0.88 * clean) * Clamp((s.Speed - 2.5) / 7, 0.15, 1) * (ice != 0 ? 0.35 : 1);
                    for (var side = 0; side < 2; side++)
                    {
                        var c = side == 0 ? left : right;
                        var n = Some(0.75 * plume);
                        if (n == 0) continue;
                        var back = (0.15 + 0.5 * Rng.Next()) * M;
                        double x = c.TailX - fx * back, z = c.TailZ - fz * back;
                        Emit(x, surfaceY(x, z) + 0.06 * M, z, s.V.X * 0.1 * M, 0.5 * M, s.V.Z * 0.1 * M, n, 0.7, 1, Plume);
                        if (clean < 0.5) Shade.Emit(x, surfaceY(x, z) + 0.02 * M, z, s.V.X * 0.05 * M, 0, s.V.Z * 0.05 * M, n, 0.4, 2, PlumeShade);
                    }
                }
                if (firm > 0.05 && s.Speed > 1.5)
                {
                    // A carve: the edge cuts a groove and what it cuts jets out from under the boot and behind it.
                    var carve = edge * load * pace;
                    if (carve > 0.1)
                    {
                        double across = (0.7 + 2.8 * edge) * (0.5 + 0.5 * pace) * @out, up = Math.Abs(across) * (0.2 + 0.75 * edge);
                        // It was lying still and is only pushed aside, so it keeps little of the skier's speed and is left
                        // behind as a tail along the outside of the arc.
                        // Held clean, the edge slices and hardly throws: what flies is snow a skid has scraped loose.
                        var n = carve * 7 * loose * firm * (Trail > 0 ? 1 - .82 * Clamp(s.Clean * 1.15, 0, 1) : 1);
                        ThrowFrom(outLeft, Rng.Range(0.08, 0.55), across, up, 0.3, Some(n), 0.9, SprayLook.Grain);
                        ThrowFrom(outLeft, Rng.Range(0.05, 0.5), across * 0.8, up * 0.8, 0.26, Some(n * 0.9), 0.8, SprayLook.Spritz, 0.03);
                        ThrowFrom(inLeft, Rng.Range(0.08, 0.5), across * 0.7, up * 0.6, 0.3, Some(n * 0.3), 0.7, SprayLook.Grain);
                        // Really leaning on it at speed: the finest of it streams off the tail as a low veil.
                        if (carve > 0.8 && s.Speed > 9 && s.Clean < .5)
                            ThrowFrom(outLeft, Rng.Range(0, 0.2), across * 0.4, 0.8 + edge, 0.32, Some((carve - 0.8) * 0.9 * firm), 0.8, SprayLook.Veil, 0.15);
                    }
                    // A skid, a slide, a hockey stop: the whole length of both skis ploughs a wall of it.
                    if (vlat > 0.8)
                    {
                        var k = Clamp(vlat / 5, 0, 1.6) * (0.75 + 0.25 * loose) * firm; // a sliding edge scrapes its own snow loose
                        // The base of the ski is a plough: the snow leaves square to the ski at the speed the ski is
                        // sliding, so it flies on ahead of a skier who is stopping.
                        double across = (1.05 * vlat + 0.6) * skidSign, up = vlat * (0.16 + 0.3 * edge) + 0.4;
                        for (var side = 0; side < 2; side++)
                        {
                            var isLeft = side == 0;
                            ThrowFrom(isLeft, Rng.Next(), across, up, 0.12, Some(k * 9), 1.2, GrainPlough, 0.01, 0.1);
                            ThrowFrom(isLeft, Rng.Next(), across * 0.85, up * 0.8, 0.1, Some(k * 4), 1.4, SprayLook.Dust, 0.05, 0.15);
                        }
                        if (k > 0.5) ThrowFrom(outLeft, Rng.Next(), across * 0.5, 1.2, 0.1, Some((k - 0.5) * 0.8), 1, SprayLook.Veil, 0.3, 0.3);
                    }
                }
                // Ice gives almost nothing back: a scrape of bright chips, and only when the skis are across it.
                if (ice != 0 && s.Speed > 2 && (vlat > 0.8 || edge * load > 0.5))
                {
                    var k = Clamp(vlat / 6, 0.15, 1.2);
                    ThrowFrom(Rng.Next() < 0.5, Rng.Next(), (0.4 * vlat + 0.6) * skidSign, 0.25, 0.6, Some(k * 2.2), 0.7, SprayLook.Shard);
                }
                if ((deep > 0.1 || s.Snow.Depth > 0.12) && firm < 0.9 && s.Speed > 1.2 && !rock && ice == 0)
                {
                    var go = Clamp(s.Speed / 10, 0.15, 1.3);
                    // Running straight, the snow parts round the shins and rolls off low to both sides.
                    var wake = SprayLook.Wake.WithSize(0.2, 0.3 + 0.35 * deep);
                    for (var side = 0; side < 2; side++)
                    {
                        var o = side == 0 ? 1 : -1;
                        ThrowFrom(side == 0, Rng.Range(0.5, 0.9), o * (1 + 1.3 * go), (0.4 + 1.7 * deep) * go, 0.78, Some(deep * go * 1.8), 1.2 + deep,
                            wake, 0.05 + 0.3 * deep * Rng.Next());
                    }
                    // A turn loads the outside of the arc and throws a wall of it out and up.
                    // A ski that floats still has all that snow beside it to push: the wall goes by the snow, not the sink.
                    var bank = Math.Max(deep, 0.8 * Clamp(s.Snow.Depth / 0.45, 0, 1));
                    var turn = Math.Max(Math.Max(edge * load * 0.8, slip * 1.5), s.Slide) * bank * go;
                    if (turn > 0.1)
                    {
                        double across = (2.2 + 5 * turn) * skidSign, up = (1 + 3.8 * turn) * (0.4 + 0.6 * bank);
                        ThrowFrom(outLeft, Rng.Range(0.2, 1), across, up, 0.5, Some(0.8 + turn * 6), 2.4,
                            SprayLook.Billow.WithSize(0.45 + 0.3 * bank, 0.8 + 0.9 * bank), 0.15, 0.5);
                        ThrowFrom(outLeft, Rng.Range(0.4, 1), across * 1.2, up * 1.25, 0.55, Some(turn * 5), 2.4, SprayLook.Crest, 0.2, 0.5);
                        ThrowFrom(outLeft, Rng.Range(0.3, 1), across * 1.3, up * 1.4, 0.55, Some(turn * 2), 2.6, SprayLook.Clump, 0.1, 0.3); // lumps that outrun the cloud
                        ThrowFrom(outLeft, Rng.Range(0.2, 0.8), across * 0.45, up * 0.5, 0.3, Some(turn * 2), 1.4, SprayLook.Hang, 0.5, 0.6);
                        // Deep enough and it comes up over the skis and breaks round the body.
                        if (bank > 0.6 && turn > 0.45)
                            ThrowFrom(inLeft, Rng.Range(0.6, 1), across * 0.3, up * 1.1, 0.8, Some((turn - 0.45) * 3), 1.6, CrestOver, 0.4);
                    }
                    // And the lightest of it is left hanging in the air behind, turn or no turn.
                    if (Rng.Next() < deep * go * 0.45)
                        Emit((s.P.X - fx * 0.6) * M, surfaceY(s.P.X * M, s.P.Z * M) + 0.3 * M, (s.P.Z - fz * 0.6) * M,
                            s.V.X * 0.3 * M, s.V.Y * 0.3 * M, s.V.Z * 0.3 * M, 1, 1.4, 1, HangBehind);
                }
                // Rock under the skis: chips and grit.
                if (rock && s.Speed > 0.5)
                    Emit(wpX, surfaceY(wpX, wpZ) + 0.004, wpZ, s.V.X * 0.4 * M, 1.4 * M, s.V.Z * 0.4 * M, 6, 3, 0.34, SprayLook.Chips);
            }
            s = null;
            surfaceY = null;
        }

        static readonly SprayLook Plume = Trailing(0.24, 0.55, 0.9, 2.1, 2.2, 0.8, 0.45);
        static readonly SprayLook PlumeShade = Trailing(0.35, 0.7, 0.8, 1.7, 2.0, 0.2, 1);

        static SprayLook Trailing(double small, double big, double least, double most, double grow, double alpha, double soft)
        {
            var l = SprayLook.Hang;
            (l.SizeMin, l.SizeMax, l.LifeMin, l.LifeMax, l.Grow, l.Alpha, l.Soft, l.Jitter, l.Weight, l.Shadow) = (small, big, least, most, grow, alpha, soft, 0.18, 0.05, 0);
            return l;
        }

        static readonly SprayLook GrainPlough = SprayLook.Grain.WithDrag(0.5);
        static readonly SprayLook CrestOver = SprayLook.Crest.WithAlpha(0.75);
        static readonly SprayLook HangBehind = SprayLook.Hang.WithAlpha(0.16).WithShadow(0);

        /// <summary>
        /// Throw from a point along a ski (0 tail .. 1 tip): `across` m/s sideways (sign: to the skier's left), `up` m/s
        /// off the snow, carrying `carry` of the skier's own velocity.
        /// </summary>
        void ThrowFrom(bool isLeft, double t, double across, double up, double carry, int count, double spread, in SprayLook thrown,
            double lift = 0.01, double off = 0)
        {
            if (count <= 0) return;
            var look = thrown;
            if (Trail > 0)
            {
                t *= 1 - 0.55 * Trail; // off the back half of the ski
                carry *= 1 - 0.7 * Trail;
                across *= 1 - 0.25 * Trail;
                look.LifeMin *= 1 + 0.6 * Trail;
                look.LifeMax *= 1 + 0.9 * Trail;
                look.SizeMin *= 1 + 0.35 * Trail;
                look.SizeMax *= 1 + 0.35 * Trail;
                if (look.Alpha > 0.5) look.Shadow = Math.Max(look.Shadow * (1 + Trail), 0.14 * Trail);
            }
            var c = isLeft ? left : right;
            var back = Rng.Next() * s.Speed / 60 * M;
            var o = Sign(across) * off * M; // start this far out to the side it is thrown to
            double x = Lerp(c.TailX, c.TipX, t) - fx * back + sx * o, z = Lerp(c.TailZ, c.TipZ, t) - fz * back + sz * o;
            Emit(x, surfaceY(x, z) + lift * M, z,
                (s.V.X * carry + sx * across + s.N.X * up) * M, (s.V.Y * carry + s.N.Y * up) * M, (s.V.Z * carry + sz * across + s.N.Z * up) * M,
                count, spread, 1, look);
            if (look.Shadow != 0)
            {
                // Its shade slides along the snow under it: the same throw with the part that leaves the ground taken out.
                double vx = s.V.X * carry + sx * across, vz = s.V.Z * carry + sz * across, vy = -(vx * s.N.X + vz * s.N.Z) / Math.Max(0.3, s.N.Y);
                var shade = look;
                shade.UpMin = shade.UpMax = 0;
                shade.SizeMin = look.SizeMin * 1.3;
                shade.SizeMax = look.SizeMax * 1.5;
                shade.Alpha = look.Shadow;
                shade.Weight = 0;
                shade.Soft = 1;
                Shade.Emit(x, surfaceY(x, z) + 0.02 * M, z, vx * M, vy * M, vz * M, Some(count * 0.6), spread * 0.6, 2, shade);
            }
        }
    }
}
