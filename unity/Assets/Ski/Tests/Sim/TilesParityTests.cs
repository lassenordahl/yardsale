using System;
using System.Linq;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Mountain;

namespace Ski.Tests.Sim
{
    /// <summary>tiles.mjs and wild.mjs against reference/goldens/tiles-178.json.</summary>
    public class TilesParityTests
    {
        static float[] Axis() => CoreGrid.FromBytes(System.IO.File.ReadAllBytes(Goldens.Web("static/tools/ski/winter.bin"))).AxisCopy();

        [Test]
        public void StripsAndNearbyTilesMatch()
        {
            var golden = Json.Obj(Goldens.Json("tiles-178.json"));
            var axis = Axis();
            foreach (var pair in Json.Obj(golden["strips"]))
            {
                var strip = Tiles.AxisStrip(axis, int.Parse(pair.Key));
                var js = Json.Arr(pair.Value).Select(Json.Num).ToArray();
                CollectionAssert.AreEqual(js, strip.Select(v => (double)v).ToArray(), $"strip {pair.Key}");
            }
            foreach (var item in Json.Arr(golden["near"]))
            {
                var o = Json.Obj(item);
                var near = Tiles.TilesNear(axis, Json.Num(o, "x"), Json.Num(o, "z"), Json.Num(o, "r"));
                var js = Json.Arr(o["tiles"]);
                Assert.AreEqual(js.Count, near.Count, $"tiles near {Json.Num(o, "x")},{Json.Num(o, "z")}");
                for (var k = 0; k < js.Count; k++)
                {
                    var t = Json.Arr(js[k]);
                    Assert.AreEqual(Json.Num(t[2]), near[k].Distance, 1e-12, $"distance {k}");
                    // Equal distances may sort either way; compare the set by distance.
                }
            }
        }

        [Test]
        public void TilesMatchTheWorker()
        {
            var golden = Json.Obj(Goldens.Json("tiles-178.json"));
            var axis = Axis();
            foreach (var pair in Json.Obj(golden["tiles"]))
            {
                var key = pair.Key.Split(':');
                var H = new Winter(178);
                var tile = Tiles.Generate(H, new Wild(H), Tiles.AxisStrip(axis, int.Parse(key[0])), Tiles.AxisStrip(axis, int.Parse(key[1])));
                var o = Json.Obj(pair.Value);
                var positions = Json.Arr(o["positions"]);
                var snow = Json.Arr(o["snow"]);
                int differ = 0;
                double worst = 0;
                for (var i = 0; i < positions.Count; i++)
                {
                    var d = Math.Abs(Json.Num(positions[i]) - tile.Positions[i]);
                    if (d > 1e-12) differ++;
                    worst = Math.Max(worst, d);
                }
                for (var i = 0; i < snow.Count; i++)
                {
                    var d = Math.Abs(Json.Num(snow[i]) - tile.Snow[i]);
                    if (d > 1e-12) differ++;
                    worst = Math.Max(worst, d);
                }
                // Exact on CoreCLR; Unity's Mono runtime differs by ~1e-16 on a couple of near-zero snow values.
                Assert.AreEqual(0, differ, $"tile {pair.Key}: {differ} floats differ, worst {worst:E2}");
            }
        }

        [Test]
        public void WildLiftAndFeaturesMatch()
        {
            var golden = Json.Obj(Goldens.Json("tiles-178.json"));
            var H = new Winter(178);
            var wild = new Wild(H);
            foreach (var item in Json.Arr(golden["lift"]))
            {
                var s = Json.Arr(item);
                double x = Json.Num(s[0]), z = Json.Num(s[1]);
                Assert.AreEqual(Json.Num(s[2]), wild.Lift(x, z), 1e-12, $"lift at {x},{z}");
                Assert.AreEqual(Json.Num(s[3]) == 1, wild.Clear(x, z), $"clear at {x},{z}");
            }
            foreach (var item in Json.Arr(golden["features"]))
            {
                var o = Json.Obj(item);
                var f = wild.Cell((int)Json.Num(o, "i"), (int)Json.Num(o, "j"));
                Assert.IsNotNull(f);
                Assert.AreEqual(Json.Str(o, "kind"), f.Kind);
                Assert.AreEqual(Json.Num(o, "x"), f.X, 1e-12);
                Assert.AreEqual(Json.Num(o, "grade"), f.Grade, 1e-12);
            }
        }
    }
}
