using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using Ski.Sim.Snow;

namespace Ski.Tests.Sim
{
    /// <summary>Runs queued and sent, and the mountain fetched, against a service and a clock of the test's own.</summary>
    public sealed class TracksMailTests
    {
        const int Mountain = 178;

        sealed class Service : ITracksLink
        {
            public readonly List<RunTrack> Got = new();
            public readonly List<string> Asked = new();
            public Func<List<RunTrack>, Reply> Answer;
            public byte[] File;
            public string Name;
            public bool Down;

            static Reply Say(int code, string text) => new() { Code = code, Body = Encoding.UTF8.GetBytes(text) };

            public Task<Reply> Post(string url, byte[] body)
            {
                Asked.Add(url);
                if (Down) return Task.FromResult(new Reply());
                var runs = RunFile.Read(body, Mountain);
                if (Answer != null) { var a = Answer(runs); if (a.Code != 200) return Task.FromResult(a); }
                Got.AddRange(runs);
                return Task.FromResult(Say(200, "{\"kept\":1,\"known\":0,\"refused\":0}"));
            }

            public Task<Reply> Get(string url)
            {
                Asked.Add(url);
                if (Down) return Task.FromResult(new Reply());
                if (url.EndsWith("latest.json")) return Task.FromResult(File == null ? Say(404, "{}") : Say(200, $"{{\"format\":1,\"mountain\":178,\"file\":\"{Name}\",\"bytes\":{File.Length}}}"));
                return Task.FromResult(new Reply { Code = 200, Body = File });
            }

            public void Put(byte[] bytes)
            {
                using var sha = SHA256.Create();
                File = bytes;
                Name = "/v1/178/" + string.Concat(sha.ComputeHash(bytes).Take(8).Select(b => b.ToString("x2"))) + ".bin";
            }

            public static Reply Error(int code) => Say(code, "{\"error\":\"no\"}");
        }

        string dir;
        long clock;
        Service service;

        [SetUp]
        public void SetUp()
        {
            dir = Path.Combine(Path.GetTempPath(), "ski-mail-" + Guid.NewGuid().ToString("N"));
            clock = 1_800_000_000;
            service = new Service();
        }

        [TearDown]
        public void TearDown() { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

        TracksMail Mail(string send = "https://runs", string get = "https://mountain/") => new(dir, Mountain, send, get, service, () => clock);

        static RunTrack Run(int x, int keys = 40) =>
            new() { Keys = Enumerable.Range(0, keys).Select(k => new RunTrack.Key { X = x + k * 3, Z = k * 50, Start = k == 0 }).ToArray() };

        static byte[] Made => File.ReadAllBytes(Path.Combine(Goldens.Root, "services", "tracks", "testdata", "mountain.bin"));

        /// <summary>On another thread: in Unity a turn goes on where it began, and this one is waiting.</summary>
        static MountainFile Go(TracksMail m) => Task.Run(m.Turn).GetAwaiter().GetResult();

        [Test]
        public void RunsWaitOutAnOutageAndARestart()
        {
            service.Down = true;
            var m = Mail();
            for (var i = 0; i < 45; i++) m.Queue.Add(Run(i * 100));
            Go(m);
            Assert.That(m.Trouble, Is.Not.Null);
            Assert.That(m.Due, Is.False, "not again at once");
            m = Mail();
            Assert.That(m.Queue.Count, Is.EqualTo(45));
            Assert.That(m.Due, Is.False, "a restart is no reason to ask again");
            service.Down = false;
            clock += 301;
            Go(m);
            Assert.That(m.Queue.Count, Is.EqualTo(0));
            Assert.That(service.Got.Select(r => r.Keys[0].X), Is.EqualTo(Enumerable.Range(0, 45).Select(i => i * 100)), "each once, the oldest first");
            Assert.That(service.Asked.Count(u => u == "https://runs/v1/runs"), Is.EqualTo(1 + 3));
            m.Queue.Add(Run(9));
            clock += 1800;
            Assert.That(m.Due && service.File == null && Go(m) == null && m.Queue.Count == 0, Is.False, "within the hour a run waits");
            clock += 1801;
            Go(m);
            Assert.That(m.Queue.Count, Is.EqualTo(0));
        }

        [Test]
        public void EachFailureWaitsLonger()
        {
            service.Down = true;
            var m = Mail(get: "");
            m.Queue.Add(Run(0));
            var tries = 0;
            for (var minute = 0; minute < 3 * 24 * 60; minute++, clock += 60) if (m.Due) { Go(m); tries++; }
            Assert.That(tries, Is.InRange(5, 8), "in three days without signal");
            Assert.That(m.Queue.Count, Is.EqualTo(1));
        }

        [Test]
        public void OneBadRunDoesNotHoldUpTheRest()
        {
            service.Answer = runs => runs.Any(r => r.Keys[0].X == 300) ? Service.Error(400) : new Reply { Code = 200 };
            var m = Mail(get: "");
            for (var i = 0; i < 6; i++) m.Queue.Add(Run(i * 100));
            Go(m);
            Assert.That(m.Queue.Count, Is.EqualTo(0));
            Assert.That(service.Got.Select(r => r.Keys[0].X), Is.EqualTo(new[] { 0, 100, 200, 400, 500 }));
        }

        [TestCase(429, "{\"error\":\"enough for today\"}")]
        [TestCase(503, "")]
        [TestCase(400, "<html>")]
        [TestCase(530, "<html>")]
        public void OnlyTheServiceLetsARunGo(int code, string body)
        {
            service.Answer = _ => new Reply { Code = code, Body = Encoding.UTF8.GetBytes(body) };
            var m = Mail(get: "");
            m.Queue.Add(Run(0));
            Go(m);
            Assert.That(m.Queue.Count, Is.EqualTo(1));
            Assert.That(m.Due, Is.False);
        }

        [Test]
        public void TheQueueIsNeverEndless()
        {
            var m = Mail();
            for (var i = 0; i < RunQueue.Most + 30; i++) m.Queue.Add(Run(i));
            Assert.That(m.Queue.Count, Is.EqualTo(RunQueue.Most));
            Assert.That(m.Queue.Peek(1, 1).Runs[0].Keys[0].X, Is.EqualTo(30), "the oldest went");
            File.WriteAllBytes(Directory.GetFiles(Path.Combine(dir, "to-send")).OrderBy(f => f).First(), new byte[] { 1, 2, 3 });
            Assert.That(m.Queue.Peek(1, 1).Runs[0].Keys[0].X, Is.EqualTo(31), "and a broken one is passed over");
        }

        [Test]
        public void ARunBrokenByALiftIsSentAsTwo()
        {
            var far = Run(20_000).Keys;
            var m = Mail();
            m.Queue.Add(new RunTrack { Keys = Run(0).Keys.Concat(far).ToArray() });
            Assert.That(m.Queue.Peek(9, 1 << 20).Runs.Select(r => r.Keys.Length), Is.EqualTo(new[] { 40, 40 }));
        }

        [Test]
        public void NotSharingSendsNothingAndStillFetches()
        {
            service.Put(Made);
            var m = Mail();
            m.Queue.Add(Run(0));
            m.Share = false;
            Assert.That(Go(m), Is.Not.Null);
            Assert.That(service.Got, Is.Empty);
            m.Queue.Clear();
            Assert.That(Directory.GetFiles(Path.Combine(dir, "to-send")), Is.Empty);
        }

        [Test]
        public void TheMountainComesOnceADay()
        {
            service.Put(Made);
            var m = Mail();
            var got = Go(m);
            Assert.That(got.Runs, Is.EqualTo(300));
            Assert.That(File.ReadAllBytes(m.MountainPath), Is.EqualTo(Made));
            for (var hour = 0; hour < 72; hour++, clock += 3600) if (m.Due) Go(m);
            Assert.That(service.Asked.Count(u => u.EndsWith("latest.json")), Is.EqualTo(3));
            Assert.That(service.Asked.Count(u => u.EndsWith(".bin")), Is.EqualTo(1), "the same one is not fetched again");
            Assert.That(service.Asked, Does.Contain("https://mountain" + service.Name));
        }

        [Test]
        public void ABadMountainLeavesTheOldOne()
        {
            service.Put(Made);
            var m = Mail();
            Go(m);
            void Again(string what)
            {
                clock += 2 * 86400;
                Assert.That(Go(m), Is.Null, what);
                Assert.That(m.Trouble, Is.Not.Null, what);
                Assert.That(File.ReadAllBytes(m.MountainPath), Is.EqualTo(Made), what);
            }
            var worse = Made;
            worse[^1]++;
            service.Name = "/v1/178/0123456789abcdef.bin";
            service.File = worse;
            Again("changed on the way");
            service.Put(Made.Take(9000).ToArray());
            Again("cut short");
            service.Put(Made);
            service.Name = "/v1/178/../../../../etc.bin";
            Again("a strange name");
            service.File = null;
            Again("none there");
        }

        [Test]
        public void AClockPutRightDoesNotStopIt()
        {
            service.Put(Made);
            clock += 400L * 86400;
            Go(Mail());
            clock -= 400L * 86400;
            Assert.That(Mail().Due, "set by a clock a year ahead");
            File.WriteAllText(Path.Combine(dir, "tracks-mail.json"), "{\"nextLook\":");
            Assert.That(Mail().Due, "and a broken note is a first day");
        }

        [Test]
        public void WithNoAddressesNothingIsAsked()
        {
            var m = Mail("", "");
            m.Queue.Add(Run(0));
            Assert.That(m.Due, Is.False);
            Go(m);
            Assert.That(service.Asked, Is.Empty);
        }

        [Test]
        public void ANewMountainWipesWhatTheOldOneDrew()
        {
            var field = new Snowfield(Ski.Sim.Units.Metre);
            var run = Run(0);
            SharedTracks With(params RunTrack[] runs) { var s = new SharedTracks(new TrackPainter(runs), field.W); field.Attach(s); return s; }
            var shown = new Dictionary<int, bool>();
            void Flush(SharedTracks s)
            {
                for (var i = 0; i < 3; i++)
                {
                    field.Flush((slot, data, _, _) => shown[slot] = data != null && data.Where((_, k) => k % 4 == 0).Any(v => v != 128));
                    s.PerFrame = 10_000;
                    s.PaintAll();
                }
            }
            Flush(With(run));
            Assert.That(shown.Values.Count(v => v), Is.GreaterThan(2));
            Flush(With(new RunTrack { Keys = run.Keys.Select(k => { k.X += 200_000; return k; }).ToArray() }));
            Assert.That(shown.Values.Count(v => v), Is.EqualTo(0));
        }
    }
}
