using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace DollFight
{
    // Skill lighting, sound and particles are overlaid on the match's existing world.
    sealed partial class DuelUltimateStage : IDisposable
    {
        const int Layer = 26;
        const int FighterLayers = (1 << 8) | (1 << 10) | (1 << 12) | (1 << 13);
        static readonly int Theme = Shader.PropertyToID("_Theme");
        static readonly int Lamp = Shader.PropertyToID("_Lamp");
        static readonly int Pulse = Shader.PropertyToID("_Pulse"), FogTint = Shader.PropertyToID("_FogTint");
        static readonly int DstBlend = Shader.PropertyToID("_DstBlend");
        static readonly int Age = Shader.PropertyToID("_Age");
        static readonly int Accent = Shader.PropertyToID("_Accent");
        static readonly Color Slate = new Color(.14f, .23f, .30f);
        static readonly Color Dust = new Color(.48f, .39f, .30f);

        readonly GameObject root;
        readonly Material rock, ion, mist;
        readonly Batch fragments, lightStreaks, haze;
        readonly EffectUpload<Batch.Face> faceStream;
        static readonly Unity.Profiling.ProfilerMarker UploadMarker = new Unity.Profiling.ProfilerMarker("DollFight.Ultimate.Upload");
        readonly AudioClip[] tracks;
        readonly AudioSource audio;
        readonly Light rim;
        readonly Vector3[] rockCorners = new Vector3[10];
        Vector3 billboardRight, billboardUp, viewForward, viewPosition;
        Camera camera;
        int oldMask, attacker;
        CharacterUltimate art;
        bool StoneCourt => art.Style == DuelUltimateStyle.Stone;
        Vector3 origin, facing, impact, stomp;
        float hitAt;
        bool hit, stepped, audioPaused, alternateCut;
        public bool Active => camera != null;

        public DuelUltimateStage(Transform parent)
        {
            var groundShader = Resources.Load<Shader>("DollFight/Shaders/UltimateGround");
            var atmosphere = Resources.Load<Shader>("DollFight/Shaders/UltimateAtmosphere");
            if (groundShader == null || atmosphere == null || !groundShader.isSupported || !atmosphere.isSupported)
                return;
            root = new GameObject("Duel ultimate set") { layer = Layer };
            root.transform.SetParent(parent, false);
            rock = new Material(groundShader);
            AssignSurface(rock, "crag");
            ion = new Material(atmosphere);
            mist = new Material(atmosphere) { renderQueue = 3010 };
            var sparks = Resources.Load<Texture2D>("DollFight/UltimateMaterials/performance-sparks");
            ion.SetTexture("_ImpactMap", sparks);
            mist.SetTexture("_ImpactMap", sparks);
            mist.SetFloat(DstBlend, (float)BlendMode.OneMinusSrcAlpha);
            bool buffered = SystemInfo.graphicsShaderLevel >= 45 && SystemInfo.supportsComputeShaders &&
                SystemInfo.maxComputeBufferInputsVertex > 0 &&
                Array.IndexOf(Environment.GetCommandLineArgs(), "-dollfightCpuUltimate") < 0;
            const int stoneVertices = 2400, streakVertices = 1800, mistVertices = 384;
            if (buffered)
            {
                int capacity = Batch.Capacity(stoneVertices, true) + Batch.Capacity(streakVertices, false)
                    + Batch.Capacity(mistVertices, false);
                try { faceStream = new EffectUpload<Batch.Face>(capacity); }
                catch (Exception e) { Debug.LogWarning("Using CPU ultimate geometry: " + e.Message); }
            }
            fragments = new Batch(root.transform, "Thrown rock fragments", rock, stoneVertices, 2400, true, faceStream);
            lightStreaks = new Batch(root.transform, "Embers and light ribbons", ion, streakVertices, 2700, false, faceStream);
            haze = new Batch(root.transform, "Fog and dust", mist, mistVertices, 720, false, faceStream);
            var key = new GameObject("Ultimate edge light") { layer = Layer };
            key.transform.SetParent(root.transform, false);
            rim = key.AddComponent<Light>();
            rim.type = LightType.Point;
            rim.range = 4.9f;
            rim.cullingMask = FighterLayers;
            rim.shadows = LightShadows.None;
            audio = root.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 0;
            tracks = new[]
            {
                Resources.Load<AudioClip>("DollFight/Audio/ultimate-ember"),
                Resources.Load<AudioClip>("DollFight/Audio/ultimate-stone")
            };
            root.SetActive(false);
        }

        public void Begin(Camera view, HumanoidReplay[] actors, CharacterUltimate ultimate,
            int player, Vector3 center, Vector3 direction, float impactAt, DuelFeedback settings, bool alternate = false)
        {
            if (root == null) return;
            End();
            art = ultimate;
            alternateCut = alternate;
            attacker = player;
            facing = direction;
            hitAt = impactAt;
            hit = stepped = audioPaused = false;
            float floorY = Mathf.Min(LowestSole(actors[0]), LowestSole(actors[1]));
            origin = new Vector3(center.x, floorY - .008f, center.z);
            root.transform.SetPositionAndRotation(origin, Quaternion.identity);
            camera = view;
            oldMask = view.cullingMask;
            SetOpponentVisible(true);
            bool ember = !StoneCourt;
            var fog = ember ? new Color(.022f, .033f, .056f) : new Color(.036f, .062f, .086f);
            rock.SetColor(Accent, art.color);
            rock.SetColor(FogTint, fog);
            rock.SetFloat(Theme, ember ? 0 : 1);
            rock.SetFloat("_CutB", alternate ? (ember ? 3 : 2) : 0);
            rim.color = art.PerformanceLightColor;
            ResetTrails();
            fragments.Begin();
            fragments.Upload();
            root.SetActive(true);
            audio.clip = alternate ? Resources.Load<AudioClip>("DollFight/Audio/performance-" +
                art.PerformanceId) : tracks[StoneCourt ? 1 : 0];
            audio.priority = 24;
            audio.dopplerLevel = 0;
            if (audio.clip != null) audio.clip.LoadAudioData();
            SyncAudio(true, settings);
            if (audio.clip != null) audio.Play();
        }

        public void RecordImpact(Vector3 point)
        {
            impact = point - origin;
            hit = true;
        }

        public void SyncAudio(bool playing, DuelFeedback settings)
        {
            if (!Active) return;
            audio.mute = !settings.soundEnabled;
            audio.volume = Mathf.Clamp01(settings.volume * DuelFeedback.SkillGain);
            if (audioPaused == !playing) return;
            audioPaused = !playing;
            if (audioPaused) audio.Pause(); else audio.UnPause();
        }

        public void FollowScore(float age)
        {
            if (!Active || !alternateCut || audioPaused || !audio.isPlaying || audio.clip == null) return;
            int wanted = Mathf.Clamp(Mathf.RoundToInt(age * audio.clip.frequency),0,audio.clip.samples - 1);
            if (Mathf.Abs(audio.timeSamples - wanted) > audio.clip.frequency * .10f) audio.timeSamples = wanted;
        }

        public void Draw(float age, HumanoidReplay[] actors, DuelSkillAnimation motion)
        {
            if (!Active) return;
            // Every effect in this draw uses the same camera pose, including the trail loops.
            var view = camera.transform;
            billboardRight = view.right;
            billboardUp = view.up;
            viewForward = view.forward;
            viewPosition = view.position;
            bool ember = !StoneCourt;
            var actor = actors[attacker].Bones;
            var other = actors[1 - attacker].Bones;
            Vector3 source = actor[0].position - origin;
            Vector3 target = other[0].position - origin;
            float after = age - hitAt;
            float accent = hit ? Mathf.Exp(-Mathf.Max(0, after) * 5.3f) : .20f + .18f * Mathf.Sin(age * 4);
            ion.SetFloat(Age, age);
            rim.transform.localPosition = (hit ? impact : (source + target) * .50f) +
                Vector3.up * .50f - viewForward * 1.30f;
            rim.intensity = ember ? .6f + 2.7f * accent : .44f + 2.0f * accent;
            rock.SetVector(Lamp, new Vector3(0, 3.8f, 0) - viewForward * 1.18f);
            rock.SetFloat(Pulse, accent * .63f);

            lightStreaks.Begin();
            fragments.Begin();
            haze.Begin();
            if (alternateCut)
            {
                if (art.Style == DuelUltimateStyle.Gale || art.Style == DuelUltimateStyle.Frost)
                    DrawGaleFrost(age, actor, other, motion);
                else
                    DrawAlternateSet(ember, age, actor, other, motion);
            }
            else if (ember)
            {
                DrawEmberBackdrop(age);
                DrawEmberArcs(source, actor[7].position - origin, actor[10].position - origin, age);
                if (hit) DrawEmberBurst(after);
            }
            else
            {
                DrawStoneBackdrop(age);
                if (!stepped && age >= DuelSkillAnimation.StoneStomp)
                {
                    stomp = actor[13].position - origin;
                    stomp.y = .03f;
                    stepped = true;
                }
                if (stepped) DrawStoneBurst(stomp, age - DuelSkillAnimation.StoneStomp, 13, .57f, 77);
                if (hit) DrawStoneBurst(new Vector3(impact.x, .04f, impact.z), after, 38, 1.15f, 101);
            }
            using (UploadMarker.Auto())
            {
                lightStreaks.Upload();
                fragments.Upload();
                haze.Upload();
                faceStream?.Commit();
            }
        }

        void DrawEmberBackdrop(float time)
        {
            for (int i = 0; i < 74; i++)
            {
                float p = Noise(i + 11), a = Noise(i + 71) * 6.28318f;
                float height = Mathf.Repeat(Noise(i + 4) * 4.2f + time * (.28f + p * .71f), 4.2f);
                Vector3 position = Polar(a + time * .04f) * (2.05f + Noise(i + 7) * 4.7f) +
                    Vector3.up * height;
                float fade = Mathf.Sin(Mathf.PI * height / 4.2f);
                Billboard(lightStreaks, position, .017f + p * .027f, .027f + p * .11f,
                    Tint(Color.Lerp(art.color, art.highlight, p), fade * (.19f + .70f * p)));
            }
            for (int i = 0; i < 6; i++)
            {
                Vector3 point = Polar(i * Mathf.PI / 3 + time * .03f) * 4.0f + Vector3.up * .88f;
                Billboard(lightStreaks, point, 2.3f, 1.34f, Tint(art.color, .032f));
            }
        }

        void DrawEmberArcs(Vector3 source, Vector3 leftHand, Vector3 rightHand, float age)
        {
            float glow = Ramp(.19f, .86f, age) * (1 - Ramp(hitAt + .04f, hitAt + .50f, age));
            if (glow <= .001f) return;
            for (int strand = 0; strand < 3; strand++)
            {
                Vector3 from = default, oldSide = default;
                for (int i = 0; i <= 27; i++)
                {
                    float u = i / 27f;
                    float a = age * 4.2f + strand * 2.0944f + u * 2.72f;
                    float r = .50f + .42f * u + .20f * Mathf.Sin(age * 2.1f + strand);
                    Vector3 point = source + Polar(a) * r + Vector3.up * (u * .71f - .65f + .19f * Mathf.Sin(a));
                    Vector3 hand = strand == 0 ? leftHand : rightHand;
                    point = Vector3.Lerp(point, hand, Mathf.Pow(u, 3) * (strand < 2 ? .83f : .49f));
                    Vector3 side = Vector3.Cross(Polar(a + Mathf.PI * .5f) + .37f * Vector3.up,
                        (viewPosition - origin - point).normalized).normalized;
                    // Sin(PI) can round just below zero at the last vertex.
                    float envelope = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(u * Mathf.PI)), .70f);
                    side *= (.065f + .085f * u) * envelope;
                    if (i > 0)
                    {
                        Color color = Tint(Color.Lerp(art.color, art.highlight, u * .82f), glow * (.26f + .57f * envelope));
                        lightStreaks.Quad(from - oldSide * 2.3f, from + oldSide * 2.3f, point + side * 2.3f, point - side * 2.3f,
                            Tint(art.color, glow * envelope * .22f), 2);
                        lightStreaks.Quad(from - oldSide, from + oldSide, point + side, point - side, color, 2);
                    }
                    from = point;
                    oldSide = side;
                }
            }
        }

        void DrawEmberBurst(float age)
        {
            if (age < 0 || age > 1.18f) return;
            float glow = Mathf.Exp(-age * 5.8f);
            Vector3 basePoint = new Vector3(impact.x, .06f, impact.z);
            float column = Ramp(0, .075f, age) * (1 - Ramp(.23f, .70f, age));
            Vector3 columnBase = basePoint + viewForward * .23f;
            for (int i = 0; i < 11; i++)
            {
                float spread = Noise(i + 4), height = (1.47f + 1.24f * spread) * Mathf.Lerp(.56f, 1, Ramp(0, .15f, age));
                Vector3 flame = columnBase + Polar(i * 2.40f + age * 1.6f) *
                    (.08f + spread * .39f + .18f * age) + Vector3.up * (height * .51f);
                Color hue = Color.Lerp(art.color, art.highlight, i / 12f);
                Billboard(lightStreaks, flame, .55f + spread * .73f, height, Tint(hue, column * (.22f + .22f * spread)), 4);
            }
            float flare = Ramp(.025f, .12f, age) * (1 - Ramp(.29f, .79f, age));
            for (int i = 0; i < 5; i++)
            {
                Vector3 flame = columnBase + facing * (.12f + age * .58f) +
                    Polar(i * 2.399f + age * 2.8f) * (.34f + .60f * age) +
                    Vector3.up * (1.06f + i * .22f + age * 1.22f);
                Billboard(lightStreaks, flame, .76f + .39f * age, 1.85f, Tint(i % 2 == 0 ? art.color : art.highlight, .44f * flare), 4);
            }
            Billboard(lightStreaks, basePoint + Vector3.up * .68f, 1.28f, 1.65f,
                Tint(Color.Lerp(art.highlight, Color.white, .35f), .79f * Mathf.Exp(-18 * age)));
            for (int i = 0; i < 82; i++)
            {
                float p = Noise(i + 67), q = Noise(i + 109);
                float a = p * 6.28318f + age * (1.8f + 2.4f * q);
                float radius = .08f + age * (.31f + 1.47f * p);
                float h = .14f + q * .47f + age * (.91f + 3.65f * q);
                Vector3 position = basePoint + Polar(a) * radius + Vector3.up * h + facing * (.39f * age);
                float fade = (1 - Ramp(.58f + p * .20f, 1.18f, age)) * (1 - q * .4f);
                Color hue = Color.Lerp(art.color, art.highlight, .23f + q * .71f);
                float width = .023f + .102f * p * glow;
                Billboard(lightStreaks, position, width, width * (1.9f + q * 3.1f), Tint(hue, fade * .90f));
            }
        }

        void DrawStoneBackdrop(float time)
        {
            for (int i = 0; i < 19; i++)
            {
                float a = Noise(i + 30) * 6.28318f + time * .06f;
                Vector3 point = Polar(a) * (2.5f + Noise(i + 165) * 4.9f);
                point.y = .36f + Noise(i + 11) * .69f;
                Billboard(haze, point, 2.8f, .42f + Noise(i + 2) * .52f, Tint(new Color(.12f, .24f, .31f), .18f));
            }
        }

        void DrawStoneBurst(Vector3 site, float age, int amount, float strength, int seed)
        {
            if (age < 0 || age > 1.15f) return;
            for (int i = 0; i < amount; i++)
            {
                float p = Noise(i + seed), q = Noise(i + seed + 77);
                Vector3 axis = Polar(p * 6.28318f);
                float lift = age * (1.13f + q * 2.58f) * strength - 4.3f * age * age;
                float travel = .13f + strength * (.43f + p * 2.16f) * age;
                float size = (.047f + q * .079f) * strength * (1 - Ramp(.48f, 1.10f, age));
                if (size <= .004f) continue;
                Vector3 center = site + axis * travel + Vector3.up * Mathf.Max(size * .45f, lift);
                if (alternateCut)
                {
                    float depth = Vector3.Dot(origin+center-viewPosition,viewForward);
                    size *= Mathf.SmoothStep(0,1,Mathf.InverseLerp(.50f,1.33f,depth));
                    if(size<.004f) continue;
                }
                Stone(fragments, center, new Vector3(size * 1.18f, size, size * .63f),
                    Quaternion.Euler(130 * age + p * 120, i * 29 + age * 299, age * 490 * q),
                    Color.Lerp(Slate, Dust, .28f + .47f * q), i + seed);
            }
            for (int i = 0; i < 22; i++)
            {
                float a = Noise(i + seed + 9) * 6.28318f;
                float p = Noise(i + seed + 53);
                Vector3 point = site + Polar(a) * (age * (1.05f + p * 1.03f) * strength) +
                    Vector3.up * (.10f + age * (.37f + p * .42f)) * strength;
                Billboard(haze, point, (.30f + age * 1.18f) * strength, (.19f + age * .61f) * strength,
                    Tint(Dust, (.21f + p * .14f) * (1 - Ramp(.13f, 1.14f, age))));
            }
            if (strength > 1)
            {
                Billboard(lightStreaks, site + Vector3.up * .28f, .92f, .65f, Tint(art.highlight, .6f * Mathf.Exp(-age * 21)));
            }
        }

        void Stone(Batch batch, Vector3 center, Vector3 size, Quaternion rotation, Color color, int seed)
        {
            for (int i = 0; i < 5; i++)
            {
                Vector3 dir = Polar(i * 6.28318f / 5);
                float r = .78f + .36f * Noise(seed + i);
                rockCorners[i] = center + rotation * Vector3.Scale(dir * r + Vector3.down * (.58f + Noise(i + seed + 7) * .35f), size);
                rockCorners[i + 5] = center + rotation * Vector3.Scale(dir * (r * .71f) + Vector3.up * (.53f + Noise(i + seed + 23) * .4f), size);
            }
            Vector3 top = center + rotation * Vector3.up * (size.y * .75f);
            for (int i = 0; i < 5; i++)
            {
                int j = (i + 1) % 5;
                Color shade = color * (.71f + .30f * Noise(i + seed + 36));
                batch.Quad(rockCorners[i], rockCorners[j], rockCorners[j + 5], rockCorners[i + 5], shade);
                batch.Triangle(rockCorners[i + 5], rockCorners[j + 5], top, color * (1.11f + .15f * Noise(i + seed)));
            }
        }

        void Billboard(Batch batch, Vector3 point, float width, float height, Color tint, float shape = 0)
        {
            Vector3 horizontal = billboardRight * (width * .5f);
            Vector3 vertical = billboardUp * (height * .5f);
            batch.Quad(point - horizontal - vertical, point + horizontal - vertical,
                point + horizontal + vertical, point - horizontal + vertical, tint, shape);
        }

        public void End()
        {
            if (camera != null) camera.cullingMask = oldMask;
            camera = null;
            if (audio != null) audio.Stop();
            if (root != null) root.SetActive(false);
        }

        public void Dispose()
        {
            End();
            if (root == null) return;
            foreach (var item in new[] { fragments, lightStreaks, haze }) item.Dispose();
            faceStream?.Dispose();
            foreach (var item in new[] { rock, ion, mist }) UnityEngine.Object.Destroy(item);
            UnityEngine.Object.Destroy(root);
        }

        static float LowestSole(HumanoidReplay actor) => actor.SoleContact?.LowestSole() ?? 0;
        static Vector3 Polar(float angle) => new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
        static float Noise(int seed) => Mathf.Repeat(Mathf.Sin(seed * 141.87f + 9.21f) * 29274.08f, 1);
        static float Ramp(float start, float end, float value) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, value));
        static Color Tint(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);

        sealed class Batch : IDisposable
        {
            static readonly int FaceBuffer = Shader.PropertyToID("_UltimateFaces");
            static readonly int FaceStart = Shader.PropertyToID("_UltimateFaceStart");
            // The ground shader reads up to four corners. Atmosphere also draws a centre
            // and nine rim vertices. Indices skip unused slots, preserving blend order.
            const int GroundStride = 4, AtmosphereStride = 10;
            const int TriangleSize = 3, QuadSize = 4, PuffSize = 10;
            static readonly Vector2[] puffRim = MakePuffRim();
            static readonly Bounds stageBounds = new Bounds(Vector3.zero, new Vector3(40,21,40));
            const MeshUpdateFlags uploadFlags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;

            // Five full-precision float4s, matching UltimateFaces.cginc. Store the
            // shape offset and flat normal in the spare lanes of the four corners.
            [StructLayout(LayoutKind.Sequential)]
            public struct Face
            {
                public Vector4 a, b, c, d;
                public Color color;
            }

            [StructLayout(LayoutKind.Sequential)]
            struct Vertex
            {
                public Vector3 position, normal;
                public Color color;
                public Vector2 uv;
            }

            readonly Mesh mesh;
            readonly Material material;
            readonly bool ground;
            readonly int vertexLimit, stride;
            readonly Face[] faces;
            readonly Vertex[] fallback;
            readonly ushort[] indices;
            readonly byte[] topology;
            readonly EffectUpload<Face> stream;
            GraphicsBuffer boundBuffer;
            int faceStart = -1;
            int vertexCount, indexCount, faceCount, cachedFaces, drawnVertices, drawnIndices;
            bool topologyChanged;

            public static int Capacity(int vertexLimit, bool ground) => vertexLimit / (ground ? TriangleSize : QuadSize);

            public Batch(Transform parent, string name, Material material, int vertexLimit, int indexLimit,
                bool ground, EffectUpload<Face> stream)
            {
                this.material = material;
                this.stream = stream;
                this.ground = ground;
                this.vertexLimit = vertexLimit;
                stride = ground ? GroundStride : AtmosphereStride;
                int capacity = Capacity(vertexLimit, ground);
                topology = new byte[capacity];
                indices = new ushort[indexLimit];
                if (stream != null) faces = new Face[capacity];
                else fallback = new Vertex[vertexLimit];
                mesh = new Mesh { name = name };
                mesh.MarkDynamic();
                // Prepare the mesh while setting up the stage, before the first cinematic hit.
                Allocate();
                var item = new GameObject(name) { layer = Layer };
                item.transform.SetParent(parent, false);
                item.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = item.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            public void Begin() { vertexCount = indexCount = faceCount = 0; }

            static Vector2[] MakePuffRim()
            {
                var rim = new Vector2[PuffSize - 1];
                for (int i = 0; i < rim.Length; i++)
                {
                    float angle = i * (2 * Mathf.PI / rim.Length);
                    rim[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                }
                return rim;
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color tint, float u = 0)
                => Emit(QuadSize, a, b, c, d, tint, u);

            public void SoftPuff(Vector3 center, Vector3 horizontal, Vector3 vertical, Color tint)
                => Emit(PuffSize, center, horizontal, vertical, default, tint, -1);

            public void Triangle(Vector3 a, Vector3 b, Vector3 c, Color tint)
                => Emit(TriangleSize, a, b, c, default, tint, 0);

            void Emit(byte size, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color tint, float u)
            {
                int elements = size == QuadSize ? 6 : size == TriangleSize ? 3 : puffRim.Length * 3;
                // Capacity is measured in actual vertices, not padded GPU slots.
                if (vertexCount + size > vertexLimit || indexCount + elements > indices.Length) return;
                if (faceCount >= cachedFaces || topology[faceCount] != size)
                {
                    // Only the prefix up to this face remains reusable after a layout change.
                    topology[faceCount] = size;
                    cachedFaces = faceCount + 1;
                    topologyChanged = true;
                    WriteIndices(size, faces != null ? faceCount * stride : vertexCount);
                }
                Vector3 normal = ground ? Vector3.Cross(b - a, c - a).normalized : default;
                if (faces != null)
                {
                    faces[faceCount] = new Face {
                        a = new Vector4(a.x, a.y, a.z, u),
                        b = new Vector4(b.x, b.y, b.z, normal.x),
                        c = new Vector4(c.x, c.y, c.z, normal.y),
                        d = new Vector4(d.x, d.y, d.z, normal.z),
                        color = tint
                    };
                }
                else Expand(size, a, b, c, d, normal, tint, u);
                vertexCount += size;
                indexCount += elements;
                faceCount++;
            }

            void WriteIndices(byte size, int first)
            {
                int offset = indexCount;
                if (size == PuffSize)
                {
                    for (int i = 0; i < puffRim.Length; i++)
                    {
                        indices[offset++] = (ushort)first;
                        indices[offset++] = (ushort)(first + 1 + i);
                        indices[offset++] = (ushort)(first + 1 + (i + 1) % puffRim.Length);
                    }
                    return;
                }
                indices[offset++] = (ushort)first;
                indices[offset++] = (ushort)(first + 1);
                indices[offset++] = (ushort)(first + 2);
                if (size == TriangleSize) return;
                indices[offset++] = (ushort)first;
                indices[offset++] = (ushort)(first + 2);
                indices[offset] = (ushort)(first + 3);
            }

            void Expand(byte size, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Color tint, float u)
            {
                int offset = vertexCount;
                if (size == PuffSize)
                {
                    Put(offset++, a, normal, tint, 16.5f, .5f);
                    tint.a = 0;
                    foreach (var xy in puffRim)
                        Put(offset++, a + xy.x * b + xy.y * c, normal, tint, 16.5f + .5f * xy.x, .5f + .5f * xy.y);
                    return;
                }
                Put(offset++, a, normal, tint, u, 0);
                Put(offset++, b, normal, tint, u + 1, 0);
                Put(offset++, c, normal, tint, u + 1, 1);
                if (size == QuadSize) Put(offset, d, normal, tint, u, 1);
            }

            void Put(int offset, Vector3 position, Vector3 normal, Color color, float u, float v)
            {
                fallback[offset] = new Vertex { position = position, normal = normal, color = color, uv = new Vector2(u, v) };
            }

            void Allocate()
            {
                if (faces != null)
                {
                    var slots = new Vector3[faces.Length * stride];
                    if (!ground)
                        for (int i = 0; i < slots.Length; i += stride)
                            for (int j = 0; j < puffRim.Length; j++)
                                slots[i + 1 + j] = puffRim[j];
                    mesh.SetVertices(slots);
                    material.EnableKeyword("DOLLFIGHT_ULTIMATE_FACES");
                }
                else
                {
                    mesh.SetVertexBufferParams(vertexLimit,
                        new VertexAttributeDescriptor(VertexAttribute.Position,VertexAttributeFormat.Float32,3),
                        new VertexAttributeDescriptor(VertexAttribute.Normal,VertexAttributeFormat.Float32,3),
                        new VertexAttributeDescriptor(VertexAttribute.Color,VertexAttributeFormat.Float32,4),
                        new VertexAttributeDescriptor(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,2));
                }
                mesh.SetIndexBufferParams(indices.Length, IndexFormat.UInt16);
                mesh.subMeshCount = 1;
                mesh.bounds = stageBounds;
                mesh.SetSubMesh(0, new SubMeshDescriptor(0, 0) { bounds = stageBounds }, uploadFlags);
            }

            public void Upload()
            {
                if (faceCount > 0)
                {
                    if (stream != null)
                    {
                        int offset = stream.Append(faces, faceCount);
                        if (boundBuffer != stream.Buffer)
                        {
                            boundBuffer = stream.Buffer;
                            material.SetBuffer(FaceBuffer, boundBuffer);
                        }
                        if (faceStart != offset)
                        {
                            faceStart = offset;
                            material.SetInteger(FaceStart, offset);
                        }
                    }
                    else mesh.SetVertexBufferData(fallback, 0, 0, vertexCount, 0, uploadFlags);
                }
                if (topologyChanged)
                {
                    mesh.SetIndexBufferData(indices, 0, 0, indexCount, uploadFlags);
                    topologyChanged = false;
                }
                int activeVertices = faces == null ? vertexCount : faceCount * stride;
                if (drawnIndices == indexCount && drawnVertices == activeVertices) return;
                drawnIndices = indexCount;
                drawnVertices = activeVertices;
                mesh.SetSubMesh(0, new SubMeshDescriptor(0, indexCount, MeshTopology.Triangles)
                {
                    bounds = stageBounds, firstVertex = 0, vertexCount = activeVertices
                }, uploadFlags);
            }

            public void Dispose()
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(mesh);
                else UnityEngine.Object.DestroyImmediate(mesh);
            }
        }
    }
}
