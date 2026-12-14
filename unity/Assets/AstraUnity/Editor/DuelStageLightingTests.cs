using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DollFight;
using GaussianSplatting.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AstraUnity.Editor
{
    public sealed class DuelStageLightingTests
    {
        [UnityTest]
        public IEnumerator SwitchingStagesReplacesTheLightRigAndRestoresTheOpeningLook()
        {
            yield return new EnterPlayMode();
            SceneManager.LoadScene("DollFight");
            yield return WaitForStage(null, "underground");
            var demo = Object.FindFirstObjectByType<DollFightDemo>();
            var players = demo.CharacterIds;
            var opening = CheckLighting(demo);
            var fogColors = new HashSet<Color32> { RenderSettings.fogColor };

            foreach (string id in new[] { "saint-maurice", "cloud", "dohyo", "orrery", "underground" })
            {
                // A missing optional scan logs once in OnEnable before the authored set is built.
                if (id == "saint-maurice") ExpectMissingScan("Environments/SaintMaurice/church.spz");
                if (id == "cloud") ExpectMissingScan("Environments/Cloud/cloud.spz");
                var previousSun = RenderSettings.sun;
                demo.StartMatch(players[0], players[1], id);
                yield return WaitForStage(demo, id);
                demo = Object.FindFirstObjectByType<DollFightDemo>();
                Assert.That(previousSun == null, Is.True, $"{id} retained the previous key light");
                var lighting = CheckLighting(demo);
                if (id == "underground") Assert.That(lighting, Is.EqualTo(opening));
                else Assert.That(fogColors.Add(RenderSettings.fogColor), Is.True, $"{id} reused another stage's fog");
            }
        }

        static void ExpectMissingScan(string path)
        {
            if (!File.Exists(GaussianSplatReader.ResolvePath(Application.streamingAssetsPath, path)))
                LogAssert.Expect(LogType.Error, new Regex($"^Cannot load splats '{Regex.Escape(path)}':"));
        }

        static IEnumerator WaitForStage(DollFightDemo previous, string id)
        {
            float deadline = Time.realtimeSinceStartup + 45f;
            while (Time.realtimeSinceStartup < deadline)
            {
                var demo = Object.FindFirstObjectByType<DollFightDemo>();
                if (demo != null && demo != previous && demo.Ready && demo.EnvironmentReady && !demo.IntroLocked)
                {
                    Assert.That(demo.SelectedStageId, Is.EqualTo(id));
                    demo.playing = false;
                    yield return null; // Let camera framing and both fighter lights update.
                    yield break;
                }
                yield return null;
            }
            Assert.Fail($"Stage {id} did not initialize");
        }

        static (Color key, float intensity, Color fog, Vector3 rim) CheckLighting(DollFightDemo demo)
        {
            string id = demo.SelectedStageId;
            Assert.That(demo.MainCamera != null && demo.MainCamera.isActiveAndEnabled, Is.True, id);
            var sun = RenderSettings.sun;
            Assert.That(sun != null && sun.isActiveAndEnabled && sun.intensity > 0, Is.True, id);
            Assert.That(sun.type, Is.EqualTo(LightType.Directional), id);
            Vector3 view = Vector3.ProjectOnPlane(demo.MainCamera.transform.forward, Vector3.up).normalized;
            Vector3 rim = Shader.GetGlobalVector("_DuelRimDir");
            // The sun's forward vector follows its rays. The shader points toward the rim source.
            Assert.That(Vector3.Dot(view, sun.transform.forward), Is.Positive, $"{id} key behind fighters");
            Assert.That(Vector3.Dot(view, rim), Is.Positive, $"{id} rim in front of fighters");

            Assert.That(RenderSettings.fog && RenderSettings.fogDensity > 0, Is.True, id);
            Assert.That(RenderSettings.ambientMode, Is.EqualTo(AmbientMode.Trilight), id);
            var ambient = new[] { RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor };
            Assert.That(ambient, Is.Unique, id);
            Assert.That(ambient.All(color => color.maxColorComponent > 0), Is.True, id);

            var lights = demo.GetComponentsInChildren<Light>()
                .Where(light => light.enabled && light.type == LightType.Directional && light.intensity > 0).ToArray();
            Assert.That(lights.Count(light => Vector3.Dot(-light.transform.forward, rim) > .999f), Is.EqualTo(1), id);
            for (int player = 0; player < 2; player++)
            {
                int mask = (1 << (8 + 2 * player)) | demo.PlayerBodyCamera(player).cullingMask;
                Assert.That(lights.Count(light => light.cullingMask == mask), Is.EqualTo(1), $"{id} P{player + 1} fill");
            }
            return (sun.color, sun.intensity, RenderSettings.fogColor, rim);
        }

        [UnityTearDown]
        public IEnumerator LeavePlayMode()
        {
            if (Application.isPlaying) yield return new ExitPlayMode();
        }
    }
}
