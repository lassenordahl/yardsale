using System;
using System.Collections.Generic;
using Ski.Sim.Mountain;
using Ski.Sim.Paint;

namespace Ski.Sim.World
{
    /// <summary>Everything world.mjs prepareWorld returns that the game and the skier read.</summary>
    public sealed class WorldResult
    {
        public double Seed;
        public bool Original;
        /// <summary>Beyond the web game: on the ridges of <see cref="Massif"/> and not the web's cone.</summary>
        /// <summary>The ridges under it all, or null on the web's mountain.</summary>
        public Massif Land;
        public bool Ridges;
        /// <summary>The core mesh before incision (g): what ramps and outcrops sample.</summary>
        public GroundMesh Bare;
        /// <summary>The finished core mesh (chute incised, moguls refined).</summary>
        public GroundMesh Mesh;
        public Func<double, double, double> H, Surface, BareSurface;
        public List<Run> Surveyed, BaseRuns, ParkRuns, Runs;
        public List<Catwalk> Links;
        public List<List<LiftPoint>> Routes, Added;
        public List<CliffSite> Cliffs;
        public Ponds Ponds;
        public Parks Parks;
        public List<double[]> Cabins;
        public List<GuardSite> Guards;
        public List<TreeSite> Candidates;
        public List<Tree> Trees;
        public List<RampSite> Ramps;
        public Chute.Site Chute;
        public Site Lip, ChuteSite, PowderSite;
        public List<(string name, double x, double z)> Stages = new();
        // --- Furnished (the second half of prepareWorld): what is painted and where it is lit ---
        public List<RaceCourse> Courses;
        /// <summary>The resort's courses and the ones on the trails below it, and the runs all of them are on.</summary>
        public List<RaceCourse> AllCourses { get { var all = new List<RaceCourse>(Courses ?? new List<RaceCourse>()); if (Country != null) all.AddRange(Country.Courses); return all; } }
        public List<Run> AllRuns { get { var all = new List<Run>(Runs); if (Country != null) all.AddRange(Country.RaceRuns); return all; } }
        public List<Lamp> Lamps;
        public Painter Edging, Roping;
        public List<Rope> Ropes;
        public List<ParkPaint> ParkPaints;
        /// <summary>Beyond the web game: the made-up sponsor's logos, flags and cans (playtest 11).</summary>
        public SponsorPaint Sponsor;
        /// <summary>The snowcat's windrow along the runs (berms.mjs), built in <see cref="World.Furnish"/>.</summary>
        public Berms Berms;
        /// <summary>What the summit's ridge moved (<see cref="SummitRidge"/>), once furnished: the web's summit is under it.</summary>
        public BuriedCabins.Drifts Ridge;
        public AnimalTracks Tracks;
        public Dictionary<string, (double x, double z)?> Landmarks;
        /// <summary>The park's entry, for the landmark drop: where and which way.</summary>
        public (double x, double z, double heading)? ParkEntry;
        /// <summary>The superpipe (beyond the web game), or null where it does not fit.</summary>
        public Superpipe Pipe;
        /// <summary>Beyond the web game: the loading areas and fences at the lift terminals (<see cref="World.LiftAreas"/>).</summary>
        public List<LiftAreas.Area> LiftAreas;
        /// <summary>The lift areas painted (solid, soft and flat), and their maze ropes among <see cref="Ropes"/>.</summary>
        public LiftAreaPaint LiftPaint;
        /// <summary>Beyond the web game: cabins drifted in to the eaves or under (<see cref="BuriedCabins"/>).</summary>
        public List<BuriedCabins.Burial> Burials;
        /// <summary>The core's ground before the drifts over buried cabins: what the cabins themselves stand on.</summary>
        public Func<double, double, double> Unburied;
        /// <summary>What the drifts and the lift pads moved on <see cref="Mesh"/> (to see the web's ground again), or null.</summary>
        public BuriedCabins.Drifts Drifts;
        /// <summary>Beyond the web game: the rock outcrops (<see cref="World.PlaceCrags"/>), or null until placed.</summary>
        public List<Crag> Crags;
        /// <summary>Beyond the web game: the race pistes (<see cref="KeepClear.OnCourse"/>), kept as one list for the station index.</summary>
        public List<Run> CourseRuns;
        /// <summary>Beyond the web game: named drops with their heading and speed (homemade jumps, cornices, gullies, the creek, the ski jumps).</summary>
        public Dictionary<string, Drop> Drops = new();
        /// <summary>Beyond the web game: the places on the mountain below the resort, or null (the web's outer mountain).</summary>
        public Country Country;
        public Placements.Blocked Blocked, Excluded, NearLift, NearAdded, Cliffy, Reserved, Structures, Occupied;
    }

    /// <summary>A drop the world names: where the skier comes in (units), which way (radians, atan2(dx, dz)) and how fast (as view.js drops, ×1.6 m/s).</summary>
    public readonly struct Drop
    {
        public readonly double X, Z, Heading, Speed;
        public Drop(double x, double z, double heading, double speed) { X = x; Z = z; Heading = heading; Speed = speed; }
    }

    /// <summary>world.mjs prepareWorld: shape the core mesh and place everything on it, in the web game's order.</summary>
    public static class World
    {
        public static readonly List<GuardSite> OriginalGuards = new()
        {
            new GuardSite { X = -1.64, Z = -2.85, Material = "timber", Seed = 178 },
            new GuardSite { X = -4.24, Z = -.12, Material = "steel", Seed = 181 },
        };

        static List<List<LiftPoint>> ParseRoutes(string text)
        {
            var routes = new List<List<LiftPoint>>();
            foreach (var line in Json.Arr(Json.Parse(text)))
            {
                var route = new List<LiftPoint>();
                foreach (var p in Json.Arr(line))
                {
                    var o = Json.Obj(p);
                    route.Add(new LiftPoint(Json.Num(o, "x"), Json.Num(o, "y"), Json.Num(o, "z")));
                }
                routes.Add(route);
            }
            return routes;
        }

        static List<double[]> ParseRows(string text)
        {
            var rows = new List<double[]>();
            foreach (var row in Json.Arr(Json.Parse(text)))
            {
                var a = Json.Arr(row);
                var r = new double[a.Count];
                for (var i = 0; i < r.Length; i++) r[i] = Json.Num(a[i]);
                rows.Add(r);
            }
            return rows;
        }

        static bool NearLine(List<List<LiftPoint>> lines, double x, double z, double pad)
        {
            foreach (var line in lines)
            {
                var a = line[0];
                var b = line[line.Count - 1];
                double dx = b.X - a.X, dz = b.Z - a.Z;
                var t = JsMath.Max(0, JsMath.Min(1, ((x - a.X) * dx + (z - a.Z) * dz) / (dx * dx + dz * dz)));
                if (JsMath.Hypot(x - a.X - t * dx, z - a.Z - t * dz) < pad + .3) return true;
            }
            return false;
        }

        static bool OnRuns(List<Run> runs, List<Catwalk> links, double x, double z, double pad)
        {
            return StationIndex.For(runs, links).Near(x, z, pad);
        }

        /// <summary>A top, or a nose with the ground falling away all round it: no place for a lake.</summary>
        static bool Knoll(Func<double, double, double> h, double x, double z)
        {
            double here = h(x, z);
            var under = 0;
            for (var k = 0; k < 12; k++) if (h(x + 3 * Math.Cos(k * Math.PI / 6), z + 3 * Math.Sin(k * Math.PI / 6)) < here - .35) under++;
            return under >= 8;
        }

        /// <summary>
        /// prepareWorld(g, seed, load). g is changed in place; load reads one of the authored files (routes.json,
        /// huts.json, clear.json) as text, and is only asked for seed 178.
        /// </summary>
        public static WorldResult Prepare(GroundMesh g, double seed, Func<string, string> load, Action<string, GroundMesh> stage = null, Action<string> mark = null, bool ridges = false, List<List<LiftPoint>> express = null)
        {
            var w = new WorldResult { Seed = seed, Bare = g, Ridges = ridges };
            var hs = new Sampler(g);
            Func<double, double, double> h = hs.At;
            w.H = h;
            // The authored lines are drawn on the web's cone. On the game's own land everything is laid out by what the ground is, as for any other seed.
            var original = seed == 178 && !ridges;
            w.Original = original;
            var winter = new Winter(seed, ridges);
            var sites = winter.Sites;
            w.Land = winter.Land;
            Site SiteOf(int id) => Array.Find(sites, p => p.Id == id);
            var lip = SiteOf(11);
            var site3 = SiteOf(3);
            w.Lip = lip;
            w.ChuteSite = site3;
            var chute = original ? null : new Chute.Site { X = site3.X, Z = site3.Z, S = site3.S, C = site3.C, Floor = h(site3.X, site3.Z) - .18 };
            w.Chute = chute;
            WindLip.Shape(g, h, original ? WindLip.Winter178 : new WindLip.LipSite { Seed = lip.Seed, X = lip.X, Z = lip.Z, S = lip.S, C = lip.C, Tilt = lip.Tilt, Size = lip.Size });
            stage?.Invoke("windLip", g);
            List<List<LiftPoint>> routes;
            Placements.Blocked blocked;
            if (original)
            {
                routes = ParseRoutes(load("routes.json"));
                blocked = (x, z, pad) => false;
            }
            else (routes, blocked) = Placements.LiftPlan(h, seed, lip, site3);
            if (express != null)
            {
                // The lifts to the summit from below stand here already.
                var first = blocked;
                blocked = (x, z, pad) => first(x, z, pad) || NearLine(express, x, z, pad + .1);
                routes.RemoveAll(route => route.Exists(p => NearLine(express, p.X, p.Z, 1)));
            }
            w.Blocked = blocked;
            Benches.Settle(g, h, routes);
            stage?.Invoke("settle", g);
            var huts = original ? ParseRows(load("huts.json")) : null;
            var surveyed = original ? Groom.PlanRuns() : SeedRuns.Plan(h, seed, blocked);
            w.Surveyed = surveyed; mark?.Invoke("surveyed");
            var keepClear = new List<(double x, double z)>();
            if (huts != null) foreach (var hut in huts) keepClear.Add((hut[0], hut[1]));
            if (original) foreach (var gd in OriginalGuards) keepClear.Add((gd.X, gd.Z));
            keepClear.Add((lip.X, lip.Z));
            keepClear.Add((site3.X, site3.Z));
            var sunk = SiteOf(2);
            w.PowderSite = sunk;
            bool Kept(List<(double x, double z)> list, double x, double z, double r)
            {
                foreach (var (u, v) in list) if (JsMath.Hypot(x - u, z - v) < r) return true;
                return false;
            }
            var added = Lifts.ExtraRoutes(h, seed, (x, z, pad) => blocked(x, z, pad) || Groom.OnRun(surveyed, x, z, pad + .3) || World.Ice(x, z, chute) ||
                Kept(keepClear, x, z, 1.4 + pad) || (sunk != null && JsMath.Hypot(x - sunk.X, z - sunk.Z) < 4.6 + pad) || JsMath.Hypot(x - lip.X, z - lip.Z) < 5, routes);
            Benches.Settle(g, h, added);
            stage?.Invoke("settleAdded", g);
            foreach (var route in added) foreach (var p in route) p.Y = h(p.X, p.Z);
            routes.AddRange(added);
            w.Routes = routes;
            w.Added = added; mark?.Invoke("extraRoutes");
            Placements.Blocked nearAdded = (x, z, pad) => NearLine(added, x, z, pad);
            Placements.Blocked nearLift = (x, z, pad) => NearLine(routes, x, z, pad) || express != null && NearLine(express, x, z, pad);
            w.NearAdded = nearAdded;
            w.NearLift = nearLift;
            var keepOut = keepClear; // the same list, built the same way
            var powder = sunk;
            var cliffs = Cliffs.Sites(h, seed, (x, z, pad) => blocked(x, z, pad) || Groom.OnRun(surveyed, x, z, pad + .6) || nearLift(x, z, pad + .4) || World.Ice(x, z, chute) ||
                Kept(keepOut, x, z, 1.6 + pad) || (powder != null && JsMath.Hypot(x - powder.X, z - powder.Z) < 4.6 + pad) || JsMath.Hypot(x - lip.X, z - lip.Z) < 5);
            Cliffs.Shape(g, cliffs);
            stage?.Invoke("cliffs", g);
            w.Cliffs = cliffs;
            Placements.Blocked cliffy = (x, z, pad) => Cliffs.OnCliff(cliffs, x, z, pad);
            w.Cliffy = cliffy;
            var baseRuns = LowerRuns.Plan(h, surveyed, (x, z, pad) => blocked(x, z, pad) || cliffy(x, z, pad + .3) || nearLift(x, z, pad + .3) || World.Ice(x, z, chute) ||
                Kept(keepOut, x, z, 1.1 + pad) || (powder != null && JsMath.Hypot(x - powder.X, z - powder.Z) < 4.6 + pad) || z < -27.5);
            w.BaseRuns = baseRuns; mark?.Invoke("lowerRuns");
            var parkRuns = new List<Run>();
            for (var k = 0; k < 4; k++)
            {
                var run = Park.Plan(h, seed, (x, z, pad) => blocked(x, z, pad) || cliffy(x, z, pad) || Groom.OnRun(baseRuns, x, z, pad) || nearLift(x, z, pad) ||
                    (powder != null && JsMath.Hypot(x - powder.X, z - powder.Z) < 4 + pad) || Groom.OnRun(parkRuns, x, z, pad + 6), keepOut, k > 0 ? 26.5 : 20.5);
                if (run == null) break;
                parkRuns.Add(run);
            }
            w.ParkRuns = parkRuns; mark?.Invoke("parks planned");
            var all = new List<Run>(baseRuns);
            all.AddRange(parkRuns);
            var runs = Groom.GradeRuns(g, h, all);
            stage?.Invoke("gradeRuns", g);
            w.Runs = runs;
            var links = Catwalks.Grade(g, h, runs);
            stage?.Invoke("catwalks", g);
            w.Links = links;
            Placements.Blocked excluded = (x, z, pad) => OnRuns(runs, links, x, z, pad);
            w.Excluded = excluded;
            var ponds = new Ponds(Ponds.Sites(h, seed, (x, z, pad) => ridges && (JsMath.Hypot(x, z) < 9 + pad || Knoll(h, x, z)) || blocked(x, z, pad) || cliffy(x, z, pad) || excluded(x, z, pad) || nearLift(x, z, pad), keepOut));
            Ponds.Shape(g, ponds.List);
            stage?.Invoke("ponds", g);
            w.Ponds = ponds;
            var (mesh, carved) = Chute.Incise(g, h, chute);
            stage?.Invoke("chute", mesh);
            var bare = Moguls.Shape(mesh, runs, carved);
            stage?.Invoke("moguls", mesh);
            w.Mesh = mesh;
            w.BareSurface = bare;
            Func<double, double, double> lakeLevel = (x, z) => ponds.Cap(bare(x, z), x, z);
            var parks = parkRuns.Count > 0 ? new Parks(parkRuns.ConvertAll(run => Park.Build(run, lakeLevel))) : null;
            w.Parks = parks; mark?.Invoke("parks built");
            Func<double, double, double> surface = parks != null ? (x, z) => parks.Cap(lakeLevel(x, z), x, z) : lakeLevel;
            w.Surface = surface;
            foreach (var route in routes) foreach (var p in route) p.Y = surface(p.X, p.Z);
            Lifts.FitSupports(original ? added : routes, surface);
            Placements.Blocked reserved = (x, z, pad) => blocked(x, z, pad) || excluded(x, z, pad) || ponds.Inside(x, z, pad);
            w.Reserved = reserved;
            var cabins = huts ?? SeedCabins.Plan(surface, routes, seed, reserved);
            w.Cabins = cabins; mark?.Invoke("cabins");
            Placements.Blocked structures = (x, z, pad) => reserved(x, z, pad) || cabins.Exists(c => JsMath.Hypot(x - c[0], z - c[1]) < .34 + pad);
            w.Structures = structures;
            var guards = original ? OriginalGuards : Placements.GuardSites(surface, seed, structures);
            w.Guards = guards; mark?.Invoke("guards");
            Placements.Blocked occupied = (x, z, pad) => structures(x, z, pad) || guards.Exists(gd => JsMath.Hypot(x - gd.X, z - gd.Z) < .52 + pad);
            w.Occupied = occupied;
            List<TreeSite> candidates;
            if (original)
            {
                candidates = new List<TreeSite>();
                foreach (var r in ParseRows(load("clear.json"))) candidates.Add(new TreeSite { X = r[0], Y = r[1], Z = r[2], Scale = r[3], Yaw = r[4], Light = r[5] });
            }
            else candidates = ridges ? new List<TreeSite>() : Placements.ForestSites(g, seed, occupied);
            w.Candidates = candidates; mark?.Invoke("forest");
            w.Trees = Trees.PlantCore(candidates, surface, (x, z, pad) => excluded(x, z, pad) || nearAdded(x, z, pad + .1) || cliffy(x, z, pad) || ponds.Inside(x, z, pad - .1), chute);
            if (ridges)
            {
                // Beyond the web game: the woods run through the resort as they do below it, not in a ring round it.
                w.Trees = Woods.PlantCore(surface, (x, z) => Chute.InIce(x, z, chute) || occupied(x, z, .14) || cliffy(x, z, .14) || nearLift(x, z, .14), 30.05);
                foreach (var t in w.Trees) candidates.Add(new TreeSite { X = t.X, Y = t.Y, Z = t.Z, Scale = t.H, Yaw = t.Yaw, Light = t.Light });
            }
            mark?.Invoke("plant");
            // Kickers keep off the runs, but their packed in-runs may come off one.
            var beside = new List<RunAt>();
            foreach (var run in runs)
                for (var i = 0; i < 40; i++) beside.Add(run.At(i * run.Length / 39));
            var ramps = Ramps.CoreRamps(g, candidates, routes, cabins,
                (x, z) => ponds.Inside(x, z, .4) || cliffy(x, z, .3) || (!original && (blocked(x, z, .22) || cabins.Exists(c => JsMath.Hypot(x - c[0], z - c[1]) < .56) ||
                    guards.Exists(gd => JsMath.Hypot(x - gd.X, z - gd.Z) < .74))),
                (lip.X, lip.Z), chute, guards, beside, (x, z) => excluded(x, z, .22));
            if (parks != null) foreach (var p in parks.List) ramps.AddRange(p.Ramps);
            w.Ramps = ramps; mark?.Invoke("ramps");
            return w;
        }

        public static bool Ice(double x, double z, Chute.Site chute) => Chute.InIce(x, z, chute);
    
        /// <summary>
        /// The rest of prepareWorld after the ramps: race courses, lamps and netting, rope lines round open
        /// water, the animal tracks and the landmarks. Painted in the web game's order, so every jitter matches.
        /// </summary>
        public static void Furnish(WorldResult w, Action<string> mark = null)
        {
            // Beyond the web game: a rocky ridge for a summit, before anything is painted on the snow.
            w.Ridge = w.Ridges ? SummitCrags.Shape(w, w.Land) : SummitRidge.Shape(w); // the game's own land has its crest
            var surface = w.Surface;
            var runs = w.Runs;
            var ponds = w.Ponds;
            mark?.Invoke("summit shaped");
            w.Courses = new List<RaceCourse>();
            for (var i = 0; i < Math.Min(2, runs.Count); i++) w.Courses.Add(RaceCourse.Build(surface, runs[i]));
            mark?.Invoke("courses");
            var edging = new Painter(431);
            var roping = new Painter(432);
            w.Edging = edging;
            w.Roping = roping;
            Placements.Blocked offPiste = (x, z, pad) => OnRuns(new List<Run>(), w.Links, x, z, pad) || w.NearLift(x, z, pad);
            var lamps = Lights.LightMasts(edging, surface, runs.GetRange(0, Math.Min(2, runs.Count)), blocked: offPiste);
            for (var i = 2; i < runs.Count; i++)
            {
                var run = runs[i];
                var others = runs.FindAll(r => r != run);
                lamps.AddRange(Lights.LightMasts(edging, surface, new[] { run }, 2.3,
                    blocked: (x, z, pad) => offPiste(x, z, pad) || Groom.OnRun(others, x, z, pad + .05) || ponds.Inside(x, z, pad + .1)));
            }
            bool Lit(double x, double z) => !w.Excluded(x, z, .1) && !w.NearLift(x, z, .15) && !ponds.Inside(x, z, .15) && JsMath.Max(Math.Abs(x), Math.Abs(z)) < 28.5;
            foreach (var r in w.Ramps)
            {
                var u = Ramps.Width / 2 + .22;
                double x = r.X - .25 * r.Dx + r.Dz * u, z = r.Z - .25 * r.Dz - r.Dx * u;
                if (Lit(x, z)) lamps.Add(Lights.Mast(edging, surface, x, z, r.X + .9 * r.Dx, r.Z + .9 * r.Dz));
            }
            foreach (var c in w.Cliffs)
            {
                double x = c.X - .2 * c.Dx + c.Dz * 1.5, z = c.Z - .2 * c.Dz - c.Dx * 1.5;
                if (Lit(x, z)) lamps.Add(Lights.Mast(edging, surface, x, z, c.X + 1.1 * c.Dx, c.Z + 1.1 * c.Dz));
            }
            foreach (var tarn in ponds.List)
            {
                var ring = Ponds.ShoreRing(tarn, 1.5);
                foreach (var k in new[] { (int)Math.Floor(ring.Length * .2), (int)Math.Floor(ring.Length * .7) })
                {
                    var (x, z) = ring[k];
                    if (Lit(x, z)) lamps.Add(Lights.Mast(edging, surface, x, z, x + .55 * (tarn.X - x), z + .55 * (tarn.Z - z)));
                }
            }
            foreach (var route in w.Routes)
                foreach (var p in route)
                    lamps.Add(new Lamp { X = p.X, Y = surface(p.X, p.Z) + .42, Z = p.Z, Tx = p.X + .25, Ty = surface(p.X + .25, p.Z + .2), Tz = p.Z + .2 });
            foreach (var c in w.Cabins)
            {
                double x = c[0], z = c[1];
                lamps.Add(new Lamp { Dim = true, X = x, Y = surface(x, z) + .06, Z = z, Tx = x + .3, Ty = surface(x + .3, z + .3), Tz = z + .3 });
            }
            for (var i = 0; i < Math.Min(2, runs.Count); i++)
            {
                var run = runs[i];
                var side = run.Id % 2 != 0 ? -1 : 1;
                for (var s = 1.7; s < run.Length - 2.6; s += 2.6, side = -side)
                {
                    var line = Fences.RunEdge(run.At, s, s + 1.3, side, .05);
                    if (!line.Exists(p => offPiste(p.x, p.z, .12))) Fences.NetFence(edging, surface, line);
                }
            }
            foreach (var tarn in ponds.List)
            {
                if (tarn.Kind == "frozen") continue;
                // Roped all round but for a 6 m way in on the uphill side.
                var (line, gap) = Fences.OpenRing(Ponds.ShoreRing(tarn, 1.24), surface);
                Fences.RopeLine(roping, surface, line);
                foreach (var k in new[] { 3, 12, 21 })
                {
                    var (x, z) = Ponds.ShoreRing(tarn, 1.36)[k];
                    if (JsMath.Hypot(x - gap.x, z - gap.z) > .4) Fences.CrossedPoles(roping, surface, x, z, k);
                }
            }
            w.Lamps = lamps;
            w.Ropes = new List<Rope>(roping.Ropes);
            // park.mjs buildPark's drawing (its own painters), and its rope lines among the ones to duck.
            mark?.Invoke("lamps");
            w.ParkPaints = new List<ParkPaint>();
            if (w.Parks != null)
                foreach (var park in w.Parks.List)
                {
                    var paint = ParkPaint.Paint(park, surface);
                    w.ParkPaints.Add(paint);
                    w.Ropes.AddRange(paint.Soft.Ropes);
                }
            mark?.Invoke("parks painted");
            Placements.Blocked wild = (x, z, pad) => w.Excluded(x, z, pad + .05) || ponds.Inside(x, z, pad) || w.Cabins.Exists(c => JsMath.Hypot(x - c[0], z - c[1]) < .3 + pad);
            w.Tracks = AnimalTracks.Build(surface, w.Trees, wild, w.Seed);
            mark?.Invoke("animal tracks");
            RampSite nearest = null;
            foreach (var r in w.Ramps) if (nearest == null || JsMath.Hypot(r.X, r.Z) < JsMath.Hypot(nearest.X, nearest.Z)) nearest = r;
            (double, double)? Of(RunAt? a) => a == null ? null : (a.Value.X, a.Value.Z);
            w.ParkEntry = w.Parks?.Entry;
            w.Landmarks = new Dictionary<string, (double x, double z)?>
            {
                ["Course"] = Of(runs[0].At(3)),
                ["Slalom"] = runs.Count > 1 ? Of(runs[1].At(3)) : null,
                ["Moguls"] = Of(w.Mesh.MogulField),
                ["Ramp"] = nearest == null ? null : (nearest.X, nearest.Z),
                ["Catwalk"] = w.Links.Count > 0 ? Of(w.Links[0].At(w.Links[0].Length / 2)) : null,
                ["Chute"] = (w.ChuteSite.X, w.ChuteSite.Z),
                ["Lip"] = (w.Lip.X, w.Lip.Z),
                ["Lifts"] = w.Routes.Count > 0 ? (w.Routes[w.Routes.Count - 1][0].X, w.Routes[w.Routes.Count - 1][0].Z) : null,
                ["Powder"] = w.PowderSite == null ? null : (w.PowderSite.X, w.PowderSite.Z),
                ["Park"] = w.Parks == null ? null : (w.Parks.Middle.X, w.Parks.Middle.Z),
                ["ParkEntry"] = w.ParkEntry == null ? null : (w.ParkEntry.Value.x, w.ParkEntry.Value.z),
                ["Pond"] = ponds.List.Count > 0 ? (ponds.List[0].X, ponds.List[0].Z) : null,
            };
            // Beyond the web game: a superpipe on the open slope that suits one best, dropped into from just above its top.
            mark?.Invoke("landmarks");
            w.Pipe = Superpipe.Place(w);
            mark?.Invoke("pipe placed");
            if (w.Pipe != null)
            {
                // The pipe is the snow in its footprint: the ground goes under it (the world's surface reads the mesh).
                w.Pipe.Carve(w.Mesh);
                w.Landmarks["Pipe"] = w.Pipe.World(0, 3);
            }
            // Beyond the web game: every kicker bigger, and the parks' sponsor on all of it.
            foreach (var r in w.Ramps) global::Ski.Sim.World.Ramps.Built(r);
            // Beyond the web game: loading areas and fences at the lift terminals, then cabins drifted in.
            mark?.Invoke("pipe carved");
            w.LiftAreas = global::Ski.Sim.World.LiftAreas.Plan(w.Routes, (route, x, z, pad) => Built(w, x, z, pad) || NearOtherLift(w.Routes, route, x, z, pad), w.Trees, surface);
            // The bottom pads graded flat into both meshes (the drawn one and the bare one the surface reads), then painted.
            w.Drifts = new BuriedCabins.Drifts();
            global::Ski.Sim.World.LiftAreas.Grade(w.Mesh, w.LiftAreas, w.Drifts);
            if (w.Bare != w.Mesh) global::Ski.Sim.World.LiftAreas.Grade(w.Bare, w.LiftAreas);
            w.LiftPaint = LiftAreaPaint.Paint(w.LiftAreas, surface);
            w.Ropes.AddRange(w.LiftPaint.Soft.Ropes);
            mark?.Invoke("lift areas");
            w.Unburied = surface;
            w.Burials = BuriedCabins.Plan(w.Cabins, surface, w.Seed, (cabin, x, z, pad) =>
                Built(w, x, z, pad, cabin) || w.NearLift(x, z, pad + .1) || global::Ski.Sim.World.LiftAreas.Covers(w.LiftAreas, x, z, pad + .05) ||
                w.Lamps.Exists(l => !l.Dim && JsMath.Hypot(x - l.X, z - l.Z) < .08 + pad));
            if (w.Burials.Count > 0)
            {
                // Keep the ground as it was for the cabins to stand on, then raise the drifts.
                w.Unburied = BuriedCabins.Before(surface, w.Burials);
                // Both meshes: the drawn one, and the bare one the world's surface is read from (chute.mjs keeps it).
                BuriedCabins.Shape(w.Mesh, w.Burials, w.Drifts);
                if (w.Bare != w.Mesh) BuriedCabins.Shape(w.Bare, w.Burials);
            }
            mark?.Invoke("burials");
            w.Sponsor = SponsorPaint.Paint(w, surface);
            // world.mjs build: the windrow along each groomed run but the mogul run, never across another run or a kicker's in-run.
            mark?.Invoke("sponsor");
            var cut = w.Runs.FindAll(run => run.Id != 2);
            var besideRuns = new Dictionary<Run, List<Run>>();
            foreach (var run in cut) besideRuns[run] = w.Runs.FindAll(r => r != run);
            w.Berms = Berms.Build(cut, (run, x, z) => !OnDeck(w, x, z) && !OnRuns(besideRuns[run], w.Links, x, z, .05));
            mark?.Invoke("berms");
        }

        /// <summary>
        /// Beyond the web game: anything built, groomed or wet at (x, z) within pad (units): runs and catwalks (with their
        /// netting), water, ice, kickers, the pipe, cabins (but <paramref name="exceptCabin"/>), guards, cliff jumps.
        /// </summary>
        public static bool Built(WorldResult w, double x, double z, double pad, int exceptCabin = -1)
        {
            if (w.Excluded(x, z, pad + .05) || w.Ponds.Inside(x, z, pad) || Chute.InIce(x, z, w.Chute) || w.Cliffy(x, z, pad + .1)) return true;
            if (w.Pipe != null && w.Pipe.Covers(x, z, pad + .05)) return true;
            if (OnDeck(w, x, z)) return true;
            for (var i = 0; i < w.Cabins.Count; i++)
                if (i != exceptCabin && JsMath.Hypot(x - w.Cabins[i][0], z - w.Cabins[i][1]) < .3 + pad) return true;
            foreach (var g in w.Guards) if (JsMath.Hypot(x - g.X, z - g.Z) < .5 + pad) return true;
            return false;
        }

        /// <summary>Near a lift line other than route <paramref name="except"/>.</summary>
        static bool NearOtherLift(List<List<LiftPoint>> routes, int except, double x, double z, double pad)
        {
            for (var r = 0; r < routes.Count; r++)
                if (r != except && NearLine(new List<List<LiftPoint>> { routes[r] }, x, z, pad)) return true;
            return false;
        }

        /// <summary>How far round a lift terminal no crag stands (units, 15 m): the loading and unloading snow.</summary>
        public const double Spare = 1.2;

        /// <summary>
        /// Beyond the web game: the rock outcrops, where the ground already shows rock (<paramref name="cover"/> is
        /// coverAtJS), clear of everything built, the lift areas and the drifts, the stages, lamps and trees.
        /// </summary>
        public static List<Crag> PlaceCrags(WorldResult w, Func<double, double, double> cover, IEnumerable<(string name, double x, double z)> views = null)
        {
            var starts = KeepClear.Starts(w, views ?? KeepClear.WebViews(w.Ridges ? double.NaN : w.Seed));
            bool Closed(double x, double z, double pad)
            {
                // The race courses and the first seconds of every drop stay open snow.
                if (KeepClear.OnCourse(w, x, z, pad) || KeepClear.InDrop(starts, x, z, pad)) return true;
                if (Built(w, x, z, pad) || w.NearLift(x, z, pad + .15) || LiftAreas.Covers(w.LiftAreas, x, z, pad + .1)) return true;
                // The open snow round each terminal, where skiers load and unload, stays clear (Spare units).
                if (w.LiftAreas != null)
                    foreach (var a in w.LiftAreas) if (JsMath.Hypot(x - a.X, z - a.Z) < Spare + pad) return true;
                if (w.Burials != null)
                    foreach (var b in w.Burials)
                        if (JsMath.Hypot(x - b.X, z - b.Z) < Math.Max(b.HalfX, b.HalfZ) + BuriedCabins.Flat + b.Reach + pad) return true;
                if (w.Lamps != null)
                    foreach (var l in w.Lamps) if (JsMath.Hypot(x - l.X, z - l.Z) < .1 + pad) return true;
                if (w.Landmarks != null)
                    foreach (var m in w.Landmarks.Values) if (m != null && JsMath.Hypot(x - m.Value.x, z - m.Value.z) < .8 + pad) return true;
                return false;
            }
            w.Crags = Crags.Plan(w.Surface, cover, Closed, w.Trees, w.Seed);
            return w.Crags;
        }

        /// <summary>world.mjs: on a kicker's deck or in-run.</summary>
        public static bool OnDeck(WorldResult w, double x, double z)
        {
            foreach (var site in w.Ramps)
            {
                var d = Ramps.DeckAt(site, x, z, 0);
                if (d != null && (d.Value.Lane > .02 || d.Value.Blend > .02)) return true;
            }
            return false;
        }

        /// <summary>world.mjs build: the debris in the open snow, kept off the runs, decks, ice, lakes, cabins, lift
        /// posts and guards. <paramref name="cover"/> is coverAtJS.</summary>
        public static (List<Tree> tips, List<Debris.Item> items) Litter(WorldResult w, Func<double, double, double> cover, float[] axis)
        {
            var posts = new List<LiftPoint>();
            foreach (var r in w.Routes) posts.AddRange(r);
            bool Closed(double x, double z)
            {
                if (OnRuns(w.Runs, w.Links, x, z, .14) || OnDeck(w, x, z) || Chute.InIce(x, z, w.Chute) || w.Ponds.Inside(x, z, .15)) return true;
                if (w.Pipe != null && w.Pipe.Covers(x, z, .1)) return true;
                if (Crags.Covers(w.Crags, x, z, .04) || LiftAreas.Covers(w.LiftAreas, x, z, .03)) return true;
                foreach (var c in w.Cabins) if (JsMath.Hypot(x - c[0], z - c[1]) < .5) return true;
                foreach (var p in posts) if (JsMath.Hypot(x - p.X, z - p.Z) < .3) return true;
                foreach (var g in w.Guards) if (JsMath.Hypot(x - g.X, z - g.Z) < .6) return true;
                return false;
            }
            var reach = Math.Min(24, Math.Min(axis[axis.Length - 1] - 1, -axis[0] - 1));
            return Debris.Sites(w.Surface, cover, Closed, reach);
        }

        /// <summary>Playtest 2: the fine litter (<see cref="Debris.Fine"/>) over the core, kept off what the debris is
        /// kept off, thickest round the core's trees and buried in deep powder (<paramref name="powderDepth"/>, metres).</summary>
        public static List<Debris.Item> FineLitter(WorldResult w, Func<double, double, double> cover, float[] axis, Func<double, double, double> powderDepth)
        {
            var posts = new List<LiftPoint>();
            foreach (var r in w.Routes) posts.AddRange(r);
            bool Closed(double x, double z)
            {
                if (OnRuns(w.Runs, w.Links, x, z, .1) || OnDeck(w, x, z) || Chute.InIce(x, z, w.Chute) || w.Ponds.Inside(x, z, .1)) return true;
                foreach (var c in w.Cabins) if (JsMath.Hypot(x - c[0], z - c[1]) < .4) return true;
                foreach (var p in posts) if (JsMath.Hypot(x - p.X, z - p.Z) < .2) return true;
                return false;
            }
            var trees = new List<(double, double)>();
            foreach (var t in w.Trees) trees.Add((t.X, t.Z));
            var reach = Math.Min(24, Math.Min(axis[axis.Length - 1] - 1, -axis[0] - 1));
            return Debris.Fine(w.Surface, cover, Closed, new Debris.Woods(trees), powderDepth, reach);
        }
    }
}
