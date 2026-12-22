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
    /// The iPhone port, checked without an iPhone: scripted touches on an Input System touch screen through the phone's
    /// menu and the input adapter (the picture's gestures ski, the menu's fingers never steer); every shader of ours
    /// compiled for Metal; the iOS player settings (portrait) and the mobile quality tier as committed.
    /// </summary>
    public class PhoneTests
    {
        const int W = 1179, H = 2556; // an iPhone 15 Pro held upright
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

        static PhoneMenuInput Menu(int views = 13)
        {
            var input = new PhoneMenuInput { Views = views };
            input.Configure(W, H, 0, 177, 0, 102, 460);
            return input;
        }

        /// <summary>The Input System's position (y up) of a box's centre (the menu's y is down).</summary>
        static Vector2 At(MenuRect r) => new((float)(r.X + r.W / 2), (float)(H - (r.Y + r.H / 2)));

        void Finger(int id, TouchPhase phase, Vector2 p) =>
            InputSystem.QueueStateEvent(screen, new TouchState { touchId = id, phase = phase, position = p });

        void Frame() => InputSystem.Update();

        [Test]
        public void ThumbsOnTheSidesSkiAndNothingIsDrawnToHold()
        {
            var input = new DeviceSkiInput(Menu());
            Finger(1, TouchPhase.Began, new Vector2(W * .15f, H * .35f));
            Frame();
            var k = input.Held();
            Assert.IsTrue(k.Left && !k.Right && !k.Space, "a thumb held on the left side turns left");
            Assert.IsTrue(input.Pressed(SkiCommand.StandUp), "a finger down stands a fallen skier up");

            Finger(2, TouchPhase.Began, new Vector2(W * .85f, H * .35f));
            Frame();
            k = input.Held();
            Assert.IsTrue(k.Space && !k.Left && !k.Right, "both thumbs: the crouch (let go to pop)");

            // The left thumb dragged down half way: the analogue slide (49 CSS px).
            Finger(2, TouchPhase.Ended, new Vector2(W * .85f, H * .35f));
            Finger(1, TouchPhase.Moved, new Vector2(W * .15f, H * .35f - 49 * (float)input.Touch.Touch.PixelsPerCss));
            Frame();
            k = input.Held();
            Assert.IsTrue(k.Left, "still turning");
            Assert.AreEqual(.5, k.Slide, .02, "half a slide");

            Finger(1, TouchPhase.Ended, new Vector2(W * .15f, H * .35f));
            Frame();
            k = input.Held();
            Assert.IsFalse(k.Left || k.Right || k.Up || k.Space || k.Slide > 0, "all fingers up");
        }

        [Test]
        public void TheMenusFingersNeverSteerAndItsPicksAreCommands()
        {
            var input = new DeviceSkiInput(Menu());
            var menu = input.Menu.Menu;
            var id = 10;
            void Tap(MenuRect r)
            {
                Finger(++id, TouchPhase.Began, At(r));
                Frame();
                var held = input.Held();
                Assert.IsFalse(held.Left || held.Right || held.Space, "a finger on the menu holds nothing");
                Assert.IsTrue(input.Menu.Claims(id), "the menu's finger");
                Assert.IsFalse(input.Touch.Touch.Any, "the picture never saw it");
                Finger(id, TouchPhase.Ended, At(r));
                Frame();
                input.Held();
            }

            Tap(menu.Icon);
            Assert.IsTrue(input.Open, "the icon opens the menu (the game pauses)");
            Assert.IsFalse(input.Pressed(SkiCommand.StandUp), "a tap on the menu does not stand the skier up");
            Tap(menu.SkiRects[2]);
            Assert.IsFalse(input.Open, "a pick closes it");

            // The pick is read the frame it is made, as the game does in its commands.
            Tap(menu.Icon);
            Finger(++id, TouchPhase.Began, At(menu.SkiRects[2]));
            Frame();
            Assert.IsTrue(input.TakeSki(out var ski), "a ski was picked");
            Assert.AreEqual(2, ski);
            Assert.AreEqual("powder", Ski.Sim.Ride.Skis.Ids[ski]);
            Assert.IsFalse(input.TakeSki(out _), "once");
            Finger(id, TouchPhase.Ended, At(menu.SkiRects[2]));
            Frame();

            (MenuRect r, SkiCommand command)[] actions = { (menu.Retry, SkiCommand.RaceRestart), (menu.Lift, SkiCommand.Summit), (menu.Settings, SkiCommand.CameraPanel) };
            foreach (var (r, command) in actions)
            {
                Finger(++id, TouchPhase.Began, At(menu.Icon));
                Frame();
                input.Held();
                Finger(id, TouchPhase.Ended, At(menu.Icon));
                Frame();
                Finger(++id, TouchPhase.Began, At(r));
                Frame();
                Assert.IsTrue(input.Pressed(command), command.ToString());
                Assert.IsFalse(input.Pressed(command), command + " is one press");
                Finger(id, TouchPhase.Ended, At(r));
                Frame();
                Assert.IsFalse(input.Pressed(command), command + " not again next frame");
            }

            Finger(++id, TouchPhase.Began, At(menu.Icon));
            Frame();
            input.Held();
            Finger(id, TouchPhase.Ended, At(menu.Icon));
            Frame();
            Finger(++id, TouchPhase.Began, At(menu.ViewRects[12]));
            Frame();
            Assert.IsTrue(input.TakeDrop(out var view), "a view was picked");
            Assert.AreEqual(12, view);
            Finger(id, TouchPhase.Ended, At(menu.ViewRects[12]));
            Frame();

            // A thumb already skiing keeps skiing while the other opens the menu; one coming down while it is open
            // (anywhere) is the menu's and closes it.
            Finger(40, TouchPhase.Began, new Vector2(W * .8f, H * .3f));
            Frame();
            Assert.IsTrue(input.Held().Right);
            Finger(41, TouchPhase.Began, At(menu.Icon));
            Frame();
            Assert.IsTrue(input.Held().Right && input.Open);
            Finger(41, TouchPhase.Ended, At(menu.Icon));
            Finger(42, TouchPhase.Began, new Vector2(W * .2f, 20));
            Frame();
            var k = input.Held();
            Assert.IsFalse(input.Open, "a tap outside closes the menu");
            Assert.IsTrue(k.Right && !k.Left && !k.Space, "and is not a second thumb");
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
        public void TheIPhonePlayerSettingsArePortraitMetalIl2cppArm64()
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
            // Held upright, one way up: portrait only, never upside down or on its side.
            Assert.AreEqual(UIOrientation.Portrait, PlayerSettings.defaultInterfaceOrientation);
            Assert.IsTrue(PlayerSettings.allowedAutorotateToPortrait);
            Assert.IsFalse(PlayerSettings.allowedAutorotateToPortraitUpsideDown, "no upside down");
            Assert.IsFalse(PlayerSettings.allowedAutorotateToLandscapeLeft || PlayerSettings.allowedAutorotateToLandscapeRight, "no landscape");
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
