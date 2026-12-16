using NUnit.Framework;
using UnityEngine;

namespace DollFight.Tests
{
    public sealed class DuelPresentationLayoutTests
    {
        [TestCase(1440, 900)]
        [TestCase(960, 640)]
        [TestCase(640, 480)]
        [TestCase(2560, 1080)]
        [TestCase(720, 1100)]
        public void ArenaFitsWithoutDistortionAndReservesControls(int width, int height)
        {
            Rect arena = DuelPresentationLayout.Arena(width, height);
            Assert.That(arena.width / arena.height, Is.EqualTo(16f / 9).Within(.00001f));
            Assert.That(arena.xMin, Is.GreaterThanOrEqualTo(-.001f));
            Assert.That(arena.yMin, Is.GreaterThanOrEqualTo(-.001f));
            Assert.That(arena.xMax, Is.LessThanOrEqualTo(width + .001f));
            Assert.That(arena.yMax, Is.LessThanOrEqualTo(height - DuelPresentationLayout.ToolbarHeight(width) + .001f));
            Rect a = DuelPresentationLayout.PlayerView(arena, 0), b = DuelPresentationLayout.PlayerView(arena, 1);
            Assert.That(a.width / a.height, Is.EqualTo(16f / 9).Within(.00001f));
            Assert.That(a.xMin, Is.GreaterThan(arena.xMin));
            Assert.That(b.xMax, Is.LessThan(arena.xMax));
            Assert.That(a.yMax, Is.LessThan(arena.yMax));
            Assert.IsFalse(a.Overlaps(b));
            Assert.That(a.width, Is.LessThan(arena.width * .25f));
        }
        [TestCase(1920, 1080)]
        [TestCase(1280, 720)]
        [TestCase(2560, 1080)]
        [TestCase(1024, 768)]
        [TestCase(640, 480)]
        [TestCase(720, 1100)]
        public void FeedsStayInOppositeBottomCornersAtCameraAspect(int width, int height)
        {
            var screen = new Rect(0, 0, width, height);
            Rect left = DuelPresentationLayout.CameraFeed(screen, 0);
            Rect right = DuelPresentationLayout.CameraFeed(screen, 1);
            Assert.That(left.size, Is.EqualTo(right.size));
            Assert.That(left.height, Is.EqualTo(.75f * left.width));
            Assert.That(left.width, Is.InRange(1f, width * .2f));
            Assert.That(left.yMin, Is.GreaterThan(height * .74f));
            Assert.That(left.yMax, Is.EqualTo(right.yMax));
            Assert.That(left.xMin, Is.InRange(1f, width * .03f));
            Assert.That(width - right.xMax, Is.EqualTo(left.xMin));
            Assert.That(height - left.yMax, Is.EqualTo(left.xMin));
            Assert.IsFalse(left.Overlaps(right));
        }

        [Test]
        public void TogglingFeedsLeavesGameViewportUnchanged()
        {
            bool previous = DuelPresentationLayout.CameraPanelVisible;
            try
            {
                var full = new Rect(0, 0, Screen.width, Screen.height);
                foreach (bool visible in new[] { false, true, false })
                {
                    DuelPresentationLayout.CameraPanelVisible = visible;
                    Assert.That(DuelPresentationLayout.GamePixels, Is.EqualTo(full));
                }
            }
            finally { DuelPresentationLayout.CameraPanelVisible = previous; }
        }

        [Test]
        public void CameraUsesItsPixelViewportAndClearsCustomProjection()
        {
            var owner = new GameObject("layout-camera");
            try
            {
                var camera = owner.AddComponent<Camera>();
                Rect pixels = new Rect(80, 140, 640, 360);
                camera.projectionMatrix = Matrix4x4.identity;
                DuelPresentationLayout.Apply(camera, pixels, 960, 640);
                Assert.That(camera.aspect, Is.EqualTo(16f / 9).Within(.00001f));
                Assert.That(camera.rect.x, Is.EqualTo(80f / 960).Within(.00001f));
                Assert.That(camera.rect.y, Is.EqualTo(140f / 640).Within(.00001f));
                Assert.That(camera.projectionMatrix, Is.Not.EqualTo(Matrix4x4.identity));
            }
            finally { Object.DestroyImmediate(owner); }
        }
    }
}
