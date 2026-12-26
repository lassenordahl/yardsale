using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Ski.Sim.Snow
{
    /// <summary>What came back: the HTTP code, 0 for no answer at all.</summary>
    public struct Reply
    {
        public int Code;
        public byte[] Body;
    }

    /// <summary>The network, as far as tracks need one.</summary>
    public interface ITracksLink
    {
        Task<Reply> Post(string url, byte[] body);
        Task<Reply> Get(string url);
    }

    /// <summary>
    /// The skier's runs out, everyone's mountain in (services/tracks, docs/shared-tracks.md). Runs go in batches, an hour
    /// apart at the least; the mountain is looked for once a day. When it does not work out it waits, longer each time.
    /// What is waiting and when to try again is on disk, so a start of the game is no reason to ask again.
    /// </summary>
    public sealed class TracksMail
    {
        public const long SendEvery = 3600, LookEvery = 86400;
        static readonly long[] Waits = { 300, 1200, 3600, 4 * 3600, 12 * 3600, 86400 };
        /// <summary>The service takes 50 runs and 512 KB at once.</summary>
        const int MostRuns = 20;
        const long MostBytes = 300_000;
        const int MostMountain = 25 << 20;

        readonly string sendTo, getFrom, statePath;
        readonly int mountain;
        readonly ITracksLink link;
        readonly Func<long> now;
        long nextSend, nextLook;
        int sendFails, lookFails;
        string file = "";
        bool busy;

        public readonly RunQueue Queue;
        public readonly string MountainPath;
        /// <summary>Whether the skier's runs are sent. The mountain comes either way.</summary>
        public bool Share = true;
        public int Sent { get; private set; }
        /// <summary>What last went wrong, for the log.</summary>
        public string Trouble { get; private set; }

        /// <param name="sendTo">The service, or "" to send nothing.</param>
        /// <param name="getFrom">Where the mountain is, or "" to fetch nothing.</param>
        /// <param name="now">Seconds since 1970.</param>
        public TracksMail(string folder, int mountain, string sendTo, string getFrom, ITracksLink link, Func<long> now)
        {
            this.mountain = mountain; this.link = link; this.now = now;
            this.sendTo = sendTo.TrimEnd('/'); this.getFrom = getFrom.TrimEnd('/');
            Directory.CreateDirectory(folder);
            Queue = new RunQueue(Path.Combine(folder, "to-send"), mountain);
            MountainPath = Path.Combine(folder, "shared-tracks.bin");
            statePath = Path.Combine(folder, "tracks-mail.json");
            try
            {
                if (!File.Exists(statePath) || Json.Parse(File.ReadAllText(statePath)) is not Dictionary<string, object> s) return;
                nextSend = (long)Json.Num(s, "nextSend", 0); nextLook = (long)Json.Num(s, "nextLook", 0);
                sendFails = (int)Json.Num(s, "sendFails", 0); lookFails = (int)Json.Num(s, "lookFails", 0);
                file = s.TryGetValue("file", out var f) && f is string name ? name : "";
            }
            // Broken: as on the first day.
            catch (Exception) { nextSend = nextLook = 0; file = ""; }
        }

        /// <summary>A time further off than any wait is from a clock that has since been put right.</summary>
        bool Past(long time) { var t = now(); return t >= time || time > t + LookEvery + 60; }
        bool SendDue => Share && sendTo != "" && Queue.Count > 0 && Past(nextSend);
        bool LookDue => getFrom != "" && Past(nextLook);
        /// <summary>Whether <see cref="Turn"/> has anything to do. No garbage: ask as often as you like.</summary>
        public bool Due => !busy && (SendDue || LookDue);

        static long Wait(ref int fails) => Waits[Math.Min(fails++, Waits.Length - 1)];

        void Save()
        {
            var s = new Dictionary<string, object>
            {
                ["nextSend"] = (double)nextSend, ["nextLook"] = (double)nextLook, ["sendFails"] = (double)sendFails, ["lookFails"] = (double)lookFails, ["file"] = file,
            };
            Replace(statePath, Encoding.UTF8.GetBytes(Json.Write(s)));
        }

        static void Replace(string path, byte[] bytes)
        {
            File.WriteAllBytes(path + ".new", bytes);
            if (File.Exists(path)) File.Delete(path);
            File.Move(path + ".new", path);
        }

        /// <summary>The mountain on disk is no good: get it again.</summary>
        public void Forget() { file = ""; nextLook = 0; Save(); }

        /// <summary>Send and fetch what is due. The new mountain, if one came; it is on disk already.</summary>
        public async Task<MountainFile> Turn()
        {
            if (busy) return null;
            busy = true;
            Trouble = null;
            try
            {
                if (SendDue) await Send();
                return LookDue ? await Look() : null;
            }
            finally { busy = false; }
        }

        async Task Send()
        {
            var most = MostRuns;
            string why = null;
            try
            {
                while (Share)
                {
                    var (batch, body) = await Task.Run(() =>
                    {
                        var b = Queue.Peek(most, MostBytes);
                        return (b, b.Runs.Count > 0 ? RunFile.Write(b.Runs, mountain) : null);
                    });
                    if (body == null) break;
                    var r = await link.Post(sendTo + "/v1/runs", body);
                    // Only the service's own answer lets a run go: not a hotel's sign-in page.
                    var said = r.Code is 200 or 400 ? Object(r.Body) : null;
                    if (r.Code == 200 && said != null && said.ContainsKey("kept")) { Queue.Drop(batch.Files); Sent += batch.Runs.Count; }
                    else if (r.Code == 413 || r.Code == 400 && said != null && said.ContainsKey("error"))
                    {
                        // One of them is bad: one at a time finds it.
                        if (batch.Files.Count == 1) Queue.Drop(batch.Files);
                        else most = 1;
                    }
                    else { why = $"sending runs: {r.Code}"; break; }
                }
            }
            catch (Exception e) { why = "sending runs: " + e.Message; }
            if (why == null) { sendFails = 0; nextSend = now() + SendEvery; }
            else { Trouble = why; nextSend = now() + Wait(ref sendFails); }
            Save();
        }

        static Dictionary<string, object> Object(byte[] body)
        {
            try { return body == null || body.Length > 10_000 ? null : Json.Parse(Encoding.UTF8.GetString(body)) as Dictionary<string, object>; }
            catch (Exception) { return null; }
        }

        async Task<MountainFile> Look()
        {
            MountainFile found = null;
            string why = null;
            try
            {
                var r = await link.Get($"{getFrom}/v1/{mountain}/latest.json");
                var list = r.Code == 200 ? Object(r.Body) : null;
                if (list == null) why = $"looking for the mountain: {r.Code}";
                // Another format is for a newer game: this one keeps the mountain it has.
                else if (Json.Num(list, "format", 0) == 1 && Json.Num(list, "mountain", 0) == mountain)
                {
                    var name = list.TryGetValue("file", out var f) ? f as string : null;
                    var hash = HashIn(name);
                    if (hash == null) why = "the mountain's name makes no sense";
                    else if (name != file || !File.Exists(MountainPath))
                    {
                        r = await link.Get(getFrom + name);
                        if (r.Code != 200 || r.Body == null) why = $"fetching the mountain: {r.Code}";
                        else
                        {
                            found = await Task.Run(() =>
                            {
                                if (r.Body.Length > MostMountain || Hash(r.Body) != hash) throw new InvalidDataException("not what was sent");
                                var m = new MountainFile(r.Body, mountain);
                                Replace(MountainPath, r.Body);
                                return m;
                            });
                            file = name;
                        }
                    }
                }
            }
            catch (Exception e) { why = "fetching the mountain: " + e.Message; }
            if (why == null) { lookFails = 0; nextLook = now() + LookEvery; }
            else { Trouble = why; nextLook = now() + Wait(ref lookFails); }
            Save();
            return found;
        }

        /// <summary>The hash a mountain is named by (/v1/178/0123456789abcdef.bin), or null for any other name.</summary>
        string HashIn(string name)
        {
            var before = $"/v1/{mountain}/";
            if (name == null || name.Length != before.Length + 20 || !name.StartsWith(before, StringComparison.Ordinal) || !name.EndsWith(".bin", StringComparison.Ordinal)) return null;
            var hash = name.Substring(before.Length, 16);
            foreach (var c in hash) if (c is not (>= '0' and <= '9' or >= 'a' and <= 'f')) return null;
            return hash;
        }

        static string Hash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            var h = sha.ComputeHash(bytes);
            var s = new StringBuilder(16);
            for (var i = 0; i < 8; i++) s.Append(h[i].ToString("x2"));
            return s.ToString();
        }
    }
}
