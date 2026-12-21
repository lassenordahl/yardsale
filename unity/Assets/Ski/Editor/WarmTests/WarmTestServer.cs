using System;
using System.IO;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace Ski.EditorTools
{
    [InitializeOnLoad]
    static class WarmTestServer
    {
        const string Id = "Ski.Warm.Id", Phase = "Ski.Warm.Phase", Results = "Ski.Warm.Results",
            Filter = "Ski.Warm.Filter", Started = "Ski.Warm.Started", Refreshed = "Ski.Warm.Refreshed",
            Reloaded = "Ski.Warm.Reloaded", RunStarted = "Ski.Warm.RunStarted", Active = "Ski.Warm.Active",
            Reloads = "Ski.Warm.Reloads", Runs = "Ski.Warm.Runs";

        static readonly string folder = Argument("-skiWarmTests");
        static readonly double idleSeconds = double.TryParse(Argument("-skiWarmIdleMinutes"), out var minutes) ? minutes * 60 : 30 * 60;
        static double nextPoll, nextBeat;

        static WarmTestServer()
        {
            if (string.IsNullOrEmpty(folder)) return;
            Directory.CreateDirectory(folder);
            SessionState.SetInt(Reloads, SessionState.GetInt(Reloads, 0) + 1);
            if (SessionState.GetFloat(Active, 0) == 0) Touch();
            var phase = SessionState.GetString(Phase, "");
            if (phase == "refresh" || phase == "reloading")
            {
                SessionState.SetString(Phase, "run");
                SessionState.SetFloat(Reloaded, (float)EditorApplication.timeSinceStartup);
            }
            CompilationPipeline.assemblyCompilationFinished += Compiled;
            ScriptableObject.CreateInstance<TestRunnerApi>().RegisterCallbacks(new Callbacks());
            EditorApplication.update += Update;
            WriteState();
        }

        static string Argument(string name)
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, name);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }

        static double Now => EditorApplication.timeSinceStartup;
        static void Touch() => SessionState.SetFloat(Active, (float)Now);
        static string PathOf(string name) => Path.Combine(folder, name);

        static void Update()
        {
            if (Now >= nextBeat) { nextBeat = Now + 2; WriteState(); }
            if (Now < nextPoll) return;
            nextPoll = Now + 0.2;
            switch (SessionState.GetString(Phase, ""))
            {
                case "":
                    Idle();
                    break;
                case "reloading":
                    var waited = Now - SessionState.GetFloat(Refreshed, 0);
                    if (EditorApplication.isCompiling || EditorApplication.isUpdating) break;
                    if (EditorUtility.scriptCompilationFailed && waited > 2) Finish("compile-failed", "Scripts did not compile; see compileErrors.");
                    else if (waited > 600) Finish("error", "The domain did not reload within 10 minutes of the refresh.");
                    break;
                case "run":
                    if (EditorApplication.isCompiling || EditorApplication.isUpdating) break;
                    StartRun();
                    break;
            }
        }

        static void Idle()
        {
            if (Now - SessionState.GetFloat(Active, (float)Now) > idleSeconds)
            {
                Debug.Log($"[WarmTests] Idle for {idleSeconds / 60:0} minutes; quitting.");
                WriteState("quitting");
                EditorApplication.Exit(0);
                return;
            }
            var path = PathOf("request.json");
            if (!File.Exists(path)) return;
            Request request;
            try
            {
                request = JsonUtility.FromJson<Request>(File.ReadAllText(path));
                File.Delete(path);
            }
            catch (IOException) { return; } // the tool is still writing it
            catch (ArgumentException error)
            {
                Debug.LogError($"[WarmTests] Unreadable request, set aside as request.bad.json: {error.Message}");
                File.Copy(path, PathOf("request.bad.json"), true);
                File.Delete(path);
                return;
            }
            if (request == null || string.IsNullOrEmpty(request.id)) return;
            Touch();
            if (request.quit)
            {
                Debug.Log("[WarmTests] Asked to quit.");
                File.WriteAllText(PathOf($"done-{request.id}.json"), JsonUtility.ToJson(new Done { id = request.id, result = "quit" }));
                WriteState("quitting");
                EditorApplication.Exit(0);
                return;
            }
            SessionState.SetString(Id, request.id);
            SessionState.SetString(Filter, request.filter ?? "");
            SessionState.SetString(Results, request.results ?? "");
            SessionState.SetFloat(Started, (float)Now);
            SessionState.SetString(Phase, "refresh");
            File.Delete(PathOf("compile-errors.txt"));
            WriteState();
            Debug.Log($"[WarmTests] Run {request.id}: refreshing assets.");
            AssetDatabase.Refresh();
            SessionState.SetFloat(Refreshed, (float)Now);
            SessionState.SetString(Phase, "reloading");
            EditorUtility.RequestScriptReload();
        }

        static void StartRun()
        {
            SessionState.SetString(Phase, "running");
            SessionState.SetFloat(RunStarted, (float)Now);
            WriteState();
            var filter = SessionState.GetString(Filter, "");
            Debug.Log($"[WarmTests] Run {SessionState.GetString(Id, "")}: running {filter}");
            var settings = new ExecutionSettings(new UnityEditor.TestTools.TestRunner.Api.Filter
            {
                testMode = TestMode.EditMode,
                groupNames = string.IsNullOrEmpty(filter) ? null : filter.Split(';'),
            });
            ScriptableObject.CreateInstance<TestRunnerApi>().Execute(settings);
        }

        static void Finish(string result, string message, ITestResultAdaptor tests = null)
        {
            var id = SessionState.GetString(Id, "");
            var results = SessionState.GetString(Results, "");
            if (tests != null && !string.IsNullOrEmpty(results)) TestRunnerApi.SaveResultToFile(tests, results);
            var started = SessionState.GetFloat(Started, 0);
            var refreshed = SessionState.GetFloat(Refreshed, started);
            var reloaded = SessionState.GetFloat(Reloaded, refreshed);
            var runStarted = SessionState.GetFloat(RunStarted, reloaded);
            var done = new Done
            {
                id = id, result = result, message = message, results = tests != null ? results : "",
                refreshSeconds = refreshed - started, reloadSeconds = reloaded - refreshed,
                waitSeconds = runStarted - reloaded, testSeconds = tests != null ? (float)(Now - runStarted) : 0,
                compileErrors = File.Exists(PathOf("compile-errors.txt")) ? File.ReadAllText(PathOf("compile-errors.txt")) : "",
                reloads = SessionState.GetInt(Reloads, 0), runs = SessionState.GetInt(Runs, 0) + 1,
            };
            SessionState.SetInt(Runs, done.runs);
            foreach (var key in new[] { Id, Phase, Filter, Results }) SessionState.EraseString(key);
            foreach (var key in new[] { Started, Refreshed, Reloaded, RunStarted }) SessionState.EraseFloat(key);
            Touch();
            var temporary = PathOf($"done-{id}.json.tmp");
            File.WriteAllText(temporary, JsonUtility.ToJson(done, true));
            File.Move(temporary, PathOf($"done-{id}.json"));
            Debug.Log($"[WarmTests] Run {id}: {result}. {message}");
            WriteState();
        }

        static void Compiled(string assembly, CompilerMessage[] messages)
        {
            if (SessionState.GetString(Id, "") == "") return;
            foreach (var message in messages)
                if (message.type == CompilerMessageType.Error)
                    File.AppendAllText(PathOf("compile-errors.txt"), message.message + "\n"); // already "file(line,col): error ..."
        }

        static void WriteState(string phase = null)
        {
            var state = new State
            {
                pid = System.Diagnostics.Process.GetCurrentProcess().Id,
                phase = phase ?? (SessionState.GetString(Phase, "") is var current && current != "" ? current : "idle"),
                id = SessionState.GetString(Id, ""),
                beatUtc = DateTime.UtcNow.ToString("o"),
                idleSeconds = (float)(Now - SessionState.GetFloat(Active, (float)Now)),
                quitAfterIdleSeconds = (float)idleSeconds,
                reloads = SessionState.GetInt(Reloads, 0), runs = SessionState.GetInt(Runs, 0),
            };
            try
            {
                var temporary = PathOf("state.json.tmp");
                File.WriteAllText(temporary, JsonUtility.ToJson(state, true));
                File.Copy(temporary, PathOf("state.json"), true);
                File.Delete(temporary);
            }
            catch (IOException) { } // the tool is reading it; the next beat writes it again
        }

        sealed class Callbacks : ICallbacks, IErrorCallbacks
        {
            public void RunStarted(ITestAdaptor tests) { }

            public void RunFinished(ITestResultAdaptor result)
            {
                if (SessionState.GetString(Phase, "") != "running") return;
                Finish("finished", $"{result.PassCount} passed, {result.FailCount} failed, {result.SkipCount} skipped.", result);
            }

            public void TestStarted(ITestAdaptor test) { }

            public void TestFinished(ITestResultAdaptor result)
            {
                var id = SessionState.GetString(Id, "");
                if (id == "" || result.Test.IsSuite) return;
                File.AppendAllText(PathOf($"progress-{id}.txt"), $"{result.TestStatus}\t{result.Duration:0.0}\t{result.FullName}\n");
            }

            public void OnError(string message)
            {
                if (SessionState.GetString(Phase, "") == "running") Finish("error", message);
            }
        }

        [Serializable] class Request { public string id, filter, results; public bool quit; }

        [Serializable]
        class Done
        {
            public string id, result, message, results, compileErrors;
            public float refreshSeconds, reloadSeconds, waitSeconds, testSeconds;
            public int reloads, runs;
        }

        [Serializable]
        class State
        {
            public int pid, reloads, runs;
            public string phase, id, beatUtc;
            public float idleSeconds, quitAfterIdleSeconds;
        }
    }
}
