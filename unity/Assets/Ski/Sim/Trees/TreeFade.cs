using System;
using Ski.Sim.Ride;
using Ski.Sim.World;

namespace Ski.Sim.Trees
{
    /// <summary>
    /// Trees that hide the skier turn see-through: any whose crown the line from the camera to the skier passes through,
    /// or that the skier stands under. Each eases out and back at its own time. It keeps a fixed number of them, so asking
    /// makes no garbage. Mountain units.
    /// </summary>
    public sealed class TreeFade
    {
        /// <summary>How much of a tree's foliage is left when it is all the way out of the way.</summary>
        public const double Least = .16;
        /// <summary>Seconds to ease most of the way: quick to clear, slower to come back.</summary>
        public const double Out = .11, Back = .28;
        /// <summary>How far clear of the crown the skier's line must be before the tree is solid again.</summary>
        public const double Margin = .9 * Units.Metre;
        const int Most = 64;

        struct Slot { public double X, Z, Left; public int Seen; }
        readonly Slot[] slots = new Slot[Most];
        int count, frame;
        V3 eye, skier;
        bool on;
        double outward, back;

        /// <summary>Trees on their way out or back.</summary>
        public int Count => count;

        /// <summary>Once a frame, before any tree is asked about. No skier: everything comes back.</summary>
        public void Begin(double dt, V3 camera, V3? rider)
        {
            (on, eye, skier) = (rider.HasValue, camera, rider ?? camera);
            (outward, back) = (1 - Math.Exp(-dt / Out), 1 - Math.Exp(-dt / Back));
            // Those out of the picture last frame come back unseen.
            for (var i = count - 1; i >= 0; i--)
                if (slots[i].Seen != frame && Ease(i, 1)) slots[i] = slots[--count];
            frame++;
        }

        /// <summary>How much of this tree's foliage to draw: 1 solid, down to <see cref="Least"/>.</summary>
        public double Of(in Tree t)
        {
            var want = on ? Wanted(t, eye, skier) : 1;
            if (count == 0 && want >= 1) return 1;
            var k = 0;
            while (k < count && (slots[k].X != t.X || slots[k].Z != t.Z)) k++;
            if (k == count)
            {
                if (want >= 1 || count == Most) return 1;
                slots[count++] = new Slot { X = t.X, Z = t.Z, Left = 1 };
            }
            slots[k].Seen = frame;
            if (!Ease(k, want)) return slots[k].Left;
            slots[k] = slots[--count];
            return 1;
        }

        /// <summary>One step toward how it should be; true when it is solid again and can be forgotten.</summary>
        bool Ease(int k, double want)
        {
            ref var s = ref slots[k];
            s.Left += (want - s.Left) * (want < s.Left ? outward : back);
            return want >= 1 && s.Left > .996;
        }

        /// <summary>What a tree would settle at with the camera and the skier there.</summary>
        public static double Wanted(in Tree t, V3 eye, V3 skier)
        {
            // Near the line at all? Most trees are not, and leave here.
            double dx = skier.X - eye.X, dz = skier.Z - eye.Z, flat = dx * dx + dz * dz;
            var widest = .30 * t.H * t.Width + Margin;
            var s = flat > 1e-12 ? Math.Min(1, Math.Max(0, ((t.X - eye.X) * dx + (t.Z - eye.Z) * dz) / flat)) : 1;
            double nx = eye.X + dx * s - t.X, nz = eye.Z + dz * s - t.Z;
            if (nx * nx + nz * nz > widest * widest) return 1;
            // The stretch of the line within the crown's height, walked for where it comes nearest the foliage.
            double dy = skier.Y - eye.Y, foot = t.Y - t.H * t.Sink, clear = double.PositiveInfinity;
            double from = 0, to = 1;
            if (flat > 1e-12)
            {
                var half = widest / Math.Sqrt(flat);
                (from, to) = (Math.Max(0, s - half), Math.Min(1, s + half));
            }
            const int steps = 12;
            for (var i = 0; i <= steps; i++)
            {
                var k = from + (to - from) * i / steps;
                double up = (eye.Y + dy * k - foot) / t.H, x = eye.X + dx * k - t.X, z = eye.Z + dz * k - t.Z;
                if (up > 1.1) continue;
                var r = Reach(t.Form, up) * t.H * t.Width;
                clear = Math.Min(clear, Math.Sqrt(x * x + z * z) - r);
            }
            var c = Math.Min(1, Math.Max(0, clear / Margin));
            return Least + (1 - Least) * c * c * (3 - 2 * c);
        }

        /// <summary>How far a form's foliage reaches from its trunk at a height, both in tree heights.</summary>
        static double Reach(TreeForm form, double up) => form is TreeForm.Pine or TreeForm.Aspen ? .27 : .28 * Math.Min(1, Math.Max(.12, 1.12 - up));
    }
}
