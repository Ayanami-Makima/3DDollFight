using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace DollFight
{
    /// <summary>Selection-only actors. Never re-poses, relayers or changes combat actors or their materials.</summary>
    public sealed class SelectionPortraits : MonoBehaviour
    {
        const int PortraitLayer = 31;
        readonly Dictionary<string, RenderTexture[]> images = new Dictionary<string, RenderTexture[]>(StringComparer.Ordinal);
        readonly Dictionary<string, Texture2D> rosterImages = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        readonly List<Material> materials = new List<Material>();
        readonly Dictionary<string, HumanoidReplay> actors = new Dictionary<string, HumanoidReplay>(StringComparer.Ordinal);
        readonly Dictionary<string, Vector2> framing = new Dictionary<string, Vector2>(StringComparer.Ordinal);
        readonly RenderTexture[] tables = new RenderTexture[2];
        Camera lens;
        PortraitStudio studio;
        GameObject loadingActor;
        bool started, disposed;
        public bool Ready { get; private set; }
        public int LoadedCount => images.Count;
        public string Error { get; private set; }

        public Texture Get(string id, int side = 0) => id != null && images.TryGetValue(id, out var pair) ? pair[Mathf.Clamp(side, 0, 1)] : null;
        public Texture GetRoster(string id) => id != null && rosterImages.TryGetValue(id, out var image) ? image : null;

        public void Begin(CharacterCatalog catalog)
        {
            if (started) return;
            started = true; StartCoroutine(LoadAll(catalog));
        }

        IEnumerator LoadAll(CharacterCatalog catalog)
        {
            string root = Path.Combine(Application.streamingAssetsPath, "DollFight");
            foreach (var definition in catalog.Characters)
            {
                string motion;
                try
                {
                    var take=Path.Combine(root,"Interface",definition.id+".json");
                    motion=File.ReadAllText(File.Exists(take) ? take : Path.Combine(root,"player-1-motion.json"));
                }
                catch (Exception error) { Error = error.Message; Debug.LogException(error, this); yield break; }
                var task = CreateActor(definition, root, motion);
                while (!task.IsCompleted) yield return null;
                if (disposed) yield break;
                if (task.IsCanceled) yield break;
                if (task.IsFaulted)
                {
                    Error = task.Exception.GetBaseException().Message;
                    Debug.LogException(task.Exception.GetBaseException(), this);
                    if (loadingActor != null) Destroy(loadingActor);
                    loadingActor = null; continue;
                }
                var actor = task.Result;
                // Let skinning see the evaluated fighting pose before the isolated render.
                yield return new WaitForEndOfFrame();
                if (disposed || actor == null) yield break;
                try { Capture(definition.id, actor); }
                catch (Exception error) { Error = error.Message; Debug.LogException(error, this); }
                actors[definition.id] = actor;
                loadingActor.SetActive(false);
                loadingActor = null;
                yield return null;
            }
            Ready = images.Count == catalog.Characters.Count;
        }

        async Task<HumanoidReplay> CreateActor(CharacterDefinition definition, string root, string motion)
        {
            loadingActor = new GameObject("Selection portrait / " + definition.id);
            loadingActor.transform.SetParent(transform, false);
            // Hidden from every gameplay view, even while an asynchronous VRM is importing.
            loadingActor.transform.position = new Vector3(1000, 0, 0);
            var actor = loadingActor.AddComponent<HumanoidReplay>();
            actor.externallyDriven = true; actor.playing = false;
            if (definition.modelKind == "prefab")
            {
                var prefab = Resources.Load<GameObject>(definition.resourcePath);
                if (prefab == null) throw new FileNotFoundException("Missing selection model: " + definition.id);
                var model = Instantiate(prefab, loadingActor.transform);
                actor.existingHumanoid = model.GetComponent<Animator>();
            }
            await actor.LoadAsync(definition.modelKind == "vrm" ? Path.Combine(root, definition.modelFile) : null, motion);
            if (disposed || actor == null) return null;
            foreach (Transform node in loadingActor.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = PortraitLayer;
            foreach (var renderer in loadingActor.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                if (renderer is SkinnedMeshRenderer skin) skin.updateWhenOffscreen = true;
            }
            int first = materials.Count;
            DuelFighterVisuals.ApplyLitSurfaces(actor,materials);
            actor.Apply(0); actor.ProcessSecondary();
            for (int i = first; i < materials.Count; i++) materials[i].SetVector("_FaceForward",DuelFighterVisuals.FaceDirection(actor));
            return actor;
        }

        void Capture(string id, HumanoidReplay actor)
        {
            var go = new GameObject("Selection studio capture");
            var camera = go.AddComponent<Camera>(); camera.enabled = false;
            camera.cameraType = CameraType.Preview; camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear; camera.cullingMask = 1 << PortraitLayer;
            camera.nearClipPlane = .02f; camera.farClipPlane = 15;
            camera.allowHDR = true; camera.allowMSAA = true; camera.orthographic = true;
            var oldActive = RenderTexture.active;
            using var studio = new PortraitStudio(go.transform,1<<PortraitLayer);
            try
            {
                Vector3 hip = actor.Bones[0].position, head = actor.Bones[4].position;
                float floor = Mathf.Min(actor.Bones[13].position.y, actor.Bones[17].position.y);
                float height = Mathf.Max(.8f, head.y - floor);
                float bottom = hip.y - height * .38f;
                // SkinnedMeshRenderer.bounds can retain the imported animation envelope. Use the
                // evaluated four-weight world-space vertices, just like the native sole probe.
                var silhouette = UpperBodyVertices(actor.ModelRoot, bottom);
                if (silhouette.Count == 0) throw new InvalidOperationException("Portrait model has no upper-body surface: " + id);
                float top = head.y;
                foreach (var point in silhouette) top = Mathf.Max(top, point.y);
                framing[id] = new Vector2((top - floor) * .5f - height * .042f, (top - floor) + height * .20f);
                images[id] = new RenderTexture[2];
                // The small roster has its own face/shoulder composition. A wide hat must not
                // shrink the identifiable face just because the large poster fits its silhouette.
                camera.aspect = 1;
                camera.orthographicSize = height * .36f;
                Vector3 faceTarget = head - Vector3.up * height * .078f;
                faceTarget.y = Mathf.Max(faceTarget.y, top - camera.orthographicSize + height * .018f);
                camera.transform.position = faceTarget + new Vector3(.85f, .04f, 3.5f);
                camera.transform.LookAt(faceTarget);

                var roster = new RenderTexture(400, 400, 24, RenderTextureFormat.ARGB32) {
                    name = id + " roster face", antiAliasing = 4, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
                };
                try
                {
                    roster.Create(); studio.Render(camera,roster);
                    RenderTexture.active=roster;
                    var face=new Texture2D(400,400,TextureFormat.RGBA32,true);
                    face.ReadPixels(new Rect(0,0,400,400),0,0,false);
                    var pixels=face.GetPixels32();
                    for(int i=0;i<pixels.Length;i++)
                    {
                        float x=i%400,y=i/400;
                        float lower=(y+.12f*x-39)/79;
                        float side=Mathf.Min(x,399-x)/27;
                        pixels[i].a=(byte)(pixels[i].a*FoyerArt.Ease(lower)*FoyerArt.Ease(side));
                    }
                    face.SetPixels32(pixels); face.Apply(true,true);
                    rosterImages[id]=face;
                }
                finally { RenderTexture.active=oldActive; roster.Release(); Destroy(roster); }
            }
            finally
            {
                camera.targetTexture = null; RenderTexture.active = oldActive;
                Destroy(go);
            }
        }

        internal static void AccumulateSkin(SkinnedMeshRenderer renderer,List<Vector3> points,float bottom)
        {
            var mesh = renderer.sharedMesh;
            var vertices = mesh.vertices; var weights = mesh.boneWeights;
            var binds = mesh.bindposes; var bones = renderer.bones;
            var palette = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length && i < binds.Length; i++)
                if (bones[i] != null) palette[i] = bones[i].localToWorldMatrix * binds[i];
            for (int i = 0; i < vertices.Length && i < weights.Length; i++)
            {
                var weight = weights[i]; var vertex = vertices[i];
                Vector3 point = WeightedPoint(palette, weight.boneIndex0, weight.weight0, vertex) +
                    WeightedPoint(palette, weight.boneIndex1, weight.weight1, vertex) +
                    WeightedPoint(palette, weight.boneIndex2, weight.weight2, vertex) +
                    WeightedPoint(palette, weight.boneIndex3, weight.weight3, vertex);
                if (point.y >= bottom) points.Add(point);
            }
        }

        static List<Vector3> UpperBodyVertices(Transform modelRoot, float bottom)
        {
            var points = new List<Vector3>();
            foreach (var renderer in modelRoot.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer.sharedMesh == null) continue;
                AccumulateSkin(renderer,points,bottom);
            }
            foreach (var renderer in modelRoot.GetComponentsInChildren<MeshRenderer>())
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                foreach (var vertex in filter.sharedMesh.vertices)
                {
                    var point = renderer.transform.TransformPoint(vertex);
                    if (point.y >= bottom) points.Add(point);
                }
            }
            return points;
        }

        static Vector3 WeightedPoint(Matrix4x4[] palette, int index, float weight, Vector3 vertex) =>
            weight > 0 && index >= 0 && index < palette.Length ? palette[index].MultiplyPoint3x4(vertex) * weight : Vector3.zero;

        // Only the two visible views need full-size framebuffers. Re-use the loaded
        // rigs even for a mirror match, with separate view and animation clocks.
        public void Turntable(string id, int side, float yaw, float seconds, float inspection)
        {
            RenderPose(id,side,yaw,seconds,inspection,false);
        }

        internal void CoverPose(string id,int side,float yaw,float seconds)
        {
            RenderPose(id,side,yaw,seconds,0,true);
        }

        void RenderPose(string id,int side,float yaw,float seconds,float inspection,bool cover)
        {
            if (!actors.TryGetValue(id, out var actor) || !framing.TryGetValue(id, out var span)) return;
            if (lens == null)
            {
                var root = new GameObject("Roster light stage");
                root.transform.SetParent(transform, false);
                lens = root.AddComponent<Camera>();
                lens.enabled = false;
                lens.cameraType = CameraType.Preview;
                lens.clearFlags = CameraClearFlags.SolidColor;
                lens.backgroundColor = Color.clear;
                lens.cullingMask = 1 << PortraitLayer;
                lens.nearClipPlane = .05f; lens.farClipPlane = 16;
                lens.aspect = 1; lens.fieldOfView = 24;
                studio = new PortraitStudio(root.transform, lens.cullingMask, true);
            }
            if (tables[side] == null)
            {
                tables[side] = new RenderTexture(1024,1024,24,RenderTextureFormat.ARGB32) {
                    name = "Selection view " + side, antiAliasing = 2, filterMode = FilterMode.Bilinear
                };
                tables[side].Create();
            }

            actor.gameObject.SetActive(true);
            try
            {
                // Time always advances. The take already includes the cross-faded
                // seam, so a ready click never rewinds an active punch or kick.
                float sample=Mathf.Repeat(seconds,actor.Duration+1f/30f);
                actor.Apply(sample);
                var b = actor.Bones;
                actor.ProcessSecondary();
                var target = b[0].position;
                float floor=Mathf.Min(b[13].position.y,b[17].position.y);
                target.y = floor + span.x + span.y*.035f*(1-inspection);
                var view=Quaternion.Euler(0,yaw,0)*new Vector3(side==0?.52f:-.52f,.023f,1).normalized;
                float scale=Mathf.LerpUnclamped(1f,1.32f,inspection);
                if(cover)
                {
                    // Anchor the composition on the eyes, leaving the lower
                    // half outside the frame. The camera still orbits a 3D rig.
                    target=Vector3.Lerp(target,b[4].position,.82f);
                    target.y=floor+span.y*.581f;
                    view.y=-.052f;
                    scale=.79f;
                }
                lens.transform.position=target+view*(span.y*.5f*scale/Mathf.Tan(12*Mathf.Deg2Rad));
                lens.transform.LookAt(target);
                studio.Render(lens, tables[side],poster:cover);
                images[id][side] = tables[side];
            }
            finally { actor.gameObject.SetActive(false); }
        }

        void OnDestroy()
        {
            disposed = true; StopAllCoroutines();
            if (loadingActor != null) Destroy(loadingActor);
            studio?.Dispose();
            foreach (var texture in tables)
                if (texture != null) { texture.Release(); Destroy(texture); }
            foreach (var texture in rosterImages.Values) if (texture != null) Destroy(texture);
            foreach (var material in materials) if (material != null) Destroy(material);
            images.Clear(); rosterImages.Clear(); materials.Clear();
        }
    }

    // The capture is synchronous. Restore all scene lighting before another camera renders.
    internal sealed class PortraitStudio : IDisposable
    {
        readonly AmbientMode mode = RenderSettings.ambientMode;
        readonly Color ambient = RenderSettings.ambientLight;
        readonly Color sky = RenderSettings.ambientSkyColor, equator = RenderSettings.ambientEquatorColor, ground = RenderSettings.ambientGroundColor;
        readonly Light sun = RenderSettings.sun;
        readonly Vector4 rim = Shader.GetGlobalVector("_DuelRimDir");
        readonly Color shadow = Shader.GetGlobalColor("_DuelShadowColor");
        readonly Dictionary<Light,int> sceneMasks = new Dictionary<Light,int>();
        readonly Light key, fill, back;
        readonly Transform parent;
        readonly Material grade;

        readonly bool isolated;
        public PortraitStudio(Transform parent,int mask, bool isolated = false)
        {
            this.parent=parent;
            this.isolated=isolated;
            var shader=Resources.Load<Shader>("DollFight/Shaders/ScreenEffects");
            if (shader!=null && shader.isSupported && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf))
                grade=new Material(shader) { hideFlags=HideFlags.HideAndDontSave };
            foreach(var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if((light.cullingMask&mask)!=0) { sceneMasks[light]=light.cullingMask; light.cullingMask&=~mask; }
            key=Light("Portrait key",new Color(1,.96f,.92f),.96f,mask);
            fill=Light("Portrait fill",new Color(.76f,.88f,1),.26f,mask);
            back=Light("Portrait backlight",new Color(.86f,.96f,1),.88f,mask);
            if (isolated) { key.enabled=fill.enabled=back.enabled=false; return; }
            RenderSettings.sun=key;
            RenderSettings.ambientMode=AmbientMode.Flat; RenderSettings.ambientLight=new Color(.36f,.40f,.52f);
            Shader.SetGlobalColor("_DuelShadowColor",new Color(.54f,.60f,.82f));
        }

        Light Light(string name,Color tint,float strength,int mask)
        {
            var light=new GameObject(name).AddComponent<Light>(); light.transform.SetParent(parent,false);
            light.type=LightType.Directional; light.color=tint; light.intensity=strength;
            light.renderMode=LightRenderMode.ForcePixel; light.cullingMask=mask; light.shadows=LightShadows.None;
            return light;
        }

        public void Render(Camera camera, RenderTexture target, SurfaceAssembly assembly=null, float progress=1, bool poster=false)
        {
            var oldRim=Shader.GetGlobalVector("_DuelRimDir");
            if (isolated) key.enabled=fill.enabled=back.enabled=true;
            var previousShadow=Shader.GetGlobalColor("_DuelShadowColor");
            if(poster)
            {
                key.intensity=1.23f;
                fill.intensity=.39f;
                back.intensity=1.01f;
                Shader.SetGlobalColor("_DuelShadowColor",new Color(.81f,.66f,.70f));
            }
            var rotation=camera.transform.rotation;
            key.transform.rotation=rotation*(poster?Quaternion.Euler(15,-12,0):Quaternion.Euler(21,-30,0));
            fill.transform.rotation=rotation*Quaternion.Euler(8,48,0);
            back.transform.rotation=rotation*Quaternion.Euler(15,155,0);
            Shader.SetGlobalVector("_DuelRimDir",-back.transform.forward);
            var previous=camera.targetTexture;
            var active=RenderTexture.active;
            var hdr=grade==null ? null : RenderTexture.GetTemporary(target.width,target.height,24,
                RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear,target.antiAliasing);
#if UNITY_EDITOR
            // This one-shot render is cached for the menu's lifetime. Never cache the
            // editor's cyan placeholder while a new fighter shader variant compiles.
            bool asyncCompilation = UnityEditor.ShaderUtil.allowAsyncCompilation;
#endif
            try
            {
#if UNITY_EDITOR
                UnityEditor.ShaderUtil.allowAsyncCompilation = false;
#endif
                camera.targetTexture=hdr!=null?hdr:target;
                if (assembly==null) camera.Render(); else assembly.Render(camera,progress);
                if (hdr!=null) Graphics.Blit(hdr,target,grade,4);
            }
            finally
            {
                if(poster)
                {
                    key.intensity=.96f; fill.intensity=.26f; back.intensity=.88f;
                    Shader.SetGlobalColor("_DuelShadowColor",previousShadow);
                }
                if (isolated)
                {
                    key.enabled=fill.enabled=back.enabled=false;
                    Shader.SetGlobalVector("_DuelRimDir",oldRim);
                }
#if UNITY_EDITOR
                UnityEditor.ShaderUtil.allowAsyncCompilation = asyncCompilation;
#endif
                camera.targetTexture=previous;
                RenderTexture.active=active;
                if (hdr!=null) RenderTexture.ReleaseTemporary(hdr);
            }
        }

        public void Dispose()
        {
            key.enabled=fill.enabled=back.enabled=false;
            if (grade!=null) UnityEngine.Object.Destroy(grade);
            foreach(var pair in sceneMasks) if(pair.Key!=null) pair.Key.cullingMask=pair.Value;
            if (isolated) return;
            RenderSettings.sun=sun;
            RenderSettings.ambientLight=ambient;
            RenderSettings.ambientSkyColor=sky; RenderSettings.ambientEquatorColor=equator; RenderSettings.ambientGroundColor=ground;
            RenderSettings.ambientMode=mode;
            Shader.SetGlobalVector("_DuelRimDir",rim); Shader.SetGlobalColor("_DuelShadowColor",shadow);
        }
    }
}
