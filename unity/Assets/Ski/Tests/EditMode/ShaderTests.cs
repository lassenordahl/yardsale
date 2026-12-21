using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Ski.Tests
{
    /// <summary>Every shader of ours compiles for this machine's graphics API with no errors.</summary>
    public class ShaderTests
    {
        static readonly string[] Names = { "Ground", "Solid", "Painted", "Canopy", "TreePocket", "Ramp", "Banner", "Tarn", "Blob", "Prints", "Toon", "Spray", "Wash", "NightPools", "Glow", "SkierShadow", "Silhouette", "GroundHorizon", "GroundDepth" };

        [TestCaseSource(nameof(Names))]
        public void Compiles(string name)
        {
            var shader = Resources.Load<Shader>("Shaders/" + name);
            Assert.That(shader, Is.Not.Null, name);
            ShaderUtil.CompilePass(new Material(shader), 0, true);
            var errors = ShaderUtil.GetShaderMessages(shader).Where(m => m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)
                .Select(m => $"{m.message} (line {m.line}) {m.messageDetails}").ToArray();
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            Assert.That(shader.isSupported, Is.True, name + " is not supported");
        }
    }
}
