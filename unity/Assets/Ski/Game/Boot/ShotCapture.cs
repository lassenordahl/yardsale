using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Ski.Game
{
    /// <summary>
    /// Screenshot-and-quit: <c>-ski-capture &lt;shot&gt; -ski-capture-out &lt;dir&gt;</c> builds the shot's scene, waits for it
    /// to settle, writes <c>&lt;shot&gt;.png</c>, <c>console.txt</c> and <c>done.txt</c>, and quits (exit 1 on logged errors).
    /// Shots register themselves in <see cref="Shots"/>; tools/capture.py launches the player with these flags.
    /// </summary>
    public sealed class ShotCapture : MonoBehaviour
    {
        public const string Flag = "-ski-capture";
        public const string OutFlag = "-ski-capture-out";

        /// <summary>A shot: sets the scene up (may take frames), then says how many frames to let it settle.</summary>
        public delegate IEnumerator Setup(ShotCapture capture);

        public static readonly Dictionary<string, Setup> Shots = new()
        {
            ["empty"] = _ => Empty(),
        };

        public static bool Requested => LaunchArgs.Has(Flag);
        public static string ShotName => LaunchArgs.Value(Flag, "empty");

        public string Output { get; private set; }
        public int Errors { get; private set; }
        readonly StringBuilder console = new();

        public static void Run()
        {
            var capture = new GameObject("Shot Capture").AddComponent<ShotCapture>();
            DontDestroyOnLoad(capture.gameObject);
            capture.Output = Path.GetFullPath(LaunchArgs.Value(OutFlag, Path.Combine(Application.persistentDataPath, "Captures")));
        }

        void OnEnable() => Application.logMessageReceived += Log;
        void OnDisable() => Application.logMessageReceived -= Log;

        void Log(string message, string stack, LogType type)
        {
            if (type is LogType.Error or LogType.Exception or LogType.Assert) Errors++;
            if (type != LogType.Log) console.Append(type).Append(": ").AppendLine(message);
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(Output);
            Stage.Build();
            var name = ShotName;
            if (!Shots.TryGetValue(name, out var setup))
            {
                Debug.LogError($"Unknown shot {name}. Known: {string.Join(", ", Shots.Keys)}");
                Finish("unknown shot");
                yield break;
            }
            yield return setup(this);
            for (var i = 0; i < 10; i++) yield return null;
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(Output, name + ".png"));
            yield return null;
            yield return null;
            Finish("captured");
        }

        static IEnumerator Empty()
        {
            yield return null;
        }

        void Finish(string how)
        {
            File.WriteAllText(Path.Combine(Output, "console.txt"), console.ToString());
            File.WriteAllText(Path.Combine(Output, "done.txt"), how);
            Application.Quit(Errors == 0 && how == "captured" ? 0 : 1);
        }
    }
}
