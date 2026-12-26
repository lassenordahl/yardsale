// Skis runs down the whole mountain with the game's own rider and no engine, for tools/shared-tracks.py.
// Usage: skiers.dll ski <out.bin> <first> <count>    runs first .. first + count - 1, each from its own seed
//        skiers.dll join <out.bin> <n> <in.bin> ...  one file of n: the runs skied, and shifted copies of them to make up the number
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
            case "join": Join(args[1], int.Parse(args[2]), args.Skip(3)); return 0;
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
            var t0 = watch.Elapsed.TotalSeconds; var c0 = session.Crashes; var clock = session.Clock; var from = session.LeftM(session.WorldPosition().X, session.WorldPosition().Z);
            Down(session, random);
            if (Environment.GetEnvironmentVariable("SKIERS_LOG") != null) Console.WriteLine($"run {n}: {session.ActiveLandmark}, {session.Clock - clock:0} s skied in {watch.Elapsed.TotalSeconds - t0:0.0} s, {session.DistanceM:0} m, {from:0} to {session.LeftM(session.WorldPosition().X, session.WorldPosition().Z):0} m up, {session.Crashes - c0} falls ({session.Crash?.Reason}), {session.S.Speed:0.0} m/s, finished {session.Finished}");
            // Stuck behind a rock at the top: from somewhere else, then.
            for (var again = 0; again < 5 && session.DistanceM < 300 && !session.Finished; again++)
            {
                Start(session, ground, random);
                Down(session, random);
            }
            session.Recorder.End();
            if ((n - first) % 10 == 9) Console.WriteLine($"{n - first + 1} of {count} in {watch.Elapsed.TotalSeconds:0} s");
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
        const double dt = 1 / 20.0; // the rider still steps at its own 1/120 s
        double swing = .25 + .75 * random.NextDouble(), wander = 0, wanted = 0, still = 0, down = 0, turned = 0, hill = 0, look = 0;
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
            if ((look -= dt) <= 0) { session.HillUnder(out hill, out _); look = .2; }
            var off = Wrap(s.Yaw - hill - wander);
            turned += dt;
            // The camera looks up the hill at the skier, so the right key takes the yaw up.
            if (turned > .35 && (left ? off < -swing : off > swing)) { left = !left; turned = 0; }
            // Slow, or just stood up: straight down until there is speed to turn with.
            var straight = s.Speed < 4;
            var keys = new HeldKeys { Left = left && !straight, Right = !left && !straight };
            session.Frame(dt, keys, hill, 0);
            still = s.Speed < .7 ? still + dt : 0;
            if (still > 12) return;
        }
    }

    static double Wrap(double a) => a - 2 * Math.PI * Math.Round(a / (2 * Math.PI));

    static void Join(string output, int count, IEnumerable<string> inputs)
    {
        var skied = inputs.SelectMany(p => RunFile.Read(File.ReadAllBytes(p), 178)).Where(r => r.Keys.Length > 100).ToList();
        var trunks = new HashSet<(int, int)>();
        foreach (var t in RangeWorld.World().Trees)
            for (var i = -1; i <= 1; i++)
                for (var j = -1; j <= 1; j++) trunks.Add(((int)Math.Floor(t.X / M / .5) + i, (int)Math.Floor(t.Z / M / .5) + j));
        var random = new Random(31);
        var runs = new List<RunTrack>();
        for (var i = 0; i < count; i++) runs.Add(i < skied.Count ? skied[i] : Shifted(skied[random.Next(skied.Count)], random, trunks));
        for (var i = runs.Count - 1; i > 0; i--) { var j = random.Next(i + 1); (runs[i], runs[j]) = (runs[j], runs[i]); }
        for (var i = 0; i < runs.Count; i++) runs[i].Age = (byte)(255 * (runs.Count - 1 - i) / Math.Max(1, runs.Count - 1));
        Console.WriteLine($"{Math.Min(count, skied.Count)} skied, {Math.Max(0, count - skied.Count)} shifted copies");
        File.WriteAllBytes(output, RunFile.Write(runs, 178));
    }

    /// <summary>The same turns somewhere near: moved by up to some tens of metres, slowly more or less, and lifted over tree trunks.</summary>
    static RunTrack Shifted(RunTrack from, Random random, HashSet<(int, int)> trunks)
    {
        double Wide() => (random.NextDouble() + random.NextDouble() - 1) * 40 / RunTrack.TexelM;
        double ax = Wide(), az = Wide(), bx = Wide(), bz = Wide(), f = 2 * Math.PI / (120 + 200 * random.NextDouble()), phase = random.NextDouble() * 7;
        var keys = new List<RunTrack.Key>();
        var lifted = true;
        for (var k = 0; k < from.Keys.Length; k++)
        {
            var key = from.Keys[k];
            // From the same start, then apart over the first 100 m or so.
            double grow = Math.Min(1, k / 50.0), swing = .3 * Math.Sin(k * f + phase);
            key.X += (int)Math.Round(grow * (ax + bx * swing)); key.Z += (int)Math.Round(grow * (az + bz * swing));
            if (trunks.Contains(((int)Math.Floor(key.X * RunTrack.TexelM / .5), (int)Math.Floor(key.Z * RunTrack.TexelM / .5)))) { lifted = true; continue; }
            var far = keys.Count > 0 && Math.Max(Math.Abs(key.X - keys[^1].X), Math.Abs(key.Z - keys[^1].Z)) > RunTrack.MaxStep;
            key.Start = key.Start || lifted || far;
            lifted = false;
            keys.Add(key);
        }
        return new RunTrack { Keys = keys.ToArray() };
    }

    /// <summary>A mountain made by services/tracks: a skier going down the busy parts of it, a window of tiles at a time.</summary>
    static void MeasureMountain(byte[] bytes)
    {
        var watch = Stopwatch.StartNew();
        var file = new MountainFile(bytes, 178);
        var painter = new MountainPainter(file);
        Console.WriteLine($"{file.Runs} runs, {file.Strokes} strokes, at most {file.MostStrokes} in a cell, {bytes.Length / 1e6:0.00} MB in the file, {painter.Bytes / 1e6:0.0} MB held, opened in {watch.ElapsedMilliseconds} ms");
        var cell = new MountainFile.CellData(file.MostStrokes);
        var tile = new byte[Snowfield.Blank.Length];
        var ms = new List<double>();
        var random = new Random(5);
        int painted = 0, trips = 0;
        while (trips < 60)
        {
            file.Read(random.Next(MountainFile.Cells * MountainFile.Cells), cell);
            if (cell.Count < 200) continue;
            trips++;
            var s = cell.Strokes[random.Next(cell.Count)];
            int cx = s.X * MountainFile.Unit >> 7, cz = s.Z * MountainFile.Unit >> 7;
            for (var i = 0; i < 150; i++)
            {
                var t0 = Stopwatch.GetTimestamp();
                if (painter.Paint(cx + random.Next(-12, 12), cz + random.Next(-12, 12), tile)) painted++;
                ms.Add((Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);
            }
        }
        ms.Sort();
        Console.WriteLine($"{ms.Count} tiles, {painted} with something on them: mean {ms.Average():0.000} ms, p50 {ms[ms.Count / 2]:0.000}, p95 {ms[ms.Count * 95 / 100]:0.000}, p99 {ms[ms.Count * 99 / 100]:0.000}, worst {ms[^1]:0.00}");
        // Reading a cell out, which a tile may have to wait for.
        var most = 0.0;
        watch.Restart();
        var n = 0;
        for (var i = 0; i < MountainFile.Cells * MountainFile.Cells; i++)
        {
            var t0 = Stopwatch.GetTimestamp();
            file.Read(i, cell);
            if (cell.Count == 0) continue;
            n++;
            most = Math.Max(most, (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);
        }
        Console.WriteLine($"{n} cells with lines read in {watch.ElapsedMilliseconds} ms, the slowest in {most:0.00} ms");
    }

    static void Measure(string input)
    {
        var bytes = File.ReadAllBytes(input);
        if (bytes[0] != 0x1f) { MeasureMountain(bytes); return; }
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
