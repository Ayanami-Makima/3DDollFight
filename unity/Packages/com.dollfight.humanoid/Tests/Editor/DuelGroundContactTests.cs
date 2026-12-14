using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace DollFight.Tests
{
    public sealed class DuelGroundContactTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

        [Test]
        public void ShoeCentreTracksHeelToeRollAndUsesMeasuredSoleHeight()
        {
            var method = typeof(DuelArtDirection).GetMethod("ShoeCentre", BindingFlags.Static | BindingFlags.NonPublic);
            var ankle = new Vector3(1f, .21f, 2f);
            var toes = new Vector3(1f, .08f, 2.2f);
            Vector3 Centre(float pitch, float height) => (Vector3)method.Invoke(null, new object[] { ankle, toes, height, pitch });
            Assert.That(Centre(0f, 0f).z, Is.EqualTo(2.1f).Within(.001f));
            Assert.That(Centre(.6f, 0f).z, Is.GreaterThan(2.17f));
            Assert.That(Centre(-.6f, 0f).z, Is.LessThan(2.03f));
            Assert.That(Centre(0f, -.02f).y, Is.Zero);
            Assert.That(Centre(0f, .15f).y, Is.EqualTo(.15f));
        }

        [Test]
        public void PrimaryShadowStaysUnderSupportAndFadesOutDuringJump()
        {
            var root = new GameObject("weight shadow test");
            var material = new Material(Resources.Load<Shader>("DollFight/Shaders/ContactShadow"));
            try
            {
                var art = root.AddComponent<DuelArtDirection>();
                var shadow = new GameObject("weight shadow").transform;
                shadow.SetParent(root.transform);
                var type = typeof(DuelArtDirection);
                ((Transform[])type.GetField("primaryShadows", Hidden).GetValue(art))[0] = shadow;
                ((Material[])type.GetField("primaryShadowMaterials", Hidden).GetValue(art))[0] = material;
                var update = type.GetMethod("UpdatePrimaryShadow", Hidden);
                void Pose(float left, float right) => update.Invoke(art, new object[]
                    { 0, new Vector3(-.45f, left, 0), new Vector3(.45f, right, 0) });
                Pose(0f, 0f);
                float grounded = material.color.a;
                Assert.That(shadow.position.x, Is.EqualTo(0).Within(.001f));
                Pose(0f, .8f);
                Assert.That(shadow.position.x, Is.EqualTo(-.45f).Within(.01f));
                Pose(.8f, 0f);
                Assert.That(shadow.position.x, Is.EqualTo(.45f).Within(.01f));
                Pose(.3f, .3f);
                Assert.That(material.color.a, Is.InRange(.01f, grounded * .5f));
                Pose(.9f, .9f);
                Assert.That(shadow.gameObject.activeSelf, Is.False);
                Pose(0f, 0f);
                Assert.That(shadow.gameObject.activeSelf, Is.True);
            }
            finally { Object.DestroyImmediate(material); Object.DestroyImmediate(root); }
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void LandingFiresOnceAcrossMultipleFramesAndIgnoresGroundJitter(int fps)
        {
            var type = typeof(DuelParticleDirector).GetNestedType("Landing", BindingFlags.NonPublic);
            var landing = System.Activator.CreateInstance(type);
            var step = type.GetMethod("Step");
            float Sample(float y) => (float)step.Invoke(landing, new object[] { y, 1f / fps });
            int hits = 0;
            for (int i = 0; i < fps; i++)
                if (Sample(Mathf.Max(0f, .25f - 1.25f * i / fps)) > 0f) hits++;
            Assert.That(hits, Is.EqualTo(1));
            for (int i = 0; i < 10; i++)
                Assert.That(Sample(i % 2 == 0 ? .05f : 0f), Is.Zero);
            Assert.That(Sample(.22f), Is.Zero);
            Assert.That(Sample(float.PositiveInfinity), Is.Zero);
            Assert.That(Sample(0f), Is.Zero);
        }
    }
}
