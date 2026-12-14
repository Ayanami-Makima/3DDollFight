using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace DollFight.Tests
{
    public sealed class DuelCameraDirectorTests
    {
        [Test]
        public void CombatLensClosesTenPercentAndOpensForAirOrSpacing()
        {
            var lens = typeof(DuelCameraDirector).GetMethod("CombatLens", BindingFlags.NonPublic | BindingFlags.Static);
            float Fov(float stage, float distance, float air) =>
                (float)lens.Invoke(null, new object[] { stage, distance, air });
            Assert.That(Fov(46, 1.25f, 0), Is.EqualTo(41.4f).Within(.001f));
            Assert.That(Fov(50, 1.25f, 0), Is.EqualTo(45).Within(.001f));
            Assert.That(Fov(46, 1.25f, 1), Is.GreaterThan(46f));
            Assert.That(Fov(46, 2.6f, 0), Is.InRange(42f, 45f));
            Assert.That(Fov(46, 4f, 0), Is.GreaterThan(46f));
        }

        [Test]
        public void UltimateMotionSlowsAfterTheCueThenRejoinsTheClockWithoutReversing()
        {
            var warp = typeof(LiveDuelController).GetMethod("ImpactSample", BindingFlags.NonPublic | BindingFlags.Static);
            const float cue = 8.8f;
            float Age(float time) => (float)warp.Invoke(null, new object[] { time, cue });
            Assert.That(Age(cue - .05f), Is.EqualTo(cue - .05f));
            Assert.That(Age(cue), Is.EqualTo(cue));
            Assert.That(Age(cue + .05f) - cue, Is.InRange(.015f, .022f));
            float last = cue;
            for (int i = 1; i <= 60; i++)
            {
                float t = cue + i * .01f;
                float age = Age(t);
                Assert.That(age, Is.GreaterThan(last).And.LessThanOrEqualTo(t));
                last = age;
            }
            Assert.That(last, Is.EqualTo(cue + .60f).Within(.0001f));
        }

        [Test]
        public void KnockoutsSlowOncePerRoundAndRetainTheLongerFinalHold()
        {
            var root = new GameObject("round camera test");
            float originalScale = Time.timeScale;
            try
            {
                var demo = root.AddComponent<DollFightDemo>();
                demo.enabled = false;
                typeof(DollFightDemo).GetProperty(nameof(demo.MainCamera)).SetValue(demo, root.AddComponent<Camera>());
                typeof(DollFightDemo).GetProperty(nameof(demo.Ready)).SetValue(demo, true);
                var frame = new DuelFrame { round = 1, roundState = "finished", roundReason = "time", matchState = "active" };
                var timeline = new DuelTimeline { frames = new[] { frame } };
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(DollFightDemo).GetField("timeline", flags).SetValue(demo, timeline);
                using var director = new DuelCameraDirector(demo, null);
                var update = typeof(DuelCameraDirector).GetMethod("UpdateKnockout", flags);
                void Step(float seconds) => update.Invoke(director, new object[] { seconds });

                Time.timeScale = .8f;
                Step(0);
                Assert.That(Time.timeScale, Is.EqualTo(.8f));
                frame.roundReason = "knockout";
                Step(0);
                Assert.That(Time.timeScale, Is.EqualTo(.28f));
                Step(.39f);
                Assert.That(Time.timeScale, Is.InRange(.29f, .79f));
                Step(.07f);
                Step(.1f);
                Assert.That(Time.timeScale, Is.EqualTo(.8f));

                frame.round = 2;
                frame.roundReason = "double_ko";
                frame.roundWinner = -1;
                Step(0);
                Assert.That(Time.timeScale, Is.EqualTo(.28f));
                frame.roundState = "ready"; // Double KO replays the same round number.
                Step(0);
                Assert.That(Time.timeScale, Is.EqualTo(.8f));
                frame.roundState = frame.matchState = "finished";
                frame.roundReason = "ko";
                Step(0);
                Step(.46f);
                Assert.That(Time.timeScale, Is.EqualTo(.28f));
                Step(.34f);
                Assert.That(Time.timeScale, Is.EqualTo(.8f));

                // Live retargeting reads Time.deltaTime; only the rendered skeleton should slow down.
                demo.RegisterLiveInput(0, null, true);
                var liveFrame = demo.CurrentFrame;
                liveFrame.roundState = "finished";
                liveFrame.roundReason = "knockout";
                liveFrame.round = 1;
                Step(0);
                Assert.That(Time.timeScale, Is.EqualTo(.8f));
            }
            finally
            {
                Time.timeScale = originalScale;
                Object.DestroyImmediate(root);
            }
        }
    }
}
