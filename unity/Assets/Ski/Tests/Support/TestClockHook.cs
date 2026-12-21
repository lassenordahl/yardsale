using NUnit.Framework.Interfaces;
using UnityEditor;
using UnityEngine.TestRunner;

[assembly: TestRunCallback(typeof(Ski.Tests.TestClockHook))]

namespace Ski.Tests
{
    /// <summary>Puts every test on <see cref="GameClock"/>: each test starts on it, and so does Play Mode entered during a
    /// run. A test that needs the wall clock stops it with <see cref="GameClock.Stop"/>.</summary>
    public sealed class TestClockHook : ITestRunCallback
    {
        static bool running;

        public void RunStarted(ITest testsToRun)
        {
            running = true;
            EditorApplication.playModeStateChanged -= Entered;
            EditorApplication.playModeStateChanged += Entered;
        }

        public void RunFinished(ITestResult testResults)
        {
            running = false;
            EditorApplication.playModeStateChanged -= Entered;
            GameClock.Stop();
        }

        public void TestStarted(ITest test)
        {
            if (!test.IsSuite) GameClock.Resume();
        }

        public void TestFinished(ITestResult result) { }

        static void Entered(PlayModeStateChange change)
        {
            if (running && change == PlayModeStateChange.EnteredPlayMode) GameClock.Resume();
        }
    }
}
