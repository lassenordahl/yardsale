using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Ski.EditorTools
{
    /// <summary>
    /// One-time (idempotent) project setup, run in batch mode with <c>-executeMethod Ski.EditorTools.ProjectSetup.Run</c>:
    /// the URP asset and renderer, Linear colour, the Boot scene and the build list. Settings lean to what an iPhone can
    /// carry later: one cascade-light shadow setup, no HDR-heavy post, MSAA 4x.
    /// </summary>
    public static class ProjectSetup
    {
        const string Folder = "Assets/Ski/Settings";
        const string PipelinePath = Folder + "/SkiURP.asset";
        const string RendererPath = Folder + "/SkiRenderer.asset";
        public const string BootScene = "Assets/Ski/Scenes/Boot.unity";

        public static void Run()
        {
            Directory.CreateDirectory(Folder);
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline == null)
            {
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, RendererPath);
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
            }
            pipeline.supportsHDR = true;
            pipeline.msaaSampleCount = 4;
            pipeline.shadowDistance = 400;
            pipeline.shadowCascadeCount = 4;
            pipeline.supportsCameraDepthTexture = true;
            pipeline.supportsCameraOpaqueTexture = false;
            pipeline.renderScale = 1;
            EditorUtility.SetDirty(pipeline);

            GraphicsSettings.defaultRenderPipeline = pipeline;
            var levels = QualitySettings.names.Length;
            var current = QualitySettings.GetQualityLevel();
            for (var i = 0; i < levels; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = pipeline;
                QualitySettings.vSyncCount = 0;
            }
            QualitySettings.SetQualityLevel(current, false);

            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.productName = "Ski";
            PlayerSettings.companyName = "lassenordahl";
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Standalone, "com.lassenordahl.ski");
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.iOS, "com.lassenordahl.ski");
            PlayerSettings.runInBackground = true;

            if (!File.Exists(BootScene))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(BootScene));
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, BootScene);
            }
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(BootScene, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[Ski] Project setup done.");
        }
    }
}
