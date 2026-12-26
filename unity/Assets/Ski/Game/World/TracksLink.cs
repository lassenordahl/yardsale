using System.Threading.Tasks;
using Ski.Sim.Snow;
using UnityEngine.Networking;

namespace Ski.Game
{
    /// <summary>Where everyone's tracks come from and go to (docs/shared-tracks.md).</summary>
    public static class TracksAddress
    {
        /// <summary>
        /// Where the mountain is fetched, and where runs are sent: "https://..." with nothing after the name. Both are the service
        /// at home, by a name that stays when the machine behind it changes. Both empty: the game never goes on the network. The
        /// published privacy policy must say what is sent (docs/shared-tracks.md, "Going live"; tools/dev release ios checks).
        /// </summary>
        public const string Mountain = "https://yardsale-runs.lassenordahl.com", Service = Mountain;
    }

    /// <summary>The network by Unity's own requests, from the main thread.</summary>
    public sealed class TracksLink : ITracksLink
    {
        public Task<Reply> Post(string url, byte[] body) => Send(new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST)
        {
            uploadHandler = new UploadHandlerRaw(body) { contentType = "application/octet-stream" }, downloadHandler = new DownloadHandlerBuffer(), timeout = 30,
        });

        // 10 MB may take a while on a mountain.
        public Task<Reply> Get(string url) => Send(new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET) { downloadHandler = new DownloadHandlerBuffer(), timeout = 180 });

        static Task<Reply> Send(UnityWebRequest request)
        {
            var done = new TaskCompletionSource<Reply>();
            request.SendWebRequest().completed += _ =>
            {
                // Cut off half way it has a code and a body too, but not all of it.
                var whole = request.result is UnityWebRequest.Result.Success or UnityWebRequest.Result.ProtocolError;
                var reply = whole ? new Reply { Code = (int)request.responseCode, Body = request.downloadHandler.data } : new Reply();
                request.Dispose();
                done.SetResult(reply);
            };
            return done.Task;
        }
    }
}
