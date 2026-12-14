using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace AstraUnity.Editor
{
    public sealed class AstraCameraPitchTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        GameObject station;
        AstraLivePlayer live;

        [SetUp]
        public void SetUp()
        {
            station = new GameObject("Offline pitch calibration");
            station.SetActive(false);
            live = station.AddComponent<AstraLivePlayer>();
            live.receiver = station.AddComponent<AstraSkeletonReceiver>();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(station);

        static SkeletonBody Body(float pitch, float lean = 0f, bool feet = true, bool knees = true)
        {
            var body = new SkeletonBody { id = 1, status = 2, joints = new SkeletonJoint[19] };
            for (int i = 0; i < body.joints.Length; i++)
                body.joints[i] = new SkeletonJoint { type = i, orientation = new float[9] };
            var tilt = Quaternion.AngleAxis(pitch, Vector3.right);
            var spine = Quaternion.AngleAxis(-lean, Vector3.right) * Vector3.up;
            void Set(JointType type, Vector3 relative)
            {
                var joint = body.Joint(type);
                joint.status = 2;
                joint.position = 2000f * Vector3.forward + tilt * relative;
            }
            Set(JointType.BaseSpine, Vector3.zero);
            Set(JointType.MidSpine, 250f * spine);
            Set(JointType.ShoulderSpine, 480f * spine);
            if (knees)
            {
                Set(JointType.LeftKnee, new Vector3(-130f, -450f, 0f));
                Set(JointType.RightKnee, new Vector3(130f, -450f, 0f));
            }
            if (feet)
            {
                Set(JointType.LeftFoot, new Vector3(-130f, -900f, 180f));
                Set(JointType.RightFoot, new Vector3(130f, -900f, -180f));
            }
            return body;
        }

        float Estimate(SkeletonBody body, Vector3 right, bool tPose = false) =>
            Mathf.Rad2Deg * (float)typeof(AstraLivePlayer).GetMethod("EstimateCameraPitchRadians", Private)
                .Invoke(live, new object[] { body, right, tPose });

        [TestCase(false, 0f)]
        [TestCase(false, 24f)]
        [TestCase(true, -14f)]
        public void StaggeredFeetLimitGuardLeanDuringCalibration(bool tPose, float pitch)
        {
            var body = Body(pitch, lean: 22f, knees: false);
            Assert.That(Estimate(body, Vector3.right, tPose), Is.EqualTo(pitch).Within(2.01f));
        }

        [Test]
        public void CroppedFeetUseKneesAndARaisedFootCannotSetTheZero()
        {
            var cropped = Body(15f, lean: 12f, feet: false);
            Assert.That(Estimate(cropped, Vector3.right), Is.EqualTo(15f).Within(4f));
            var raised = Body(0f);
            raised.Joint(JointType.LeftFoot).position += new Vector3(0f, 260f, -360f);
            Assert.That(Estimate(raised, Vector3.right), Is.EqualTo(0f).Within(.01f));
        }

        [TestCase(24f, 0f, 24f)]
        [TestCase(-10f, 3f, -7f)]
        [TestCase(25f, 6f, 27f)]
        [TestCase(-32f, 0f, -27f)]
        public void StandingBindAcceptsInferredSpineAndAppliesTrim(float pitch, float trim, float expected)
        {
            var body = Body(pitch, feet: false, knees: false);
            body.Joint(JointType.BaseSpine).status = body.Joint(JointType.ShoulderSpine).status = 1;
            live.cameraPitchOffsetDegrees = trim;
            Assert.That(Estimate(body, Vector3.right), Is.EqualTo(expected).Within(.01f));
        }

        [Test]
        public void StandingBindUsesFilteredSpineWhenTheLastInferredPointJumps()
        {
            for (int i = 0; i < 8; i++)
            {
                var body = Body(22f, feet: false, knees: false);
                if (i == 7)
                {
                    var shoulder = body.Joint(JointType.ShoulderSpine);
                    shoulder.status = 1;
                    shoulder.position.z -= 300f;
                }
                var frame = new SkeletonFrame { version = 1, units = "mm", session = "pitch",
                    sequence = i, timestampMs = 33 * i, bodies = new[] { body } };
                Assert.That(live.receiver.IngestFrame(frame, System.Diagnostics.Stopwatch.GetTimestamp()), Is.True);
            }
            Assert.That(Estimate(live.receiver.LatestFrame.bodies[0], Vector3.right), Is.EqualTo(22f).Within(1f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ChangingShoulderHeadingKeepsCameraVertical(bool mirror)
        {
            live.receiver.mirrorX = mirror;
            var body = Body(20f);
            var heading = Quaternion.Euler(0f, 47f, 0f) * (mirror ? Vector3.left : Vector3.right);
            float pitch = Estimate(body, heading);
            foreach (var right in new[] { heading, mirror ? Vector3.left : Vector3.right })
            {
                typeof(AstraLivePlayer).GetMethod("RebuildSourceBasis", Private)
                    .Invoke(live, new object[] { right, pitch * Mathf.Deg2Rad });
                var vertical = Quaternion.AngleAxis(20f, Vector3.right) * Vector3.up;
                var mapped = (Vector3)typeof(AstraLivePlayer).GetMethod("ToStation", Private)
                    .Invoke(live, new object[] { vertical });
                Assert.That(Vector3.Distance(mapped, Vector3.up), Is.LessThan(1e-5f));
                var axis = (Vector3)typeof(AstraLivePlayer).GetField("sourceRight", Private).GetValue(live);
                axis.y = 0f;
                Assert.That(Vector3.Distance(axis.normalized, right), Is.LessThan(1e-5f));
            }
        }
    }
}
