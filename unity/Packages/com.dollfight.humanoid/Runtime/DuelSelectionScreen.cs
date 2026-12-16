using System;
using System.IO;
using System.Collections;
using UnityEngine;
using static DollFight.FoyerArt;

namespace DollFight
{
    [DefaultExecutionOrder(14000)]
    public sealed class DuelSelectionScreen : MonoBehaviour
    {
        enum Page { Title = -1, Fighters = 0, Stages = 1 }
        Page page;
        readonly int[] picks = { 0, 1 };
        readonly bool[] confirmed = new bool[2];
        readonly float[] yaw = new float[2], spin = new float[2], poseStart = new float[2];
        readonly Texture[] venues = new Texture[StageCatalog.All.Count];
        static readonly Rect BackButton = new Rect(60, 39, 150, 78);
        static readonly Rect NextButton = new Rect(1515, 898, 302, 84);
        static readonly Rect StartButton = Center(960, 948, 300, 86);
        static readonly Rect ExitButton = new Rect(1780, 40, 84, 84);
        static readonly Rect PlayButton = Center(467,786,392,106);
        readonly Rect[] places = new Rect[StageCatalog.All.Count];
        DollFightDemo demo;
        CharacterCatalog catalog;
        SelectionPortraits portraits;
        FoyerArt art;
        internal FoyerArt Artwork => art ??= new FoyerArt();
        float coverClock, coverHover;
        Vector2 wind;
        StageVisit visit;
        readonly float[] inspection=new float[2], readyZoom=new float[2];
        float age, clock, slide, previousSlide, draggingOffset, clickTime, lastWheel;
        float blend = 1, lockTime;
        int activePlayer, stageIndex, lastStage, dragPlayer = -1;
        bool dragging, moved, launching, turningPage, primed, coverPresented;
        bool handoff;
        float releaseVelocity;
        const float TurnDuration=.56f;
        public bool StartReady => primed && demo!=null && demo.Ready && demo.EnvironmentReady && !demo.LoadFailed;
        float TurnProgress => turningPage ? Ease((clock-clickTime)/TurnDuration) : 0;
        Page destination;
        Vector2 pressed, lastPointer;

        public bool IsOpen { get; private set; }
        public bool TitlePage => page == Page.Title;
        public bool CharactersPage => page == Page.Fighters;
        public int ActivePlayer => activePlayer;
        public string SelectedStageId => StageCatalog.All[stageIndex].id;
        public bool PortraitsReady => portraits != null && portraits.Ready;
        public string PortraitError => portraits != null ? portraits.Error : null;
        public string SelectedCharacterId(int player) { Validate(player); return catalog.Characters[picks[player]].id; }
        public bool PlayerConfirmed(int player) { Validate(player); return confirmed[player]; }
        bool Both => confirmed[0] && confirmed[1];
        static void Validate(int p) { if ((uint)p > 1) throw new ArgumentOutOfRangeException(nameof(p)); }

        public void Initialize(DollFightDemo owner)
        {
            if (demo != null) return;
            demo = owner != null ? owner : throw new ArgumentNullException(nameof(owner));
            catalog = demo.Catalog ?? CharacterCatalog.Load();
            for (int p = 0; p < 2; p++) picks[p] = IndexOfCharacter(demo.SelectedCharacter(p).id);
            SelectStage(demo.SelectedStageId);
        }

        void Open(Page next)
        {
            if (demo == null) throw new InvalidOperationException("Selection requires a game");
            art ??= new FoyerArt();

            IsOpen = true;
            bool continued=turningPage && next==Page.Fighters;
            page = next;
            Debug.Log($"DOLLFIGHT_MENU_PAGE page={page} frame={Time.frameCount} focused={Application.isFocused}");
            age = 0;
            launching = dragging = moved = turningPage = false;
            dragPlayer = -1;
            draggingOffset = slide = previousSlide = 0;
            blend = 1;
            if (portraits == null)
            {
                portraits = gameObject.AddComponent<SelectionPortraits>();
                portraits.Begin(catalog);
            }
            if (!handoff) { handoff=true; StartCoroutine(PrepareMenu()); }
            if (next == Page.Fighters)
            {
                activePlayer = 0;
                for (int i = 0; i < 2; i++)
                {
                    confirmed[i] = false;
                    if(!continued) poseStart[i] = clock;
                    yaw[i] = spin[i] = inspection[i] = readyZoom[i] = 0;
                }
            }
        }

        static string TicketPath()
        {
            var token=Environment.GetEnvironmentVariable("DOLLFIGHT_START_TICKET");
            return Guid.TryParseExact(token,"N",out _) ? Path.Combine(Path.GetTempPath(),"DollFight-"+token) : null;
        }

        static bool Signal(string path,string content)
        {
            try { File.WriteAllText(path,content); return true; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            { Debug.LogWarning("Doll Fight launch: "+e.Message); return false; }
        }

        internal static void LaunchFailed()
        {
            string path=TicketPath();
            if(path!=null) Signal(path+".error","error");
        }

        IEnumerator PrepareMenu()
        {
            string path=TicketPath();
            bool delayed=path!=null && Environment.GetEnvironmentVariable("DOLLFIGHT_WAIT_FOR_WINDOW")=="1";
            // Warm actual menu assets, including the isolated 3D turntables.
            // Cameras that have no player in view must never stall the title.
            var preview=Venue(stageIndex);
            _ = art.Sky; _ = art.Logo; _ = art.Flight; _ = art.Ridge; _ = art.Silk;
            if (TitlePage) PaintVenue(0,true);
            while(!demo.Ready || !demo.EnvironmentReady || !PortraitsReady)
            {
                if (demo.LoadFailed || PortraitError!=null)
                {
                    LaunchFailed();
                    yield break;
                }
                yield return null;
            }
            if (TitlePage)
            {
                PoseCover(0);
                yield return null;
                PoseCover(1);
            }
            primed=true;
            var presented=new WaitForEndOfFrame();
            do { yield return presented; } while(TitlePage && !coverPresented);
            if (path!=null)
            {
                Debug.Log($"DOLLFIGHT_MENU_READY portraits={portraits.LoadedCount} scene={SelectedStageId} frame={Time.frameCount}");
                if(!Signal(path+".ready","ready")) yield break;
                if(delayed)
                {
                    // The game is already full size. Wait only for the paper fold
                    // to cover the desktop, then present two live menu frames.
                    float deadline=Time.realtimeSinceStartup+12;
                    while(!File.Exists(path+".shown"))
                    {
                        if(Time.realtimeSinceStartup>deadline)
                        {
                            Debug.LogError("Launcher stopped before showing the menu.");
                            LaunchFailed();
                            Application.Quit();
                            yield break;
                        }
                        yield return null;
                    }
                    yield return null;
                    yield return presented;
                    FoyerArt.BrandPlayerWindow();
                    yield return presented;
                    Signal(path+".live","live");
                    Debug.Log($"DOLLFIGHT_MENU_LIVE frame={Time.frameCount} size={Screen.width}x{Screen.height} interactive={StartReady}");
                }
                Environment.SetEnvironmentVariable("DOLLFIGHT_START_TICKET",null);
                Environment.SetEnvironmentVariable("DOLLFIGHT_WAIT_FOR_WINDOW",null);
            }
            FoyerArt.BrandPlayerWindow();
        }

        public void ShowTitle() => Open(Page.Title);
        public void ShowCharacters() => Open(Page.Fighters);
        public void ShowStages() => Open(Page.Stages);
        public void Hide() { DropVisit(); IsOpen = false; dragging = launching = turningPage = false; }
        public void FocusPlayer(int player) { Validate(player); activePlayer = player; }

        int IndexOfCharacter(string id)
        {
            catalog.Get(id);
            for (int i = 0; i < catalog.Characters.Count; i++) if (catalog.Characters[i].id == id) return i;
            throw new ArgumentException("Unknown fighter " + id);
        }

        public void SelectCharacter(int player, string id)
        {
            Validate(player);
            if(picks[player]==IndexOfCharacter(id)) { activePlayer=player; return; }
            picks[player] = IndexOfCharacter(id);
            activePlayer = player;
            confirmed[player] = false;
            poseStart[player] = clock;
            yaw[player] = spin[player] = 0;
            if (IsOpen) demo.Soundscape?.SelectionChanged();
        }

        static int Wrap(int n, int count) => (n % count + count) % count;

        public void SelectStage(string id)
        {
            StageCatalog.Get(id);
            int count = venues.Length, target = 0;
            for (int i = 0; i < count; i++) if (StageCatalog.All[i].id == id) target = i;
            if (target == stageIndex) return;
            lastStage = stageIndex;
            int delta = Wrap(target - stageIndex + count / 2, count) - count / 2;
            stageIndex = target;
            if (!IsOpen) return;
            slide = Mathf.Clamp(slide + delta, -2, 2);
            previousSlide = Mathf.Sign(delta);
            blend = 0;
            demo.Soundscape?.SelectionChanged();
        }

        void Turn(Page target, bool back = false)
        {
            destination = target;
            if (target==Page.Fighters)
            {
                for (int p=0;p<2;p++)
                {
                    confirmed[p]=false;
                    inspection[p]=yaw[p]=spin[p]=readyZoom[p]=0;
                    poseStart[p]=clock+.08f;
                }
            }
            turningPage = true;
            clickTime = clock;
            dragging = false;
            if (back) demo.Soundscape?.UiConfirm();
            else demo.Soundscape?.SelectionConfirmed();
        }

        public void ConfirmSelection()
        {
            if (!IsOpen || launching || turningPage) return;
            if (TitlePage) { if(StartReady) Turn(Page.Stages); return; }
            if (page == Page.Stages)
            {
                // If the arena failed to load the fighter choices are already valid.
                if (demo.LoadFailed)
                {
                    demo.Soundscape?.SelectionConfirmed();
                    demo.StartMatch(SelectedCharacterId(0), SelectedCharacterId(1), SelectedStageId);
                }
                else Turn(Page.Fighters);
                return;
            }
            if (Both)
            {
                launching = true;
                lockTime = clock;
                demo.Soundscape?.SelectionConfirmed();
                return;
            }
            Lock(activePlayer);
        }

        void Lock(int p)
        {
            if (confirmed[p]) { confirmed[p] = false; activePlayer = p; demo.Soundscape?.UiMove(); return; }
            confirmed[p] = true;
            spin[p] = 0;
            activePlayer = 1 - p;
            demo.Soundscape?.SelectionConfirmed();
            demo.Soundscape?.AnnouncePlayerConfirmation(p);
        }

        public void Back()
        {
            if (!IsOpen || launching || turningPage) return;
            if (CharactersPage && (confirmed[0] || confirmed[1]))
            {
                activePlayer = confirmed[1] ? 1 : 0;
                confirmed[activePlayer] = false;
                demo.Soundscape?.UiMove();
            }
            else if (CharactersPage) Turn(Page.Stages, back: true);
            else if (demo.CanResumeMatch) demo.ResumeFromSelection();
            else if (!TitlePage) Turn(Page.Title, back: true);
        }

        void StepStage(int d) => SelectStage(StageCatalog.All[Wrap(stageIndex + d, venues.Length)].id);
        void Move(int p, int d) => SelectCharacter(p, catalog.Characters[Wrap(picks[p] + d, catalog.Characters.Count)].id);

        void Update()
        {
            if (!IsOpen) return;
            float dt = Mathf.Min(.06f, Time.unscaledDeltaTime);
            clock += dt; age += dt;
            if (launching)
            {
                if (clock - lockTime >= .51f && (demo.Soundscape?.PlayerCallsPending != true || clock - lockTime > 1.6f))
                {
                    launching = false;
                    demo.StartMatch(SelectedCharacterId(0), SelectedCharacterId(1), SelectedStageId);
                }
                return;
            }
            if (turningPage)
            {
                if (clock - clickTime >= TurnDuration) Open(destination);
                return;
            }
            if (TitlePage && !StartReady) return;
            bool overGame = Input.mousePosition.x < DuelPresentationLayout.GamePixels.xMax;
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Backspace) || (overGame && Input.GetMouseButtonDown(1)))
            { Back(); return; }
            bool ok = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space);
            bool enter = Input.GetKeyDown(KeyCode.KeypadEnter);
            if (TitlePage)
            {
                if (Input.GetMouseButtonDown(0) && ExitButton.Contains(Pointer)) { Application.Quit(); return; }
                if (ok || enter || (overGame && Input.GetMouseButtonDown(0))) ConfirmSelection();
                return;
            }
            if (Input.GetMouseButtonDown(0) && BackButton.Contains(Pointer)) { Back(); return; }
            if (page == Page.Stages)
            {
                slide = Mathf.Lerp(slide, 0, 1 - Mathf.Exp(-13 * dt));
                blend = Mathf.Min(1, blend + dt * 2.9f);
                if (ok || enter) { ConfirmSelection(); return; }
                if (Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.LeftArrow)) StepStage(-1);
                if (Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.RightArrow)) StepStage(1);
                float wheel = overGame ? Input.mouseScrollDelta.y : 0;
                if (Mathf.Abs(wheel) > .01f && clock - lastWheel > .12f)
                { StepStage(wheel > 0 ? -1 : 1); lastWheel = clock; }
            }
            else
            {
                if (Input.GetKeyDown(KeyCode.Tab)) activePlayer = 1 - activePlayer;
                if (Input.GetKeyDown(KeyCode.A)) Move(0,-1);
                if (Input.GetKeyDown(KeyCode.D)) Move(0,1);
                if (Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.S)) Move(0,2);
                if (Input.GetKeyDown(KeyCode.LeftArrow)) Move(1,-1);
                if (Input.GetKeyDown(KeyCode.RightArrow)) Move(1,1);
                if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.DownArrow)) Move(1,2);
                if (Input.GetKeyDown(KeyCode.F)) Lock(0);
                else if (enter) Lock(1);
                else if (ok) ConfirmSelection();
                for (int p = 0; p < 2; p++)
                {
                    float k=1-Mathf.Exp(-7*dt);
                    bool looking=dragPlayer==p && ((dragging&&moved) || Mathf.Abs(spin[p])>9);
                    inspection[p]=Mathf.Lerp(inspection[p],looking?1:0,k);
                    readyZoom[p]=Mathf.Lerp(readyZoom[p],confirmed[p]?1:0,k);
                    if (confirmed[p] && !looking) yaw[p]=Mathf.LerpAngle(yaw[p],0,k);
                    if (!dragging || dragPlayer!=p)
                    {
                        float decay=Mathf.Exp(-10*dt);
                        yaw[p]+=spin[p]*(1-decay)/10;
                        spin[p]*=decay;
                    }
                }
            }
            if (overGame && Input.GetMouseButtonDown(0)) PointerDown(Pointer);
            if (dragging && Input.GetMouseButton(0)) PointerDrag(Pointer, dt);
            if (dragging && !Input.GetMouseButton(0)) PointerUp(Pointer);
        }

        void PointerDown(Vector2 point)
        {
            if (CharactersPage)
            {
                if (Both && StartButton.Contains(point)) { ConfirmSelection(); return; }
                int p = point.x < 960 ? 0 : 1;
                activePlayer = dragPlayer = p;
                if (LockRect(p).Contains(point)) { Lock(p); return; }
                for (int i = 0; i < catalog.Characters.Count; i++)
                    if (RosterRect(p,i).Contains(point)) { SelectCharacter(p, catalog.Characters[i].id); return; }
                if (point.y > 830) return;
                releaseVelocity=spin[p]=0;
            }
            else
            {
                if (NextButton.Contains(point)) { ConfirmSelection(); return; }
                if (Arrow(-1).Contains(point)) { StepStage(-1); return; }
                if (Arrow(1).Contains(point)) { StepStage(1); return; }
            }
            pressed = lastPointer = point;
            dragging = true; moved = false;
        }

        void PointerDrag(Vector2 point, float dt)
        {
            float delta = point.x - lastPointer.x;
            if ((point - pressed).sqrMagnitude > 36) moved = true;
            if (CharactersPage)
            {
                // Orbiting the camera has the opposite sign to rotating the actor.
                // Integrate only pointer travel while held, never the release inertia.
                const float degreesPerPixel=.32f;
                yaw[dragPlayer]+=delta*degreesPerPixel;
                float v=delta*degreesPerPixel/Mathf.Max(.001f,dt);
                releaseVelocity=Mathf.Lerp(releaseVelocity,Mathf.Clamp(v,-370,370),1-Mathf.Exp(-22*dt));
            }
            else draggingOffset = Mathf.Clamp((point.x-pressed.x) / 300f, -2, 2);
            lastPointer = point;
        }

        void PointerUp(Vector2 point)
        {
            dragging = false;
            if (CharactersPage)
            {
                spin[dragPlayer]=moved ? releaseVelocity*.52f : 0;
                releaseVelocity=0; return;
            }
            if (moved)
            {
                int steps = Mathf.Abs(draggingOffset) < .16f ? 0 : Mathf.CeilToInt(Mathf.Abs(draggingOffset) - .15f);
                slide += draggingOffset;
                StepStage(-Mathf.RoundToInt(Mathf.Sign(draggingOffset)) * steps);
            }
            else for (int i = 0; i < places.Length; i++)
                if (places[i].Contains(point))
                {
                    if (i == stageIndex) ConfirmSelection(); else SelectStage(StageCatalog.All[i].id);
                    break;
                }
            draggingOffset = 0;
        }

        void OnApplicationFocus(bool focus)
        {
            if (!focus) { dragging = false; draggingOffset = releaseVelocity = spin[0] = spin[1] = 0; }
        }

        void PaintVenue(float offset,bool blurred)
        {
            try
            {
                if (visit==null && !visitFailed) visit=new StageVisit(transform);
                visit?.Paint(stageIndex,offset,Time.unscaledDeltaTime,blurred);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Map camera: "+e.Message);
                DropVisit(); visitFailed=true;
            }
        }

        // Curated moments in the same CMU takes as the selection studio.
        // Keep the cast independent from a previous match's picks.
        string Lead(int side) => catalog.Characters[Mathf.Min(side,catalog.Characters.Count-1)].id;

        void PoseCover(int side)
        {
            float t=coverClock;
            if(side==0)
                portraits.CoverPose(Lead(0),0,-54+5*Mathf.Sin(.53f*t)+wind.x*5,.185f+.071f*Mathf.Sin(1.45f*t));
            else
                portraits.CoverPose(Lead(1),1,63+4*Mathf.Sin(.61f*t+1)+wind.x*5,.43f+.116f*Mathf.Sin(1.36f*t));
        }

        void LateUpdate()
        {
            if (!IsOpen) return;
            if((TitlePage || (turningPage && destination==Page.Title)) && StartReady)
            {
                float delta=Mathf.Min(Time.unscaledDeltaTime,.06f);
                coverClock+=delta;
                Vector2 aim=Vector2.ClampMagnitude((Pointer-new Vector2(960,540))/760,1);
                wind=Vector2.Lerp(wind,aim,1-Mathf.Exp(-4*delta));
                coverHover=Mathf.MoveTowards(coverHover,PlayButton.Contains(Pointer)?1:0,delta*6);
                for(int p=0;p<2;p++) PoseCover(p);
            }
            if(TitlePage && !turningPage) return;
            bool showingCast=CharactersPage || (turningPage && destination==Page.Fighters);
            PaintVenue(slide+draggingOffset,showingCast);
            if (!showingCast || portraits == null) return;
            for (int p = 0; p < 2; p++)
                portraits.Turntable(SelectedCharacterId(p),p,yaw[p],
                    Mathf.Max(0,clock-(picks[0]==picks[1] ? Mathf.Min(poseStart[0],poseStart[1]) : poseStart[p])),
                    inspection[p]-.19f*readyZoom[p]);
        }

        void OnGUI()
        {
            if (!IsOpen) return;
            // A click delivered while focus moves from the launcher can reach
            // IMGUI between two Update polls. Turn() latches the first input.
            var e=Event.current;
            if (TitlePage && StartReady && !turningPage && !launching &&
                ((e.type==EventType.MouseDown && e.button==0 && DuelPresentationLayout.GamePixels.Contains(e.mousePosition)) ||
                (e.type==EventType.KeyDown && (e.keyCode==KeyCode.Return ||
                    e.keyCode==KeyCode.KeypadEnter || e.keyCode==KeyCode.Space))))
            {
                if(e.isMouse && ExitButton.Contains(e.mousePosition/Scale+FoyerArt.Canvas.position)) Application.Quit();
                else ConfirmSelection();
                e.Use();
                return;
            }
            if(e.type!=EventType.Repaint) return;
            var matrix = GUI.matrix; var color = GUI.color; int depth = GUI.depth;
            try
            {
                GUI.depth = -500;
                GUI.matrix = FoyerArt.Matrix;
                GUI.color = Color.white;
                Fill(FoyerArt.Canvas, Ink);
                if (TitlePage && !StartReady)
                {
                    art.Bird(960,540,136,clock,1);
                    if(PortraitError!=null) art.Label(Center(960,680,900,72),"角色资源加载失败",32,Ivory);
                    return;
                }
                // Peel the cover off the stage. The cast steps in front of
                // that same camera when the player confirms a venue.
                bool cover=TitlePage || (turningPage && destination==Page.Title);
                bool cast=CharactersPage || (turningPage && destination==Page.Fighters);
                float t=TurnProgress;
                if (cover)
                {
                    float toMap=TitlePage ? t : 1-t;
                    Cover(toMap);
                    if(toMap>0) Stages(toMap,0);
                    if(TitlePage) coverPresented=true;
                }
                else if (cast)
                {
                    float toCast=!turningPage ? 1 : CharactersPage ? 1-t : t;
                    if(toCast<1) Stages(1,toCast);
                    Fighters(toCast);
                }
                else Stages(1,0);
                if (!cover && !launching) DrawBack();
                if (launching)
                {
                    float elapsed=clock-lockTime;
                    Fill(FoyerArt.Canvas,Alpha(Ink,Ease(elapsed/.45f)));
                    art.Bird(960,540,132,Time.realtimeSinceStartup,Ease((elapsed-.25f)/.23f));
                }
            }
            finally { GUI.matrix = matrix; GUI.color = color; GUI.depth = depth; }
        }

        bool visitFailed;
        void DropVisit() { visit?.Dispose(); visit=null; }

        void Cover(float t)
        {
            var full=FoyerArt.Canvas;
            float time=coverClock, drift=Mathf.Sin(time*.59f);
            float zoom=1+.013f*drift+.29f*t;
            float dx=wind.x*20+drift*6,dy=wind.y*10;
            var paper=new Color32(255,241,212,255);
            var red=new Color32(226,51,33,255);
            var blue=new Color32(18,33,50,255);
            Fill(full,paper);
            Backdrop(art.Sky,1.05f*zoom,-dx*.4f);
            float r=913*zoom;
            art.Print(Center(1367+dx*.46f+380*t,555+dy*.62f-t*44,r,r),Disc,red);
            float edge=full.yMin-8+dy*.46f;
            art.Print(new Rect(full.xMax-560+dx*.6f,edge,621,426),MapleBranch,Color.white);
            art.Leaves(full,time,.69f,t,28);
            float fade=1-Ease(t/.92f);
            var matrix=GUI.matrix;
            for(int p=1;p>=0;p--)
            {
                float size=Mathf.Max(p==0?1510:1360,full.yMax+78)*(1+.1f*t);
                float x=(p==0?1110:1547)+(p==0?1.42f:.87f)*dx+(p==0?423:700)*t;
                float y=(p==0?-63:-69)+dy*(p==0?1.47f:.73f)-t*210;
                var pose=portraits.Get(Lead(p),p);
                var box=new Rect(x-size*.5f,y,size,size);
                var shadow=box;
                shadow.position+=new Vector2(-7,7);
                Draw(shadow,pose,Alpha(blue,.33f*fade));
                Draw(box,pose,Alpha(Color.white,fade));
            }

            float span=Mathf.Max(full.width+174,2120);
            Draw(new Rect(960-span*.5f+dx*2,full.yMax-span*.25f+54+168*t,span,span*.25f),art.Ridge,Color.white);
            art.Leaves(full,time*.91f+.5f,.88f*fade,t,11);

            float push=1-Ease(t/.62f);
            GUI.matrix=matrix*Matrix4x4.Translate(new Vector3(-t*675-dx*.22f,-t*59-dy*.25f,0));
            var logo=Center(468,413,882,573);
            if(art.Logo) Draw(logo,art.Logo,Alpha(Color.white,push));
            else art.Label(logo,"DOLL FIGHT",151,blue,battle:true);
            float hover=Ease(coverHover);
            float beat=.5f+.5f*Mathf.Sin(time*2.81f);
            float cx=PlayButton.center.x, cy=PlayButton.center.y;
            art.Print(Center(cx-9,cy+5,413+24*hover,113),Swipe,Alpha(red,push),-2);
            art.Print(Center(cx+4,cy,380+40*hover,102),Swipe,Alpha(Color.Lerp(blue,red,hover),push));
            art.Bird(cx-121-4*hover,cy,65,time,push);
            art.Label(Center(cx+4,cy-1,230,75),"点 击 开 始",33,Alpha(Ivory,push),bold:true);
            Chevron(cx+122+6*beat+11*hover,cy-2,10,1,Alpha(Amber,push));
            GUI.matrix=matrix;
            if(t>0) return;
            var point=ExitButton.center;
            art.Print(Center(point.x,point.y,110,80),Swipe,Alpha(blue,.93f),-9);
            var exit=ExitButton.Contains(Pointer) ? Amber : Ivory;
            for(int i=0;i<2;i++)
            {
                var d=new Vector2(12,i==0?12:-12);
                Stroke(point-d,point+d,6,Alpha(Ink,.55f));
                Stroke(point-d,point+d,3,exit);
            }
        }

        void DrawBack()
        {
            bool hover=BackButton.Contains(Pointer);
            var c=hover?Amber:Ivory;
            var x=hover?89:96;
            Draw(Center(98,77,154,131),DuelUiArt.Glow,Alpha(Ink,.55f));
            Stroke(new Vector2(x-7,77),new Vector2(x+31,77),2,c);
            Chevron(x,77,13,-1,c);
            if(hover) art.Label(Center(169,77,90,48),"返回",22,Ivory);
        }

        Texture Venue(int i) => venues[i] ?? (venues[i] = Resources.Load<Texture2D>(StageCatalog.All[i].previewResource));
        static Rect Arrow(int d) => Center(960+d*866,490,112,168);
        static Vector2 Route(float slot)
        {
            return new Vector2(960+550*Mathf.Sin(slot*.44f),947-109*(1-Mathf.Cos(slot*.44f)));
        }

        // Carry the title's red slash across the live stage. Only draw the
        // exposed portion so faces never dissolve into the buildings.
        void RevealStage(Texture scene,float t)
        {
            var full=FoyerArt.Canvas;
            float zoom=Mathf.Max(full.width/scene.width,full.height/scene.height)*(1.01f+.19f*(1-t));
            var plate=Center(960,540,scene.width*zoom,scene.height*zoom);
            float margin=full.height*.26f;
            float seam=Mathf.Lerp(full.xMax+margin,full.x-margin,t);
            const int strips=48;
            float step=full.height/strips;
            for(int i=0;i<strips;i++)
            {
                float y=full.y+i*step;
                float start=Mathf.Max(full.x,seam-(y+step*.5f-540)*.231f);
                if(start>=full.xMax) continue;
                float w=full.xMax-start;
                GUI.DrawTextureWithTexCoords(new Rect(start,y,w,step+.6f),
                    scene,new Rect((start-plate.x)/plate.width,(plate.yMax-y-step-.6f)/plate.height,
                        w/plate.width,(step+.6f)/plate.height));
            }
            float length=full.height*1.62f;
            art.Print(Center(seam-31,540,length,215),Banner,new Color32(211,46,30,255),-77);
            art.Print(Center(seam,540,length,144),Banner,Ink,-77);
            art.Print(Center(seam+38,540,length,19),Banner,Amber,-77);
        }

        void Stages(float entry,float cast)
        {
            float scroll=slide+draggingOffset;
            Texture backdrop=visit?.View ?? Venue(stageIndex);
            float u=Ease(blend);
            if(entry<1 && backdrop!=null) RevealStage(backdrop,entry);
            else
            {
                if(visit!=null && u<1) Backdrop(visit.Outgoing,1.18f,-previousSlide*132*u);
                Backdrop(backdrop,1.01f+.16f*(1-u)+cast*.08f,previousSlide*126*(1-u),u);
            }
            var oldMatrix=GUI.matrix;
            float presence=Ease((entry-.54f)/.46f)*(1-Ease(cast/.71f));
            // The lamp lies beyond the lens. Drifting shafts cross the stage as it turns.
            var sun=(stageIndex==1 || stageIndex==3) ? new Color(1,.74f,.38f) : new Color(.52f,.77f,1);
            float spot=stageIndex==2 ? 325 : 1390;
            Draw(Center(spot,88,1420,827),DuelUiArt.Glow,Alpha(sun,.17f*entry));
            for(int j=0;j<4;j++)
                DuelUiArt.Rotated(Center(spot+j*114-260+36*scroll,176+j*31,129+64*j,1672),DuelUiArt.Glow,
                    Alpha(sun,entry*(.07f+.03f*Mathf.Sin(.42f*clock+j))),29-2*j);
            Shade(.98f*entry,.28f*entry);
            if(presence<.001f) return;
            GUI.matrix=oldMatrix*Matrix4x4.Translate(new Vector3(0,440*(1-presence),0));
            Draw(Center(960,908,2100,780),DuelUiArt.Glow,Alpha(Ink,.86f));
            Embers(clock,54,.72f*presence);
            for(int d=-1;d<=1;d+=2)
            {
                var r=Arrow(d); var m=r.center;
                m.x+=d*275*(1-presence);
                bool over=r.Contains(Pointer);
                Draw(Center(m.x,m.y,192,212),DuelUiArt.Glow,Alpha(Ink,.58f));
                Chevron(m.x+d*(over?8:0),m.y,over?26:19,d,over?Amber:Ivory);
            }
            var stage=StageCatalog.All[stageIndex];
            float x=960+scroll*106;
            float y=716+18*(1-u);
            Draw(Center(x,y,945,186),DuelUiArt.Glow,Alpha(Ink,.7f));
            art.Display(Center(x,y+3,1310,137),stage.displayName,94,Alpha(Ink,.95f));
            art.Display(Center(x,y,1310,137),stage.displayName,94,Ivory);
            art.Label(Center(x,y+81,800,63),string.Join("  ",Array.ConvertAll(stage.subtitle.ToCharArray(),ch=>ch.ToString())),29,Amber);
            // Small prints travel up the two sides of the arc. The current
            // landscape comes forward, with no badge or line connecting it.
            for(int i=0;i<venues.Length;i++)
            {
                float s=Mathf.Repeat(i-stageIndex+scroll+venues.Length*.5f,venues.Length)-venues.Length*.5f;
                float active=Mathf.Exp(-s*s*5);
                var pos=Route(s);
                places[i]=Center(pos.x,pos.y,167,117);
                bool hot=places[i].Contains(Pointer);
                float w=157+active*72+(hot?10:0);
                float alpha=1-Ease((Mathf.Abs(s)-2)/.5f);
                float brightness=hot?1:.64f+.36f*active;
                var print=Venue(i);
                float angle=-s*4.5f;
                var prior=GUI.matrix;
                GUI.matrix=prior*Matrix4x4.Translate(pos)*Matrix4x4.Rotate(Quaternion.Euler(0,0,angle))*Matrix4x4.Translate(-pos);
                var cell=Center(pos.x,pos.y-(hot?6:0),w,w*.58f);
                DuelUiArt.SkewFill(new Rect(cell.x+5,cell.y+9,cell.width,cell.height),Alpha(Ink,.78f*alpha),10);
                if (active>.1f) DuelUiArt.SkewFill(new Rect(cell.x-5,cell.y+5,cell.width,cell.height),Alpha(Amber,alpha*active),10);
                if(print) DuelUiArt.SkewFill(cell,new Color(brightness,brightness,brightness,alpha),10,print);
                else art.Label(cell,StageCatalog.All[i].subtitle,23,Ivory);
                GUI.matrix=prior;
            }
            art.Action(NextButton,"进入选角");
            GUI.matrix=oldMatrix;
        }

        static Rect LockRect(int p) => Center(p==0 ? 241 : 1679,743,282,92);
        static Rect RosterRect(int p,int i) => Center((p==0 ? 162 : 1242)+i*172,930,151,154);

        void Fighters(float t)
        {
            var backdrop=visit?.Defocus ?? Venue(stageIndex);
            Backdrop(backdrop,1.06f+.065f*t,0,t);
            Fill(FoyerArt.Canvas,Alpha(Ink,.42f*t));
            Shade(.92f*t,.34f*t);
            float depart=launching ? Ease((clock-lockTime)/.52f) : 0;
            for(int p=0;p<2;p++)
            {
                float d=p==0?-1:1;
                var tint=Side(p);
                float center=960+(369+238*(1-t)-73*depart)*d;
                float entering=Out((clock-poseStart[p])/.44f)*t;
                float lockIn=readyZoom[p];
                float inspect=inspection[p];
                float height=(Mathf.Lerp(1280,1035,inspect)+lockIn*57)*(1+.17f*depart);
                float y=Mathf.Lerp(645,442,inspect)+lockIn*65;
                Draw(Center(center,464,1270,1370),DuelUiArt.Glow,Alpha(tint,(.35f+.1f*lockIn)*t));
                DuelUiArt.Rotated(Center(center-86*d,312,325,1770),DuelUiArt.Glow,Alpha(Ivory,.18f*t),19*d);
                Draw(Center(center,833,632,124),DuelUiArt.Glow,Alpha(Ink,.83f*t));
                var def=catalog.Characters[picks[p]];
                var model=portraits.Get(def.id,p);
                if (model!=null)
                    Draw(Center(center+d*97*(1-entering),y,height,height),model,Alpha(Color.white,(.53f+.47f*entering)*t));
                else art.Label(Center(center,451,465,52),PortraitError==null?"角色载入中…":"角色加载失败",25,Ash);
            }
            if(t<=.03f) return;
            var oldMatrix=GUI.matrix;
            float settle=Ease((t-.17f)/.83f);
            GUI.matrix=oldMatrix*Matrix4x4.Translate(new Vector3(0,(1-settle)*642+depart*264,0));
            var full=FoyerArt.Canvas;
            DuelUiArt.Rotated(new Rect(full.x,651,full.width,full.yMax-651),DuelUiArt.Fade,Alpha(Ink,.99f),180);
            Draw(Center(960,1040,3230,448),DuelUiArt.Glow,Alpha(Ink,.94f));
            Embers(clock,78,.77f);
            for(int p=0;p<2;p++)
            {
                var def=catalog.Characters[picks[p]];
                var tint=Side(p);
                string name=def.displayName.ToUpperInvariant();
                var r=LockRect(p);
                float x=r.center.x;
                Draw(Center(x,657,795,671),DuelUiArt.Glow,Alpha(Ink,.91f));
                Draw(Center(x,637,654,285),DuelUiArt.Glow,Alpha(Ink,.53f));
                art.Display(Center(x,531,241,63),"P"+(p+1),38,tint);
                art.Display(Center(x,602,625,98),name,name.Length>11 ? 42 : name.Length>9 ? 48 : 65,Ivory);
                bool over=r.Contains(Pointer);
                if(!confirmed[p]) art.Action(r,"确认");
                else
                {

                    art.Label(r,over ? "取消准备" : "已 就 绪",28,over ? Ivory : tint,bold:true);

                }
                for(int i=0;i<catalog.Characters.Count;i++)
                {
                    var rect=RosterRect(p,i);
                    bool picked=i==picks[p],hot=rect.Contains(Pointer);
                    var q=rect.center;
                    float size=picked?172:hot?158:136;
                    q.y+=picked?-12:hot?-6:4;
                    var face=portraits.GetRoster(catalog.Characters[i].id);
                    if(face!=null)
                    {
                        var tone=picked || hot ? Color.white : new Color(.88f,.91f,.98f,.88f);
                        Draw(Center(q.x,q.y,size,size),face,tone);
                    }
                    if (picked) Draw(Center(q.x-47,q.y+52,64,64),art.Mark,Color.white);
                }
            }
            if (Both) art.Action(StartButton,"开始对战");
            GUI.matrix=oldMatrix;
            if(activePlayer>=0 && !Both && !dragging && age>6)
            {
                var p=Pointer;
                if(p.y>201 && p.y<763 && Mathf.Abs(Mathf.Abs(p.x-960)-372)<205)
                    art.Label(Center(960,942,305,44),"拖动旋转",21,Ash);
            }
        }
        void OnDestroy() { DropVisit(); art?.Dispose(); }
    }
}
