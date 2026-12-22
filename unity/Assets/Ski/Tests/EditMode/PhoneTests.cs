using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Ski.Game;
using Ski.Sim.Play;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace Ski.Tests
{
    /// <summary>
    /// The iPhone port, checked without an iPhone: scripted touches on an Input System touch screen through the
    /// on-screen controls and the input adapter; every shader of ours compiled for Metal; the iOS player settings and
    /// the mobile quality tier as committed.
    /// </summary>
    public class PhoneTests
    {
        const int W = 2556, H = 1179; // an iPhone 15 Pro on its side
        Touchscreen screen;
        InputSettings.UpdateMode savedMode;

        [SetUp]
        public void AddScreen()
        {
            savedMode = InputSystem.settings.updateMode;
            InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            screen = InputSystem.AddDevice<Touchscreen>();
            InputSystem.Update();
        }

        [TearDown]
        public void RemoveScreen()
        {
            InputSystem.RemoveDevice(screen);
            InputSystem.settings.updateMode = savedMode;
        }

        static TouchPadInput Pad(int views = 12)
        {
            var input = new TouchPadInput { Views = views };
            input.Configure(W, H, 177, 0, 177, 63, 460);
            return input;
        }

        /// <summary>The Input System's position (y up) of a control's centre (the pad's y is down).</summary>
        static Vector2 At(PadRect r) => new((float)(r.X + r.W / 2), (float)(H - (r.Y + r.H / 2)));

        void Finger(int id, TouchPhase phase, Vector2 p) =>
            InputSystem.QueueStateEvent(screen, new TouchState { touchId = id, phase = phase, position = p });

        void Frame() => InputSystem.Update();

        [Test]
        public void ScriptedThumbsSteerJumpAndTuckThroughTheAdapter()
        {
            var input = Pad();
            var pad = input.Pad;
            var left = At(pad.Rects[(int)PadKey.Left]);
            var right = At(pad.Rects[(int)PadKey.Right]);
            var jump = At(pad.Rects[(int)PadKey.Jump]);
            var tuck = At(pad.Rects[(int)PadKey.Tuck]);

            Finger(1, TouchPhase.Began, left);
            Frame();
            var k = input.Held();
            Assert.IsTrue(k.Left && !k.Right && !k.Space, "left thumb on ◀");

            Finger(2, TouchPhase.Began, jump);
            Frame();
            k = input.Held();
            Assert.IsTrue(k.Left && k.Space, "◀ and JUMP held together: the crouch");
            Assert.IsTrue(input.Pressed(SkiCommand.StandUp), "JUMP's press stands up after a wipeout");

            Finger(2, TouchPhase.Ended, jump);
            Finger(1, TouchPhase.Moved, right);
            Frame();
            k = input.Held();
            Assert.IsTrue(!k.Space && k.Right && !k.Left, "let go of JUMP (the pop), thumb slid to ▶");

            Finger(3, TouchPhase.Began, tuck);
            Frame();
            k = input.Held();
            Assert.IsTrue(k.Up && k.Right, "TUCK with a side (in the air: a flip back while spinning)");

            Finger(1, TouchPhase.Ended, right);
            Finger(3, TouchPhase.Ended, tuck);
            Frame();
            k = input.Held();
            Assert.IsFalse(k.Left || k.Right || k.Up || k.Down || k.Space, "all fingers up");
        }

        [Test]
        public void ButtonsAreCommandsOnceAndTheViewsMenuDropsWherePicked()
        {
            var input = Pad();
            var pad = input.Pad;
            (PadKey key, SkiCommand command)[] buttons =
            {
                (PadKey.Race, SkiCommand.RaceRestart), (PadKey.Summit, SkiCommand.Summit), (PadKey.Ski, SkiCommand.NextSki),
                (PadKey.Menu, SkiCommand.CameraPanel),
            };
            var id = 10;
            foreach (var (key, command) in buttons)
            {
                Finger(++id, TouchPhase.Began, At(pad.Rects[(int)key]));
                Frame();
                Assert.IsTrue(input.Pressed(command), key.ToString());
                Assert.IsFalse(input.Pressed(command), key + " is one press");
                Finger(id, TouchPhase.Ended, At(pad.Rects[(int)key]));
                Frame();
                Assert.IsFalse(input.Pressed(command), key + " not again next frame");
            }

            Finger(++id, TouchPhase.Began, At(pad.Rects[(int)PadKey.Views]));
            Frame();
            input.Held(); // the game reads the fingers every frame
            Assert.IsTrue(pad.ViewsOpen, $"VIEWS opens the menu (hit {pad.Hit(At(pad.Rects[(int)PadKey.Views]).x, H - At(pad.Rects[(int)PadKey.Views]).y)}, touches {screen.touches.Count(t => t.press.isPressed)})");
            Finger(id, TouchPhase.Ended, At(pad.Rects[(int)PadKey.Views]));
            Frame();
            Finger(++id, TouchPhase.Began, At(pad.ViewRects[3]));
            Frame();
            Assert.IsTrue(input.TakeDrop(out var view), "a view was picked");
            Assert.AreEqual(3, view);
            Assert.IsFalse(input.TakeDrop(out _), "dropped once");
        }

        [Test]
        public void TheDeviceAdapterLeavesThePadsFingersToThePadAndTheRestToThePicture()
        {
            var input = new DeviceSkiInput(Pad());
            var jump = At(input.Pad.Pad.Rects[(int)PadKey.Jump]);
            Finger(1, TouchPhase.Began, jump);
            Frame();
            var k = input.Held();
            Assert.IsTrue(k.Space, "the pad's JUMP");
            Assert.IsTrue(input.Pad.Claims(1));
            Assert.IsFalse(input.Touch.Touch.Any, "the picture's gestures never saw the finger on JUMP");

            // A finger on the open picture is the web's gestures: it holds that side of the screen.
            Finger(2, TouchPhase.Began, new Vector2(W * .45f, H * .5f));
            Frame();
            input.Held();
            Assert.IsTrue(input.Touch.Touch.Any, "the picture took the finger in the middle");
            Assert.IsFalse(input.Pad.Claims(2));
        }

        // --- Metal ---

        static readonly string[] Shaders = { "Ground", "Solid", "Painted", "Canopy", "TreePocket", "Ramp", "Banner", "Tarn", "Blob", "Prints", "Toon", "Spray", "Wash", "NightPools", "Glow", "SkierShadow", "Silhouette", "GroundHorizon", "GroundDepth", "Rock" };

        /// <summary>
        /// Every pass of every shader of ours, compiled for Metal (iOS where the Editor has the module, else the
        /// macOS Metal compiler, the same language): no errors. Catches geometry or tessellation stages, D3D-only
        /// intrinsics and anything else Metal cannot take.
        /// </summary>
        [TestCaseSource(nameof(Shaders))]
        public void CompilesForMetal(string name)
        {
            var shader = Resources.Load<Shader>("Shaders/" + name);
            Assert.That(shader, Is.Not.Null, name);
            var target = BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.iOS, BuildTarget.iOS) ? BuildTarget.iOS : BuildTarget.StandaloneOSX;
            var data = ShaderUtil.GetShaderData(shader);
            var errors = new List<string>();
            var compiled = 0;
            for (var s = 0; s < data.SubshaderCount; s++)
            {
                var sub = data.GetSubshader(s);
                for (var p = 0; p < sub.PassCount; p++)
                {
                    var pass = sub.GetPass(p);
                    foreach (var stage in new[] { ShaderType.Vertex, ShaderType.Fragment })
                    {
                        if (!pass.HasShaderStage(stage)) continue;
                        var info = pass.CompileVariant(stage, new string[0], ShaderCompilerPlatform.Metal, target);
                        compiled++;
                        if (!info.Success)
                            errors.AddRange(info.Messages.Where(m => m.severity == ShaderCompilerMessageSeverity.Error)
                                .Select(m => $"pass {pass.Name} {stage}: {m.message} (line {m.line})"));
                    }
                }
            }
            Assert.That(compiled, Is.GreaterThan(0), name + " has nothing to compile");
            Assert.That(errors, Is.Empty, $"{name} for Metal ({target}):\n" + string.Join("\n", errors));
        }

        // --- settings ---

        [Test]
        public void TheIPhonePlayerSettingsAreLandscapeMetalIl2cppArm64()
        {
            var ios = NamedBuildTarget.iOS;
            Assert.AreEqual(ScriptingImplementation.IL2CPP, PlayerSettings.GetScriptingBackend(ios));
            Assert.AreEqual(1, PlayerSettings.GetArchitecture(ios), "ARM64");
            Assert.AreEqual("com.lassenordahl.yardsale", PlayerSettings.GetApplicationIdentifier(ios));
            Assert.That(PlayerSettings.GetGraphicsAPIs(BuildTarget.iOS), Is.EqualTo(new[] { GraphicsDeviceType.Metal }));
            // Metal is also the iOS default; the explicit choice is in the YAML (an Editor without the iOS module
            // reports the default list whatever is set, so it is read from the file).
            var yaml = File.ReadAllText(Path.Combine(Application.dataPath, "../ProjectSettings/ProjectSettings.asset")).Replace("\r\n", "\n");
            StringAssert.Contains("  - m_BuildTarget: iOSSupport\n    m_APIs: 10000000\n    m_Automatic: 0\n", yaml, "Metal (16) chosen for iOS");
            Assert.AreEqual(UIOrientation.AutoRotation, PlayerSettings.defaultInterfaceOrientation);
            Assert.IsFalse(PlayerSettings.allowedAutorotateToPortrait || PlayerSettings.allowedAutorotateToPortraitUpsideDown, "no portrait");
            Assert.IsTrue(PlayerSettings.allowedAutorotateToLandscapeLeft && PlayerSettings.allowedAutorotateToLandscapeRight);
            Assert.That(float.Parse(PlayerSettings.iOS.targetOSVersionString, System.Globalization.CultureInfo.InvariantCulture), Is.GreaterThanOrEqualTo(15));
            Assert.AreEqual(iOSTargetDevice.iPhoneOnly, PlayerSettings.iOS.targetDevice, "iPhone only until the iPad layout has been tried");
            var icon = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any);
            Assert.That(icon, Has.Length.EqualTo(1).And.All.Not.Null, "an app icon");
            Assert.AreEqual((1024, 1024), (icon[0].width, icon[0].height), "the App Store's icon size");
            Assert.IsEmpty(PlayerSettings.iOS.appleDeveloperTeamID, "no team in a public repo: chosen in Xcode");
            Assert.IsEmpty(PlayerSettings.iOS.cameraUsageDescription, "no camera");
            Assert.IsEmpty(PlayerSettings.iOS.microphoneUsageDescription, "no microphone");
        }

        [Test]
        public void TheMobileTierIsTheIPhonesDefaultOnItsOwnLighterPipeline()
        {
            var names = QualitySettings.names;
            var mobile = System.Array.IndexOf(names, MobileTier.QualityName);
            Assert.That(mobile, Is.GreaterThanOrEqualTo(0), "a Mobile quality level");
            var yaml = File.ReadAllText(Path.Combine(Application.dataPath, "../ProjectSettings/QualitySettings.asset"));
            StringAssert.Contains($"    iPhone: {mobile}\n", yaml.Replace("\r\n", "\n"), "the iPhone's default quality level");

            var asset = QualitySettings.GetRenderPipelineAssetAt(mobile) as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            var desktop = QualitySettings.GetRenderPipelineAssetAt(System.Array.IndexOf(names, "Ultra")) as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            Assert.NotNull(asset);
            Assert.AreNotSame(desktop, asset);
            Assert.That(asset.msaaSampleCount, Is.LessThanOrEqualTo(2));
            Assert.IsFalse(asset.supportsHDR);
            Assert.That(asset.mainLightShadowmapResolution, Is.LessThanOrEqualTo(1024));
            Assert.That(asset.shadowCascadeCount, Is.LessThanOrEqualTo(2));
            Assert.That(asset.shadowDistance, Is.LessThan(desktop.shadowDistance));
            Assert.AreEqual(UnityEngine.Rendering.Universal.UpscalingFilterSelection.FSR, asset.upscalingFilter, "FSR 1 when the pace draws fewer pixels");
        }
    }
}
