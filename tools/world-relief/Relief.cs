// Samples the engine-free Winter (Ski.Sim.Mountain) on a square grid and writes relief.bin for tools/world-relief.py:
// int32 n, float64 x0, z0, step (mountain units), then float32 surface (bed + depth) and float32 depth, row-major in z.
// Usage: relief.exe <out.bin> <seed> <x0> <z0> <span> <n>
using System;
using System.IO;
using System.Threading.Tasks;
using Ski.Sim.Mountain;

static class Relief
{
    // The core's grid on the game's own land, kept as the web's winter.bin is (its axis is taken from that file).
    static int Core(string axisFrom, string output, double seed)
    {
        var data = CoreGrid.Blank(CoreGrid.FromBytes(File.ReadAllBytes(axisFrom)).AxisCopy());
        const int rows = 8;
        Parallel.For(0, CoreGrid.N / rows, j => Terrain.Regenerate(data, seed, Make(seed), j * rows, (j + 1) * rows));
        File.WriteAllBytes(output, new CoreGrid(data).ToBytes());
        return 0;
    }

    // With its ridges, where the revision has them.
    static Winter Make(double seed) =>
        (Winter)(typeof(Winter).GetConstructor(new[] { typeof(double), typeof(bool) })?.Invoke(new object[] { seed, true }) ?? Activator.CreateInstance(typeof(Winter), seed));

    static int Main(string[] args)
    {
        if (args[0] == "core") return Core(args[1], args[2], double.Parse(args[3]));
        var output = args[0];
        var seed = double.Parse(args[1]);
        double x0 = double.Parse(args[2]), z0 = double.Parse(args[3]), span = double.Parse(args[4]);
        var n = int.Parse(args[5]);
        var step = span / (n - 1);
        var surface = new float[n * n];
        var depth = new float[n * n];
        // One generator per row: Winter's caches are not shared between threads.
        Parallel.For(0, n, j =>
        {
            var h = Make(seed);
            for (var i = 0; i < n; i++)
            {
                var l = h.LayersAt(x0 + i * step, z0 + j * step);
                surface[j * n + i] = (float)(l.Bed + l.Depth);
                depth[j * n + i] = (float)l.Depth;
            }
        });
        using var writer = new BinaryWriter(File.Create(output));
        writer.Write(n);
        writer.Write(x0);
        writer.Write(z0);
        writer.Write(step);
        foreach (var v in surface) writer.Write(v);
        foreach (var v in depth) writer.Write(v);
        return 0;
    }
}
