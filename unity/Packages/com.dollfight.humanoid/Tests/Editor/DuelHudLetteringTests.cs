using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DollFight.Tests
{
    public sealed class DuelHudLetteringTests
    {
        [Test]
        public void RepeatedSceneSetupKeepsTheSameFullSizeCombatTextures()
        {
            var prepare = typeof(DuelUiArt).GetMethod("PrepareCombatArt", BindingFlags.Static | BindingFlags.NonPublic);
            prepare.Invoke(null, null);
            prepare.Invoke(null, null);
            var lines = DuelUiArt.SpeedLines;
            var burst = DuelUiArt.Burst;
            var wings = DuelUiArt.RoundCrestWings;
            var flame = DuelUiArt.FlamePlume;
            Assert.That((lines.width, lines.height), Is.EqualTo((512, 512)));
            Assert.That((burst.width, burst.height), Is.EqualTo((256, 256)));
            Assert.That((wings.width, wings.height), Is.EqualTo((512, 128)));
            Assert.That((flame.width, flame.height), Is.EqualTo((256, 96)));
            prepare.Invoke(null, null);
            Assert.That(DuelUiArt.SpeedLines, Is.SameAs(lines));
            Assert.That(DuelUiArt.Burst, Is.SameAs(burst));
            Assert.That(DuelUiArt.RoundCrestWings, Is.SameAs(wings));
            Assert.That(DuelUiArt.FlamePlume, Is.SameAs(flame));
        }

        [Test]
        public void ClockAndHealthReuseTextWithoutMixingFormatsOrPlayers()
        {
            var hud = new DuelHud();
            const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
            var clock = typeof(DuelHud).GetMethod("Clock", hidden);
            var hp = typeof(DuelHud).GetMethod("HealthText", hidden);
            string TimeText(float seconds, bool wide) => (string)clock.Invoke(hud, new object[] { seconds, wide });
            string Health(int player, float current, float max, bool live) =>
                (string)hp.Invoke(hud, new object[] { player, current, max, live });
            try
            {
                string text = TimeText(60.8f, true);
                Assert.That(text, Is.EqualTo("01:01"));
                Assert.That(TimeText(60.1f, true), Is.SameAs(text));
                Assert.That(TimeText(60, true), Is.EqualTo("01:00"));
                Assert.That(TimeText(60, false), Is.EqualTo("60"));
                Assert.That(TimeText(0, false), Is.EqualTo("00"));
                string first = Health(0, 71, 100, false);
                Assert.That(first, Is.EqualTo("071"));
                Assert.That(Health(1, 63, 100, false), Is.EqualTo("063"));
                Assert.That(Health(0, 71, 100, false), Is.SameAs(first));
                Assert.That(Health(0, 71, 100, true), Is.EqualTo("71 / 100"));
                Assert.That(Health(0, 71, 110, true), Is.EqualTo("71 / 110"));
                Assert.That(Health(0, 0, 110, true), Is.EqualTo("0 / 110"));
            }
            finally { hud.Dispose(); }
        }

        [TestCase("BarlowCondensed-ExtraBoldItalic", "DOLL FIGHT", 24, 152, 28, TextAnchor.MiddleLeft, false)]
        [TestCase("BarlowCondensed-ExtraBoldItalic", "CHALLENGER", 29, 362, 32, TextAnchor.MiddleRight, false)]
        [TestCase("Rajdhani-SemiBold", "100 / 100", 21, 116, 26, TextAnchor.MiddleRight, false)]
        [TestCase("Rajdhani-SemiBold", "00:55", 40, 148, 66, TextAnchor.MiddleCenter, true)]
        public void CombatLabelRetainsOrderedGlowLayersAndOneGradient(string family, string text, int size,
            int width, int height, TextAnchor align, bool bevel)
        {
            var shader = Resources.Load<Shader>("DollFight/Shaders/HudLettering");
            Assert.That(shader, Is.Not.Null);
            Assert.That(ShaderUtil.ShaderHasError(shader), Is.False);
            var font = Resources.Load<Font>("DollFight/Fonts/" + family);
            Assert.That(font, Is.Not.Null);
            var hud = new DuelHud();
            var mesh = new Mesh();
            const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
            try
            {
                var cache = typeof(DuelHud).GetField("lettering", hidden).GetValue(hud);
                var rebuild = cache.GetType().GetMethod("Rebuild", hidden);
                bool Build(string value) => (bool)rebuild.Invoke(cache, new object[] {
                    mesh, value, font, size, align, new Vector2(width, height), Color.cyan, 4f, .4f, bevel
                });
                Assert.That(Build(text), Is.True);
                Assert.That(mesh.subMeshCount, Is.EqualTo(1));
                var uvs = new List<Vector4>();
                mesh.GetUVs(0, uvs);
                int face = uvs.FindIndex(v => v.w > .5f);
                int faceVertices = uvs.Count - face;
                Assert.That(faceVertices, Is.GreaterThan(0));
                // Twelve halos, a shadow, an optional five-layer bevel and one face.
                Assert.That(uvs.Count, Is.EqualTo(faceVertices * (bevel ? 19 : 14)));
                Assert.That(mesh.bounds.center.y, Is.InRange(0f, (float)height));
                Assert.That(mesh.bounds.center.x, Is.InRange(0f, (float)width));
                Assert.That(Build("双人对战"), Is.False, "An unsupported glyph must use the original fallback path.");
            }
            finally
            {
                hud.Dispose();
                Object.DestroyImmediate(mesh);
            }
        }
    }
}
