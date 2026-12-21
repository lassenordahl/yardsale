using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Ski.Tests
{
    /// <summary>Play Mode transitions for EditMode tests that follow the project's Enter Play Mode settings.</summary>
    public static class PlayModeTest
    {
        public static bool ReloadsDomain =>
            !EditorSettings.enterPlayModeOptionsEnabled
            || (EditorSettings.enterPlayModeOptions & EnterPlayModeOptions.DisableDomainReload) == 0;

        public static EnterPlayMode Enter() => new EnterPlayMode(ReloadsDomain);

        public static IEnumerator PhysicsStep(int frames = 120)
        {
            var stepped = UnityEngine.Time.fixedTime;
            for (var waited = 0; waited < frames && UnityEngine.Time.fixedTime == stepped; waited++) yield return null;
        }

        public static IEnumerator Open<T>(string scenePath, int frames = 300) where T : UnityEngine.Object =>
            Open(scenePath, () => UnityEngine.Object.FindFirstObjectByType<T>() != null, frames);

        public static IEnumerator Open(string scenePath, Func<bool> ready, int frames = 300)
        {
            EditorSceneManager.LoadSceneInPlayMode(scenePath, new LoadSceneParameters(LoadSceneMode.Single));
            var waited = 0;
            do yield return null;
            while (!ready() && ++waited < frames);
        }
    }
}
