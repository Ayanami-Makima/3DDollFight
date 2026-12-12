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
        static readonly Rect PlayButton = new Rect(177, 751, 328, 88);
        readonly Rect[] places = new Rect[StageCatalog.All.Count];
        DollFightDemo demo;
        CharacterCatalog catalog;
        SelectionPortraits portraits;
        FoyerArt art;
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
                    yaw[i] = spin[i] = 0;
                }
            }
        }

        public void ShowTitle() => Open(Page.Title);
        public void ShowCharacters() => Open(Page.Fighters);
        public void ShowStages() => Open(Page.Stages);
        public void Hide() { IsOpen = false; dragging = launching = turningPage = false; }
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
            poseStart[p] = clock;
            spin[p] = yaw[p] = 0;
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
            if (CharactersPage) { if (!moved) poseStart[dragPlayer] = clock; return; }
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
            if (!IsOpen || !CharactersPage || portraits == null) return;
            for (int p = 0; p < 2; p++)
                portraits.Turntable(SelectedCharacterId(p), p, yaw[p], clock - poseStart[p], picks[p], confirmed[p]);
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
                if (iris > 0 && (!TitlePage || turningPage || clickTime > 0))
                    DuelUiArt.SkewFill(new Rect(FoyerArt.Canvas.x - 180 + (turningPage ? 0 : (1-iris)*(FoyerArt.Canvas.width+360)),
                        FoyerArt.Canvas.y, (FoyerArt.Canvas.width+360)*iris, FoyerArt.Canvas.height), Ink, 330);
                if (launching)
                {
                    float t=clock-lockTime;
                    Fill(FoyerArt.Canvas, Alpha(Ink, Ease(t/.32f)));
                    float a=Ease((t-.18f)/.25f);
                    if (a>0)
                    {
                        Embers(clock,88,.8f*a);
                        Draw(Center(960,461,107,107),art.Mark,Alpha(Color.white,a));
                        art.Display(Center(960,591,1150,124),StageCatalog.All[stageIndex].displayName,84,Alpha(Ivory,a));
                        art.Label(Center(960,689,550,56),StageCatalog.All[stageIndex].subtitle,27,Alpha(Ash,a));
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

        void Cover()
        {
            Backdrop(art.Key, 1 + .022f * (.5f-.5f*Mathf.Cos(clock*.37f)));
            var full = FoyerArt.Canvas;
            Draw(new Rect(full.x, full.y, full.width*.61f, full.height), DuelUiArt.FadeH, Alpha(Ink,.62f));
            Shade(.5f);
            Embers(clock, 62, .87f);
            if (art.Logo != null) Draw(new Rect(110,338,686,342),art.Logo,Color.white);
            else art.Display(new Rect(96,352,680,270),"DOLL FIGHT",153,Ivory);
            var r = PlayButton;
            bool over = r.Contains(Pointer);
            float flicker = .78f + .22f * Mathf.Sin(clock*3);
            Draw(Center(147,793,38,38),art.Mark,Alpha(Color.white,over?1:flicker));
            art.Label(r, "点 击 开 始", 32, over ? Amber : Ivory, TextAnchor.MiddleLeft,true);
            float end = 379 + 8 * Mathf.Sin(clock * 3.2f) + (over ? 14 : 0);
            Chevron(end,795,10,1,Amber);
            Chevron(end+14,795,10,1,Alpha(Amber,.55f));
            var x = ExitButton.center;
            var exit = ExitButton.Contains(Pointer) ? Amber : Ivory;
            Stroke(x-new Vector2(11,11),x+new Vector2(11,11),3,exit);
            Stroke(x+new Vector2(-11,11),x+new Vector2(11,-11),3,exit);
        }

        void DrawBack()
        {
            var c = BackButton.Contains(Pointer) ? Amber : Ivory;
            Chevron(88,77,12,-1,c);
            art.Label(new Rect(113,51,142,52), "返回", 25,c,TextAnchor.MiddleLeft,true);
        }

        Texture Venue(int i) => venues[i] ?? (venues[i] = Resources.Load<Texture2D>(StageCatalog.All[i].previewResource));
        static Rect Arrow(int d) => Center(960 + d * 866, 490, 112, 168);
        void Stages()
        {
            float t = Ease(blend);
            if (blend < 1) Backdrop(Venue(lastStage),1+.09f*t,-previousSlide*t*70);
            Backdrop(Venue(stageIndex),1.045f + .095f*(1-t)+.018f*Mathf.Sin(clock*.42f),
                previousSlide*(1-t)*64+draggingOffset*15,t);
            Shade(1,.62f);
            Draw(new Rect(FoyerArt.Canvas.x,FoyerArt.Canvas.y,1050,FoyerArt.Canvas.height),DuelUiArt.FadeH,Alpha(Ink,.24f));
            Embers(clock,35,.7f);
            art.Label(new Rect(1500,51,333,54),"选择场地",28,Ivory,TextAnchor.MiddleRight,true);
            var stage = StageCatalog.All[stageIndex];
            float x = 114 + previousSlide*78*(1-t);
            art.Display(new Rect(x,560,1600,181), stage.displayName, 149, Alpha(Ivory,.4f+.6f*t),TextAnchor.MiddleLeft);
            art.Label(new Rect(x+7,735,840,63),stage.subtitle,42,Amber,TextAnchor.MiddleLeft,true);
            for (int d = -1; d <= 1; d+=2)
            {
                var r = Arrow(d);
                Chevron(r.center.x,r.center.y,r.Contains(Pointer)?26:20,d,r.Contains(Pointer)?Amber:Ivory);
            }
            // Project the five previews onto a shallow arc. Only the active venue fills the scene.
            int count = venues.Length;
            for (int i = 0; i < count; i++)
            {
                float step = Mathf.Repeat(i - stageIndex + slide + draggingOffset + count*.5f,count) - count*.5f;
                float angle = step * .48f;
                float focus = Mathf.Pow(Mathf.Max(0,Mathf.Cos(angle)),3);
                float pull = Mathf.Clamp01(1 - Mathf.Abs(step));
                float width = 176 + 65*focus + 58*pull;
                float h = 103 + 26*focus + 37*pull;
                float opacity = Mathf.Clamp01((2.5f-Mathf.Abs(step))*3);
                var r = Center(755 + 620*Mathf.Sin(angle), 930-84*(1-focus)-18*pull, width, h);
                places[i] = r;
                var old = GUI.matrix;
                var shear = Matrix4x4.identity;
                shear.m10 = -.105f * Mathf.Sin(angle);
                shear.m13 = -shear.m10*r.center.x;
                GUI.matrix = old * shear;
                float light = r.Contains(Pointer) ? 1 : .45f+.55f*pull;
                Fill(r,Alpha(Ink,opacity));
                DuelUiArt.Draw(r,Venue(i),new Color(light,light,light,opacity),ScaleMode.ScaleAndCrop);
                if (i == stageIndex) Fill(new Rect(r.x,r.yMax+5,r.width,5),Amber);
                GUI.matrix = old;
            }
            art.Action(NextButton,"选择角色");
        }

        static Rect LockRect(int p) => Center(p==0 ? 241 : 1679, 743, 248, 70);
        static Rect RosterRect(int p,int i) => Center((p==0 ? 162 : 1242)+i*172,930,151,154);

        void Fighters()
        {
            Backdrop(Venue(stageIndex),1.12f);
            Fill(FoyerArt.Canvas,Alpha(Ink,.68f));
            Shade(.96f,.58f);
            for (int p=0;p<2;p++)
            {
                bool right = p==1;
                float center = right ? 1328 : 592;
                Color tint = Side(p);
                float enter = Out((clock-poseStart[p])/.35f);
                var def = catalog.Characters[picks[p]];
                Draw(Center(center,509,1040,1030),DuelUiArt.Glow,Alpha(tint,.29f));
                Draw(Center(center,784,555,65),DuelUiArt.Glow,Alpha(Color.black,.9f));
                var model = portraits.Get(def.id,p);
                if (model != null)
                {
                    float dz = (1-enter)*.033f;
                    Draw(Center(center+(right?1:-1)*95*(1-enter),422,780*(1+dz),780*(1+dz)),model,Alpha(Color.white,.55f+.45f*enter));
                }
                else art.Label(Center(center,443,440,55),PortraitError==null ? "角色载入中…" : "角色加载失败",25,Ash);
            }
            Embers(clock,46,.64f);
            art.Label(Center(960,76,500,52),"选择角色",29,Ivory,bold:true);
            art.Label(Center(960,128,550,42),"拖动角色可旋转查看",21,Ash);
            for (int p=0;p<2;p++)
            {
                var def = catalog.Characters[picks[p]];
                bool right = p==1;
                TextAnchor align = right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
                float x = right ? 1350 : 94;
                Color tint = Side(p);
                string name = def.displayName.ToUpperInvariant();
                art.Display(new Rect(x,371,476,69),"P"+(p+1),63,tint,align);
                art.Display(new Rect(x,425,476,105),name,name.Length>11 ? 55:76,Ivory,align);
                art.Label(new Rect(x,538,476,49),def.combatProfile.archetype,29,Ivory,align,true);
                art.Label(new Rect(x,591,476,44),def.ultimate.displayName+"   /   "+def.combatProfile.trait,23,Ash,align);
                var button = LockRect(p);
                if (confirmed[p])
                {
                    var c = button.Contains(Pointer) ? Ivory : tint;
                    art.Label(button,button.Contains(Pointer) ? "取消准备" : "已就绪",29,c,bold:true);
                    if (!button.Contains(Pointer))
                    {
                        var point = button.center - new Vector2(83,0);
                        Stroke(point+new Vector2(-11,1),point+new Vector2(-2,10),4,c);
                        Stroke(point+new Vector2(-2,10),point+new Vector2(15,-11),4,c);
                    }
                }
                else
                {
                    bool hover = button.Contains(Pointer);
                    DuelUiArt.SkewFill(button, hover ? Ivory : tint,17);
                    art.Label(button,"确认角色",27,Ink,bold:true);
                }
                for (int i=0;i<catalog.Characters.Count;i++)
                {
                    var rect = RosterRect(p,i);
                    bool picked = i==picks[p], over=rect.Contains(Pointer);
                    if (picked || over) rect.y-=picked ? 13 : 6;
                    var face = portraits.GetRoster(catalog.Characters[i].id);
                    var bg = picked ? tint : over ? new Color(.34f,.39f,.44f) : new Color(.14f,.17f,.21f);
                    DuelUiArt.SkewFill(rect,bg,16);
                    if (face!=null) DuelUiArt.SkewFill(rect, picked||over ? Color.white : new Color(.69f,.71f,.74f), 16, face);
                    if (picked) DuelUiArt.SkewFill(new Rect(rect.x-8,rect.yMax+5,rect.width,5),tint,1);
                }
            }
            if (Both) art.Action(StartButton,"开始对战");
            else
            {
                art.Display(Center(960,493,220,170),"VS",122,Alpha(Ivory,.76f));
                art.Label(Center(960,928,330,52),StageCatalog.All[stageIndex].subtitle,24,Ash);
            }
        }

        void OnDestroy() { art?.Dispose(); }
    }
}
