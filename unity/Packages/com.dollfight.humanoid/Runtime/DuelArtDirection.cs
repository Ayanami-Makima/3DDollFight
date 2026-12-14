using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DollFight
{
    /// <summary>Owns the local arena art and one-time, pose-preserving HUD portraits.</summary>
    // Read the final live pose (12700) before the particle pass (13500).
    [DefaultExecutionOrder(13200)]
    public sealed class DuelArtDirection : MonoBehaviour
    {
        readonly List<Object> owned = new List<Object>();
        readonly RenderTexture[] portraits = new RenderTexture[2];
        readonly RenderTexture[] podium = new RenderTexture[2];
        readonly Transform[,] shadows = new Transform[2, 2];
        readonly Material[,] shadowMaterials = new Material[2, 2];
        readonly Vector3[,] soleCentres = new Vector3[2, 2];
        readonly Transform[] primaryShadows = new Transform[2];
        readonly Material[] primaryShadowMaterials = new Material[2];
        readonly Transform[] calibrationRings = new Transform[2];
        readonly Material[] calibrationRingMaterials = new Material[2];
        readonly Light[] calibrationLights = new Light[2];
        readonly float[] calibrationAlpha = new float[2];
        Texture2D standbyRingTex, lockedRingTex;
        DuelArenaScenery scenery;
        readonly Light[] teamLights = new Light[2];
        readonly Light[] impactLights = new Light[2];
        readonly float[] impactLightAges = { -1, -1 }, impactLightDurations = new float[2], impactLightPeaks = new float[2];
        readonly Light[] palmLights = new Light[2];
        readonly float[] palmLightTargets = new float[2];
        readonly Light[] fighterFills = new Light[2];
        ReflectionProbe stageProbe;
        readonly float[] teamBoost = new float[2];
        readonly List<GroundPulse> groundPulses = new List<GroundPulse>(12);
        DuelFeedback feedback;
        DollFightDemo demo;
        int nextImpactLight;
        bool conesBuilt;

        sealed class GroundPulse
        {
            public GameObject gameObject;
            public Material material;
            public Color color;
            public float age = -1, duration, radius;
        }
        Transform artRoot;
        bool portraitCaptureStarted;
        bool splatContactShadows;

        public Texture Podium(int player) => player >= 0 && player < podium.Length ? podium[player] : null;
        public Texture Portrait(int player) => player >= 0 && player < portraits.Length ? portraits[player] : null;

        public void Initialize(DollFightDemo owner, Shader surface, Shader unlit)
        {
            demo = owner;
            artRoot = new GameObject("DollFight authored arena art").transform;
            artRoot.SetParent(transform, false);
            BuildLighting();
            BuildImpactLights();
            if (demo.createDefaultEnvironment) BuildScenery(demo.SelectedStageId, false);
            BuildContactShadows();
            BuildCalibrationRings();
            BuildGroundImpacts();
        }

        public void BindFeedback(DuelFeedback events)
        {
            if (feedback != null) { feedback.Impacted -= OnImpact; feedback.Cleared -= OnCleared; }
            feedback = events;
            if (feedback != null) { feedback.Impacted += OnImpact; feedback.Cleared += OnCleared; }
        }

        T Own<T>(T item) where T : Object { owned.Add(item); return item; }

        public void BuildScenery(string stage, bool hasScan)
        {
            if (scenery != null) return;
            var holder = new GameObject("Arena architecture");
            holder.transform.SetParent(artRoot, false);
            scenery = holder.AddComponent<DuelArenaScenery>();
            scenery.Build(stage, hasScan);
            BuildLightCones(stage, hasScan);
            BakeStageReflectionProbe();
        }

        void BakeStageReflectionProbe()
        {
            if (stageProbe != null || !Application.isPlaying) return;
            var go = new GameObject("Arena reflection probe");
            go.transform.SetParent(artRoot, false);
            go.transform.position = new Vector3(0, 1.32f, 0);
            stageProbe = go.AddComponent<ReflectionProbe>();
            stageProbe.mode = ReflectionProbeMode.Realtime;
            stageProbe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            stageProbe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            stageProbe.resolution = 128;
            stageProbe.hdr = true;
            stageProbe.clearFlags = ReflectionProbeClearFlags.SolidColor;
            stageProbe.backgroundColor = RenderSettings.fogColor;
            stageProbe.cullingMask = 1 << 0;
            stageProbe.size = new Vector3(24, 14, 24);
            stageProbe.intensity = 1.05f;
            StartCoroutine(RenderProbeOnce());
        }

        IEnumerator RenderProbeOnce()
        {
            yield return null;
            if (stageProbe != null && stageProbe.isActiveAndEnabled) stageProbe.RenderProbe();
        }

        void BuildLighting()
        {
            string stage = demo.SelectedStageId;
            var lighting = StageLighting.For(stage);
            Shader.SetGlobalColor("_DuelShadowColor", lighting.shadow.tint);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = lighting.fog.color;
            RenderSettings.fogDensity = lighting.fog.density;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = lighting.ambient.sky;
            RenderSettings.ambientEquatorColor = lighting.ambient.equator;
            RenderSettings.ambientGroundColor = lighting.ambient.ground;

            var key = NewLight("Arena side key", LightType.Directional, lighting.key.color, lighting.key.intensity);
            key.transform.rotation = Quaternion.Euler(lighting.key.pitch, lighting.key.yaw, 0);
            key.shadows = LightShadows.Soft;
            key.shadowStrength = lighting.shadow.strength;
            key.shadowBias = .0035f; key.shadowNormalBias = .012f;
            RenderSettings.sun = key;
            // Each softbox lights just its fighter, including the first-person copy.
            for (int p = 0; p < fighterFills.Length; p++)
            {
                var fill = NewLight("Fighter softbox P" + (p + 1), LightType.Directional,
                    lighting.fill.color, lighting.fill.intensity);
                fill.cullingMask = (3 << (8 + 2 * p)) | (1 << (12 + p));
                fill.renderMode = LightRenderMode.ForcePixel;
                fighterFills[p] = fill;
            }
            var rim = NewLight("Silhouette backlight", LightType.Directional, lighting.rim.color, lighting.rim.intensity);
            rim.transform.rotation = Quaternion.Euler(lighting.rim.pitch, lighting.rim.yaw, 0);
            Shader.SetGlobalVector("_DuelRimDir", -rim.transform.forward);
            if (stage == "orrery")
            {
                var spot = NewLight("Vault overhead", LightType.Spot, new Color(.80f, .90f, 1f), 3.8f);
                spot.transform.SetPositionAndRotation(new Vector3(0, 5.1f, 0), Quaternion.Euler(90, 0, 0));
                spot.spotAngle = 60; spot.range = 9.5f;
                foreach (int s in new[] { -1, 1 })
                {
                    var candle = NewLight("Chamber brazier warm fill", LightType.Point, new Color(1f, .64f, .30f), .62f);
                    candle.transform.position = new Vector3(s * 3.2f, 1.55f, 1.8f);
                    candle.range = 5.4f;
                }
            }
            if (stage == "dohyo")
            {
                var bounce = NewLight("Water bounce", LightType.Point, lighting.rim.color, .64f);
                bounce.transform.position = new Vector3(0, .45f, -2); bounce.range = 5.5f;
                var lantern = NewLight("Dohyo lantern warm glow", LightType.Point, new Color(1f, .58f, .28f), .52f);
                lantern.transform.position = new Vector3(0, 2.35f, 2.6f); lantern.range = 6.2f;
            }
            if (stage != "underground") return;
            for (int p = 0; p < 2; p++)
            {
                var light = NewLight("Quay water reflection", LightType.Point, DuelUiArt.TeamPrimary(p), .42f);
                light.transform.position = new Vector3(p == 0 ? -3.8f : 3.8f, .42f, -2.6f);
                light.range = 4.6f; teamLights[p] = light;
            }
        }

        void BuildImpactLights()
        {
            const int mask = (1 << 0) | (1 << 8) | (1 << 10);
            for (int i = 0; i < impactLights.Length; i++)
            {
                var light = NewLight("Transient combat flash " + i, LightType.Point, Color.white, 0);
                light.cullingMask = mask;
                light.renderMode = LightRenderMode.ForcePixel;
                light.range = 3.8f;
                light.enabled = false;
                impactLights[i] = light;
            }
            for (int p = 0; p < palmLights.Length; p++)
            {
                var light = NewLight("Palm energy dynamic glow P" + (p + 1), LightType.Point,
                    p == 0 ? new Color(1f, .20f, .58f) : new Color(.16f, .82f, 1f), 0);
                light.cullingMask = mask;
                light.renderMode = LightRenderMode.ForcePixel;
                light.range = 2.9f;
                light.enabled = false;
                palmLights[p] = light;
            }
        }

        public void PulsePalmLight(int player, Vector3 worldPos, float strength)
        {
            if ((uint)player >= 2 || palmLights[player] == null) return;
            var light = palmLights[player];
            light.transform.position = worldPos;
            palmLightTargets[player] = Mathf.Max(palmLightTargets[player], strength);
            if (strength > .01f && !light.enabled) light.enabled = true;
        }

        Light NewLight(string name, LightType type, Color color, float intensity)
        {
            var light = new GameObject(name).AddComponent<Light>(); light.transform.SetParent(artRoot, false);
            light.type = type; light.color = color; light.intensity = intensity;
            light.cullingMask = ~(1 << 31); light.shadows = LightShadows.None; return light;
        }

        void BuildContactShadows()
        {
            var shader = Resources.Load<Shader>("DollFight/Shaders/ContactShadow");
            if (shader == null) return;
            var texture = Own(new Texture2D(64, 64, TextureFormat.RGBA32, false) { name = "Soft contact falloff", wrapMode = TextureWrapMode.Clamp });
            var pixels = new Color[64 * 64];
            for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
            {
                float r = new Vector2((x + .5f) / 32 - 1, (y + .5f) / 32 - 1).magnitude;
                pixels[y * 64 + x] = new Color(1, 1, 1, Mathf.Pow(Mathf.Clamp01(1 - r * r), 3));
            }
            texture.SetPixels(pixels); texture.Apply();
            for (int p = 0; p < 2; p++) for (int f = 0; f < 2; f++)
            {
                var material = Own(new Material(shader) { name = "Soft sole contact", mainTexture = texture, color = new Color(.08f, .13f, .24f, .32f) });
                var go = GameObject.CreatePrimitive(PrimitiveType.Quad); go.name = "Soft sole ground contact";
                go.transform.SetParent(artRoot, false); Destroy(go.GetComponent<Collider>());
                go.GetComponent<Renderer>().sharedMaterial = material; go.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                go.transform.rotation = Quaternion.Euler(90, 0, 0); go.SetActive(false);
                shadows[p, f] = go.transform; shadowMaterials[p, f] = material;
            }
            for (int p = 0; p < 2; p++)
            {
                var material = Own(new Material(shader) { name = "Primary weight contact", mainTexture = texture,
                    color = new Color(.07f, .11f, .21f, .25f) });
                var go = GameObject.CreatePrimitive(PrimitiveType.Quad); go.name = "Primary weight ground contact";
                go.transform.SetParent(artRoot, false); Destroy(go.GetComponent<Collider>());
                var renderer = go.GetComponent<Renderer>();
                renderer.sharedMaterial = material; renderer.shadowCastingMode = ShadowCastingMode.Off;
                go.transform.rotation = Quaternion.Euler(90, 0, 0); go.SetActive(false);
                primaryShadows[p] = go.transform; primaryShadowMaterials[p] = material;
            }
        }

        void BuildCalibrationRings()
        {
            var shader = Resources.Load<Shader>("DollFight/Shaders/ContactShadow");
            if (shader == null) return;
            standbyRingTex = Own(MakeCalibrationRingTexture("AR calibration ring standby", false));
            lockedRingTex = Own(MakeCalibrationRingTexture("AR calibration ring locked", true));
            for (int p = 0; p < 2; p++)
            {
                var material = Own(new Material(shader)
                {
                    name = "AR calibration floor halo P" + (p + 1),
                    mainTexture = standbyRingTex,
                    color = Color.clear
                });
                var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                go.name = "Calibration floor halo";
                go.transform.SetParent(artRoot, false);
                Destroy(go.GetComponent<Collider>());
                var renderer = go.GetComponent<Renderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                go.transform.rotation = Quaternion.Euler(90, 0, 0);
                go.SetActive(false);
                calibrationRings[p] = go.transform;
                calibrationRingMaterials[p] = material;

                var bounce = NewLight("Calibration floor glow P" + (p + 1), LightType.Point,
                    p == 0 ? new Color(1f, .36f, .66f) : new Color(.22f, .88f, 1f), 0f);
                bounce.cullingMask = 1 << 0;
                bounce.range = 2.3f;
                bounce.enabled = false;
                calibrationLights[p] = bounce;
            }
        }

        static Texture2D MakeCalibrationRingTexture(string name, bool locked)
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = (x + .5f) / (size * .5f) - 1f;
                    float py = (y + .5f) / (size * .5f) - 1f;
                    float r = Mathf.Sqrt(px * px + py * py);
                    if (r >= .99f) { pixels[y * size + x] = Color.clear; continue; }
                    float a = Mathf.Atan2(py, px);

                    float outer = Mathf.Exp(-Mathf.Pow((r - .83f) / (locked ? .022f : .018f), 2f));
                    float outerHalo = Mathf.Exp(-Mathf.Pow((r - .83f) / .085f, 2f)) * (locked ? .46f : .34f);
                    float discGlow = Mathf.Exp(-r * r * 2.8f) * (locked ? .24f : .14f);
                    // 4 cardinal compass crosshair notches
                    float cardinal = Mathf.Pow(Mathf.Abs(Mathf.Cos(a * 2f)), 44f);
                    float ticks = (r > .74f && r < .93f) ? cardinal * .85f : 0f;

                    float alpha;
                    if (locked)
                    {
                        // Double-layer locked sci-fi tracking ring with inner tech ticks & quadrant arcs
                        float second = Mathf.Exp(-Mathf.Pow((r - .68f) / .020f, 2f)) * .92f;
                        float inner = Mathf.Exp(-Mathf.Pow((r - .54f) / .013f, 2f)) * .52f;
                        float degTicks = (r > .68f && r < .74f) ? Mathf.Pow(Mathf.Abs(Mathf.Cos(a * 18f)), 16f) * .55f : 0f;
                        float arcs = Mathf.Clamp01((Mathf.Cos(a * 4f + .785f) + .30f) * 4f);
                        float bracket = Mathf.Exp(-Mathf.Pow((r - .90f) / .014f, 2f)) * .72f * arcs;
                        alpha = outer + outerHalo + second + inner + degTicks + ticks + bracket + discGlow;
                    }
                    else
                    {
                        // Warm standby calibration ring with gentle dashed inner track
                        float dash = .42f + .58f * Mathf.Clamp01(Mathf.Cos(a * 16f) * 3f);
                        float inner = Mathf.Exp(-Mathf.Pow((r - .64f) / .013f, 2f)) * .48f * dash;
                        alpha = outer * .88f + outerHalo + inner + ticks * .75f + discGlow;
                    }

                    float edgeFade = Mathf.Clamp01((.99f - r) * 14f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha * edgeFade));
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        void UpdateCalibrationRings(float dt)
        {
            if (demo == null || demo.Actors == null || demo.Actors.Length < 2) return;
            var frame = demo.CurrentFrame;
            bool showForMatch = demo.LiveMode && !demo.IntroLocked && !demo.SelectionOpen &&
                (frame == null || frame.roundState == "waiting");
            float now = Time.unscaledTime;

            for (int p = 0; p < 2; p++)
            {
                var ring = calibrationRings[p];
                var mat = calibrationRingMaterials[p];
                var light = calibrationLights[p];
                if (ring == null || mat == null) continue;

                var actor = demo.Actors[p];
                bool actorVisible = actor != null && actor.gameObject.activeInHierarchy && actor.Bones != null && actor.Bones.Length > 17;
                float target = (showForMatch && actorVisible) ? 1f : 0f;
                calibrationAlpha[p] = Mathf.MoveTowards(calibrationAlpha[p], target, dt * (target > calibrationAlpha[p] ? 5f : 2.8f));

                if (calibrationAlpha[p] <= .005f)
                {
                    if (ring.gameObject.activeSelf) ring.gameObject.SetActive(false);
                    if (light != null && light.enabled) { light.intensity = 0f; light.enabled = false; }
                    continue;
                }

                bool locked = !demo.LiveMode || demo.LivePlayerTracked(p);
                var targetTex = locked ? lockedRingTex : standbyRingTex;
                if (mat.mainTexture != targetTex) mat.mainTexture = targetTex;

                var leftFoot = actor.Bones[13].position;
                var rightFoot = actor.Bones[17].position;
                Vector3 centre = new Vector3((leftFoot.x + rightFoot.x) * .5f, .018f, (leftFoot.z + rightFoot.z) * .5f);
                float pulse = 1f + (locked ? .025f * Mathf.Sin(now * 4.5f + p) : .035f * Mathf.Sin(now * 2.4f + p * 1.4f));
                float diameter = (locked ? 1.18f : 1.06f) * pulse;

                if (!ring.gameObject.activeSelf) ring.gameObject.SetActive(true);
                ring.position = centre;
                ring.rotation = Quaternion.Euler(90f, now * (locked ? (p == 0 ? 18f : -18f) : (p == 0 ? 7f : -7f)), 0f);
                ring.localScale = new Vector3(diameter, diameter, 1f);

                // Warm rose-pink for P1, electric cyan for P2 — HDR-boosted for wet concrete bloom
                Color tint = p == 0
                    ? (locked ? new Color(1.45f, .44f, .76f, .92f) : new Color(1.25f, .54f, .72f, .74f + .10f * Mathf.Sin(now * 2.8f)))
                    : (locked ? new Color(.30f, 1.45f, 1.75f, .95f) : new Color(.45f, 1.05f, 1.30f, .74f + .10f * Mathf.Sin(now * 2.8f)));
                tint.a *= calibrationAlpha[p];
                mat.color = tint;

                if (light != null)
                {
                    light.transform.position = new Vector3(centre.x, .24f, centre.z);
                    light.intensity = (locked ? .62f : .36f) * calibrationAlpha[p];
                    if (!light.enabled) light.enabled = true;
                }
            }
        }

        public void SetSplatContactShadows(bool active)
        {
            splatContactShadows = active;
            if (!active) return;
            foreach (var shadow in shadows) if (shadow != null) shadow.gameObject.SetActive(false);
            foreach (var shadow in primaryShadows) if (shadow != null) shadow.gameObject.SetActive(false);
        }

        void LateUpdate()
        {
            if (demo == null || !demo.Ready) return;
            if (demo.MainCamera != null && demo.Actors?[0] != null && demo.Actors[1] != null)
            {
                var cameraTransform = demo.MainCamera.transform;
                Vector3 across = demo.Actors[0].Bones[0].position - demo.Actors[1].Bones[0].position;
                // Use projected separation so a reverse angle or crossover swaps the light directions
                // smoothly. Near a tie both lights face the camera instead of flickering sides.
                float side = Mathf.Clamp(Vector3.Dot(across, cameraTransform.right) / .42f, -1f, 1f);
                Vector3 forward = cameraTransform.forward + Vector3.down * .08f;
                Vector3 offset = cameraTransform.right * (.78f * side);
                for (int p = 0; p < fighterFills.Length; p++)
                    if (fighterFills[p] != null)
                        fighterFills[p].transform.rotation = Quaternion.LookRotation(forward + (p == 0 ? offset : -offset));
            }
            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
            UpdateContactShadows();
            UpdateCalibrationRings(dt);
            UpdateTeamLights(dt);
            UpdateTransientLights(dt);
            UpdateGroundImpulses(dt);
        }

        // The y component is clearance above the arena, not the ankle's height.
        internal Vector3 SoleCentre(int player, int side) => soleCentres[player, side];

        static Vector3 ShoeCentre(Vector3 ankle, Vector3 toes, float clearance, float pitch)
        {
            // Positive pitch means the heel is raised. Shift the dark core to the forefoot.
            Vector3 centre = Vector3.Lerp(ankle, toes, .5f + .42f * Mathf.Clamp(pitch * 2f, -1f, 1f));
            centre.y = Mathf.Max(0f, clearance);
            return centre;
        }

        void UpdateContactShadows()
        {
            for (int p = 0; p < 2; p++)
            {
                var actor = demo.Actors[p];
                if (actor == null || !actor.isActiveAndEnabled || !actor.Ready)
                {
                    soleCentres[p, 0] = soleCentres[p, 1] = Vector3.positiveInfinity;
                    for (int f = 0; f < 2; f++)
                        if (shadows[p, f] != null) shadows[p, f].gameObject.SetActive(false);
                    if (primaryShadows[p] != null) primaryShadows[p].gameObject.SetActive(false);
                    continue;
                }
                var contact = actor.SoleContact;
                contact?.Refresh();
                for (int f = 0; f < 2; f++)
                {
                    int index = f == 0 ? 13 : 17;
                    Transform foot = actor.Bones[index];
                    Vector3 ankle = foot.position, toes = actor.Bones[index + 1].position;
                    float height = contact?.SoleHeightCached(f) ?? Mathf.Min(ankle.y - .07f, toes.y - .025f);
                    Vector3 axis = Vector3.ProjectOnPlane(toes - ankle, Vector3.up);
                    float pitch = contact != null && contact.TrySoleUp(f, out var normal)
                        ? Vector3.Dot(foot.TransformDirection(normal), axis.normalized) : 0f;
                    Vector3 centre = soleCentres[p, f] = ShoeCentre(ankle, toes, height, pitch);
                    // The church scan draws its own contact shadows, but still uses these positions for dust.
                    var shadow = shadows[p, f];
                    if (splatContactShadows || shadow == null) continue;
                    float strength = Mathf.Clamp01(1f - centre.y / .18f);
                    bool visible = strength > .05f;
                    if (shadow.gameObject.activeSelf != visible) shadow.gameObject.SetActive(visible);
                    if (!visible) continue;
                    float length = Mathf.Clamp(.26f + axis.magnitude * 1.65f, .38f, .58f);
                    length *= 1f - .35f * Mathf.Clamp01(Mathf.Abs(pitch) * 2f);
                    height = centre.y;
                    centre.y = .006f;
                    shadow.SetPositionAndRotation(centre, Quaternion.LookRotation(Vector3.down,
                        axis.sqrMagnitude > .0001f ? axis : Vector3.forward));
                    shadow.localScale = new Vector3(.24f + .14f * height, length + .12f * height, 1);
                    shadowMaterials[p, f].color = new Color(.045f, .062f, .11f, .46f * strength * strength);
                }
                if (!splatContactShadows) UpdatePrimaryShadow(p, soleCentres[p, 0], soleCentres[p, 1]);
            }
        }

        void UpdatePrimaryShadow(int player, Vector3 left, Vector3 right)
        {
            var shadow = primaryShadows[player];
            if (shadow == null) return;
            float strength = Mathf.Clamp01(1f - Mathf.Min(left.y, right.y) / .68f);
            bool visible = strength > .06f;
            if (shadow.gameObject.activeSelf != visible) shadow.gameObject.SetActive(visible);
            if (!visible) return;
            // A high kick must neither drag the shadow out from under the support leg nor stretch it.
            float weight = 1f / (1f + Mathf.Exp((right.y - left.y) * 16f));
            Vector3 centre = Vector3.Lerp(left, right, weight);
            float span = Vector3.ProjectOnPlane(right - left, Vector3.up).magnitude * (4f * weight * (1f - weight));
            float overlapDamp = Mathf.Lerp(.66f, 1f, Mathf.Clamp01(span / .42f));
            shadow.position = new Vector3(centre.x, .005f, centre.z);
            shadow.localScale = new Vector3(.70f + span * .48f, .46f + span * .18f, 1);
            primaryShadowMaterials[player].color = new Color(.05f, .08f, .15f, .38f * overlapDamp * strength * strength);
        }

        void UpdateTeamLights(float dt)
        {
            var frame = demo.CurrentFrame;
            for (int p = 0; p < 2; p++)
            {
                teamBoost[p] = Mathf.MoveTowards(teamBoost[p], 0, dt * 1.65f);
                bool full = frame?.power != null && frame.power.Length > p && frame.power[p] >= LiveCombat.FullPower &&
                    frame.ultimateUsed != null && frame.ultimateUsed.Length > p && !frame.ultimateUsed[p] &&
                    frame.ultimateCooldown != null && frame.ultimateCooldown.Length > p && frame.ultimateCooldown[p] <= 0 &&
                    frame.roundState == "fighting";
                float breath = .76f + .11f * Mathf.Sin(Time.unscaledTime * 2.1f + p * 1.7f);
                float flare = teamBoost[p] + (full ? .55f + .16f * Mathf.Sin(Time.unscaledTime * 8) : 0);
                if (scenery != null && demo.createDefaultEnvironment) scenery.SetTeamGlow(p, breath + flare);
                if (teamLights[p] != null) teamLights[p].intensity = .26f + breath * .12f + flare * .29f;
            }
        }

        void UpdateTransientLights(float dt)
        {
            for (int i = 0; i < impactLights.Length; i++)
            {
                var light = impactLights[i];
                if (light == null || impactLightAges[i] < 0) continue;
                impactLightAges[i] += dt;
                if (impactLightAges[i] >= impactLightDurations[i])
                {
                    impactLightAges[i] = -1;
                    light.intensity = 0;
                    light.enabled = false;
                }
                else
                {
                    float rem = 1f - impactLightAges[i] / impactLightDurations[i];
                    light.intensity = impactLightPeaks[i] * rem * rem;
                }
            }
            for (int p = 0; p < palmLights.Length; p++)
            {
                var light = palmLights[p];
                if (light == null) continue;
                float target = palmLightTargets[p];
                palmLightTargets[p] = 0;
                light.intensity = Mathf.MoveTowards(light.intensity, target, dt * (target > light.intensity ? 14f : 9f));
                if (light.intensity <= .01f && light.enabled) light.enabled = false;
            }
        }

        void TriggerImpactLight(Vector3 worldPos, Color tint, float peak, float duration)
        {
            float gain = feedback != null ? Mathf.Clamp(feedback.intensity, 0, 1.5f) : 1f;
            if (gain <= 0 || impactLights[0] == null) return;
            int idx = nextImpactLight;
            nextImpactLight = (nextImpactLight + 1) % impactLights.Length;
            var light = impactLights[idx];
            Vector3 pull = demo?.MainCamera != null ? -demo.MainCamera.transform.forward * .22f : Vector3.up * .12f;
            light.transform.position = worldPos + pull;
            light.color = Color.Lerp(tint, Color.white, .26f);
            impactLightPeaks[idx] = peak * gain;
            impactLightDurations[idx] = duration;
            impactLightAges[idx] = 0;
            light.intensity = impactLightPeaks[idx];
            light.enabled = true;
        }

        void OnImpact(DuelImpact impact)
        {
            var contact = impact.contact;
            if (contact == null || impact.LightHit) return;
            if (impact.kind != DuelImpactKind.Dodge && impact.kind != DuelImpactKind.Glancing)
            {
                bool big = impact.heavy || impact.kind == DuelImpactKind.GuardBreak || impact.kind == DuelImpactKind.Clash || contact.action == "ultimate";
                float peak = big ? 2.65f : impact.kind == DuelImpactKind.Parry ? 2.15f : impact.kind == DuelImpactKind.Block ? 1.25f : 1.75f;
                TriggerImpactLight(impact.world, impact.color, peak, big ? .16f : .105f);
            }
            if (contact.attacker >= 0 && contact.attacker < 2 &&
                (contact.comboCount > 1 || impact.heavy || impact.kind == DuelImpactKind.GuardBreak))
                teamBoost[contact.attacker] = Mathf.Max(teamBoost[contact.attacker], contact.comboCount > 1 ? 1.15f : .82f);
            bool groundHit = impact.kind == DuelImpactKind.GuardBreak || impact.kind == DuelImpactKind.Hit && impact.heavy;
            if (!groundHit || contact.defender < 0 || contact.defender > 1 || demo.Actors == null ||
                demo.Actors.Length <= contact.defender || demo.Actors[contact.defender] == null ||
                demo.Actors[contact.defender].Bones == null) return;
            Vector3 at = demo.Actors[contact.defender].Bones[0].position;
            GroundImpact(at, impact.color, impact.kind == DuelImpactKind.GuardBreak ? 1.2f : 1);
        }

        void OnCleared()
        {
            scenery?.ResetCues();
            System.Array.Clear(teamBoost, 0, teamBoost.Length);
            for (int i = 0; i < impactLights.Length; i++)
            {
                impactLightAges[i] = -1;
                if (impactLights[i] != null) { impactLights[i].intensity = 0; impactLights[i].enabled = false; }
            }
            for (int p = 0; p < palmLights.Length; p++)
            {
                palmLightTargets[p] = 0;
                if (palmLights[p] != null) { palmLights[p].intensity = 0; palmLights[p].enabled = false; }
            }
            foreach (var pulse in groundPulses) { pulse.age = -1; pulse.gameObject.SetActive(false); }
        }

        public void GroundImpact(Vector3 at, Color color, float strength = 1)
        {
            float gain = feedback != null ? Mathf.Clamp(feedback.intensity, 0, 1.5f) : 1f;
            if (groundPulses.Count == 0 || !DuelParticleDirector.Enabled || gain <= 0) return;
            scenery?.Impact(at,strength*gain);
            GroundPulse chosen = groundPulses[0];
            foreach (var pulse in groundPulses)
            {
                if (pulse.age < 0) { chosen = pulse; break; }
                if (chosen.age >= 0 && pulse.age / pulse.duration > chosen.age / chosen.duration) chosen = pulse;
            }
            chosen.age = 0;
            chosen.duration = Mathf.Lerp(.32f, .48f, Mathf.Clamp01(strength));
            chosen.radius = Mathf.Lerp(.55f, 1.15f, Mathf.Clamp01(strength));
            chosen.color = new Color(color.r, color.g, color.b, Mathf.Clamp01(.78f * gain));
            chosen.gameObject.transform.position = new Vector3(at.x, .024f, at.z);
            chosen.gameObject.SetActive(true);
        }

        void UpdateGroundImpulses(float dt)
        {
            foreach (var pulse in groundPulses)
            {
                if (pulse.age < 0) continue;
                pulse.age += dt;
                if (pulse.age >= pulse.duration || !DuelParticleDirector.Enabled)
                { pulse.age = -1; pulse.gameObject.SetActive(false); continue; }
                float t = pulse.age / pulse.duration;
                float diameter = Mathf.Lerp(.12f, pulse.radius * 2, Mathf.Sqrt(t));
                pulse.gameObject.transform.localScale = new Vector3(diameter, diameter, 1);
                Color color = pulse.color; color.a *= Mathf.Pow(1 - t, 1.7f);
                pulse.material.color = color;
            }
        }

        void BuildGroundImpacts()
        {
            var shader = Resources.Load<Shader>("DollFight/Shaders/ContactShadow");
            if (shader == null) return;
            var texture = Own(new Texture2D(64, 64, TextureFormat.RGBA32, false) { name = "Ground shock ring", wrapMode = TextureWrapMode.Clamp });
            var pixels = new Color[64 * 64];
            for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
            {
                float r = new Vector2((x + .5f) / 32 - 1, (y + .5f) / 32 - 1).magnitude;
                // A clear leading edge and softer trailing ripple both fade before the quad boundary.
                float edge = Mathf.Exp(-Mathf.Pow((r - .78f) / .043f, 2));
                float wake = .32f * Mathf.Exp(-Mathf.Pow((r - .62f) / .075f, 2));
                float alpha = edge + wake;
                pixels[y * 64 + x] = new Color(1, 1, 1, alpha);
            }
            texture.SetPixels(pixels); texture.Apply();
            for (int i = 0; i < 12; i++)
            {
                var material = Own(new Material(shader) { name = "Ground shock ring", mainTexture = texture, color = Color.clear });
                var go = GameObject.CreatePrimitive(PrimitiveType.Quad); go.name = "Expanding ground impact";
                go.transform.SetParent(artRoot, false); go.transform.rotation = Quaternion.Euler(90, 0, 0);
                Destroy(go.GetComponent<Collider>());
                var renderer = go.GetComponent<Renderer>(); renderer.sharedMaterial = material; renderer.shadowCastingMode = ShadowCastingMode.Off;
                go.SetActive(false);
                groundPulses.Add(new GroundPulse { gameObject = go, material = material });
            }
        }

        void BuildLightCones(string stage, bool hasScan)
        {
            if (conesBuilt) return;
            bool belfry = stage == "saint-maurice" && !hasScan;
            bool orrery = stage == "orrery";
            bool underground = stage == "underground";
            if (!underground && !belfry && !orrery) return;
            var shader = Resources.Load<Shader>("DollFight/Shaders/LightCone");
            if (shader == null || !shader.isSupported) return;
            conesBuilt = true;
            const int segments = 32;
            var vertices = new Vector3[(segments + 1) * 2];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[segments * 6];
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2 / segments;
                Vector3 radial = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                vertices[i * 2] = radial * .24f;
                vertices[i * 2 + 1] = radial * 1.38f + Vector3.down * 3.65f;
                uv[i * 2] = new Vector2(i / (float)segments, 0);
                uv[i * 2 + 1] = new Vector2(i / (float)segments, 1);
                if (i == segments) continue;
                int t = i * 6, v = i * 2;
                triangles[t] = v; triangles[t + 1] = v + 2; triangles[t + 2] = v + 1;
                triangles[t + 3] = v + 1; triangles[t + 4] = v + 2; triangles[t + 5] = v + 3;
            }
            var mesh = Own(new Mesh { name = "Fake volumetric cone", vertices = vertices, triangles = triangles, uv = uv });
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            if (orrery)
            {
                SpawnCone(mesh, shader, new Vector3(0, 4.75f, 0), Quaternion.identity,
                    new Vector3(1.45f, 1.32f, 1.45f), new Color(.66f, .84f, 1f, .085f));
                foreach (int side in new[] { -1, 1 })
                    SpawnCone(mesh, shader, new Vector3(side * 2.8f, 4.35f, 1.4f), Quaternion.Euler(8, 0, -side * 12),
                        new Vector3(.85f, 1.15f, .85f), new Color(1f, .82f, .54f, .055f));
                return;
            }
            if (belfry)
            {
                foreach (int side in new[] { -1, 1 })
                    SpawnCone(mesh, shader, new Vector3(side * 2.4f, 4.15f, .6f), Quaternion.Euler(18, -side * 14, -side * 16),
                        new Vector3(1.1f, 1.25f, 1.1f), side < 0 ? new Color(.33f, .64f, 1f, .13f) : new Color(1f, .52f, .25f, .12f));
                return;
            }
            foreach (int side in new[] { -1, 1 })
                SpawnCone(mesh, shader, new Vector3(side * 3.5f, 3.45f, -1.8f), Quaternion.identity,
                    Vector3.one, side < 0 ? new Color(1f, .77f, .68f, .085f) : new Color(.62f, .82f, 1f, .080f));
        }

        void SpawnCone(Mesh mesh, Shader shader, Vector3 pos, Quaternion rot, Vector3 scale, Color tint)
        {
            var material = Own(new Material(shader) { name = "Soft overhead volume", color = tint });
            var go = new GameObject("Fake volumetric overhead beam");
            go.transform.SetParent(artRoot, false);
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        public void CapturePortraits()
        {
            if (portraitCaptureStarted) return;
            portraitCaptureStarted = true; StartCoroutine(CaptureAfterPose());
        }

        IEnumerator CaptureAfterPose()
        {
            // Capture the evaluated world pose, never a temporary bind/portrait pose.
            yield return new WaitForEndOfFrame();
            if (demo == null || !demo.Ready) yield break;
            var cameraObject = new GameObject("One-time local portrait camera");
            var camera = cameraObject.AddComponent<Camera>(); camera.enabled = false;
            camera.cameraType = CameraType.Preview; camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear; camera.nearClipPlane = .035f; camera.farClipPlane = 4;
            camera.allowHDR = true; camera.allowMSAA = true; camera.fieldOfView = 34;
            var previousActive = RenderTexture.active;
            using var studio=new PortraitStudio(cameraObject.transform,(1<<8)|(1<<10)|(1<<12)|(1<<13));
            try
            {
                for (int p = 0; p < 2; p++)
                {
                    var actor = demo.Actors[p]; var head = actor.Bones[4].position;
                    Vector3 facing = demo.Actors[1 - p].Bones[0].position - actor.Bones[0].position;
                    facing.y = 0; facing.Normalize(); if (facing.sqrMagnitude < .5f) facing = p == 0 ? Vector3.left : Vector3.right;
                    Vector3 side = Vector3.Cross(Vector3.up, facing);
                    Vector3 target = head + Vector3.up * .012f;
                    // Face/shoulder crops deliberately let the broad hat leave frame.
                    camera.fieldOfView = 25;
                    float distance = 1.04f;
                    camera.transform.position = target + facing * distance + side * .19f + Vector3.up * .015f;
                    camera.transform.LookAt(target); camera.aspect = .8f;
                    // Native Gaussian rendering respects these masks; Preview additionally skips its callbacks.
                    camera.cullingMask = (1 << (8 + p * 2)) | (1 << (12 + p));
                    portraits[p] = new RenderTexture(320, 400, 24, RenderTextureFormat.ARGB32)
                    { name = "P" + (p + 1) + " transparent portrait", antiAliasing = 4, useMipMap = true, filterMode = FilterMode.Trilinear };
                    portraits[p].Create(); studio.Render(camera,portraits[p]);

                    // A separate three-quarter composition for the final screen.
                    // Never zoom a cropped HUD headshot or re-pose live players.
                    float height=Mathf.Max(.72f,head.y-Mathf.Min(actor.Bones[13].position.y,actor.Bones[17].position.y));
                    target=head-Vector3.up*(height*.105f);
                    camera.aspect=1;
                    camera.farClipPlane=12;
                    camera.fieldOfView=29;
                    camera.transform.position=target+(facing+side*.54f-Vector3.up*.052f).normalized*(height*2.17f);
                    camera.transform.LookAt(target);
                    podium[p]=new RenderTexture(1024,1024,24,RenderTextureFormat.ARGB32)
                        { name="P"+(p+1)+" podium",antiAliasing=2,filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp };
                    podium[p].Create(); studio.Render(camera,podium[p],poster:true);
                }
            }
            finally { camera.targetTexture = null; RenderTexture.active = previousActive; Destroy(cameraObject); }
        }

        void OnDestroy()
        {
            if (feedback != null) { feedback.Impacted -= OnImpact; feedback.Cleared -= OnCleared; }
            StopAllCoroutines();
            foreach (var portrait in portraits) if (portrait != null) { portrait.Release(); Destroy(portrait); }
            foreach (var hero in podium) if (hero != null) { hero.Release(); Destroy(hero); }
            foreach (var item in owned) if (item != null) Destroy(item);
            if (artRoot != null) Destroy(artRoot.gameObject);
        }
    }
}
