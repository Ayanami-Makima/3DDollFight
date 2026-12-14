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
        SurfaceAssembly assembly;
        const float VenueTime = 2.64f, BuildTime = 1.68f, LiftAt = .48f + BuildTime;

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
            main.cullingMask &= ~(BothFighters | (1 << DemonstrationLayer) | (1 << SurfaceAssembly.FlightLayer));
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
            isolate.transform.SetPositionAndRotation(home,homeRot);
            isolate.fieldOfView=homeFov+8;
            isolate.cullingMask=main.cullingMask;
            isolate.backgroundColor=Ink;
            Color light=stage switch
            {
                "saint-maurice" => new Color32(255,193,105,255),
                "cloud" => new Color32(126,232,210,255),
                "dohyo" => new Color32(255,129,86,255),
                "orrery" => new Color32(176,157,255,255),
                _ => new Color32(85,201,255,255)
            };
            assembly=new SurfaceAssembly(transform,isolate,null,light);
            owner.Soundscape?.PlayVenueAssembly();
        }

        void RenderVenue()
        {
            float t = Mathf.Clamp01(age/VenueTime);
            isolate.fieldOfView=homeFov+8*(1-Out(t));
            var previous=RenderTexture.active;
            try
            {
                isolate.targetTexture=fighter;
                assembly.Render(isolate,t);
            }
            finally
            {
                isolate.targetTexture=null;
                RenderTexture.active=previous;
            }
        }

        void SetShot(Phase next, Vector3 end, Quaternion rotation, float fov)
        {
            start = main.transform.position; startRot = main.transform.rotation; startFov = main.fieldOfView;
            focus = end; focusRot = rotation; focusFov = fov;
            phase = next; age = hold = 0; acceptedAt = -1;
        }

        void Portrait(int p)
        {
            assembly?.Dispose(); assembly=null;
            isolate.cullingMask=1<<DemonstrationLayer;
            isolate.backgroundColor=Color.clear;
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
                    RenderVenue();
                    if (age >= VenueTime + .21f) Portrait(0);
                }
                else if (phase == Phase.Player)
                {
                    Fly(.49f);
                    if (age >= .47f) RenderFigure();
                    if (age < LiftAt+.82f) return;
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
                        else { main.cullingMask &= ~(BothFighters | (1 << DemonstrationLayer) | (1 << SurfaceAssembly.FlightLayer)); Portrait(missing); }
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
            assembly?.Dispose(); assembly=null;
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
            float angle = Mathf.Lerp(-67,0,Ease((age-LiftAt)/.82f)) * Mathf.Deg2Rad;
            for (int i=0;i<4;i++)
            {
                int j = ArmBones[i];
                var arm = axis * ((i < 2 ? -1 : 1) * Mathf.Cos(angle)) + Vector3.up*Mathf.Sin(angle);
                b[j].rotation = Quaternion.FromToRotation(b[j+1].position-b[j].position,arm) * b[j].rotation;
            }
            float fraction = Mathf.Clamp01((age-.48f)/BuildTime);
            if (fraction<1) assembly ??= new SurfaceAssembly(transform,isolate,mannequin,Side(player));
            else if (assembly!=null) { assembly.Dispose(); assembly=null; }
            lighting.Render(isolate,fighter,assembly,fraction);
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
                    art.Bird(960,540,132,Time.realtimeSinceStartup,1);
                    return;
                }
                if (phase==Phase.Venue)
                {
                    if (age < VenueTime)
                    {
                        // A distant sky dome cannot be sliced like nearby geometry.
                        // Let the matching live camera take over the horizon.
                        float cover=1-Ease((age/VenueTime-.82f)/.18f);
                        if (cover>=1) Fill(full,Ink);
                        Backdrop(fighter,alpha:cover);
                    }
                    return;
                }
                if (phase==Phase.Return)
                {
                    Fill(full,Alpha(Ink,.53f*(1-Ease((age-.09f)/.42f))));
                    Fill(full,Alpha(Ivory,.24f*Mathf.Exp(-Mathf.Abs(age-.35f)*14)));
                    Embers(seconds,96,1-Ease(age/.9f));
                    return;
                }
                float appear=Ease(age/.53f);
                Fill(full,Alpha(Ink,.36f + .16f*(1-appear)));
                Shade(.84f,.44f);
                if (age>=.48f)
                {
                    float leave=acceptedAt>=0 ? Ease((age-acceptedAt-.36f)/.25f) : 0;
                    Draw(new Rect(-115*leave,0,1920,1080),fighter,Alpha(Color.white,1-leave));
                }
                if (age>1.4f) Guide();

            }
            finally { GUI.matrix=old; GUI.color=color; GUI.depth=depth; }
        }

        void Guide()
        {
            float alpha=Ease((age-1.42f)/.55f)*(acceptedAt<0 ? 1:1-Ease((age-acceptedAt-.34f)/.26f));
            float amount=Mathf.Clamp01(hold/.46f);
            bool ready=acceptedAt>=0;
            Color tint=ready?Amber:Side(player);
            var state=GUI.color;
            GUI.color=Alpha(Color.white,alpha);
            const float x=1388;
            float y=451+29*(1-alpha);
            Draw(Center(x,y+82,1060,729),DuelUiArt.Glow,Alpha(Ink,.84f));
            Draw(Center(x,y+66,845,290),DuelUiArt.Glow,Alpha(Ink,.66f));
            float drift=player==0 ? -1:1;
            float inset=drift*72*(1-alpha);
            art.Label(Center(x+inset,y-77,250,59),"P"+(player+1),43,tint,battle:true);
            var name=names[player].ToUpperInvariant();
            int size=name.Length>11 ? 86:106;
            art.Label(Center(x-inset,y+5,920,131),name,size,Alpha(Ink,.84f),battle:true);
            art.Label(Center(x-inset,y,920,131),name,size,Ivory,battle:true);
            if (owner.LiveMode)
            {
                art.Label(Center(x,y+122,620,84),ready ? "已就绪" : "双臂平举",41,ready ? tint:Ivory,bold:true);
                // Two short folds extend like the demonstrating fighter's arms.
                float spread=Out(amount);
                for(int d=-1;d<=1;d+=2)
                {
                    float length=18+spread*136;
                    var from=new Vector2(x+7*d,y+181);
                    var tip=new Vector2(x+length*d,y+181-(1-spread)*5);
                    Stroke(from,tip,5,tint);
                    DuelUiArt.Rotated(Center(tip.x+d*6,tip.y,22,10),DuelUiArt.Diamond,tint,-12*d*(1-spread));
                }
                if(!ready && age>5)
                {
                    string prompt=owner.LivePlayerTracked(player) ? "面向镜头，手腕和双肩保持同高" : "请让全身进入画面";
                    art.Label(Center(x,y+271,740,52),prompt,28,Ivory);
                    art.Label(Center(x,y+333,690,46),"F1  查看摄像头    ·    Esc  返回",21,Ash);
                }
            }
            GUI.color=state;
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
