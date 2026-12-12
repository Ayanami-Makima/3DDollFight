using System;
using System.IO;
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
        static readonly Rect PlayButton = Center(960,775,380,88);
        readonly Rect[] places = new Rect[StageCatalog.All.Count];
        DollFightDemo demo;
        CharacterCatalog catalog;
        SelectionPortraits portraits;
        FoyerArt art;
        StageVisit visit;
        readonly float[] inspection=new float[2], readyZoom=new float[2];
        float age, clock, slide, previousSlide, draggingOffset, clickTime, lastWheel;
        float blend = 1, lockTime;
        int activePlayer, stageIndex, lastStage, dragPlayer = -1;
        bool dragging, moved, launching, signalled, turningPage;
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
            if (next==Page.Title) DropVisit();
            IsOpen = true;
            page = next;
            age = 0;
            launching = dragging = moved = turningPage = false;
            dragPlayer = -1;
            draggingOffset = slide = previousSlide = 0;
            blend = 1;
            if (next != Page.Title && portraits == null)
            {
                portraits = gameObject.AddComponent<SelectionPortraits>();
                portraits.Begin(catalog);
            }
            if (next == Page.Fighters)
            {
                activePlayer = 0;
                for (int i = 0; i < 2; i++)
                {
                    confirmed[i] = false;
                    poseStart[i] = clock;
                    yaw[i] = spin[i] = inspection[i] = readyZoom[i] = 0;
                }
            }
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
            if (IsOpen) demo.Soundscape?.UiMove();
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
            demo.Soundscape?.UiMove();
        }

        void Turn(Page target)
        {
            destination = target;
            turningPage = true;
            clickTime = clock;
            dragging = false;
            demo.Soundscape?.UiConfirm();
        }

        public void ConfirmSelection()
        {
            if (!IsOpen || launching || turningPage) return;
            if (TitlePage) { Turn(Page.Stages); return; }
            if (page == Page.Stages)
            {
                // If the arena failed to load the fighter choices are already valid.
                if (demo.LoadFailed) demo.StartMatch(SelectedCharacterId(0), SelectedCharacterId(1), SelectedStageId);
                else Turn(Page.Fighters);
                return;
            }
            if (Both)
            {
                launching = true;
                lockTime = clock;
                demo.Soundscape?.UiConfirm();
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
            demo.Soundscape?.UiConfirm();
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
            else if (CharactersPage) Turn(Page.Stages);
            else if (demo.CanResumeMatch) demo.ResumeFromSelection();
            else if (!TitlePage) Turn(Page.Title);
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
                if (clock - lockTime >= .24f && (demo.Soundscape?.PlayerCallsPending != true || clock - lockTime > 1.6f))
                {
                    launching = false;
                    demo.StartMatch(SelectedCharacterId(0), SelectedCharacterId(1), SelectedStageId);
                }
                return;
            }
            if (turningPage)
            {
                if (clock - clickTime >= .22f) Open(destination);
                return;
            }
            if (age < .10f) return;
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Backspace) || Input.GetMouseButtonDown(1))
            { Back(); return; }
            bool ok = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space);
            bool enter = Input.GetKeyDown(KeyCode.KeypadEnter);
            if (TitlePage)
            {
                if (Input.GetMouseButtonDown(0) && ExitButton.Contains(Pointer)) { Application.Quit(); return; }
                if (ok || enter || Input.GetMouseButtonDown(0)) ConfirmSelection();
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
                float wheel = Input.mouseScrollDelta.y;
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
                    yaw[p] += spin[p] * dt;
                    spin[p] *= Mathf.Exp(-8 * dt);
                }
            }
            if (Input.GetMouseButtonDown(0)) PointerDown(Pointer);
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
                spin[p] = 0;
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
                yaw[dragPlayer] -= delta * .38f;
                spin[dragPlayer] = Mathf.Clamp(-.25f * delta / Mathf.Max(.001f, dt), -350, 350);
            }
            else draggingOffset = Mathf.Clamp((point.x-pressed.x) / 300f, -2, 2);
            lastPointer = point;
        }

        void PointerUp(Vector2 point)
        {
            dragging = false;
            if (CharactersPage) { if (!moved) activePlayer=dragPlayer; return; }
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
            if (!focus) { dragging = false; draggingOffset = 0; }
        }

        void LateUpdate()
        {
            if (!IsOpen || TitlePage) return;
            try
            {
                if (visit==null && !visitFailed) visit=new StageVisit(transform);
                visit?.Paint(stageIndex,slide+draggingOffset,Time.unscaledDeltaTime,CharactersPage);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Map camera: "+e.Message);
                DropVisit(); visitFailed=true;
            }
            if (!CharactersPage || portraits == null) return;
            for (int p = 0; p < 2; p++)
                portraits.Turntable(SelectedCharacterId(p),p,yaw[p],
                    clock-(picks[0]==picks[1] ? Mathf.Min(poseStart[0],poseStart[1]) : poseStart[p]),
                    inspection[p]-.19f*readyZoom[p]);
        }

        void OnGUI()
        {
            if (!IsOpen || Event.current.type != EventType.Repaint) return;
            var matrix = GUI.matrix; var color = GUI.color; int depth = GUI.depth;
            try
            {
                GUI.depth = -500;
                GUI.matrix = FoyerArt.Matrix;
                GUI.color = Color.white;
                Fill(FoyerArt.Canvas, Ink);
                if (TitlePage) Cover();
                else
                {
                    if (CharactersPage) Fighters(); else Stages();
                    DrawBack();
                }
                float iris = turningPage ? Ease((clock-clickTime)/.22f) : 1 - Ease(age/.34f);
                if (iris>0 && (!TitlePage || turningPage || clickTime>0))
                {
                    var bounds=FoyerArt.Canvas;
                    Fill(bounds,Alpha(Ink,iris));
                    float edge=bounds.x+(turningPage ? iris*.5f : 1-iris*.5f)*bounds.width;
                    float strength=Mathf.Sin(iris*Mathf.PI);
                    DuelUiArt.Rotated(Center(edge,540,460,3200),DuelUiArt.Glow,Alpha(Amber,.38f*strength),26);
                    Gleam(edge,540,105,Alpha(Ivory,strength));
                }
                if (launching)
                {
                    float t=clock-lockTime;
                    Fill(FoyerArt.Canvas, Alpha(Ink, Ease(t/.29f)));
                    float a=Ease((t-.18f)/.25f);
                    if (a>0)
                    {
                        Embers(clock,88,.8f*a);
                        Draw(Center(960,540,120,120),art.Mark,Alpha(Color.white,a));
                    }
                }
                if (!signalled)
                {
                    signalled = true;
                    FoyerArt.BrandPlayerWindow();
                    var ticket = Environment.GetEnvironmentVariable("DOLLFIGHT_START_TICKET");
                    if (Guid.TryParseExact(ticket, "N", out _))
                    {
                        try { File.WriteAllText(Path.Combine(Path.GetTempPath(),"DollFight-"+ticket+".ready"), "ready"); }
                        catch (IOException e) { Debug.LogWarning(e.Message); }
                        Environment.SetEnvironmentVariable("DOLLFIGHT_START_TICKET", null);
                    }
                }
            }
            finally { GUI.matrix = matrix; GUI.color = color; GUI.depth = depth; }
        }

        bool visitFailed;
        void DropVisit() { visit?.Dispose(); visit=null; }

        void Cover()
        {
            float z=1+.017f*(.5f-.5f*Mathf.Cos(age*.51f));
            Backdrop(art.Key,z);
            var full=FoyerArt.Canvas;
            float k=Mathf.Max(full.width/1920,full.height/1080)*z;
            float sun=540+394*k;
            Draw(Center(973,sun,530,96),DuelUiArt.Glow,Alpha(Amber,.27f+.11f*Mathf.Sin(age*2.3f)));
            for(int j=0;j<19;++j)
            {
                float t=Mathf.Repeat(Noise(j)+age*.095f,1);
                Draw(Center(973+18*Mathf.Sin(8*t+j),sun+55+t*132,23+46*Noise(199+j),3),DuelUiArt.Glow,
                    Alpha(Ivory,.58f*Mathf.Sin(Mathf.PI*t)));
            }
            if(art.Logo) Draw(new Rect(590,151,740,493.333f),art.Logo,Color.white);
            else art.Display(Center(960,418,900,200),"DOLL FIGHT",105,Ivory);
            Gleam(960,267,32+8*Mathf.Sin(2*age),Alpha(Ivory,.79f));
            Embers(clock,71,.89f);
            art.Action(PlayButton,"点击开始");
            var x=ExitButton.center;
            var exit=ExitButton.Contains(Pointer) ? Amber : Alpha(Ivory,.79f);
            Stroke(x-new Vector2(12,12),x+new Vector2(12,12),2.5f,exit);
            Stroke(x+new Vector2(-12,12),x+new Vector2(12,-12),2.5f,exit);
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

        static void Emblem(int n,Vector2 pos,float scale,Color c)
        {
            Vector2 P(float x,float y) => pos + new Vector2(x,y)*scale;
            void L(float x,float y,float u,float v) => Stroke(P(x,y),P(u,v),3*scale,c);
            void Circle(float x,float y,float r) => Draw(Center(P(x,y).x,P(x,y).y,r*scale,r*scale),DuelUiArt.Ring,c);
            switch(n)
            {
                case 0:
                    Circle(0,-19,12); L(0,-14,0,23); L(-13,-6,13,-6);
                    L(-22,6,-14,17); L(-14,17,0,23); L(0,23,14,17); L(14,17,22,6);
                    L(-22,6,-13,9); L(22,6,13,9); break;
                case 1:
                    L(0,-25,0,-18); Circle(0,19,8); L(-20,12,20,12);
                    for(int d=-1;d<=1;d+=2)
                    { L(0,-18,d*11,-10); L(d*11,-10,d*14,5); L(d*14,5,d*20,12); }
                    break;
                case 2:
                    L(-25,16,0,-20); L(0,-20,24,16); L(-14,1,-4,4);
                    L(-4,4,2,-3); L(2,-3,12,0); L(-21,16,18,16); break;
                case 3:
                    L(-25,-18,0,-14); L(0,-14,25,-18); L(-21,-6,21,-6);
                    L(-13,-14,-16,22); L(13,-14,16,22); L(0,-13,0,-6);break;
                default:
                    Circle(0,0,40);
                    DuelUiArt.Rotated(Center(pos.x,pos.y,62*scale,15*scale),DuelUiArt.Ring,c,-36);
                    Draw(Center(pos.x,pos.y,16*scale,22*scale),DuelUiArt.Sparkle,c);
                    break;
            }
        }

        void Stages()
        {
            float scroll=slide+draggingOffset;
            Texture backdrop=visit?.View ?? Venue(stageIndex);
            float u=Ease(blend);
            if(visit!=null && u<1) Backdrop(visit.Outgoing,1.18f,-previousSlide*132*u);
            Backdrop(backdrop,1.01f+.16f*(1-u),previousSlide*126*(1-u),u);
            // The lamp lies beyond the lens. Drifting shafts cross the stage as it turns.
            var sun=(stageIndex==1 || stageIndex==3) ? new Color(1,.74f,.38f) : new Color(.52f,.77f,1);
            float spot=stageIndex==2 ? 325 : 1390;
            Draw(Center(spot,88,1420,827),DuelUiArt.Glow,Alpha(sun,.17f));
            for(int j=0;j<4;j++)
                DuelUiArt.Rotated(Center(spot+j*114-260+36*scroll,176+j*31,129+64*j,1672),DuelUiArt.Glow,
                    Alpha(sun,.07f+.03f*Mathf.Sin(.42f*clock+j)),29-2*j);
            Shade(.98f,.28f);
            Draw(Center(960,908,2100,780),DuelUiArt.Glow,Alpha(Ink,.86f));
            Embers(clock,54,.72f);
            for(int d=-1;d<=1;d+=2)
            {
                var r=Arrow(d); var m=r.center;
                bool over=r.Contains(Pointer);
                Draw(Center(m.x,m.y,192,212),DuelUiArt.Glow,Alpha(Ink,.58f));
                Chevron(m.x+d*(over?8:0),m.y,over?26:19,d,over?Amber:Ivory);
            }
            var stage=StageCatalog.All[stageIndex];
            float x=960+scroll*106;
            float y=751+18*(1-u);
            Draw(Center(x,y,945,186),DuelUiArt.Glow,Alpha(Ink,.7f));
            art.Display(Center(x,y+3,1310,137),stage.displayName,94,Alpha(Ink,.95f));
            art.Display(Center(x,y,1310,137),stage.displayName,94,Ivory);
            art.Label(Center(x,y+81,800,63),string.Join("  ",Array.ConvertAll(stage.subtitle.ToCharArray(),ch=>ch.ToString())),29,Amber);
            for(int i=-32;i<32;i++)
            {
                float slot=i*.085f;
                Stroke(Route(slot),Route(slot+.085f),1.6f,Alpha(Amber,.55f*(1-Mathf.Pow(i/32f,4))));
            }
            for(int i=0;i<venues.Length;i++)
            {
                float s=Mathf.Repeat(i-stageIndex+scroll+venues.Length*.5f,venues.Length)-venues.Length*.5f;
                float active=Mathf.Exp(-s*s*5);
                var pos=Route(s);
                places[i]=Center(pos.x,pos.y,142,115);
                bool hot=places[i].Contains(Pointer);
                float size=74+active*37+(hot?10:0);
                var c=Color.Lerp(Ash,Amber,hot ? 1:active);
                float alpha=1-Ease((Mathf.Abs(s)-2)/.5f);
                Draw(Center(pos.x,pos.y,size*2.2f,size*2.2f),DuelUiArt.Glow,Alpha(c,.48f*active));
                Draw(Center(pos.x,pos.y,size,size),DuelUiArt.SoftDisc,Alpha(Ink,alpha*.88f));
                Draw(Center(pos.x,pos.y,size,size),DuelUiArt.Ring,Alpha(c,alpha*(.44f+.53f*active)));
                Emblem(i,pos,.81f+active*.42f,Alpha(c,alpha));
                if (active>.05f) Gleam(pos.x,pos.y+size*.48f,23,Alpha(Ivory,active));
            }
            art.Action(NextButton,"进入选角");
        }

        static Rect LockRect(int p) => Center(p==0 ? 241 : 1679,743,282,92);
        static Rect RosterRect(int p,int i) => Center((p==0 ? 162 : 1242)+i*172,930,151,154);

        void Fighters()
        {
            var backdrop=visit?.Defocus ?? Venue(stageIndex);
            Backdrop(backdrop,1.08f);
            Fill(FoyerArt.Canvas,Alpha(Ink,.42f));
            Shade(.73f,.34f);
            for(int p=0;p<2;p++)
            {
                float d=p==0?-1:1;
                var tint=Side(p);
                float center=960+369*d;
                float entering=Out((clock-poseStart[p])/.44f);
                float lockIn=readyZoom[p];
                float inspect=inspection[p];
                float height=Mathf.Lerp(1280,1035,inspect)+lockIn*57;
                float y=Mathf.Lerp(645,442,inspect)+lockIn*65;
                Draw(Center(center,464,1270,1370),DuelUiArt.Glow,Alpha(tint,.39f+.12f*lockIn));
                DuelUiArt.Rotated(Center(center-86*d,312,325,1770),DuelUiArt.Glow,Alpha(Ivory,.18f),19*d);
                Draw(Center(center,438,788,788),DuelUiArt.Ring,Alpha(tint,.105f));
                Draw(Center(center,833,632,124),DuelUiArt.Glow,Alpha(Ink,.83f));
                var def=catalog.Characters[picks[p]];
                var model=portraits.Get(def.id,p);
                if (model!=null)
                    Draw(Center(center+d*97*(1-entering),y,height,height),model,Alpha(Color.white,.48f+.52f*entering));
                else art.Label(Center(center,451,465,52),PortraitError==null?"角色载入中…":"角色加载失败",25,Ash);
            }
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
                for(int d=-1;d<=1;d+=2) Filigree(x+48*d,532,105,d,Alpha(tint,.8f));
                art.Display(Center(x,602,625,98),name,name.Length>11 ? 42 : name.Length>9 ? 48 : 65,Ivory);
                bool over=r.Contains(Pointer);
                if(!confirmed[p]) art.Action(r,"确认");
                else
                {
                    Draw(Center(x,742,455,129),DuelUiArt.Glow,Alpha(tint,.32f));
                    art.Label(r,over ? "取消准备" : "已 就 绪",28,over ? Ivory : tint,bold:true);
                    Gleam(x,776,21,tint);
                }
                for(int i=0;i<catalog.Characters.Count;i++)
                {
                    var rect=RosterRect(p,i);
                    bool picked=i==picks[p],hot=rect.Contains(Pointer);
                    var q=rect.center;
                    float radius=picked?144:hot?127:113;
                    var c=picked ? tint : hot ? Ivory : Ash;
                    if(picked) Draw(Center(q.x,q.y,245,245),DuelUiArt.Glow,Alpha(tint,.48f));
                    Draw(Center(q.x,q.y,radius,radius),DuelUiArt.SoftDisc,Alpha(Ink,.84f));
                    var face=portraits.GetRoster(catalog.Characters[i].id);
                    if(face!=null) Draw(Center(q.x,q.y,radius-8,radius-8),face,picked||hot?Color.white:new Color(.81f,.84f,.9f,.81f));
                    Draw(Center(q.x,q.y,radius,radius),DuelUiArt.Ring,Alpha(c,picked?1:.46f));
                    if(picked) Gleam(q.x,q.y+radius*.47f,22,Ivory);
                }
            }
            if (Both) art.Action(StartButton,"开始对战");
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
