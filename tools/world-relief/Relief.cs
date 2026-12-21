// Samples the engine-free Winter (Ski.Sim.Mountain) on a square grid and writes relief.bin for tools/world-relief.py:
// int32 n, float64 x0, z0, step (mountain units), then float32 surface (bed + depth) and float32 depth, row-major in z.
// Usage: relief.exe <out.bin> <seed> <x0> <z0> <span> <n>
using System;
using System.IO;
using System.Threading.Tasks;
using Ski.Sim.Mountain;

static class Relief
{
    static int Main(string[] args)
    {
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
            var h = new Winter(seed);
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
