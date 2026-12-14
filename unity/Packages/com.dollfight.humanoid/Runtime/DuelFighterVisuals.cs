using System;
using System.Collections.Generic;
using UnityEngine;

namespace DollFight
{
    /// <summary>Per-renderer faction rim and two/three rendered-frame hit confirmation.</summary>
    [DefaultExecutionOrder(13600)]
    public sealed class DuelFighterVisuals : MonoBehaviour
    {
        static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        static readonly int RimPowerId = Shader.PropertyToID("_RimPower");
        static readonly int RimStrengthId = Shader.PropertyToID("_RimStrength");
        static readonly int RimCrispId = Shader.PropertyToID("_RimCrisp");
        static readonly int AuraPulseId = Shader.PropertyToID("_AuraPulse");
        static readonly int AuraColorId = Shader.PropertyToID("_AuraColor");
        static readonly int HitFlashId = Shader.PropertyToID("_HitFlash");
        static readonly int HitColorId = Shader.PropertyToID("_HitColor");
        static readonly int HitPointId = Shader.PropertyToID("_HitPoint");
        readonly List<int> slots = new List<int>();
        readonly List<bool> faces = new List<bool>();
        DollFightDemo ownerDemo;
        HumanoidReplay model;
        float auraStrength, displayedAura = -1, comboFlare;
        Color displayedHitColor = Color.white;
        static bool IsFace(string name) => name.IndexOf("face",StringComparison.OrdinalIgnoreCase)>=0 ||
            name.IndexOf("skin",StringComparison.OrdinalIgnoreCase)>=0 || name.IndexOf("head",StringComparison.OrdinalIgnoreCase)>=0;
        static bool IsHair(string name) => name.IndexOf("hair",StringComparison.OrdinalIgnoreCase)>=0;
        static bool IsIris(string name) => name.IndexOf("iris", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("pupil", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("eye_high", StringComparison.OrdinalIgnoreCase) >= 0;

        static void SetFaceDefaults(Material material)
        {
            material.SetFloat("_RampSoftness",.24f); material.SetFloat("_ShadowWeight",.30f);
            material.SetFloat("_FaceNormalBlend",.38f);
        }

        internal static Vector3 FaceDirection(HumanoidReplay actor) => actor.HeadFacing;

        internal static void ApplyLitSurfaces(HumanoidReplay actor, List<Material> runtimeMaterials)
        {
            var fighterShader = Resources.Load<Shader>("DollFight/Shaders/FighterRim");
            if (fighterShader == null || !fighterShader.isSupported) return;
            var clones = new Dictionary<Material, Material>();
            foreach (var renderer in actor.ModelRoot.GetComponentsInChildren<Renderer>(true))
            {
                var shared = renderer.sharedMaterials;
                if (shared == null || shared.Length == 0) continue;
                bool replaced = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    var material = shared[i];
                    if (material == null || material.shader == null) continue;
                    if (clones.TryGetValue(material, out var existing))
                    {
                        shared[i] = existing;
                        replaced = true;
                        continue;
                    }
                    bool unlit = material.shader.name == "UniGLTF/UniUnlit";
                    bool standard = material.shader.name == "Standard";
                    bool mtoon = material.shader.name.IndexOf("MToon",StringComparison.OrdinalIgnoreCase)>=0;
                    if (!unlit && !standard && !mtoon) continue;
                    // Keep genuinely blended details on the authored shader (lashes, glints, veils).
                    // MToon transparent-with-ZWrite uses 2501+, and outlines/lashes may
                    // sort before 3000. Replacing these overlays paints their whole quad.
                    if (material.renderQueue > (int)UnityEngine.Rendering.RenderQueue.GeometryLast ||
                        material.GetTag("RenderType", false) == "Transparent") continue;
                    string name = material.name;
                    Texture texture = material.mainTexture;
                    Vector2 texScale = material.mainTextureScale, texOffset = material.mainTextureOffset;
                    Color tint = material.color;
                    Texture normal = material.HasProperty("_BumpMap") ? material.GetTexture("_BumpMap") : null;
                    float normalScale = material.HasProperty("_BumpScale") ? material.GetFloat("_BumpScale") : 1;
                    Texture metallicMap = standard && material.HasProperty("_MetallicGlossMap") ? material.GetTexture("_MetallicGlossMap") : null;
                    float glossMapScale = standard && material.HasProperty("_GlossMapScale") ? material.GetFloat("_GlossMapScale") : 1;
                    Texture emissionMap = material.HasProperty("_EmissionMap") ? material.GetTexture("_EmissionMap") : null;
                    Color emission = material.HasProperty("_EmissionColor") ? material.GetColor("_EmissionColor") : Color.black;
                    bool emits = material.IsKeywordEnabled("_EMISSION");
                    float gloss = standard && material.HasProperty("_Glossiness") ? material.GetFloat("_Glossiness") : name.Contains("Hair") ? .28f : .18f;
                    float metal = standard && material.HasProperty("_Metallic") ? material.GetFloat("_Metallic") : 0;
                    // Clone into a runtime-only material so prefab .mat assets on disk are never mutated.
                    var clone = new Material(fighterShader) { name = name + " (FighterRim)", hideFlags = HideFlags.HideAndDontSave };
                    clone.mainTexture = texture;
                    clone.mainTextureScale = texScale;
                    clone.mainTextureOffset = texOffset;
                    clone.color = tint;
                    bool cutout = material.IsKeywordEnabled("_ALPHATEST_ON") || material.GetTag("RenderType",false)=="TransparentCutout";
                    if (cutout && material.HasProperty("_Cutoff")) clone.SetFloat("_Cutoff",material.GetFloat("_Cutoff"));
                    clone.renderQueue = material.renderQueue;
                    if (material.HasProperty("_M_CullMode")) clone.SetFloat("_Cull",material.GetFloat("_M_CullMode"));
                    else if (material.HasProperty("_CullMode")) clone.SetFloat("_Cull",material.GetFloat("_CullMode"));
                    else if (material.HasProperty("_Cull")) clone.SetFloat("_Cull",material.GetFloat("_Cull"));
                    bool atlas = name == "TripoB9E9" || name == "TeamCharacter";
                    var regions = atlas ? Resources.Load<Texture2D>("DollFight/Characters/" + name + "Regions") : null;
                    if (regions != null)
                    {
                        clone.SetTexture("_RegionMap", regions);
                        clone.SetFloat("_HasRegions", 1);
                        clone.SetFloat("_FaceNormalBlend", .38f);
                        clone.SetFloat("_HairSpec", .58f);
                        clone.SetFloat("_EyeGlint", 1);
                        clone.SetFloat("_CavityStrength", .28f);
                        // Representative sRGB from each light leg panel. Alpha controls
                        // how much baked texture variation is removed before lighting.
                        clone.SetColor("_StockingTint", name == "TripoB9E9"
                            ? new Color32(239, 213, 201, 128) : new Color32(231, 207, 204, 168));
                    }
                    else if (IsFace(name))
                    {
                        SetFaceDefaults(clone);
                        clone.SetFloat("_CavityStrength", .05f);
                        // This VRM packs the stockings and skin into a single cutout atlas.
                        // Match both identifiers so other VRoid bodies keep their authored shading.
                        if (actor.LoadedModelFile == "Darkness_Shibu.vrm" && name == "F00_002_02_Body_00_SKIN")
                            clone.SetColor("_StockingTint", new Color32(53, 33, 26, 236));
                    }
                    else
                    {
                        clone.SetFloat("_CavityStrength", .28f);
                    }
                    if (IsHair(name)) clone.SetFloat("_HairSpec", .58f);
                    if (IsIris(name)) clone.SetFloat("_EyeGlint", 1);
                    // A separate back-face shell would fill thin, double-sided VRM cards.
                    if (cutout || IsIris(name) || clone.GetFloat("_Cull") == 0)
                        clone.SetShaderPassEnabled("Always", false);
                    clone.SetFloat("_Glossiness", gloss);
                    clone.SetFloat("_Metallic", metal);
                    if (normal != null && clone.HasProperty("_BumpMap"))
                    {
                        clone.SetTexture("_BumpMap", normal);
                        clone.SetFloat("_BumpScale", normalScale);
                        clone.EnableKeyword("_NORMALMAP");
                    }
                    if (metallicMap != null && clone.HasProperty("_MetallicGlossMap"))
                    {
                        clone.SetTexture("_MetallicGlossMap", metallicMap);
                        if (clone.HasProperty("_GlossMapScale")) clone.SetFloat("_GlossMapScale", glossMapScale);
                        clone.EnableKeyword("_METALLICGLOSSMAP");
                    }
                    if (clone.HasProperty("_EmissionMap")) clone.SetTexture("_EmissionMap", emissionMap);
                    if (clone.HasProperty("_EmissionColor")) clone.SetColor("_EmissionColor", emission);
                    if (emits) clone.EnableKeyword("_EMISSION");
                    runtimeMaterials.Add(clone);
                    clones[material] = clone;
                    shared[i] = clone;
                    replaced = true;
                }
                if (replaced)
                {
                    renderer.sharedMaterials = shared;
                    renderer.receiveShadows = true;
                }
            }
        }

        readonly List<Renderer> targets = new List<Renderer>();
        readonly List<MaterialPropertyBlock> blocks = new List<MaterialPropertyBlock>();
        DuelFeedback feedback;
        int player, flashFrames, flashLength;
        float flashStrength, displayedFlash = -1;
        Vector3 hitPoint;
        Color hitColor = Color.white;

        public void Initialize(DollFightDemo demo, HumanoidReplay actor, int slot)
        {
            ownerDemo = demo;
            player = slot;
            feedback = demo.Feedback;
            if (actor == null || actor.ModelRoot == null) return;
            model=actor;
            Color rim=slot==0?new Color(1f,.88f,.91f):new Color(.82f,.94f,1f);
            Color aura=Color.Lerp(DuelUiArt.TeamPrimary(slot), DuelUiArt.AnimeGold, .35f);
            foreach(var renderer in actor.ModelRoot.GetComponentsInChildren<Renderer>(true))
            {
                var shared=renderer.sharedMaterials;
                for(int i=0;i<shared.Length;i++)
                {
                    var material=shared[i];
                    if(material==null || material.shader.name!="DollFight/Fighter Rim") continue;
                    var block=new MaterialPropertyBlock(); renderer.GetPropertyBlock(block,i);
                    block.SetColor(RimColorId,rim); block.SetFloat(RimPowerId,4.2f);
                    block.SetFloat(RimStrengthId,.48f); block.SetFloat(RimCrispId,.52f);
                    block.SetFloat(AuraPulseId,0); block.SetColor(AuraColorId,aura);
                    block.SetFloat(HitFlashId,0);
                    block.SetColor(HitColorId,hitColor);
                    bool face=IsFace(material.name);
                    bool atlas=material.GetFloat("_HasRegions") > .5f;
                    if(face)
                    {
                        block.SetFloat("_RampSoftness",.24f); block.SetFloat("_ShadowWeight",.30f);
                        block.SetFloat("_FaceNormalBlend",.38f);
                    }
                    if (face || atlas) block.SetVector("_FaceForward",FaceDirection(actor));
                    renderer.SetPropertyBlock(block,i);
                    targets.Add(renderer); slots.Add(i); faces.Add(face || atlas); blocks.Add(block);
                }
            }
            if (feedback != null) { feedback.Impacted += OnImpact; feedback.Cleared += OnCleared; }
        }

        void OnImpact(DuelImpact impact)
        {
            var contact = impact.contact;
            if (contact == null || impact.LightHit || impact.kind == DuelImpactKind.Dodge) return;
            if (feedback != null && feedback.intensity <= 0) return;
            if (contact.attacker == player && contact.comboCount >= 2 && impact.kind == DuelImpactKind.Hit)
                comboFlare = Mathf.Max(comboFlare, .42f);
            if (impact.kind == DuelImpactKind.Glancing && contact.damage <= 0) return;
            int victim = impact.kind == DuelImpactKind.Parry ? contact.attacker : contact.defender;
            if (victim != player && impact.kind != DuelImpactKind.Clash) return;
            hitPoint = impact.world;
            hitColor = Color.Lerp(impact.color, Color.white, .32f);
            float strength = impact.kind == DuelImpactKind.Block ? .42f : (impact.heavy || contact.critical || impact.kind == DuelImpactKind.GuardBreak) ? 1.4f : .82f;
            flashStrength = strength * Mathf.Clamp01(feedback.intensity);
            flashFrames = flashLength = impact.heavy || impact.kind == DuelImpactKind.GuardBreak ? 3 : 2;
            displayedFlash = -1; // Consecutive contacts may have equal strength at different positions.
        }

        void OnCleared() { flashFrames = 0; flashStrength = 0; comboFlare = 0; auraStrength = 0; }

        void LateUpdate()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
            comboFlare = Mathf.MoveTowards(comboFlare, 0, dt * 1.4f);
            var frame = ownerDemo?.CurrentFrame;
            bool ultReady = frame?.power != null && frame.power.Length > player && frame.power[player] >= LiveCombat.FullPower &&
                (frame.ultimateUsed == null || frame.ultimateUsed.Length <= player || !frame.ultimateUsed[player]) &&
                (frame.ultimateCooldown == null || frame.ultimateCooldown.Length <= player || frame.ultimateCooldown[player] <= 0) &&
                frame.roundState == "fighting";
            float targetAura = ultReady ? .52f + .26f * Mathf.Sin(Time.unscaledTime * 7.5f) : comboFlare;
            auraStrength = Mathf.MoveTowards(auraStrength, targetAura, dt * 3.2f);

            float value = flashFrames > 0 ? flashStrength * (flashFrames == flashLength ? 1f : .16f) : 0;
            bool changed = !Mathf.Approximately(value, displayedFlash) || !Mathf.Approximately(auraStrength, displayedAura) || hitColor != displayedHitColor;
            displayedFlash = value;
            displayedAura = auraStrength;
            displayedHitColor = hitColor;
            Vector3 facing=model!=null?FaceDirection(model):Vector3.forward;
            for(int i=0;i<targets.Count;i++)
            {
                if(targets[i]==null || (!changed && !faces[i])) continue;
                if(faces[i]) blocks[i].SetVector("_FaceForward",facing);
                blocks[i].SetFloat(HitFlashId,value);
                blocks[i].SetFloat(AuraPulseId, auraStrength);
                if(value>0)
                {
                    blocks[i].SetVector(HitPointId,hitPoint);
                    blocks[i].SetColor(HitColorId,hitColor);
                }
                targets[i].SetPropertyBlock(blocks[i],slots[i]);
            }
            if (flashFrames > 0) flashFrames--;
        }

        void OnDestroy()
        {
            if (feedback != null) { feedback.Impacted -= OnImpact; feedback.Cleared -= OnCleared; }
        }
    }
}
