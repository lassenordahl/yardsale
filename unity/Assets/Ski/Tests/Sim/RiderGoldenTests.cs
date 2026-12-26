using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Ski.Sim;
using Ski.Sim.Ride;

namespace Ski.Tests.Sim
{
    /// <summary>The baseline rider against its record: the strips table and the scripted 20 s traces
    ///.</summary>
    public sealed class RiderGoldenTests
    {
        /// <summary>Largest allowed difference in any traced value (metres, radians, m/s).</summary>
        const double Tolerance = 1e-6;

        static IEnumerable<string> Scenarios => RiderTraces.All.Keys;

        [TestCaseSource(nameof(Scenarios))]
        public void TraceMatchesTheJs(string name)
        {
            var golden = Json.Obj(Json.Obj(Goldens.Json("rider-traces.json"))[name]);
            var want = Json.Arr(golden["samples"]).Select(r => Json.Arr(r).Select(Json.Num).ToArray()).ToList();
            var wantEvents = Json.Arr(golden["events"]).Select(Json.Obj).ToList();
            var got = RiderTraces.Run(RiderTraces.All[name]);

            var report = new StringBuilder();
            var worst = new double[RiderTraces.Columns];
            var worstAt = new int[RiderTraces.Columns];
            var rows = Math.Min(want.Count, got.Samples.Count);
            for (var i = 0; i < rows; i++)
                for (var c = 0; c < RiderTraces.Columns; c++)
                {
                    var d = Math.Abs(want[i][c] - got.Samples[i][c]);
                    if (c == 4 || c == 8) d = Math.Min(d, Math.Abs(Math.Abs(d) - 2 * Math.PI)); // angles wrap at ±π
                    if (d > worst[c] || double.IsNaN(d)) { worst[c] = double.IsNaN(d) ? double.PositiveInfinity : d; worstAt[c] = (int)want[i][0]; }
                }
            for (var c = 1; c < RiderTraces.Columns; c++)
                report.Append($"{RiderTraces.Fields[c]} {worst[c]:E1}@{worstAt[c]} ");
            var events = string.Join(" ", got.Events.Select(e => $"{e.frame}:{e.e}"));
            var expected = string.Join(" ", wantEvents.Select(e => $"{Json.Num(e, "frame")}:{Json.Str(e, "type")}"
                + (Json.Str(e, "quality") is { } q ? ":" + q : "") + (Json.Str(e, "reason") is { } r ? ":" + r : "")));
            Console.WriteLine($"{name}: {got.Samples.Count}/{want.Count} samples; worst {report}");
            Assert.AreEqual(want.Count, got.Samples.Count, $"{name}: sample count. events {events} vs {expected}");
            Assert.AreEqual(expected, events, $"{name}: events");
            Assert.That(worst.Skip(1).Max(), Is.LessThan(Tolerance), $"{name}: {report}");
        }

        static IEnumerable<string> SkiIds => new[] { "race", "allMountain", "powder" }; // the ones the goldens were recorded with

        [TestCaseSource(nameof(SkiIds))]
        public void ReportMatchesTheJs(string ski)
        {
            var golden = Json.Obj(Json.Obj(Goldens.Json("rider-report.json"))[ski]);
            var got = Strips.Report(ski);
            var mismatches = new List<string>();
            Assert.AreEqual(golden.Count, got.Count, "rows");
            foreach (var (key, value) in got)
            {
                var want = golden[key];
                var same = want is double w && value is double v ? w == v : want is string ws && value is string vs && ws == vs;
                if (!same) mismatches.Add($"{key}: js {Fmt(want)} c# {Fmt(value)}");
            }
            Assert.IsEmpty(mismatches, string.Join("\n", mismatches));
        }

        static string Fmt(object o) => o is double d ? d.ToString("R", CultureInfo.InvariantCulture) : o?.ToString() ?? "null";
    }
}
