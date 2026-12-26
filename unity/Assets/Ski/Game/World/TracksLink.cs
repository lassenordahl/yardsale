using System.Threading.Tasks;
using Ski.Sim.Snow;
using UnityEngine.Networking;

namespace Ski.Game
{
    /// <summary>Where everyone's tracks come from and go to (docs/shared-tracks.md).</summary>
    public static class TracksAddress
    {
        /// <summary>
        /// The mountain on Cloudflare, and the service's tunnel: "https://..." with nothing after the name. Both empty: the
        /// game never goes on the network. Before either is filled in, the published privacy policy must say so
        /// (docs/shared-tracks.md, "Before it goes live"; tools/dev release ios checks).
        /// </summary>
        public const string Mountain = "", Service = "";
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
