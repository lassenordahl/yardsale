using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Mountain;
using Ski.Sim.Paint;
using Ski.Sim.World;

namespace Ski.Tests.Sim
{
    /// <summary>
    /// What world.mjs build() hands the ground shader (GroundBake), against reference/goldens/ground-178.json, and the
    /// horizon march's rules on hand-made ground.
    /// </summary>
    public class GroundBakeTests
    {
        static Dictionary<string, object> golden;
        static Dictionary<string, object> Golden => golden ??= Json.Obj(Goldens.Json("ground-178.json"));
        static Dictionary<string, object> Part(string key) => Json.Obj(Golden[key]);

        static WorldResult World178 => WorldParityTests.Build(178, out _);
        static float[] Axis(WorldResult w) { var a = new float[CoreGrid.N]; for (var i = 0; i < a.Length; i++) a[i] = w.Mesh.Position[3 * i]; return a; }

        static string Sha(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        static string Sha(float[] a)
        {
            var bytes = new byte[a.Length * 4];
            Buffer.BlockCopy(a, 0, bytes, 0, bytes.Length);
            return Sha(bytes);
        }

        [Test]
        public void AxisPiecesAndCoreIndexMatchTheWeb()
        {
            var pieces = GroundBake.AxisPieces(Axis(World178));
            var expected = Json.Arr(Golden["pieces"]);
            Assert.That(pieces.Length, Is.EqualTo(expected.Count));
            for (var k = 0; k < pieces.Length; k++)
            {
                var e = Json.Obj(expected[k]);
                Assert.That(pieces[k].I, Is.EqualTo(Json.Num(e, "i")), $"piece {k}");
                Assert.That(pieces[k].X, Is.EqualTo(Json.Num(e, "x")), $"piece {k}");
                Assert.That(pieces[k].D, Is.EqualTo(Json.Num(e, "d")).Within(1e-12), $"piece {k}");
            }
            foreach (var s in Json.Arr(Golden["indexSamples"]))
            {
                var pair = Json.Arr(s);
                double x = Convert.ToDouble(pair[0]), index = Convert.ToDouble(pair[1]);
                Assert.That(GroundBake.CoreIndex(pieces, x), Is.EqualTo(index).Within(1e-9), $"coreIndex({x})");
            }
        }

        static void SameMatrix(double[] actual, string key)
        {
            var expected = Json.Arr(Golden[key]);
            for (var i = 0; i < 16; i++)
                Assert.That(actual[i], Is.EqualTo(Convert.ToDouble(expected[i])).Within(1e-12), $"{key}[{i}]");
        }

        [Test]
        public void SunViewsAreThreesBakeCameras()
        {
            SameMatrix(GroundBake.StructureView(), "structureView");
            SameMatrix(GroundBake.ReliefView(), "reliefView");
        }

        [Test]
        public void CoverAndHorizonHeightsMatchTheWeb()
        {
            var w = World178;
            var axis = Axis(w);
            var winter = new Winter(178);
            // The web's snow: without the drifts over buried cabins (beyond the web game).
            var snow = (float[])w.Mesh.Snow.Clone();
            w.Drifts?.Undo(null, snow);
            w.Ridge?.Undo(null, snow);
            var cover = GroundBake.ApronCover(snow, axis, axis, (x, z) => winter.LayersAt(x, z).Depth);
            var c = Part("cover");
            Assert.That(cover.w, Is.EqualTo((int)Json.Num(c, "w")));
            Assert.That(Sha(cover.grid), Is.EqualTo(Json.Str(c, "grid")), "apronCover grid");
            Assert.That(Sha(GroundBake.CoverBytes(cover.grid)), Is.EqualTo(Json.Str(c, "bytes")), "coverTexture bytes");
            // The web's ground: without the superpipe carved into it or the drifts (beyond the web game).
            var position = (float[])w.Mesh.Position.Clone();
            w.Pipe?.Uncarve(position);
            w.Drifts?.Undo(position, null);
            w.Ridge?.Undo(position, null);
            var heights = GroundBake.HorizonHeights(position, axis, (x, z) => { var l = winter.LayersAt(x, z); return l.Bed + l.Depth; });
            Assert.That(Sha(heights), Is.EqualTo(Json.Str(Part("heights"), "sha")), "horizon heights");
        }

        [Test]
        public void RacePaintAndTurnArcsMatchTheWeb()
        {
            var w = World178;
            var race = GroundBake.RacePaint(w.Runs, w.Surface);
            var expected = Json.Arr(Golden["race"]);
            Assert.That(race.Count, Is.EqualTo(expected.Count));
            for (var k = 0; k < race.Count; k++)
            {
                var e = Json.Obj(expected[k]);
                var course = Json.Arr(e["course"]);
                // The web writes these into GLSL with toFixed(5) (rhythm toFixed(6)).
                Assert.That(race[k].Id, Is.EqualTo((int)Json.Num(e, "id")));
                Assert.That(race[k].End, Is.EqualTo(Convert.ToDouble(course[0])).Within(6e-6), $"course {k} end");
                Assert.That(race[k].First, Is.EqualTo(Convert.ToDouble(course[1])).Within(6e-6), $"course {k} first roll");
                Assert.That(race[k].Second, Is.EqualTo(Convert.ToDouble(course[2])).Within(6e-6), $"course {k} second roll");
                Assert.That(race[k].Swing, Is.EqualTo(Json.Num(e, "swing")).Within(6e-6), $"course {k} swing");
                Assert.That(race[k].Ladder, Is.EqualTo(Json.Num(e, "ladder")).Within(6e-6), $"course {k} ladder");
                Assert.That(race[k].Rhythm, Is.EqualTo(Json.Num(e, "rhythm")).Within(6e-7), $"course {k} rhythm");
            }
            var arcs = Catwalks.TurnArcs(w.Links, w.Runs);
            var arcsExpected = Json.Arr(Golden["arcs"]);
            Assert.That(arcs.Count, Is.EqualTo(arcsExpected.Count));
            for (var k = 0; k < arcs.Count; k++)
            {
                var e = Json.Obj(arcsExpected[k]);
                var centre = Json.Arr(e["centre"]);
                var ang = Json.Arr(e["ang"]);
                var wv = Json.Arr(e["w"]);
                Assert.That(arcs[k].Cx, Is.EqualTo(Convert.ToDouble(centre[0])).Within(6e-6), $"arc {k}");
                Assert.That(arcs[k].Cz, Is.EqualTo(Convert.ToDouble(centre[1])).Within(6e-6), $"arc {k}");
                Assert.That(arcs[k].Turn, Is.EqualTo(Convert.ToDouble(ang[0])), $"arc {k}");
                Assert.That(arcs[k].Ax, Is.EqualTo(Convert.ToDouble(ang[1])).Within(6e-6), $"arc {k}");
                Assert.That(arcs[k].Az, Is.EqualTo(Convert.ToDouble(ang[2])).Within(6e-6), $"arc {k}");
                Assert.That(arcs[k].Radius, Is.EqualTo(Json.Num(e, "radius")).Within(6e-6), $"arc {k}");
                Assert.That(arcs[k].Sweep + .02, Is.EqualTo(Convert.ToDouble(wv[7])).Within(6e-6), $"arc {k} sweep");
            }
        }

        [Test]
        public void ShadowAndWindrowTexturesMatchTheWeb()
        {
            var w = World178;
            var gates = RaceCourse.Shadows(w.Courses);
            var g = Part("gates");
            Assert.That((gates.w, gates.h), Is.EqualTo(((int)Json.Num(g, "w"), (int)Json.Num(g, "h"))), "gate shadow size");
            Assert.That(Sha(gates.pixels), Is.EqualTo(Json.Str(g, "sha")), "gate shadows");
            Assert.That(Sha(Trees.Contacts(w.Trees)), Is.EqualTo(Json.Str(Part("roots"), "sha")), "tree contacts");
            var berm = GroundBake.BermTexture(w.Berms);
            var b = Part("berms");
            Assert.That((berm.nx, berm.nz), Is.EqualTo(((int)Json.Num(b, "nx"), (int)Json.Num(b, "nz"))), "windrow size");
            Assert.That(Sha(berm.data), Is.EqualTo(Json.Str(b, "sha")), "windrow bytes");
            var frame = Json.Arr(b["frame"]);
            var info = Json.Arr(b["info"]);
            for (var i = 0; i < 4; i++)
            {
                Assert.That(berm.frame[i], Is.EqualTo(Convert.ToDouble(frame[i])).Within(1e-12), $"windrow frame[{i}]");
                Assert.That(berm.info[i], Is.EqualTo(Convert.ToDouble(info[i])).Within(1e-12), $"windrow info[{i}]");
            }
        }

        // --- The horizon march (horizonShadow), on hand-made ground ---

        static (float[] heights, int w, GroundBake.Piece[] pieces) Field(Func<double, double, double> height)
        {
            const int n = 65;
            var axis = new float[n];
            for (var i = 0; i < n; i++) axis[i] = -16 + .5f * i;
            var pos = new float[3 * n * n];
            for (var j = 0; j < n; j++)
                for (var i = 0; i < n; i++) pos[3 * (j * n + i) + 1] = (float)height(axis[i], axis[j]);
            return (GroundBake.HorizonHeights(pos, axis, height), n + 2, GroundBake.AxisPieces(axis));
        }

        [Test]
        public void FlatGroundIsLitEverywhere()
        {
            var (h, w, pieces) = Field((x, z) => 1);
            for (var x = -12.0; x <= 12; x += 3)
                for (var z = -12.0; z <= 12; z += 3)
                    Assert.That(GroundBake.HorizonAt(h, w, pieces, x, z), Is.EqualTo(0), $"({x}, {z})");
        }

        [Test]
        public void AWallTowardTheSunShadesTheGroundBehindIt()
        {
            // The sun is at +x, -z (Ld). A wall 3 units high across the sun's way, centred at x = 4, z = -2.
            var (dx, dz) = (GroundBake.Ld.x, GroundBake.Ld.z);
            var (h, w, pieces) = Field((x, z) => Math.Abs((x - 4) * dx + (z + 2) * dz) < .8 ? 3 : 0);
            Assert.That(GroundBake.HorizonAt(h, w, pieces, 4 - 3 * dx, -2 - 3 * dz), Is.EqualTo(1), "behind the wall, away from the sun");
            Assert.That(GroundBake.HorizonAt(h, w, pieces, 4 + 3 * dx, -2 + 3 * dz), Is.EqualTo(0), "in front of the wall, sunward");
        }
    }
}
