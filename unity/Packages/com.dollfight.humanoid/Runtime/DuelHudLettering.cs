using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DollFight
{
    /// <summary>
    /// Retain the six single-line combat labels as meshes in HUD coordinates. Layer order
    /// matches DuelUiArt.GlowGradientLettering, but one shader shades all six gradient bands.
    /// No off-screen capture, readback or texture per possible health/clock value.
    /// </summary>
    sealed class DuelHudLettering
    {
        static readonly Unity.Profiling.ProfilerMarker DrawMarker = new Unity.Profiling.ProfilerMarker("DollFight.Hud.Lettering");
        public enum Slot { Title, Name1, Name2, Hp1, Hp2, Clock, Uncached }

        sealed class Entry
        {
            public readonly Mesh mesh = new Mesh { name = "Duel HUD lettering", hideFlags = HideFlags.HideAndDontSave };
            public string text;
            public Font font;
            public Vector2 extent;
            public int size;
            public TextAnchor align;
            public Color glow;
            public float radius, alpha;
            public bool bevel;
        }

        readonly Entry[] entries = new Entry[(int)Slot.Uncached];
        readonly List<Vector3> positions = new List<Vector3>(1024);
        readonly List<Vector4> uvs = new List<Vector4>(1024);
        readonly List<Color32> colors = new List<Color32>(1024);
        readonly List<int> indices = new List<int>(1536);
        static readonly int Top = Shader.PropertyToID("_Top");
        static readonly int Bottom = Shader.PropertyToID("_Bottom");
        static readonly int Atlas = Shader.PropertyToID("_MainTex");
        TextGenerator generator;
        Material material;
        CommandBuffer commands;
        bool unavailable;

        bool Initialize()
        {
            if (unavailable) return false;
            if (material != null) return true;
            var shader = Resources.Load<Shader>("DollFight/Shaders/HudLettering");
            if (shader == null || !shader.isSupported ||
                System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-dollfightLegacyHud") >= 0)
            {
                unavailable = true;
                return false;
            }
            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            commands = new CommandBuffer { name = "DollFight HUD lettering" };
            Font.textureRebuilt += Invalidate;
            return true;
        }

        void Invalidate(Font font)
        {
            foreach (var entry in entries)
                if (entry != null && entry.font == font) entry.text = null;
        }

        public bool TryDraw(Slot slot, Rect rect, string text, Font font, int size, TextAnchor align,
            Color top, Color bottom, Color glow, float radius, float alpha, bool bevel)
        {
            using var marker = DrawMarker.Auto();
            // The ordinary IMGUI path handles disabled controls, arbitrary fonts and rich content.
            if (!GUI.enabled || GUI.color != Color.white || GUI.contentColor != Color.white ||
                font == null || !font.dynamic || string.IsNullOrEmpty(text) || text.Length > 64 || !Initialize())
                return false;
            var entry = entries[(int)slot] ??= new Entry();
            if (entry.text != text || entry.font != font || entry.size != size || entry.align != align ||
                entry.extent != rect.size || entry.glow != glow || entry.radius != radius ||
                entry.alpha != alpha || entry.bevel != bevel)
            {
                if (!Rebuild(entry.mesh, text, font, size, align, rect.size, glow, radius, alpha, bevel)) return false;
                entry.text = text;
                entry.font = font;
                entry.size = size;
                entry.extent = rect.size;
                entry.align = align;
                entry.glow = glow;
                entry.radius = radius;
                entry.alpha = alpha;
                entry.bevel = bevel;
            }
            var atlas = font.material != null ? font.material.mainTexture : null;
            if (atlas == null) return false;
            material.SetTexture(Atlas, atlas);
            // Timer urgency animates the lower colour without changing any geometry.
            material.SetVector(Top, top);
            material.SetVector(Bottom, bottom);
            var transform = GUI.matrix * Matrix4x4.Translate(rect.position);
            // Draw at this point in IMGUI's paint order. DrawMeshNow with LoadPixelMatrix
            // can silently lose the glyphs in the D3D12 player with Graphics Jobs.
            commands.Clear();
            commands.SetViewProjectionMatrices(Matrix4x4.identity,
                Matrix4x4.Ortho(0, Screen.width, Screen.height, 0, -1, 1));
            commands.DrawMesh(entry.mesh, transform, material, 0, 0);
            GL.PushMatrix();
            try
            {
                Graphics.ExecuteCommandBuffer(commands);
                return true;
            }
            finally { GL.PopMatrix(); }
        }

        bool Rebuild(Mesh mesh, string text, Font font, int size, TextAnchor align, Vector2 extent,
            Color glow, float radius, float alpha, bool bevel)
        {
            foreach (char c in text)
                if (c < ' ' || c > '~' || !font.HasCharacter(c)) return false;

            var settings = new TextGenerationSettings {
                font = font, fontSize = size, fontStyle = FontStyle.Normal, color = Color.white,
                generationExtents = extent, textAnchor = align, pivot = Vector2.up,
                scaleFactor = 1, lineSpacing = 1, horizontalOverflow = HorizontalWrapMode.Overflow,
                verticalOverflow = VerticalWrapMode.Overflow
            };
            generator ??= new TextGenerator(32);
            generator.Invalidate();
            if (!generator.Populate(text, settings)) return false;
            var glyphs = generator.verts;
            if (glyphs.Count == 0 || glyphs.Count % 4 != 0) return false;
            positions.Clear();
            uvs.Clear();
            colors.Clear();
            indices.Clear();
            float height = Mathf.Min(extent.y, size * .92f);
            float start = (extent.y - height) * .5f;

            void Layer(Vector2 offset, Color32 tint, bool gradient = false)
            {
                int first = positions.Count;
                for (int i = 0; i < glyphs.Count; i++)
                {
                    var glyph = glyphs[i];
                    float y = -glyph.position.y;
                    positions.Add(new Vector3(glyph.position.x + offset.x, y + offset.y, 0));
                    uvs.Add(new Vector4(glyph.uv0.x, glyph.uv0.y, (y - start) / height, gradient ? 1 : 0));
                    colors.Add(tint);
                    if ((i & 3) != 3) continue;
                    indices.Add(first); indices.Add(first + 1); indices.Add(first + 2);
                    indices.Add(first + 2); indices.Add(first + 3); indices.Add(first);
                    first += 4;
                }
            }

            foreach (var d in DuelUiArt.Ring8) Layer(d * radius, DuelUiArt.WithAlpha(glow, alpha * .24f));
            foreach (var d in DuelUiArt.Ring4) Layer(d * (radius * .48f), DuelUiArt.WithAlpha(glow, alpha * .38f));
            Layer(new Vector2(2.5f, 3.5f), new Color(.03f, .02f, .09f, bevel ? .68f : .44f));
            if (bevel)
            {
                foreach (var d in DuelUiArt.Ring4) Layer(d * 1.8f, new Color(.22f, .12f, .04f, .88f));
                Layer(new Vector2(-1, -1.2f), new Color(1, .98f, .92f, .55f));
            }
            Layer(Vector2.zero, Color.white, true);
            mesh.Clear();
            mesh.SetVertices(positions);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            return true;
        }

        public void Dispose()
        {
            Font.textureRebuilt -= Invalidate;
            commands?.Release();
            commands = null;
            if (generator != null) ((System.IDisposable)generator).Dispose();
            generator = null;
            foreach (var entry in entries)
                if (entry != null) Release(entry.mesh);
            System.Array.Clear(entries, 0, entries.Length);
            Release(material);
            material = null;
        }

        static void Release(Object resource)
        {
            if (resource == null) return;
            if (Application.isPlaying) Object.Destroy(resource);
            else Object.DestroyImmediate(resource);
        }
    }
}
