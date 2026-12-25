// Skis runs down the whole mountain with the game's own rider and no engine, for tools/shared-tracks.py.
// Usage: skiers.dll ski <out.bin> <first> <count>    runs first .. first + count - 1, each from its own seed
//        skiers.dll join <out.bin> <in.bin> ...      one file, aged and in order, oldest first
//        skiers.dll measure <in.bin>                 what drawing them costs and how much of the mountain they cover
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using Ski.Sim.Snow;
using Ski.Sim.World;
using Ski.Tests.Sim;

static class Skiers
{
    const double M = Units.Metre, Longest = 420;

    static int Main(string[] args)
    {
        switch (args[0])
        {
            case "ski": SkiAll(args[1], int.Parse(args[2]), int.Parse(args[3])); return 0;
            case "join": Join(args[1], args.Skip(2)); return 0;
            case "measure": Measure(args[1]); return 0;
        }
        return 2;
    }

    static void SkiAll(string output, int first, int count)
    {
        var ground = RangeWorld.Ground(true);
        ground.World.Country = RangeWorld.Country(); // finishes in the valley, and the lakes and starts below the resort
        ground.RebuildSolids();
        var session = new SkiSession(ground) { Recorder = new RunRecorder() };
        var runs = new List<RunTrack>();
        session.Recorder.Done += runs.Add;
        var watch = Stopwatch.StartNew();
        for (var n = first; n < first + count; n++)
        {
            var random = new Random(9176 + n);
            Start(session, ground, random);
            Down(session, random);
            session.Recorder.End();
            if ((n - first) % 25 == 24) Console.WriteLine($"{n - first + 1} of {count} in {watch.Elapsed.TotalSeconds:0} s");
        }
        File.WriteAllBytes(output, RunFile.Write(runs, (int)ground.World.Seed));
    }

    /// <summary>Two in five from the summit, the rest from the game's other starts or anywhere on the upper mountain.</summary>
    static void Start(SkiSession session, SkierGround ground, Random random)
    {
        var u = random.NextDouble();
        if (u < .4) { session.Summit(); return; }
        if (u < .7)
        {
            var views = session.Views;
            session.Drop(views[random.Next(views.Count)].name);
            return;
        }
        for (var i = 0; i < 100; i++)
        {
            double a = random.NextDouble() * 2 * Math.PI, r = 100 * Math.Sqrt(random.NextDouble()), x = r * Math.Sin(a), z = r * Math.Cos(a);
            if (session.LeftM(x, z) < 250 || ground.SnowAtMountain(x, z).Rock > .2 || ground.WaterAt(x, z, out _) == Ponds.Water.Open) continue;
            session.Spawn(x, z);
            return;
        }
        session.Summit();
    }

    /// <summary>Linked turns of the skier's own size about a line that wanders off the fall line, back up after every fall.</summary>
    static void Down(SkiSession session, Random random)
    {
        const double dt = 1 / 60.0;
        double swing = .25 + .75 * random.NextDouble(), wander = 0, wanted = 0, still = 0, down = 0, turned = 0;
        bool left = random.Next(2) == 0;
        for (double t = 0; t < Longest && !session.Finished; t += dt)
        {
            if (session.WipedOut)
            {
                if ((down += dt) > 1) { session.StandUp(); down = 0; }
                continue;
            }
            var s = session.S;
            if (random.NextDouble() < dt / 6) wanted = 1.5 * (random.NextDouble() - .5);
            wander += (wanted - wander) * dt / 2;
            session.HillUnder(out var hill, out _);
            var off = Wrap(s.Yaw - hill - wander);
            turned += dt;
            // Left turns raise the yaw.
            if (turned > .35 && (left ? off > swing : off < -swing)) { left = !left; turned = 0; }
            var straight = Math.Abs(off) < .15 && random.NextDouble() < .1;
            var keys = new HeldKeys { Left = left && !straight, Right = !left && !straight };
            session.Frame(dt, keys, Math.Atan2(-Math.Sin(hill), -Math.Cos(hill)), 0);
            still = s.Speed < .7 ? still + dt : 0;
            if (still > 12) return;
        }
    }

    static double Wrap(double a) => a - 2 * Math.PI * Math.Round(a / (2 * Math.PI));

    static void Join(string output, IEnumerable<string> inputs)
    {
        var runs = inputs.SelectMany(p => RunFile.Read(File.ReadAllBytes(p), 178)).ToList();
        for (var i = 0; i < runs.Count; i++) runs[i].Age = (byte)(255 * (runs.Count - 1 - i) / Math.Max(1, runs.Count - 1));
        File.WriteAllBytes(output, RunFile.Write(runs, 178));
    }

    static void Measure(string input)
    {
        var bytes = File.ReadAllBytes(input);
        var watch = Stopwatch.StartNew();
        var runs = RunFile.Read(bytes, 178);
        var read = watch.ElapsedMilliseconds;
        var painter = new TrackPainter(runs);
        Console.WriteLine($"{runs.Count} runs, {painter.LengthM / 1000:0} km, {painter.Keys} keys, {bytes.Length / 1e6:0.00} MB in the file ({bytes.Length / (double)runs.Count / 1000:0.00} KB a run, {bytes.Length / painter.LengthM:0.00} B a metre), {painter.Bytes / 1e6:0} MB held");
        Console.WriteLine($"read in {read} ms, made ready in {watch.ElapsedMilliseconds - read} ms");
        var length = runs.Select(r => r.Keys.Length * 2.0).OrderBy(v => v).ToList();
        Console.WriteLine($"length p10 {length[length.Count / 10]:0} m, p50 {length[length.Count / 2]:0} m, p90 {length[length.Count * 9 / 10]:0} m");
        // Every tile along a few runs, as a skier meets them.
        var tile = new byte[Snowfield.Blank.Length];
        var ms = new List<double>();
        var random = new Random(5);
        for (var i = 0; i < 4000; i++)
        {
            var run = runs[random.Next(runs.Count)];
            var key = run.Keys[random.Next(run.Keys.Length)];
            int tx = (key.X >> 7) + random.Next(-12, 12), tz = (key.Z >> 7) + random.Next(-12, 12);
            var t0 = Stopwatch.GetTimestamp();
            painter.Paint(tx, tz, tile);
            ms.Add((Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);
        }
        ms.Sort();
        Console.WriteLine($"a tile: mean {ms.Average():0.000} ms, p50 {ms[2000]:0.000}, p95 {ms[3800]:0.000}, worst {ms[^1]:0.00}");
        // How much of the mountain has been skied: 10 m squares above the valley floor.
        var squares = new HashSet<(int, int)>();
        foreach (var r in runs) foreach (var k in r.Keys) squares.Add(((int)Math.Floor(k.X * .004), (int)Math.Floor(k.Z * .004)));
        Console.WriteLine($"{squares.Count * 1e-4:0.00} km2 of 10 m squares with a line in them");
    }
}
