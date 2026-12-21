using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.Sim.World;

namespace Ski.Tests.Sim
{
    /// <summary>world.mjs prepareWorld against reference/goldens/world-&lt;seed&gt;.json: the mesh after every stage, then the placements.</summary>
    public class WorldParityTests
    {
        static readonly Dictionary<double, (WorldResult world, List<(string name, string position, string snow, string groom)> stages)> cache = new();

        static string Sha(float[] a)
        {
            if (a == null) return null;
            var bytes = new byte[a.Length * 4];
            Buffer.BlockCopy(a, 0, bytes, 0, bytes.Length);
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        public static GroundMesh Geometry(double seed)
        {
            var grid = CoreGrid.FromBytes(File.ReadAllBytes(Goldens.Web("static/tools/ski/winter.bin")));
            if (seed != 178) Terrain.Regenerate(grid.Data, seed);
            return GroundMesh.FromGrid(grid);
        }

        public static WorldResult Build(double seed, out List<(string name, string position, string snow, string groom)> stages)
        {
            if (cache.TryGetValue(seed, out var hit)) { stages = hit.stages; return hit.world; }
            var list = new List<(string, string, string, string)>();
            var world = World.Prepare(Geometry(seed), seed, file => File.ReadAllText(Goldens.Web("static/tools/ski/" + file)),
                (name, g) => list.Add((name, Sha(g.Position), Sha(g.Snow), Sha(g.Groom))));
            World.Furnish(world);
            cache[seed] = (world, list);
            stages = list;
            return world;
        }

        public static Dictionary<string, object> Golden(double seed) =>
            Json.Obj(Json.Parse(File.ReadAllText(Path.Combine(Goldens.Root, "reference", "goldens", $"world-{seed}.json"))));

        [TestCase(178)]
        [TestCase(42)]
        public void StagesMatch(double seed)
        {
            var golden = Golden(seed);
            Build(seed, out var stages);
            var expected = Json.Arr(golden["stages"]);
            var report = new List<string>();
            var first = -1;
            for (var i = 0; i < expected.Count; i++)
            {
                var e = Json.Obj(expected[i]);
                var name = Json.Str(e, "name");
                var got = i < stages.Count ? stages[i] : default;
                var ok = got.name == name && got.position == Json.Str(e, "position") && got.snow == Json.Str(e, "snow") &&
                         got.groom == Json.Str(e, "groom");
                report.Add($"{name}: {(ok ? "match" : $"position {(got.position == Json.Str(e, "position") ? "ok" : "DIFF")} snow {(got.snow == Json.Str(e, "snow") ? "ok" : "DIFF")} groom {(got.groom == Json.Str(e, "groom") ? "ok" : "DIFF")}")}");
                if (!ok && first < 0) first = i;
            }
            Console.WriteLine(string.Join("\n", report));
            // 178 is bit-exact. Other seeds: V8's sin and exp differ from the system libm by an ulp in a few
            // percent of calls, so a float or two of the groom attribute may round the other way; the ground must not.
            if (seed == 178) Assert.AreEqual(-1, first, "first stage to differ: " + (first >= 0 ? report[first] : ""));
            else Assert.IsFalse(report.Exists(r => r.Contains("position DIFF") || r.Contains("snow DIFF")), "the ground differs");
        }

        const double Tol = 1e-6;

        static void Near(List<string> errors, string what, double expected, double actual, double tol = Tol)
        {
            if (!(Math.Abs(expected - actual) <= tol * Math.Max(1, Math.Abs(expected)))) errors.Add($"{what}: expected {expected:R} got {actual:R}");
        }

        static double N(Dictionary<string, object> o, string k) => Json.Num(o, k);

        static void Point(List<string> errors, string what, object golden, RunAt got)
        {
            var o = Json.Obj(golden);
            Near(errors, what + ".x", N(o, "x"), got.X);
            Near(errors, what + ".z", N(o, "z"), got.Z);
            Near(errors, what + ".dx", N(o, "dx"), got.Dx);
            Near(errors, what + ".dz", N(o, "dz"), got.Dz);
            Near(errors, what + ".halfWidth", N(o, "halfWidth"), got.HalfWidth);
            Near(errors, what + ".weight", N(o, "weight"), got.Weight);
        }

        static void Runs(List<string> errors, string what, object golden, int count, Func<int, (int id, double length, Func<double, RunAt> at)> get)
        {
            var list = Json.Arr(golden);
            if (list.Count != count) { errors.Add($"{what}: {list.Count} expected, {count} got"); return; }
            for (var i = 0; i < list.Count; i++)
            {
                var o = Json.Obj(list[i]);
                var (id, length, at) = get(i);
                if (N(o, "id") != id) errors.Add($"{what}[{i}].id: expected {N(o, "id")} got {id}");
                Near(errors, $"{what}[{i}].length", N(o, "length"), length);
                var samples = Json.Arr(o["at"]);
                for (var k = 0; k < samples.Count; k++) Point(errors, $"{what}[{i}].at({k * .25})", samples[k], at(k * .25));
            }
        }

        static void Check(List<string> errors)
        {
            if (errors.Count == 0) return;
            Console.WriteLine(string.Join("\n", errors.GetRange(0, Math.Min(40, errors.Count))));
            Assert.Fail($"{errors.Count} differences; first: {errors[0]}");
        }

        [TestCase(178)]
        [TestCase(42)]
        public void RunsMatch(double seed)
        {
            var golden = Golden(seed);
            var w = Build(seed, out _);
            var errors = new List<string>();
            Runs(errors, "surveyed", golden["surveyed"], w.Surveyed.Count, i => (w.Surveyed[i].Id, w.Surveyed[i].Length, w.Surveyed[i].At));
            Runs(errors, "baseRuns", golden["baseRuns"], w.BaseRuns.Count, i => (w.BaseRuns[i].Id, w.BaseRuns[i].Length, w.BaseRuns[i].At));
            Runs(errors, "parkRuns", golden["parkRuns"], w.ParkRuns.Count, i => (w.ParkRuns[i].Id, w.ParkRuns[i].Length, w.ParkRuns[i].At));
            Runs(errors, "links", golden["links"], w.Links.Count, i => (w.Links[i].Id, w.Links[i].Length, w.Links[i].At));
            Check(errors);
        }

        [TestCase(178)]
        [TestCase(42)]
        public void PlacementsMatch(double seed)
        {
            var golden = Golden(seed);
            var w = Build(seed, out _);
            var errors = new List<string>();
            var routes = Json.Arr(golden["routes"]);
            if (routes.Count != w.Routes.Count) errors.Add($"routes: {routes.Count} expected, {w.Routes.Count} got");
            else
                for (var i = 0; i < routes.Count; i++)
                {
                    var line = Json.Arr(routes[i]);
                    if (line.Count != w.Routes[i].Count) { errors.Add($"route {i}: {line.Count} poles expected, {w.Routes[i].Count} got"); continue; }
                    for (var k = 0; k < line.Count; k++)
                    {
                        var o = Json.Obj(line[k]);
                        var p = w.Routes[i][k];
                        Near(errors, $"route {i}[{k}].x", N(o, "x"), p.X);
                        Near(errors, $"route {i}[{k}].y", N(o, "y"), p.Y);
                        Near(errors, $"route {i}[{k}].z", N(o, "z"), p.Z);
                        Near(errors, $"route {i}[{k}].extension", Json.Num(o, "extension", 0), p.Extension);
                    }
                }
            var cliffs = Json.Arr(golden["cliffs"]);
            if (cliffs.Count != w.Cliffs.Count) errors.Add($"cliffs: {cliffs.Count} expected, {w.Cliffs.Count} got");
            else
                for (var i = 0; i < cliffs.Count; i++)
                {
                    var o = Json.Obj(cliffs[i]);
                    var c = w.Cliffs[i];
                    Near(errors, $"cliff {i}.x", N(o, "x"), c.X); Near(errors, $"cliff {i}.z", N(o, "z"), c.Z);
                    Near(errors, $"cliff {i}.drop", N(o, "drop"), c.Drop); Near(errors, $"cliff {i}.grade", N(o, "grade"), c.Grade);
                }
            var ponds = Json.Arr(golden["ponds"]);
            if (ponds.Count != w.Ponds.List.Count) errors.Add($"ponds: {ponds.Count} expected, {w.Ponds.List.Count} got");
            else
                for (var i = 0; i < ponds.Count; i++)
                {
                    var o = Json.Obj(ponds[i]);
                    var p = w.Ponds.List[i];
                    Near(errors, $"pond {i}.x", N(o, "x"), p.X); Near(errors, $"pond {i}.z", N(o, "z"), p.Z);
                    Near(errors, $"pond {i}.R", N(o, "R"), p.R); Near(errors, $"pond {i}.L", N(o, "L"), p.L);
                    Near(errors, $"pond {i}.phase", N(o, "phase"), p.Phase);
                    if (Json.Str(o, "kind") != p.Kind) errors.Add($"pond {i}.kind");
                }
            var cabins = Json.Arr(golden["cabins"]);
            if (cabins.Count != w.Cabins.Count) errors.Add($"cabins: {cabins.Count} expected, {w.Cabins.Count} got");
            else
                for (var i = 0; i < cabins.Count; i++)
                {
                    var o = Json.Arr(cabins[i]);
                    for (var k = 0; k < 4; k++) Near(errors, $"cabin {i}[{k}]", Json.Num(o[k]), w.Cabins[i][k]);
                }
            var guards = Json.Arr(golden["guards"]);
            if (guards.Count != w.Guards.Count) errors.Add($"guards: {guards.Count} expected, {w.Guards.Count} got");
            else
                for (var i = 0; i < guards.Count; i++)
                {
                    var o = Json.Arr(guards[i]);
                    Near(errors, $"guard {i}.x", Json.Num(o[0]), w.Guards[i].X); Near(errors, $"guard {i}.z", Json.Num(o[1]), w.Guards[i].Z);
                    if ((string)o[2] != w.Guards[i].Material) errors.Add($"guard {i}.material");
                    Near(errors, $"guard {i}.seed", Json.Num(o[3]), w.Guards[i].Seed);
                }
            var ramps = Json.Arr(golden["ramps"]);
            if (ramps.Count != w.Ramps.Count) errors.Add($"ramps: {ramps.Count} expected, {w.Ramps.Count} got");
            else
                for (var i = 0; i < ramps.Count; i++)
                {
                    var o = Json.Obj(ramps[i]);
                    var r = w.Ramps[i];
                    Near(errors, $"ramp {i}.x", N(o, "x"), r.X); Near(errors, $"ramp {i}.z", N(o, "z"), r.Z);
                    Near(errors, $"ramp {i}.y", N(o, "y"), r.Y); Near(errors, $"ramp {i}.grade", N(o, "grade"), r.Grade);
                    if (o.ContainsKey("lipGrade")) Near(errors, $"ramp {i}.lipGrade", N(o, "lipGrade"), r.LipGrade ?? double.NaN);
                }
            if (golden["moguls"] != null)
            {
                if (w.Mesh.MogulField == null) errors.Add("moguls: missing");
                else Point(errors, "moguls", golden["moguls"], w.Mesh.MogulField.Value);
            }
            Check(errors);
        }

        [TestCase(178)]
        [TestCase(42)]
        public void TreesMatch(double seed)
        {
            var golden = Json.Obj(Golden(seed)["trees"]);
            var w = Build(seed, out _);
            var list = Json.Arr(golden["list"]);
            Console.WriteLine($"{list.Count} trees expected, {w.Trees.Count} planted");
            // Sin-hashed: allow a flip or two, report them.
            var flips = 0;
            var errors = new List<string>();
            int j = 0;
            for (var i = 0; i < list.Count; i++)
            {
                var o = Json.Obj(list[i]);
                if (j >= w.Trees.Count) { flips++; continue; }
                var t = w.Trees[j];
                if (Math.Abs(N(o, "x") - t.X) > 1e-9 || Math.Abs(N(o, "z") - t.Z) > 1e-9) { flips++; continue; }
                j++;
                Near(errors, $"tree {i}.y", N(o, "y"), t.Y);
                Near(errors, $"tree {i}.h", N(o, "h"), t.H);
                if (Json.Str(o, "form") != t.Form.ToString().ToLowerInvariant()) { flips++; Console.WriteLine($"tree {i}: form {Json.Str(o, "form")} vs {t.Form}"); }
            }
            Console.WriteLine($"{flips} flips");
            Assert.LessOrEqual(flips, 3);
            Assert.LessOrEqual(Math.Abs(list.Count - w.Trees.Count), 3);
            Check(errors);
        }
    
        [TestCase(178)]
        [TestCase(42)]
        public void LampsGatesAndLandmarksMatch(double seed)
        {
            var golden = Golden(seed);
            var w = Build(seed, out _);
            var errors = new List<string>();
            var lamps = Json.Arr(golden["lamps"]);
            if (lamps.Count != w.Lamps.Count) errors.Add($"lamps: {lamps.Count} expected, {w.Lamps.Count} got");
            else
                for (var i = 0; i < lamps.Count; i++)
                {
                    var o = Json.Obj(lamps[i]);
                    var l = w.Lamps[i];
                    Near(errors, $"lamp {i}.x", N(o, "x"), l.X); Near(errors, $"lamp {i}.y", N(o, "y"), l.Y); Near(errors, $"lamp {i}.z", N(o, "z"), l.Z);
                    Near(errors, $"lamp {i}.ty", N(o, "ty"), l.Ty);
                    if (o.ContainsKey("dim") != l.Dim) errors.Add($"lamp {i}.dim");
                }
            var courses = Json.Arr(golden["gates"]);
            if (courses.Count != w.Courses.Count) errors.Add($"courses: {courses.Count} expected, {w.Courses.Count} got");
            else
                for (var c = 0; c < courses.Count; c++)
                {
                    var gates = Json.Arr(courses[c]);
                    if (gates.Count != w.Courses[c].Gates.Count) { errors.Add($"course {c}: {gates.Count} gates expected, {w.Courses[c].Gates.Count} got"); continue; }
                    for (var i = 0; i < gates.Count; i++)
                    {
                        var o = Json.Obj(gates[i]);
                        var g = w.Courses[c].Gates[i];
                        Near(errors, $"gate {c}/{i}.s", N(o, "s"), g.S);
                        var poles = Json.Arr(o["poles"]);
                        for (var k = 0; k < poles.Count; k++)
                        {
                            var p = Json.Obj(poles[k]);
                            Near(errors, $"gate {c}/{i} pole {k}.x", N(p, "x"), g.Poles[k].X);
                            Near(errors, $"gate {c}/{i} pole {k}.y", N(p, "y"), g.Poles[k].Y);
                        }
                        var shadows = Json.Arr(o["shadows"]);
                        for (var k = 0; k < shadows.Count; k++)
                        {
                            var tip = Json.Arr(Json.Arr(Json.Arr(Json.Obj(shadows[k])["poles"])[0])[1]);
                            Near(errors, $"gate {c}/{i} shadow {k}.x", Json.Num(tip[0]), g.Shadows[k].poles[0].tip.Item1);
                        }
                    }
                }
            var marks = Json.Obj(golden["landmarks"]);
            foreach (var pair in marks)
            {
                if (!w.Landmarks.TryGetValue(pair.Key, out var got)) { errors.Add($"landmark {pair.Key} missing"); continue; }
                if (pair.Value == null) { if (got != null) errors.Add($"landmark {pair.Key}: expected none"); continue; }
                var o = Json.Obj(pair.Value);
                if (got == null) { errors.Add($"landmark {pair.Key}: got none"); continue; }
                Near(errors, $"landmark {pair.Key}.x", N(o, "x"), got.Value.x);
                Near(errors, $"landmark {pair.Key}.z", N(o, "z"), got.Value.z);
            }
            Check(errors);
        }
    }
}
