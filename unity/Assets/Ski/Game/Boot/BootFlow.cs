using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ski.Game
{
    /// <summary>Boot.unity stays empty. This reads the command line and builds what it asks for:
    /// a capture (<c>-ski-capture &lt;shot&gt;</c>), a scripted run, or the game.</summary>
    public static class BootFlow
    {
        public const string Marker = "[Ski] Booted:";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Enter()
        {
            if (SceneManager.GetActiveScene().name != "Boot") return;
            MobileTier.Apply(); // the phone's quality tier, frame rate and orientation (or a desktop's -ski-phone / -ski-mobile)
            Forest.Style = (Ski.Sim.Trees.TreeStyle)LaunchArgs.Int("-ski-trees", MobileTier.Phone ? (int)Ski.Sim.Trees.TreeStyle.Boughs : (int)Forest.Style); // 0 boughs, 1 spires, 2 ghosts, 3 the web's
            if (ShotCapture.Requested)
            {
                Debug.Log($"{Marker} capture {ShotCapture.ShotName}.");
                ShotCapture.Run();
                return;
            }
            Debug.Log($"{Marker} entering the game.");
            Stage.Build();
            // Play at the display's rate; captures and play tests run unpaced.
            QualitySettings.vSyncCount = 1;
            LoadingScreen.Show(SkiGame.Create(LaunchArgs.Float("-ski-seed", 178)));
        }
    }
}
