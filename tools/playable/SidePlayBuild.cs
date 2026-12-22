using System;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Copied into a cache clone by tools/build.py. It does not live in unity/, so an open Editor never compiles it.
public static class SidePlayBuild
{
    public static void Build()
    {
        var output = Environment.GetEnvironmentVariable("SKI_PLAYER");
        if (string.IsNullOrEmpty(output))
        {
            Debug.LogError("SKI_PLAYER is not set.");
            EditorApplication.Exit(1);
            return;
        }

        PlayerSettings.productName = "Ski";
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 720;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.macRetinaSupport = true;

        var target = Target();
        if (target == BuildTarget.iOS)
        {
            // The name under the icon. Only here: the desktop player keeps "Ski", which names its save folder.
            PlayerSettings.productName = "Yardsale";
            // The Xcode project: the iOS settings are the project's own (ProjectSettings: IL2CPP, ARM64, Metal,
            // landscape, automatic signing with no team). Make sure of the two that matter most.
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetArchitecture(UnityEditor.Build.NamedBuildTarget.iOS, 1);
            // tools/dev build ios --simulator: the iOS Simulator on an Apple silicon Mac takes its own libraries.
            var simulator = Environment.GetEnvironmentVariable("SKI_IOS_SIMULATOR") == "1";
            PlayerSettings.iOS.sdkVersion = simulator ? iOSSdkVersion.SimulatorSDK : iOSSdkVersion.DeviceSDK;
            if (simulator) PlayerSettings.iOS.simulatorSdkArchitecture = AppleMobileArchitectureSimulator.ARM64;
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.iOS
                && !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.iOS, BuildTarget.iOS))
            {
                Debug.LogError("Could not switch to iOS: is the iOS Build Support module installed?");
                EditorApplication.Exit(1);
                return;
            }
        }

        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Ski/Scenes/Boot.unity" },
            locationPathName = output,
            target = target,
            options = Environment.GetEnvironmentVariable("SKI_PLAYER_DEVELOPMENT") == "1" ? BuildOptions.Development : BuildOptions.None,
        });

        var summary = report.summary;
        Debug.Log($"Side play build {summary.result} at {output} ({summary.totalErrors} errors)");
        EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
    }

    // tools/build.py names the host's player target (host.py player_target); a Mac build when it is unset.
    static BuildTarget Target()
    {
        var named = Environment.GetEnvironmentVariable("SKI_BUILD_TARGET");
        return !string.IsNullOrEmpty(named) && Enum.TryParse(named, out BuildTarget target) ? target : BuildTarget.StandaloneOSX;
    }
}
