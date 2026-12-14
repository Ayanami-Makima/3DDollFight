using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DollFight.Tests
{
    public sealed class FighterRegionTests
    {
        static void ApplySurfaces(HumanoidReplay actor, List<Material> materials) =>
            typeof(DuelFighterVisuals).GetMethod("ApplyLitSurfaces", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] {actor, materials});

        [TestCase("Darkness_Shibu.vrm", 1)]
        [TestCase("Sendagaya_Shino.vrm", 0)]
        public async Task OnlyDarknessBodyUsesTheDarkStockingMask(string file, int expected)
        {
            var root = new GameObject("VRM surface test");
            var actor = root.AddComponent<HumanoidReplay>();
            actor.externallyDriven = true;
            var materials = new List<Material>();
            try
            {
                await actor.LoadLiveAsync(Path.Combine(Application.streamingAssetsPath, "DollFight", file));
                ApplySurfaces(actor, materials);
                Assert.That(materials, Is.Not.Empty);
                var tinted = materials.FindAll(m => m.GetColor("_StockingTint").a > 0);
                Assert.That(tinted.Count, Is.EqualTo(expected));
                foreach (var m in tinted)
                {
                    Assert.That(m.name, Does.StartWith("F00_002_02_Body_00_SKIN"));
                    Assert.That(m.GetFloat("_HasRegions"), Is.Zero);
                    Assert.That(m.GetFloat("_Cutoff"), Is.Positive);
                }
            }
            finally
            {
                if (actor.Instance != null) Object.DestroyImmediate(actor.Instance.gameObject);
                Object.DestroyImmediate(root);
                foreach (var clone in materials) Object.DestroyImmediate(clone);
            }
        }

        [TestCase("DollFight/Characters/TripoB9E9")]
        [TestCase("TeamCharacter")]
        public void AtlasKeepsGarmentsSeparateFromSkinHairAndIris(string path)
        {
            var root = new GameObject("Fighter surface test");
            var materials = new List<Material>();
            var data = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            try
            {
                var model = Object.Instantiate(Resources.Load<GameObject>(path), root.transform);
                var actor = root.AddComponent<HumanoidReplay>();
                actor.existingHumanoid = model.GetComponent<Animator>();
                actor.LoadLiveAsync(null).GetAwaiter().GetResult();
                var renderer = model.GetComponentInChildren<SkinnedMeshRenderer>();
                var source = renderer.sharedMaterial;
                ApplySurfaces(actor, materials);
                var m = renderer.sharedMaterial;
                Assert.That(m, Is.Not.SameAs(source));
                Assert.That(m.mainTexture, Is.SameAs(source.mainTexture));
                Assert.That(m.GetFloat("_HasRegions"), Is.EqualTo(1f));
                Assert.That(m.GetFloat("_HairSpec"), Is.Positive);
                Assert.That(m.GetFloat("_FaceNormalBlend"), Is.Positive);
                Assert.That(m.GetFloat("_EyeGlint"), Is.Positive);
                Assert.That(m.GetColor("_StockingTint").a, Is.Positive);
                Assert.That(m.FindPass("FIGHTER_OUTLINE"), Is.GreaterThanOrEqualTo(0));
                Assert.That(ShaderUtil.ShaderHasError(m.shader), Is.False);
                string mapPath = AssetDatabase.GetAssetPath(m.GetTexture("_RegionMap"));
                var importer = (TextureImporter)AssetImporter.GetAtPath(mapPath);
                Assert.That(importer.sRGBTexture || importer.alphaIsTransparency, Is.False);
                Assert.That(data.LoadImage(File.ReadAllBytes(mapPath)), Is.True);
                int face = 0, hair = 0, iris = 0, glint = 0;
                foreach (var pixel in data.GetPixels32())
                {
                    if (pixel.r > 127) face++;
                    if (pixel.g > 127) hair++;
                    if (pixel.b > 127) iris++;
                    if (pixel.a > 76 && pixel.b > 76) glint++;
                }
                Assert.That(face, Is.GreaterThan(1000));
                Assert.That(hair, Is.GreaterThan(5000));
                Assert.That(iris, Is.InRange(20, face / 3));
                Assert.That(glint, Is.InRange(1, iris / 2));
                var mesh = renderer.sharedMesh;
                var uv = mesh.uv;
                var vertices = mesh.vertices;
                int lowerBody = 0, garment = 0, leg = 0, coated = 0, stray = 0;
                for (int i = 0; i < vertices.Length; i++)
                {
                    var p = renderer.transform.TransformPoint(vertices[i]);
                    var region = data.GetPixelBilinear(uv[i].x, uv[i].y);
                    bool stocking = region.a - region.b > .5f;
                    if ((p.y < .24f || p.y > 1.05f) && stocking) stray++;
                    if (p.y >= .70f) continue;
                    lowerBody++;
                    if (region.maxColorComponent < .1f) garment++;
                    if (p.y < .39f || Mathf.Abs(p.x) > .18f || Mathf.Abs(p.z) > .12f) continue;
                    leg++;
                    if (stocking) coated++;
                }
                Assert.That(lowerBody, Is.GreaterThan(100));
                Assert.That(garment, Is.GreaterThan(lowerBody * .96f));
                Assert.That(leg, Is.GreaterThan(100));
                Assert.That(coated, Is.GreaterThan(leg * .95f));
                Assert.That(stray, Is.LessThanOrEqualTo(2), "Only isolated UV seam samples may overlap.");
            }
            finally
            {
                Object.DestroyImmediate(data);
                Object.DestroyImmediate(root);
                foreach (var clone in materials) Object.DestroyImmediate(clone);
            }
        }
    }
}
