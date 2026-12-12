using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using static DollFight.FoyerArt;

namespace DollFight
{
    // Owns the cameras only between commit and the round controller's real countdown.
    [DefaultExecutionOrder(20000)]
    public sealed class DuelSceneTransition : MonoBehaviour
    {
        enum Phase { Loading, Venue, Player, Return }
        const int DemonstrationLayer = 30;
        const int BothFighters = (1 << 8) | (1 << 10) | (1 << 12) | (1 << 13);
        static DuelSceneTransition instance;
        public static bool IsActive => instance != null;
        const float ReturnDuration = .83f;
        // Replay has no LiveRounds clock. Keep playback stopped for the three beats.
        internal static float ReplayCountdown(DollFightDemo demo) =>
            instance != null && instance.owner == demo && !demo.LiveMode &&
            instance.phase == Phase.Return && instance.age >= ReturnDuration
                ? Mathf.Max(0, ReturnDuration + 3 - instance.age) : 0;
        DollFightDemo owner;
        AsyncOperation loading;
        int previousId, player, savedMask;
        readonly string[] names = new string[2];
        string stage;
        Phase phase;
        float age, hold, acceptedAt = -1, seconds;
        FoyerArt art;
        Camera main, isolate;
        RenderTexture fighter;
        Vector3 home, start, focus;
        Quaternion homeRot, startRot, focusRot;
        float homeFov, startFov, focusFov;
        bool closing;
        readonly int[] versions = new int[2];
        readonly bool[] enrolled = new bool[2];
        readonly bool[] insets = new bool[4];
        Transform mannequin;
        readonly Transform[] guideBones = new Transform[11];
        PortraitStudio lighting;
        static readonly int[] ArmBones = { 5, 6, 8, 9 };
        readonly Mote[] points = new Mote[850];
        int pointCount;
        struct Mote { public Vector2 pixel; public Color color; }

        public static void Begin(DollFightDemo demo, string targetScene, string targetStage, string playerOne, string playerTwo)
        {
            if (demo == null || instance != null) return;
            var go = new GameObject("Doll Fight / entrance");
            DontDestroyOnLoad(go);
            var t = instance = go.AddComponent<DuelSceneTransition>();
            t.owner = demo; t.previousId = demo.GetInstanceID();
            t.stage = targetStage;
            t.names[0] = playerOne; t.names[1] = playerTwo;
            demo.SelectionScreen?.Hide();
            demo.SetIntroLocked(true);
            try
            {
                t.loading = SceneManager.LoadSceneAsync(targetScene);
                if (t.loading == null) throw new InvalidOperationException("Unable to open " + targetScene);
            }
            catch (Exception e) { Debug.LogException(e); t.Finish(true); }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { instance = null; }

        void Prepare()
        {
            main = owner.MainCamera;
            home = main.transform.position; homeRot = main.transform.rotation;
            homeFov = main.fieldOfView; savedMask = main.cullingMask;
            main.cullingMask &= ~(BothFighters | (1 << DemonstrationLayer));
            for (int p=0; p<2; p++)
            {
                Camera a = owner.PlayerWorldCamera(p), b = owner.PlayerBodyCamera(p);
                insets[p*2] = a.enabled; insets[p*2+1] = b.enabled;
                a.enabled = b.enabled = false;
            }
            var go = new GameObject("Entrance / silhouette");
            go.transform.SetParent(transform, false);
            isolate = go.AddComponent<Camera>();
            isolate.enabled = false; isolate.cameraType = CameraType.Preview;
            isolate.clearFlags = CameraClearFlags.SolidColor;
            isolate.backgroundColor = Color.clear; isolate.aspect = 16f/9f;
            isolate.nearClipPlane = .045f;
            isolate.cullingMask = 1 << DemonstrationLayer;
            lighting = new PortraitStudio(go.transform,isolate.cullingMask,true);
            int w = Mathf.Clamp(Mathf.RoundToInt(owner.ArenaPixels.width),960,1920);
            fighter = new RenderTexture(w,w*9/16,24,RenderTextureFormat.ARGB32) {
                name="Entrance / isolated figure", antiAliasing=2, filterMode=FilterMode.Bilinear
            };
            fighter.Create();
            SetShot(Phase.Venue, home, homeRot, homeFov);
            if (!DuelParticleDirector.Enabled) return;
            var old = main.targetTexture; var rect = main.rect;
            var sample = RenderTexture.GetTemporary(480,270,24);
            try
            {
                main.targetTexture=sample; main.rect=new Rect(0,0,1,1);
                main.Render();
                ReadSurface(sample,false);
            }
            finally
            {
                main.targetTexture=old; main.rect=rect;
                RenderTexture.ReleaseTemporary(sample);
            }
        }

        void SetShot(Phase next, Vector3 end, Quaternion rotation, float fov)
        {
            start = main.transform.position; startRot = main.transform.rotation; startFov = main.fieldOfView;
            focus = end; focusRot = rotation; focusFov = fov;
            phase = next; age = hold = 0; acceptedAt = -1; pointCount = 0;
        }

        void Portrait(int p)
        {
            player = p;
            enrolled[p] = false;
            var bones = owner.Actors[p].Bones;
            float floor = Mathf.Min(bones[13].position.y,bones[17].position.y);
            float height = Mathf.Max(.85f,bones[4].position.y - floor);
            var target = bones[0].position;
            target.y = floor + height * .61f;
            var outward = p == 0 ? Vector3.left : Vector3.right;
            var look = Quaternion.LookRotation((-outward - Vector3.forward * .15f - Vector3.up * .045f).normalized);
            var center = target + look * Vector3.right * (.49f * height);
            float portraitFov=2*Mathf.Atan(Mathf.Tan(17*Mathf.Deg2Rad)*FoyerArt.Canvas.height/1080)*Mathf.Rad2Deg;
            SetShot(Phase.Player, center - look * Vector3.forward * (height * 2.79f), look, portraitFov);
            MakeDemonstration(owner.Actors[p],outward);
            Debug.Log("DOLLFIGHT_ENTRANCE player=" + (p+1));
        }

        void Fly(float duration)
        {
            float u = Ease(age/duration);
            main.transform.SetPositionAndRotation(Vector3.Lerp(start,focus,u),Quaternion.Slerp(startRot,focusRot,u));
            main.fieldOfView = Mathf.Lerp(startFov,focusFov,u) + Mathf.Sin(Mathf.PI*u)*5;
        }

        void LateUpdate()
        {
            if (closing) return;
            float dt = Mathf.Min(.06f,Time.unscaledDeltaTime);
            seconds += dt; age += dt;
            try
            {
                if (phase == Phase.Loading)
                {
                    if (loading == null || !loading.isDone) return;
                    if (owner == null || owner.GetInstanceID() == previousId)
                        owner = FindFirstObjectByType<DollFightDemo>();
                    if (owner == null || owner.GetInstanceID()==previousId || !owner.Ready || !owner.EnvironmentReady)
                    {
                        if ((owner != null && owner.LoadFailed) || seconds > 90) Finish(false);
                        return;
                    }
                    owner.SetIntroLocked(true);
                    if (age > .68f) Prepare();
                    return;
                }
                if (owner == null || main == null) { Finish(false); return; }
                if (Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1)) { Finish(true); return; }
                if (phase == Phase.Venue)
                {
                    main.fieldOfView = homeFov + 6*(1-Out(age/1.55f));
                    if (age >= 1.68f) Portrait(0);
                }
                else if (phase == Phase.Player)
                {
                    Fly(.49f);
                    if (age >= .27f) RenderFigure();
                    if (age < 1.60f) return;
                    bool live = owner.LiveMode;
                    if (acceptedAt < 0)
                    {
                        hold = !live || owner.ArmsExtended(player) ? hold + dt : 0;
                        if (hold >= .46f)
                        {
                            acceptedAt = age;
                            enrolled[player] = true;
                            versions[player] = owner.BindingVersion(player);
                            owner.Soundscape?.UiConfirm();
                            Debug.Log("DOLLFIGHT_ENTRANCE ready=" + (player+1) + " live=" + live);
                        }
                    }
                    else if (age-acceptedAt > .62f)
                    {
                        int missing = Missing();
                        if (missing >= 0) Portrait(missing);
                        else
                        {
                            ClearDemonstration();
                            SetShot(Phase.Return, home, homeRot, homeFov);
                        }
                    }
                }
                else
                {
                    Fly(.77f);
                    if (age >= .35f) main.cullingMask = savedMask;
                    if (age >= ReturnDuration && ReplayCountdown(owner) <= 0)
                    {
                        int missing = Missing();
                        if (missing < 0) Finish(false);
                        else { main.cullingMask &= ~(BothFighters | (1 << DemonstrationLayer)); Portrait(missing); }
                    }
                }
            }
            catch (Exception e) { Debug.LogException(e); Finish(true); }
        }

        int Missing()
        {
            for (int i=0;i<(owner.LiveSingleCamera ? 1 : 2);i++)
                if (!enrolled[i] || (owner.LiveMode && (!owner.LivePlayerTracked(i) || versions[i] != owner.BindingVersion(i)))) return i;
            return -1;
        }

        // A held sensor pose can arrive late, or not at all. Copy only transforms and
        // display surfaces. No sensor targets, controllers, animators or physics are copied.
        void MakeDemonstration(HumanoidReplay actor, Vector3 forward)
        {
            ClearDemonstration();
            var sourceRoot=actor.ModelRoot;
            mannequin=new GameObject("Entrance / demonstration").transform;
            mannequin.SetParent(transform,false);
            mannequin.SetPositionAndRotation(sourceRoot.position,sourceRoot.rotation);
            mannequin.localScale=sourceRoot.lossyScale;
            var nodes=new Dictionary<Transform,Transform> { [sourceRoot]=mannequin };
            Transform Copy(Transform src)
            {
                if (src==null) return null;
                if (nodes.TryGetValue(src,out var dst)) return dst;
                dst=new GameObject(src.name).transform;
                dst.SetParent(src.IsChildOf(sourceRoot) ? Copy(src.parent) : mannequin,false);
                dst.SetPositionAndRotation(src.position,src.rotation);
                dst.localScale=src.localScale;
                nodes[src]=dst;
                return dst;
            }
            for (int i=0;i<guideBones.Length;i++) guideBones[i]=Copy(actor.Bones[i]);
            var properties=new MaterialPropertyBlock();
            foreach(var src in sourceRoot.GetComponentsInChildren<Renderer>())
            {
                if (!src.enabled || src.gameObject.layer!=8+player*2) continue;
                var go=Copy(src.transform).gameObject;
                go.layer=DemonstrationLayer;
                Renderer dst;
                if (src is SkinnedMeshRenderer skin && skin.sharedMesh!=null)
                {
                    var copy=go.AddComponent<SkinnedMeshRenderer>();
                    copy.sharedMesh=skin.sharedMesh;
                    copy.bones=Array.ConvertAll(skin.bones,Copy);
                    copy.rootBone=Copy(skin.rootBone);
                    copy.localBounds=skin.localBounds;
                    copy.updateWhenOffscreen=true;
                    for(int i=0;i<copy.sharedMesh.blendShapeCount;i++)
                        copy.SetBlendShapeWeight(i,skin.GetBlendShapeWeight(i));
                    dst=copy;
                }
                else if (src is MeshRenderer && src.TryGetComponent<MeshFilter>(out var mesh))
                {
                    go.AddComponent<MeshFilter>().sharedMesh=mesh.sharedMesh;
                    dst=go.AddComponent<MeshRenderer>();
                }
                else continue;
                dst.sharedMaterials=src.sharedMaterials;
                src.GetPropertyBlock(properties);
                properties.SetVector("_FaceForward",forward);
                dst.SetPropertyBlock(properties);
                dst.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                dst.receiveShadows=false;
            }
            Vector3 facing=Vector3.Cross(guideBones[8].position-guideBones[5].position,Vector3.up);
            if(facing.sqrMagnitude>.001f)
                guideBones[0].rotation=Quaternion.FromToRotation(facing,forward)*guideBones[0].rotation;
            // Begin with the model’s own wrist and elbow alignment, independent of the last live pose.
            for (int i=5;i<=10;i++)
                guideBones[i].rotation=guideBones[0].rotation*actor.BindRelativeRotation(0,i);
        }

        void ClearDemonstration()
        {
            if (mannequin==null) return;
            mannequin.gameObject.SetActive(false);
            Destroy(mannequin.gameObject);
            mannequin=null;
        }

        void RenderFigure()
        {
            var b = guideBones;
            isolate.transform.SetPositionAndRotation(main.transform.position,main.transform.rotation);
            isolate.fieldOfView = 2*Mathf.Atan(Mathf.Tan(main.fieldOfView*.5f*Mathf.Deg2Rad)*1080/FoyerArt.Canvas.height)*Mathf.Rad2Deg;
            var axis = Vector3.ProjectOnPlane(b[8].position-b[5].position,Vector3.up).normalized;
            float angle = Mathf.Lerp(-67,0,Ease((age-.86f)/.74f)) * Mathf.Deg2Rad;
            for (int i=0;i<4;i++)
            {
                int j = ArmBones[i];
                var arm = axis * ((i < 2 ? -1 : 1) * Mathf.Cos(angle)) + Vector3.up*Mathf.Sin(angle);
                b[j].rotation = Quaternion.FromToRotation(b[j+1].position-b[j].position,arm) * b[j].rotation;
            }
            lighting.Render(isolate,fighter);
            if (DuelParticleDirector.Enabled && pointCount==0 && age >= .46f && age < .65f) ReadSurface(fighter,true);
        }

        // Sample real projected stage / skinned actor colours once per shot. No readback per frame.
        void ReadSurface(RenderTexture source,bool silhouette)
        {
            const int w=240,h=135;
            var small = RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(w,h,TextureFormat.RGBA32,false);
            var old = RenderTexture.active;
            try
            {
                Graphics.Blit(source,small); RenderTexture.active=small;
                pixels.ReadPixels(new Rect(0,0,w,h),0,0,false);
                var values = pixels.GetPixels32();
                var span = silhouette ? new Rect(0,0,1920,1080) : FoyerArt.Canvas;
                for (int i=0;i<w*h && pointCount<points.Length;i++)
                {
                    int k = i * 7919 % (w*h);
                    if (silhouette && values[k].a < 90) continue;
                    points[pointCount++] = new Mote { pixel=new Vector2(span.x+(k%w+.5f)*span.width/w,
                        span.yMax-(k/w+.5f)*span.height/h), color=values[k] };
                }
            }
            finally { RenderTexture.active=old; Destroy(pixels); RenderTexture.ReleaseTemporary(small); }
        }
        void OnGUI()
        {
            if (closing || Event.current.type != EventType.Repaint) return;
            art ??= new FoyerArt();
            var old=GUI.matrix; var color=GUI.color; int depth=GUI.depth;
            try
            {
                GUI.depth=100; GUI.matrix=FoyerArt.Matrix; GUI.color=Color.white;
                var full=FoyerArt.Canvas;
                if (phase==Phase.Loading)
                {
                    Fill(full,Ink);
                    Embers(seconds,88,.8f);
                    float r=107+9*Mathf.Sin(seconds*5);
                    Draw(Center(960,461,r,r),art.Mark,Color.white);
                    art.Display(Center(960,591,1150,124),StageCatalog.Get(stage).displayName,84,Ivory);
                    art.Label(Center(960,689,550,56),StageCatalog.Get(stage).subtitle,27,Ash);
                    return;
                }
                if (phase==Phase.Venue)
                {
                    Assemble(Mathf.Clamp01(age/1.42f),false);
                    return;
                }
                if (phase==Phase.Return)
                {
                    Fill(full,Alpha(Ink,1-Ease((age-.09f)/.42f)));
                    Fill(full,Alpha(Ivory,.72f*Mathf.Exp(-Mathf.Abs(age-.35f)*14)));
                    Embers(seconds,96,1-Ease(age/.9f));
                    return;
                }
                float appear=Ease((age-.23f)/.36f);
                Fill(full,Alpha(Ink,.36f + .64f*(1-appear)));
                Shade(.84f,.44f);
                if (age>.3f) Assemble(Mathf.Clamp01((age-.32f)/.92f),true);
                if (age>.6f) Guide();
                if (acceptedAt>=0) Fill(full,Alpha(Ink,Ease((age-acceptedAt-.39f)/.23f)));
            }
            finally { GUI.matrix=old; GUI.color=color; GUI.depth=depth; }
        }

        void Assemble(float progress,bool person)
        {
            Color tint=person ? Side(player) : Amber;
            var span=person ? new Rect(0,0,1920,1080) : FoyerArt.Canvas;
            float front=span.yMax+110-(span.height+270)*progress;
            if (person)
            {
                float height=Mathf.Clamp(1080-front,0,1080);
                if (height>0) GUI.DrawTextureWithTexCoords(new Rect(0,1080-height,1920,height),fighter,new Rect(0,0,1,height/1080),true);
            }
            else
            {
                float column=span.width/96;
                for(int i=0;i<96;i++)
                {
                    float edge=Mathf.Clamp(front + (Noise(i)-.5f)*72 + (i-48)*1.1f,span.y,span.yMax);
                    if (edge<=span.y) continue;
                    float x=span.x+i*column;
                    Fill(new Rect(x,span.y,column+1,edge-span.y),Ink);
                    if (edge<span.yMax) Fill(new Rect(x,edge,column,2+Noise(i)*6),Alpha(Ivory,.66f));
                }
            }
            if (progress>=1) return;
            float mid=person ? 645 : 960;
            float width=person ? 855 : span.width*1.2f;
            float light=Mathf.Sin(Mathf.PI*progress);
            Draw(Center(mid,front,width*1.35f,178),DuelUiArt.Glow,Alpha(tint,.56f*light));
            Draw(Center(mid,front,width,13),DuelUiArt.Glow,Alpha(Ivory,light));
            if (!DuelParticleDirector.Enabled) return;
            for(int i=0;i<pointCount;i++)
            {
                var point=points[i];
                float delta=(front-point.pixel.y)/405f;
                if (delta<-.21f || delta>1) continue;
                float u=Mathf.Max(0,delta), spread=u*u;
                float x=point.pixel.x+(Noise(i)-.5f)*spread*1160 + Mathf.Sin(seconds*6+i)*u*29;
                float y=point.pixel.y-spread*(Noise(597+i)*310+55);
                float a=Mathf.Clamp01(1-u)*Mathf.Clamp01(1+delta*5);
                Color c=Color.Lerp(point.color,i%6==0 ? tint:Ivory,.26f+.7f*Noise(i+33));
                float r=(1.65f+Noise(i+128)*5)*(person ? .8f : 1.1f);
                Fill(Center(x,y,r*(i%7==0 ? 3 : 1),r),Alpha(c,a));
                if (i%8==0) Draw(Center(x,y,r*10,r*10),DuelUiArt.Glow,Alpha(tint,.68f*a));
            }
        }

        void Guide()
        {
            Color tint=Side(player);
            float alpha=Ease((age-.6f)/.43f);
            float x=1172+55*(1-alpha);
            float amount=Mathf.Clamp01(hold/.46f);
            bool ready=acceptedAt>=0;
            var guide=GUI.color;
            GUI.color=Alpha(Color.white,alpha);
            art.Display(new Rect(x,287,620,78),"P"+(player+1),63,tint,TextAnchor.MiddleLeft);
            var name=names[player].ToUpperInvariant();
            art.Display(new Rect(x-2,352,690,125),name,name.Length>11?71:100,Ivory,TextAnchor.MiddleLeft);
            if (owner.LiveMode)
            {
                art.Label(new Rect(x,504,660,105),ready ? "绑定成功" : "双臂平举",59,ready?tint:Ivory,TextAnchor.MiddleLeft,true);
                string tip=ready ? (Missing()<0 ? "双方就绪" : "准备完毕") :
                    !owner.LivePlayerTracked(player) && age>5 ? "请确保全身入镜，并保持双臂平举" : "面向摄像头，将双臂伸直至肩高";
                art.Label(new Rect(x,620,712,57),tip,29,Ash,TextAnchor.MiddleLeft);
                Fill(new Rect(x,714,478,5),Alpha(Ivory,.23f));
                Fill(new Rect(x,714,478*amount,5),tint);
                if (amount>0) Draw(Center(x+478*amount,717,78,41),DuelUiArt.Glow,tint);
                if (!ready && age>5) art.Label(new Rect(x,775,658,46),"Esc  返回选角     F1  查看摄像头状态",23,Ash,TextAnchor.MiddleLeft);
            }
            GUI.color=guide;
        }

        void Restore()
        {
            ClearDemonstration();
            if (main!=null)
            {
                main.cullingMask=savedMask;
                main.transform.SetPositionAndRotation(home,homeRot);
                main.fieldOfView=homeFov;
                if (owner!=null) for(int i=0;i<2;i++)
                {
                    var a=owner.PlayerWorldCamera(i); var b=owner.PlayerBodyCamera(i);
                    if (a!=null) a.enabled=insets[i*2];
                    if (b!=null) b.enabled=insets[i*2+1];
                }
                main=null;
            }
            if (owner!=null) owner.SetIntroLocked(false);
        }

        void Finish(bool back)
        {
            closing=true;
            Restore();
            instance=null;
            if (back && owner!=null) owner.CancelEntrance();
            Destroy(gameObject);
        }
        void OnDestroy()
        {
            if (instance==this) { instance=null; Restore(); }
            lighting?.Dispose();
            if (fighter!=null) { fighter.Release(); Destroy(fighter); }
            art?.Dispose();
        }
    }
}
