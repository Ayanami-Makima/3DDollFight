using System.IO;
using UnityEditor;
using UnityEngine;

namespace DollFight.Editor
{
    // Offline UV data for the two single-material FBX rigs. Positions are measured in
    // the standing prefab (metres), not the animated pose or the atlas packing.
    public static class FighterRegionBaker
    {
        const int Size = 1024;

        [MenuItem("DollFight/Art/Bake fighter regions")]
        public static void Bake()
        {
            BakeModel("DollFight/Characters/TripoB9E9", false);
            BakeModel("TeamCharacter", true);
        }

        static float Ramp(float lo, float hi, float value) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(lo, hi, value));

        // Restrict the finish to the light panels between the boot/cuff and skirt.
        // Colour separates cloth trim and trailing accessories at the same height.
        static float Stocking(Vector3 p, Color albedo, bool team)
        {
            float height = team
                ? Ramp(.315f, .344f, p.y) * (1 - Ramp(.94f, .99f, p.y))
                : Ramp(.252f, .28f, p.y) * (1 - Ramp(.82f, .86f, p.y));
            if (height <= 0 || Mathf.Abs(p.x) > .18f || p.z < -.1f || p.z > .16f) return 0;
            return height * Ramp(.80f, .86f, albedo.r) * Ramp(.65f, .75f, albedo.g) *
                Ramp(.015f, .065f, albedo.r - albedo.b) * (1 - Ramp(.10f, .15f, albedo.g - albedo.b));
        }

        // R skin softness, G hair sheen, B iris. A holds the catchlight inside
        // the iris (never above B), and the stocking mask outside it.
        static Color32 Region(Vector3 p, Color albedo, bool team)
        {
            float stocking = Stocking(p, albedo, team);
            if (p.y < (team ? 1.45f : .77f)) return new Color(0, 0, 0, stocking);
            float x = Mathf.Abs(p.x);
            float eyeY = team ? 1.646f : 1.555f;
            float dy = p.y - eyeY;
            float dz = p.z - (team ? .097f : .135f);
            float r = albedo.r, g = albedo.g, b = albedo.b;
            float hair = team
                ? Ramp(.04f, .17f, b - r) * Ramp(-.01f, .065f, g - r) *
                  Ramp(1.455f, 1.535f, p.y) * (1 - Ramp(1.77f, 1.825f, p.y)) *
                  (1 - Ramp(.176f, .215f, x)) * (1 - Ramp(.16f, .20f, Mathf.Abs(p.z)))
                : Ramp(.055f, .115f, r - b) * (1 - Ramp(.16f, .245f, r - g)) *
                  Ramp(.48f, .67f, r) * (1 - Ramp(.83f, .91f, r)) *
                  Ramp(.77f, .95f, p.y) * (1 - Ramp(.31f, .4f, x));
            float face = Ramp(-.115f, -.072f, dy) * (1 - Ramp(.035f, .081f, dy)) *
                Ramp(-.09f, -.036f, dz) * (1 - Ramp(.078f, .111f, x)) * (1 - hair);
            float eye = (1 - Ramp(.016f, .027f, Mathf.Abs(dy))) *
                (1 - Ramp(.017f, .03f, Mathf.Abs(x - .041f))) *
                (1 - Ramp(.009f, .021f, Mathf.Abs(dz))) * Ramp(.14f, .36f, b - r);
            // The highlights live on the iris in bind space, across UV seams.
            float dx = p.x - Mathf.Sign(p.x) * .040f;
            float d1 = new Vector2(dx + .005f, dy - .004f).magnitude;
            float d2 = new Vector2(dx - .007f, dy + .005f).magnitude;
            float glint = eye * (1f - Ramp(.002f, .006f, d1) + .42f * (1f - Ramp(.001f, .0035f, d2)));
            return new Color(Mathf.Max(face, eye), hair * (1 - eye), eye,
                Mathf.Max(Mathf.Min(glint, eye), stocking * (1 - hair)));
        }

        static void BakeModel(string path, bool team)
        {
            var skin = Resources.Load<GameObject>(path).GetComponentInChildren<SkinnedMeshRenderer>();
            var mesh = skin.sharedMesh;
            var vertices = mesh.vertices;
            var uv = mesh.uv;
            var indices = mesh.triangles;
            var data = new Color32[Size * Size];
            var written = new byte[data.Length];
            var source = new Texture2D(2, 2, TextureFormat.RGB24, false, true);
            var atlas = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
            string file = "Assets/Resources/DollFight/Characters/" + skin.sharedMaterial.name + "Regions.png";
            try
            {
                string albedo = AssetDatabase.GetAssetPath(skin.sharedMaterial.mainTexture);
                if (!source.LoadImage(File.ReadAllBytes(albedo)))
                    throw new InvalidDataException("Cannot read " + albedo);
                for (int i = 0; i < vertices.Length; i++)
                {
                    vertices[i] = skin.transform.TransformPoint(vertices[i]);
                    uv[i] = uv[i] * Size - Vector2.one * .5f;
                }
                for (int i = 0; i < indices.Length; i += 3)
                {
                    int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                    Vector2 start = uv[a], ab = uv[b] - start, ac = uv[c] - start;
                    float area = ab.x * ac.y - ab.y * ac.x;
                    if (Mathf.Abs(area) < .00001f) continue;
                    Vector2 min = Vector2.Max(Vector2.zero, Vector2.Min(start, Vector2.Min(uv[b], uv[c])));
                    Vector2 max = Vector2.Min(Vector2.one * (Size - 1), Vector2.Max(start, Vector2.Max(uv[b], uv[c])));
                    for (int y = Mathf.CeilToInt(min.y); y <= max.y; y++)
                    for (int x = Mathf.CeilToInt(min.x); x <= max.x; x++)
                    {
                        Vector2 distance = new Vector2(x, y) - start;
                        float wb = (distance.x * ac.y - distance.y * ac.x) / area;
                        float wc = (ab.x * distance.y - ab.y * distance.x) / area;
                        if (wb < 0 || wc < 0 || wb + wc > 1) continue;
                        var p = vertices[a] * (1 - wb - wc) + vertices[b] * wb + vertices[c] * wc;
                        written[y * Size + x] = 1;
                        if (p.y < (team ? .315f : .252f)) continue;
                        var sample = source.GetPixelBilinear((x + .5f) / Size, (y + .5f) / Size);
                        data[y * Size + x] = Region(p, sample, team);
                    }
                }
                // Dilate two texels into empty UV space for bilinear filtering and mipmaps.
                for (byte pass = 1; pass <= 2; pass++)
                for (int y = 1; y < Size - 1; y++)
                for (int x = 1; x < Size - 1; x++)
                {
                    int index = y * Size + x;
                    if (written[index] != 0) continue;
                    int src = written[index - 1] == pass ? index - 1 : written[index + 1] == pass ? index + 1 :
                        written[index - Size] == pass ? index - Size : written[index + Size] == pass ? index + Size : -1;
                    if (src < 0) continue;
                    written[index] = (byte)(pass + 1);
                    data[index] = data[src];
                }
                atlas.SetPixels32(data);
                atlas.Apply();
                File.WriteAllBytes(file, atlas.EncodeToPNG());
            }
            finally
            {
                Object.DestroyImmediate(source);
                Object.DestroyImmediate(atlas);
            }
            AssetDatabase.ImportAsset(file, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(file);
            importer.sRGBTexture = false;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }
    }
}
