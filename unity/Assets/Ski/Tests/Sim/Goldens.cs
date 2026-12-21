using System;
using System.IO;
using Ski.Sim;

namespace Ski.Tests.Sim
{
    /// <summary>Paths into reference/ from either test lane (fast-tests runs at the repo root, Unity at unity/).</summary>
    public static class Goldens
    {
        static string root;

        public static string Root
        {
            get
            {
                if (root != null) return root;
                foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
                {
                    var dir = new DirectoryInfo(start);
                    while (dir != null)
                    {
                        if (Directory.Exists(Path.Combine(dir.FullName, "reference", "goldens"))) return root = dir.FullName;
                        dir = dir.Parent;
                    }
                }
                throw new DirectoryNotFoundException("No reference/goldens above " + Directory.GetCurrentDirectory());
            }
        }

        public static string Path_(string relative) => Path.Combine(Root, "reference", "goldens", relative);
        public static string Web(string relative) => Path.Combine(Root, "reference", "web", relative);
        public static byte[] Bytes(string relative) => File.ReadAllBytes(Path_(relative));
        public static object Json(string relative) => Ski.Sim.Json.Parse(File.ReadAllText(Path_(relative)));
        public static object WebJson(string relative) => Ski.Sim.Json.Parse(File.ReadAllText(Web(relative)));
    }
}
