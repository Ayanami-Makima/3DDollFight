using UnityEngine;

namespace DollFight
{
    /// <summary>Shared anime presentation of live and recorded duel frames.</summary>
    public sealed class DuelHud
    {
        static readonly Color Ink = FoyerArt.Ink;
        static readonly Color White = FoyerArt.Ivory;
        static readonly Color Muted = FoyerArt.Ash;
        static readonly Color Coral = FoyerArt.Copper;
        static readonly Color Cyan = FoyerArt.Ice;
        static readonly Color Gold = FoyerArt.Amber;
        static readonly Color DangerCoral = new Color32(253,101,78,255);

        readonly float[] trail = { 100, 100 }, previous = { 100, 100 }, hold = { 0, 0 }, hitFlash = { 0, 0 };
        readonly DuelUiParticles hudParticles = new DuelUiParticles(6029);

        const float BarStart=83;
        Texture2D print;
        readonly DuelHudLettering lettering = new DuelHudLettering();
        readonly (float hp, float max, bool live, string text)[] healthLabels = new (float, float, bool, string)[2];
        (int seconds, bool wide, string text) clockLabel;

        Rect screen;
        Font fallback, displayFont, numberFont;
        GUIStyle label, button, slider, thumb;
        GUIStyleState[] buttonStates;
        readonly GUIContent labelContent = new GUIContent();
        DuelArtDirection cachedArt;
        DollFightDemo cachedArtDemo;
        bool debugOpen, wasFinished, resultsPrimed;
        float settingsFade, finishAge, roundAge, powerSparkClock;

        public bool SettingsOpen { get; set; }
        public bool DebugOpen { get => debugOpen; set => debugOpen = value; }

        // Rails, portraits and first-person windows follow the player slots throughout the match.
        public int DisplaySide(DollFightDemo demo, int player) => player;

        public void Reset(DuelFrame frame)
        {
            for (int i = 0; i < 2; i++) { trail[i] = previous[i] = Value(frame?.health, i); hold[i] = hitFlash[i] = 0; }
            wasFinished = false; roundAge = finishAge = 0;
            hudParticles.Clear();
        }

        public void Tick(DuelFrame frame)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
            for (int i = 0; i < 2; i++)
            {
                float health = Value(frame?.health, i);
                float maxHp = frame?.maxHealth != null && frame.maxHealth.Length > i && frame.maxHealth[i] > 0 ? frame.maxHealth[i] : 100f;
                if (health < previous[i])
                {
                    hold[i] = .52f;
                    hitFlash[i] = .22f;
                    if (DuelParticleDirector.Enabled)
                    {
                        bool right = i == 1;
                        float ratio = Mathf.Clamp01(health / maxHp);
                        float tipX=BarStart+540*ratio;
                        if(right) tipX=1440-tipX;
                        hudParticles.EmitBurst(new Vector2(tipX, 69f), 14, PlayerColor(i), Gold, 190f, .85f);
                    }
                }
                if (health > previous[i]) trail[i] = health;
                hold[i] -= dt;
                hitFlash[i] = Mathf.Max(0f, hitFlash[i] - dt);
                if (hold[i] <= 0) trail[i] = Mathf.MoveTowards(trail[i], health, 42 * dt);
                previous[i] = health;
            }

            roundAge=frame?.roundState=="finished" ? roundAge+Time.unscaledDeltaTime : 0;
            bool finished = frame?.matchState == "finished";
            if (finished && !wasFinished && DuelParticleDirector.Enabled)
            {
                Color winTint = frame.matchWinner >= 0 ? PlayerColor(frame.matchWinner) : Gold;
                hudParticles.EmitBurst(new Vector2(720f, 340f), 34, Gold, winTint, 340f, 1.25f);
            }
            finishAge = finished && wasFinished ? finishAge + Time.unscaledDeltaTime : 0;
            wasFinished = finished;
            settingsFade = Mathf.MoveTowards(settingsFade, SettingsOpen ? 1 : 0, dt * 9);

            if (DuelParticleDirector.Enabled)
            {
                if (!finished && frame != null && frame.power != null)
                {
                    powerSparkClock += dt * 10f;
                    while (powerSparkClock >= 1f)
                    {
                        powerSparkClock -= 1f;
                        for (int p = 0; p < 2; p++)
                        {
                            bool ready = frame.power.Length > p && frame.power[p] >= LiveCombat.FullPower &&
                                frame.ultimateUsed != null && frame.ultimateUsed.Length > p && !frame.ultimateUsed[p] &&
                                frame.ultimateCooldown != null && frame.ultimateCooldown.Length > p && frame.ultimateCooldown[p] <= 0f;
                            if (!ready) continue;
                            bool right = p == 1;
                            float railX = right ? 1155f : 119f;
                            hudParticles.Emit(hudParticles.Range(0f, 1f) < .55f ? DuelUiParticles.Kind.Spark : DuelUiParticles.Kind.Sparkle,
                                new Vector2(railX + hudParticles.Range(4f, 164f), 93f),
                                new Vector2(hudParticles.Range(-14f, 14f), hudParticles.Range(-56f, -22f)),
                                hudParticles.Range(4.5f, 9f), hudParticles.Range(.40f, .82f),
                                Color.Lerp(Gold, new Color(1f, .52f, .14f), hudParticles.Range(0f, .45f)));
                        }
                    }
                }
                hudParticles.Update(dt);
            }
        }

        public void Dispose()
        {
            lettering.Dispose();
            if(print) Object.Destroy(print);
            print=null;
            if (fallback != null) Object.Destroy(fallback);
            fallback = null; displayFont = null; numberFont = null; label = null;
        }

        static float Value(float[] values, int index) => values != null && values.Length > index ? values[index] : 100;
        static Color PlayerColor(int player) => player == 0 ? Coral : Cyan;
        static Color PlayerLight(int player) => Color.Lerp(PlayerColor(player),White,.40f);
        static Color Alpha(Color color, float alpha) { color.a = alpha; return color; }

        void EnsureStyles()
        {
            if (label != null) return;
            fallback = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "Arial" }, 24);
            displayFont=Resources.Load<Font>("DollFight/Fonts/BarlowCondensed-ExtraBoldItalic");
            print=FoyerArt.Load("DuelPrint");
            numberFont = Resources.Load<Font>("DollFight/Fonts/Rajdhani-SemiBold");
            label = new GUIStyle(GUI.skin.label) { font = fallback, padding = new RectOffset(), clipping = TextClipping.Clip, richText = false };
            button = new GUIStyle(GUI.skin.button)
            {
                font = fallback, fontSize = 14, alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(), padding = new RectOffset()
            };
            buttonStates = new[] { button.normal, button.hover, button.active, button.focused };
            for (int i = 0; i < buttonStates.Length; i++)
            { buttonStates[i].background = null; buttonStates[i].textColor = White; }
            slider = new GUIStyle(GUIStyle.none) { fixedHeight = 24, margin = new RectOffset(), padding = new RectOffset() };
            thumb = new GUIStyle(GUI.skin.horizontalSliderThumb) { fixedWidth = 12, fixedHeight = 21 };
        }

        static void Fill(Rect rect, Color color) => DuelUiArt.Fill(rect, color);
        static void Slash(Rect rect, Color color, float cut = 10) => DuelUiArt.SkewFill(rect, color, cut);

        void Text(Rect rect, string text, int size = 16, Color? color = null, TextAnchor align = TextAnchor.MiddleLeft, bool bold = false)
        {
            Write(rect, text, size, color ?? White, align, fallback, bold ? FontStyle.Bold : FontStyle.Normal);
        }

        void Display(Rect rect, string text, int size, Color? color = null, TextAnchor align = TextAnchor.MiddleLeft)
        {
            Write(rect, text, size, color ?? White, align, displayFont != null ? displayFont : fallback, FontStyle.Normal);
        }

        void Number(Rect rect, string text, int size, Color? color = null, TextAnchor align = TextAnchor.MiddleCenter)
        {
            Write(rect, text, size, color ?? White, align, numberFont != null ? numberFont : fallback, FontStyle.Normal);
        }

        static bool IsRepaint => Event.current == null || Event.current.type == EventType.Repaint;

        DuelArtDirection ArtDirection(DollFightDemo demo)
        {
            if (cachedArtDemo != demo)
            {
                cachedArtDemo = demo;
                cachedArt = demo != null ? demo.GetComponent<DuelArtDirection>() : null;
            }
            return cachedArt;
        }

        void Write(Rect rect, string text, int size, Color color, TextAnchor align, Font font, FontStyle style)
        {
            if (!IsRepaint) return;
            label.font = font; label.fontSize = size; label.fontStyle = style;
            label.alignment = align; label.normal.textColor = color;
            labelContent.text = text ?? "";
            GUI.Label(rect, labelContent, label);
        }

        bool Button(Rect rect, string text, bool selected = false, bool primary = false)
        {
            string id = "DollFight." + text;
            if (IsRepaint)
            {
                bool hover = GUI.enabled && Event.current != null && rect.Contains(Event.current.mousePosition);
                bool focus = GUI.GetNameOfFocusedControl() == id;
                bool hot=hover || focus;
                Color bg = primary ? (hot?White:Gold) : Alpha(White,hot?.18f:selected?.105f:.045f);
                if (primary) Slash(rect,bg,11);
                else
                {
                    Fill(rect,bg);
                    if (selected) Fill(new Rect(rect.x,rect.y+8,3,rect.height-16),Gold);
                }
                Color textColor = primary ? Ink : selected ? Gold : White;
                for (int i = 0; i < buttonStates.Length; i++) buttonStates[i].textColor = textColor;
                button.fontStyle = primary ? FontStyle.Bold : FontStyle.Normal;
            }
            GUI.SetNextControlName(id);
            return GUI.Button(rect, text, button);
        }

        float Slider(Rect rect, float value, float maximum)
        {
            if (IsRepaint)
            {
                float fraction = maximum > 0 ? Mathf.Clamp01(value / maximum) : 0;
                Slash(new Rect(rect.x, rect.y + 9, rect.width, 5), Alpha(White,.22f), 3f);
                if (fraction > 0)
                    Slash(new Rect(rect.x, rect.y + 9, rect.width * fraction, 5), Cyan, 3f);
            }
            return GUI.HorizontalSlider(rect, value, 0, maximum, slider, thumb);
        }

        string Clock(float seconds, bool wide)
        {
            int whole = Mathf.Max(0, Mathf.CeilToInt(seconds));
            if (clockLabel.text == null || clockLabel.seconds != whole || clockLabel.wide != wide)
                clockLabel = (whole, wide, wide ? $"{whole / 60:00}:{whole % 60:00}" : whole.ToString("00"));
            return clockLabel.text;
        }

        string HealthText(int player, float hp, float maxHealth, bool live)
        {
            ref var label = ref healthLabels[player];
            if (label.text == null || label.hp != hp || label.max != maxHealth || label.live != live)
                label = (hp, maxHealth, live, live ? $"{hp:0} / {maxHealth:0}" : hp.ToString("000"));
            return label.text;
        }

        const float VerdictHold = 1.15f, ButtonsAt = .39f, ButtonReveal = .28f;
        // Offline captures include the full knockout, then a short hold on the finished scorecard.
        internal const float ResultCaptureDelay = VerdictHold + ButtonsAt + ButtonReveal + .25f;
        float ResultAge(DollFightDemo demo,DuelFrame frame)
        {
            bool knockout=frame.IsRoundKnockout || (!demo.LiveMode && demo.KnockoutMode);
            return finishAge-(knockout?VerdictHold:0);
        }

        bool IsRematchVisible(DollFightDemo demo) =>
            demo.MatchFinished && ResultAge(demo,demo.CurrentFrame)>=ButtonsAt;

        public void Draw(DollFightDemo demo, Rect arena)
        {
            EnsureStyles();
            bool repaint = IsRepaint;
            if (demo.LoadFailed)
            {
                if (repaint)
                {
                    Fill(arena, Ink);
                    Text(new Rect(arena.x, arena.center.y - 74, arena.width, 30),
                        "对战加载失败", 22, White, TextAnchor.MiddleCenter, true);
                    Text(new Rect(arena.x + 16, arena.center.y - 40, arena.width - 32, 60),
                        demo.status, 15, Muted, TextAnchor.MiddleCenter);
                }
                if (demo.SelectionScreen != null && Button(new Rect(arena.center.x - 100, arena.center.y + 36, 200, 40),
                    "返回选角  [T]", primary: true)) demo.OpenCharacterSelection();
                return;
            }
            // Borderless fullscreen HUD — no opaque letterbox bars or bottom engineering toolbar.
            Matrix4x4 old = GUI.matrix;
            bool enabled = GUI.enabled;
            float scale = Mathf.Min(arena.width / 1440f, arena.height / 810f);
            float viewH = arena.height / Mathf.Max(.001f, scale);
            float offsetX = arena.x + (arena.width - 1440f * scale) * .5f;
            screen = new Rect((arena.x-offsetX)/scale,0,arena.width/scale,viewH);
            if (repaint)
            {
                GUI.matrix = Matrix4x4.TRS(new Vector3(offsetX, arena.y, 0), Quaternion.identity, new Vector3(scale, scale, 1));
                GUI.enabled = enabled && !SettingsOpen;
                if (demo.Ready) ArenaHud(demo, viewH); else Loading(demo, viewH);

                if (demo.PlayerViewsVisible && demo.Ready && !demo.MatchFinished)
                {
                    Rect viewBounds = screen;
                    for (int i = 0; i < 2; i++)
                    {
                        Rect inset = DuelPresentationLayout.PlayerView(viewBounds, DisplaySide(demo, i));
                        Color team = PlayerColor(i);
                        Fill(new Rect(inset.x,inset.y,inset.width,3),team);
                        Display(new Rect(inset.x+12,inset.y+6,65,38),"P"+(i+1),26,White);
                    }
                }

                if (demo.Ready && DuelParticleDirector.Enabled && demo.ActiveUltimateArt==null)
                    hudParticles.Draw(1f);

                GUI.matrix = old;
                GUI.enabled = enabled;
            }
            else if (demo.Ready && IsRematchVisible(demo))
            {
                GUI.matrix = Matrix4x4.TRS(new Vector3(offsetX, arena.y, 0), Quaternion.identity, new Vector3(scale, scale, 1));
                GUI.enabled = enabled && !SettingsOpen;
                GUI.matrix *= Matrix4x4.Translate(Vector3.up * ((screen.height-810)*.5f));
                RematchButton(demo);
                GUI.matrix = old;
                GUI.enabled = enabled;
            }

            GUI.enabled = enabled;
            if (settingsFade > 0) Settings(demo);
        }

        void ArenaHud(DollFightDemo demo, float viewH)
        {
            var frame = demo.CurrentFrame;
            if (frame == null) return;
            if (demo.MatchFinished) { Result(demo, frame); return; }
            if(!resultsPrimed)
            {
                var paper=demo.SelectionScreen.Artwork;
                _=paper.Silk; _=paper.Ridge;
                resultsPrimed=true;
            }
            bool live = demo.LiveMode;
            float countIn = DuelSceneTransition.ReplayCountdown(demo);
            bool ready = countIn>0 || (live && frame.roundState == "ready");
            bool waiting = live && (frame.roundState == "waiting" || !demo.LivePlayerTracked(0) || !demo.LivePlayerTracked(1));
            float remaining = !live && demo.KnockoutMode ? demo.RegulationDuration - demo.time : frame.roundRemaining;
            float seconds = live ? remaining : demo.DisplaySeconds(remaining);

            bool performance=demo.ActiveUltimateArt!=null;
            float hide=0;
            if(performance)
            {
                var (age,impact)=demo.UltimateTiming;
                hide=FoyerArt.Ease(age/.19f)*(1-FoyerArt.Ease((age-impact+.16f)/.20f));
                // A missing sensor must not cover a pre-recorded close-up.
                waiting=false;
            }
            Matrix4x4 oldMatrix=GUI.matrix;
            var oldColor=GUI.color;
            GUI.matrix=oldMatrix*Matrix4x4.Translate(new Vector3(0,-121*hide,0));
            GUI.color=oldColor*Alpha(Color.white,1-hide);
            DuelUiArt.Draw(new Rect(screen.x,0,screen.width,180), DuelUiArt.Fade, Alpha(Ink,.84f));
            for (int p=0;p<2;p++) Fighter(demo,frame,p);
            string clock = waiting || ready ? "" : frame.overtime && demo.LivePartyMode ? "OT" :
                Clock(Mathf.Max(0,seconds), seconds >= 60);
            string title=frame.overtime ? "OVERTIME" : demo.KnockoutMode ? "KNOCKOUT" : "ROUND   "+frame.round;
            if(!waiting && !ready && frame.roundState!="finished")
            {
                Print(new Rect(623,-1,194,103),new Rect(610,815,219,108),Color.white);
                bool urgent=seconds<=10 || frame.overtime;
                float pulse=urgent ? Mathf.Pow(1-Mathf.Repeat(seconds,1),4):0;
                Display(new Rect(635,1,170,30),title,19,Gold,TextAnchor.MiddleCenter);
                var timerRect = new Rect(629,13,180,78);
                int timerSize = clock.Length > 3 ? 46 : 62 + (int)(pulse * 5);
                Color timerTint = urgent ? DangerCoral : White;
                if (IsRepaint && !lettering.TryDraw(DuelHudLettering.Slot.Clock, timerRect, clock,
                    displayFont, timerSize, TextAnchor.MiddleCenter, timerTint, timerTint, Ink, 1, .15f, false))
                    Display(timerRect, clock, timerSize, timerTint, TextAnchor.MiddleCenter);
            }
            else Display(new Rect(622,29,196,54),title,29,White,TextAnchor.MiddleCenter);
            GUI.matrix=oldMatrix;
            GUI.color=oldColor;

            if (frame.roundState == "finished")
            {
                if (!demo.ShowingRoundKnockout) RoundResult(demo,frame);
                return;
            }
            if (demo.LivePaused || waiting)
            {
                Fill(screen,Alpha(Ink,.34f));
                Display(new Rect(0,262,1440,142),demo.LivePaused ? "PAUSE":"HOLD",119,White,TextAnchor.MiddleCenter);
                string note = demo.LivePaused ? "按空格继续对战" : !demo.LivePlayerTracked(0) && !demo.LivePlayerTracked(1)
                    ? "等待双方回到画面内" : (!demo.LivePlayerTracked(0) ? "P1" : "P2")+"  请回到摄像头前";
                Text(new Rect(0,422,1440,48),note,24,White,TextAnchor.MiddleCenter);
                return;
            }
            if (ready)
            {
                if (countIn>0) remaining=countIn;
                int beat = Mathf.Clamp(Mathf.CeilToInt(remaining),1,3);
                Impact(beat.ToString(),beat-remaining,beat%2==0 ? Cyan : Gold,live);
                return;
            }
            float cue = live ? demo.RegulationDuration-remaining :
                demo.KnockoutMode ? demo.time : 30-remaining;
            if (!frame.overtime && cue>=0 && cue<.60f) Impact("FIGHT",cue/.60f,Gold);
            if(performance)
            {
                var (age,impact)=demo.UltimateTiming;
                if(age>=impact) Contact(demo);
                float alpha=FoyerArt.Ease(age/.18f)*(1-FoyerArt.Ease((age-Mathf.Min(1.23f,impact-.35f))/.32f));
                if(alpha<=0) return;
                float y=viewH-108+24*(1-alpha);
                DuelUiArt.Draw(FoyerArt.Center(720,y,729,126),DuelUiArt.Glow,Alpha(Ink,.88f*alpha));
                Print(FoyerArt.Center(720,y+27,420*FoyerArt.Out(age*2.8f),32),new Rect(8,949,574,46),Alpha(Gold,alpha));
                Text(FoyerArt.Center(720,y,1140,58),demo.ActiveUltimateArt.displayName,35,Alpha(White,alpha),TextAnchor.MiddleCenter,true);
                return;
            }
            Contact(demo);
            if (live && !string.IsNullOrEmpty(frame.intent) && cue>1)
            {
                float y = demo.PlayerViewsVisible ? 563 : viewH-64;
                DuelUiArt.Draw(new Rect(200,y-35,1040,104),DuelUiArt.Glow,Alpha(Ink,.79f));
                Text(new Rect(245,y,950,38),frame.intent,18,White,TextAnchor.MiddleCenter);
            }
            if (frame.upperBody) Text(new Rect(593,107,254,34),"上半身模式",16,Muted,TextAnchor.MiddleCenter);
        }

        // Atlas coordinates are measured from the print's top left. Reverse
        // the UVs (not GUI.matrix) so numbers and portraits stay readable.
        void Print(Rect box,Rect part,Color tint,bool mirror=false)
        {
            if(!print || tint.a<=.001f || box.width<=0 || box.height<=0) return;
            var original=GUI.color;
            GUI.color=original*tint;
            if(mirror) { part.x+=part.width; part.width*=-1; }
            GUI.DrawTextureWithTexCoords(box,print,new Rect(part.x/1024,1-part.yMax/1024,
                part.width/1024,part.height/1024));
            GUI.color=original;
        }

        static Rect SideBox(bool right,float x,float y,float w,float h) =>
            new Rect(right ? 1440-x-w : x,y,w,h);

        void Gauge(bool right,float fraction,Color color)
        {
            if(fraction<=0) return;
            float width=540*Mathf.Clamp01(fraction);
            var box=SideBox(right,BarStart,51,width,26);
            if(print) Print(box,new Rect(27,892,width,26),color,right);
            else Fill(box,color);
        }

        void Fighter(DollFightDemo demo, DuelFrame frame, int p)
        {
            bool right=p==1,live=demo.LiveMode;
            var align=right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
            var inside=right ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
            var tint=PlayerColor(p);
            float hp=Value(frame.health,p);
            float max=live ? Mathf.Max(1,Value(frame.maxHealth,p)) : 100;
            float amount=Mathf.Clamp01(hp/max),hit=Mathf.Clamp01(hitFlash[p]/.22f);
            var old=GUI.matrix;
            if(hit>0) GUI.matrix=old*Matrix4x4.Translate(new Vector3(0,Mathf.Sin(Time.unscaledTime*104)*hit*2,0));

            Print(SideBox(right,BarStart-19,41,574,63),new Rect(8,814,574,63),Color.white,right);
            if(!print) Fill(SideBox(right,BarStart,51,540,26),Ink);
            Gauge(right,trail[p]/max,Gold);
            var hue=right ? new Color32(126,228,249,255) : new Color32(255,142,116,255);
            Gauge(right,amount,Color.Lerp(amount<=.2f?DangerCoral:hue,White,hit));
            float end=BarStart+540*amount;
            if(amount>0 && amount<.998f)
            {
                Fill(SideBox(right,end-2,52,2,24),Alpha(White,.9f));
                if(hit>0) FoyerArt.Gleam(right ? 1440-end:end,64,32*hit,White);
            }

            // Use the already captured transparent in-engine portrait. It
            // follows the actual selected costume, including mirror matches.
            var portrait=ArtDirection(demo)?.Portrait(p);
            Print(SideBox(right,8,7,144,108),new Rect(845,816,154,125),tint,right);
            if(portrait) DuelUiArt.Draw(SideBox(right,24,5,84,105),portrait,Color.white);
            Display(SideBox(right,115,9,34,42),"P"+(p+1),24,tint,align);
            string name=demo.SelectedCharacter(p).displayName.ToUpperInvariant();
            var nameBox=SideBox(right,151,3,370,50);
            Display(nameBox,name,name.Length>15 ? 29 : 35,White,align);
            Number(SideBox(right,529,8,92,42),Mathf.CeilToInt(hp).ToString(),28,
                amount<=.2f ? DangerCoral : White,inside);

            int wins=frame.wins?.Length>p ? frame.wins[p] : 0;
            for(int j=0;!demo.KnockoutMode && j<(live?2:3);j++)
            {
                float x=604-j*23;
                var slot=SideBox(right,x,87,15,12);
                DuelUiArt.Draw(slot,DuelUiArt.Diamond,j<wins ? Gold : Alpha(White,.49f));
                if(j>=wins) DuelUiArt.Draw(SideBox(right,x+2,89,11,8),DuelUiArt.Diamond,Ink);
            }
            if(live && frame.power?.Length>p)
            {
                int power=frame.power[p];
                bool charged=power>=LiveCombat.FullPower && !frame.ultimateUsed[p] && frame.ultimateCooldown[p]<=0;
                for(int j=0;j<LiveCombat.FullPower;j++)
                {
                    float x=119+j*34;
                    bool active=j<power;
                    var cell=SideBox(right,x,87,29,8);
                    Slash(cell,active ? (charged?Gold:tint) : Alpha(White,.25f),right ? -4:4);
                    if(active) Slash(SideBox(right,x+1,87,27,2),Alpha(White,.64f),right ? -1:1);
                }
                string tip=charged ? "W  释放奥义" : frame.ultimateCooldown[p]>0 ?
                    "奥义  "+Mathf.CeilToInt(frame.ultimateCooldown[p])+"s" :
                    power>=LiveCombat.ComboCost && frame.comboCooldown[p]<=0 ? "连招就绪" : "";
                if(tip.Length>0 && frame.roundState=="fighting" && demo.ActiveUltimateArt==null)
                    Text(SideBox(right,303,78,218,27),tip,15,charged ? Gold:White,align,true);
            }
            else
            {
                float guard=Mathf.Clamp01(Value(frame.guardEnergy,p)/100)*172;
                Fill(SideBox(right,119,88,172,5),Alpha(Ink,.65f));
                if(guard>0) Slash(SideBox(right,119,88,guard,5),White,right?-3:3);
            }
            GUI.matrix=old;
        }

        // The round clock is authoritative, including pauses on loss of tracking.
        void Impact(string word,float u,Color accent,bool stanceHint=false)
        {
            u=Mathf.Clamp01(u);
            bool digit=word.Length==1, fight=word=="FIGHT";
            float release=FoyerArt.Ease((u-(digit?.73f:.66f))/(digit?.27f:.34f));
            float a=1-release;
            float strike=1-FoyerArt.Out(u*5.8f);
            float settle=Mathf.Sin(Mathf.PI*Mathf.Clamp01((u-.09f)*4.5f));
            float spread=FoyerArt.Out(u*2.8f);
            float dir=word=="2"?-1:1;
            var center=new Vector2(720,379);
            var old=GUI.matrix;
            var pivot=new Vector3(center.x,center.y,0);
            DuelUiArt.Draw(screen,Texture2D.whiteTexture,Alpha(Ink,(digit?.13f:.07f)*a));
            DuelUiArt.Draw(FoyerArt.Center(720,381,830,557),DuelUiArt.Glow,Alpha(Ink,.65f*a));
            if(print)
            {
                // The two wings fold in from opposite sides. Their vanishing
                // points cross at the beat, then travel on past the glyph.
                for(int p=0;p<2;p++)
                {
                    float d=p==0 ? -1:1;
                    float w=(digit ? 666:968)*(.64f+.36f*spread+.33f*release);
                    float h=(digit ? 146:210)*(.73f+.34f*spread-.42f*release);
                    float reach=(digit ? 119:246)+strike*313-64*spread-146*release;
                    GUI.matrix=old*Matrix4x4.Translate(pivot)*
                        Matrix4x4.Rotate(Quaternion.Euler(0,0,(p==0 ? 0:180)-6*dir+dir*strike*9))*
                        Matrix4x4.Translate(-pivot);
                    Print(FoyerArt.Center(720-reach,373-12*dir*d,w,h),new Rect(8,588,960,206),
                        Alpha(PlayerColor(p),a*(digit?.86f:1)));
                }
                GUI.matrix=old;
            }
            if(DuelParticleDirector.Enabled)
            {
                for(int i=0;i<35;i++)
                {
                    float seed=FoyerArt.Noise(i+231);
                    float side=i%2==0 ? -1:1;
                    float dx=side*((digit ? 74:191)+(117+seed*518)*spread);
                    float dy=(FoyerArt.Noise(i+16)-.5f)*(125+417*spread)-dx*.12f+u*u*68;
                    float size=3+FoyerArt.Noise(i+87)*14;
                    var tint=i%4==0 ? White : i%3==0 ? PlayerColor(i%2) : Gold;
                    DuelUiArt.Rotated(FoyerArt.Center(720+dx,379+dy,size*(2+strike*6),size*(.18f+.28f*seed)),
                        DuelUiArt.Diamond,Alpha(tint,(1-u)*a),-10+side*seed*(u*198-48));
                }
            }

            float zoom=1+strike*.54f+.04f*settle-u*.085f;
            GUI.matrix=old*Matrix4x4.Translate(pivot+new Vector3((digit?dir:1)*(release*112-strike*69),strike*-48,0))*
                Matrix4x4.Rotate(Quaternion.Euler(0,0,dir*strike*-6-3))*
                Matrix4x4.Scale(new Vector3(zoom+release*.67f,zoom*(1-.34f*release),1))*Matrix4x4.Translate(-pivot);
            if(print && (digit || fight))
            {
                var part=digit ? new Rect(('3'-word[0])*320,0,320,352) : new Rect(0,352,1024,224);
                var box=digit ? FoyerArt.Center(720,379,274,301) : FoyerArt.Center(720,379,773,169);
                Print(box,part,Alpha(Color.white,a));
            }
            else
                Display(FoyerArt.Center(720,379,1320,454),word,digit?314:word.Length>6?146:222,
                    Alpha(White,a),TextAnchor.MiddleCenter);
            GUI.matrix=old;
            if(DuelParticleDirector.Enabled)
            {
                float glint=FoyerArt.Ease((u-.07f)*2.7f);
                FoyerArt.Gleam(720+(glint-.5f)*(digit?155:645),379+(digit?102:66)-glint*49,
                    78,Alpha(White,Mathf.Sin(glint*Mathf.PI)*a));
                Fill(screen,Alpha(accent,strike*(digit?.09f:.25f)));
            }
            if(stanceHint && word=="3")
            {
                DuelUiArt.Draw(FoyerArt.Center(720,589,438,82),DuelUiArt.Glow,Alpha(Ink,.89f*a));
                Text(new Rect(0,568,1440,42),"回到格斗站姿",22,Alpha(White,a),TextAnchor.MiddleCenter,true);
            }
        }

        void Contact(DollFightDemo demo)
        {
            var feedback = demo.Feedback;
            if (feedback == null || demo.MatchFinished) return;
            if (demo.LiveMode)
            {
                for (int player = 0; player < 2; player++)
                {
                    var contact = feedback.LiveContact(player, out float age);
                    ContactRail(contact, age, player);
                }
            }
            else if (feedback.LastContact != null)
                ContactRail(feedback.LastContact, feedback.ContactAge, feedback.LastContact.attacker);
        }

        void ContactRail(DuelContact contact, float age, int player)
        {
            if (contact == null || age >= 1.24f) return;
            bool right = player==1;
            var align = right ? TextAnchor.MiddleRight:TextAnchor.MiddleLeft;
            var old = GUI.color;
            GUI.color = old*new Color(1,1,1,1-FoyerArt.Ease((age-.87f)/.37f));
            float slide = (1-FoyerArt.Out(age/.16f))*52;
            float x = right ? 979+slide:51-slide;
            var wash = new Rect(right ? 981:0,132,459,180);
            DuelUiArt.Rotated(wash,DuelUiArt.FadeH,Alpha(Ink,.50f),right ? 180:0);
            string title = contact.outcome=="perfect_dodge" ? "完美闪避" :
                contact.outcome=="parry" ? "精准拨挡" : contact.outcome=="guard_break" ? "破防" :
                contact.outcome=="clash" ? "对撞" : contact.outcome=="reflect" ? "反射" :
                contact.outcome=="deflect" ? "拨开" : contact.label;
            Print(new Rect(x+(right ? 182:0),177,228,23),new Rect(8,949,574,46),PlayerColor(player),right);
            Text(new Rect(x,145,410,44),title,24,White,align,true);
            string detail = contact.comboCount > 1 ? contact.comboCount+"  HITS" :
                contact.damage > 0 ? "−"+contact.damage.ToString("0.#") : "";
            Display(new Rect(x,183,410,80),detail,58,contact.critical ? Gold:PlayerColor(player),align);
            GUI.color=old;
        }

        static Color Lacquer(int player) => player==0 ? new Color32(225,52,35,255) :
            player==1 ? new Color32(16,141,178,255) : new Color32(204,143,65,255);
        static string Slot(int p) => p==0?"P1":"P2";

        static string VerdictReason(DuelFrame frame)
        {
            return frame.roundReason switch
            {
                "time" => "生命比例领先",
                "ring_out" => "击出擂台",
                "sudden_death" => "加时决胜",
                "double_ko" => "双方同时倒下",
                "knockout" or "ko" => "击倒获胜",
                "draw" => "加时平局",
                _ => string.IsNullOrEmpty(frame.roundLabel)?frame.matchLabel??"":frame.roundLabel
            };
        }

        // The same ink plate is visible under the score and the winner. Only
        // the sweep and portrait move. Scores remain in P1 / P2 reading order.
        void Result(DollFightDemo demo, DuelFrame frame)
        {
            float age=ResultAge(demo,frame);
            if(age<0)
            {
                Impact(frame.roundReason=="double_ko"?"DOUBLE K.O.":"K.O.",finishAge/VerdictHold,Gold);
                return;
            }
            var original=GUI.color;
            var matrix=GUI.matrix;
            float dy=(screen.height-810)*.5f;
            GUI.matrix*=Matrix4x4.Translate(Vector3.up*dy);
            var field=new Rect(screen.x,-dy,screen.width,screen.height);
            var paper=demo.SelectionScreen.Artwork;
            float enter=FoyerArt.Ease(age/.24f);
            float slide=FoyerArt.Out(age/.67f);
            int who=frame.matchWinner;
            Color ink=Lacquer(who);
            GUI.color=original*Alpha(Color.white,enter);

            // Leave a hint of the arena in the lower shadows behind the paper.
            Fill(field,Alpha(Ink,.91f));
            DuelUiArt.Draw(new Rect(field.x,field.y,field.width,field.height*.87f),DuelUiArt.Fade,
                new Color32(31,53,68,193));
            float cx=341+(slide-1)*262;
            float sun=620+56*slide;
            paper.Print(FoyerArt.Center(cx,407,sun,sun),FoyerArt.Disc,ink);
            paper.Print(FoyerArt.Center(cx-165,473,1162,452),FoyerArt.Banner,Alpha(ink,.77f),-24);
            paper.Print(FoyerArt.Center(cx-209,469,1254,168),FoyerArt.Banner,Alpha(Gold,.72f),-24);
            float width=Mathf.Max(1620,field.width+40);
            DuelUiArt.Draw(new Rect(720-width/2,field.yMax-width*.25f,width,width*.25f),paper.Ridge,Color.white);
            paper.Print(new Rect(field.x-43,field.y-20,443,304),FoyerArt.MapleBranch,Alpha(Gold,.14f),180);
            paper.Leaves(field,age,.65f,.12f*(1-slide),26);
            var studio=ArtDirection(demo);
            if(who>=0)
            {
                float size=Mathf.Max(1038,field.height+135)+117*(1-slide)+14*Mathf.Sin(age*.79f);
                var hero=FoyerArt.Center(cx-10,468,size,size);
                var edge=hero;
                edge.position+=new Vector2(-8,7);
                DuelUiArt.Draw(edge,studio?.Podium(who),Alpha(Ink,.54f));
                DuelUiArt.Draw(hero,studio?.Podium(who),Color.white);
            }
            else
            {
                float size=Mathf.Max(898,field.height+94);
                for(int p=1;p>=0;p--)
                    DuelUiArt.Draw(FoyerArt.Center(cx+(p==0?-149:158),412,size,size),studio?.Podium(p),Color.white);
            }
            // One broad painted edge carries the left portrait into the dark
            // scoreboard. It also hides the outer ends of any outstretched arms.
            float border=701+165*(1-slide);
            paper.Print(FoyerArt.Center(border+162,396,1545,543),FoyerArt.Banner,Ink,-77);
            Fill(new Rect(border+159,field.y,Mathf.Max(0,field.xMax-border-159),field.height),Ink);
            DuelUiArt.Draw(new Rect(720-width*.5f,field.yMax-width*.23f,width,width*.23f),paper.Ridge,Alpha(Color.white,.25f));
            DuelUiArt.Rotated(new Rect(field.x,field.yMax-241-dy,field.width,241+dy),DuelUiArt.Fade,Alpha(Ink,.81f),180);
            var dark=Color.Lerp(ink,Ink,.29f);
            paper.Leaves(new Rect(field.x,field.y,705-field.x,field.height),age+2,.88f,.17f*(1-slide),12);

            var left=demo.MatchStats(0); var right=demo.MatchStats(1);
            float legend=FoyerArt.Out((age-.15f)/.49f);
            float center=cx-26-159*(1-legend);
            GUI.color=original*Alpha(Color.white,legend);
            paper.Print(FoyerArt.Center(center,651,853,202),FoyerArt.Banner,Ink,-7);
            paper.Print(FoyerArt.Center(center,702,768,115),FoyerArt.Banner,dark,-7);
            var pose=GUI.matrix;
            GUI.matrix=DuelUiArt.RotateLocal(pose,new Vector2(center,656),-7);
            var best=who==0?left:right;
            string title=who<0 ? "" : best?.Title(true);
            string name=who<0 ? "P1   /   P2" : Slot(who)+"   "+demo.SelectedCharacter(who).displayName.ToUpperInvariant();
            Display(FoyerArt.Center(center,641,643,116),name,name.Length>15 ? 62:name.Length>11?77:94,White,TextAnchor.MiddleCenter);
            string result=VerdictReason(frame);
            Text(FoyerArt.Center(center,703,640,52),string.IsNullOrEmpty(title)?result:title+"    /    "+result,
                22,White,TextAnchor.MiddleCenter,true);
            GUI.matrix=pose;

            float stamp=FoyerArt.Out((age-.08f)/.38f);
            float x=1025+284*(1-stamp);
            GUI.color=original*Alpha(Color.white,stamp);
            paper.Print(FoyerArt.Center(x-11,163,745*stamp,97),FoyerArt.Banner,dark,-4);
            paper.Print(FoyerArt.Center(x,157,762*stamp,86),FoyerArt.Banner,ink,-4);
            paper.Print(FoyerArt.Center(x,117,who<0?424:642,120),who<0?FoyerArt.Drawn:FoyerArt.Victory,Color.white,-4);

            float stats=FoyerArt.Out((age-.26f)/.38f);
            GUI.color=original*Alpha(Color.white,stats);
            GUI.matrix=pose*Matrix4x4.Translate(Vector3.up*(29*(1-stats)));
            Score(demo,frame,1025,258);
            if(left!=null && right!=null)
            {
                ComparisonRow(336,"总伤害",left.TotalDamage,right.TotalDamage,stats);
                ComparisonRow(378,"最高连击",left.MaxCombo,right.MaxCombo,stats);
                ComparisonRow(420,"精准拨挡",left.Parries,right.Parries,stats);
                ComparisonRow(462,"完美闪避",left.PerfectDodges,right.PerfectDodges,stats);
                ComparisonRow(504,"头部命中",left.Headshots,right.Headshots,stats);
                ComparisonRow(546,"破防次数",left.GuardBreaks,right.GuardBreaks,stats);
                ComparisonRow(588,"出拳命中率",left.PunchAccuracy,right.PunchAccuracy,stats,AccuracyLabel(left),AccuracyLabel(right));
            }
            else
            {
                // Older recordings may have no per-player statistics.
                paper.Bird(1025,433,204,age,1);
                Text(FoyerArt.Center(1025,553,620,58),result,27,Gold,TextAnchor.MiddleCenter);
            }
            GUI.matrix=pose;
            GUI.color=original;
            if(IsRematchVisible(demo)) RematchButton(demo);
            GUI.color=original;
            GUI.matrix=matrix;
        }

        void Score(DollFightDemo demo,DuelFrame frame,float center,float y)
        {
            bool scored=frame.wins?.Length==2;
            for(int p=0;p<2;p++)
            {
                float dir=p==0?-1:1;
                string name=demo.SelectedCharacter(p).displayName.ToUpperInvariant();
                float x=center+dir*192;
                bool best=frame.matchWinner==p;
                var paper=demo.SelectionScreen.Artwork;
                if(best) paper.Print(FoyerArt.Center(x,y-19,109,46),FoyerArt.Swipe,Lacquer(p),-4);
                Display(FoyerArt.Center(x,y-22,110,45),Slot(p),32,best?White:PlayerColor(p),TextAnchor.MiddleCenter);
                Display(FoyerArt.Center(x,y+17,229,48),name,name.Length>11 ? 24:31,PlayerLight(p),TextAnchor.MiddleCenter);
                if(scored) Display(FoyerArt.Center(center+dir*50,y-6,88,107),frame.wins[p].ToString(),90,
                    best?Gold:White,TextAnchor.MiddleCenter);
            }
            Display(FoyerArt.Center(center,y-4,68,69),scored?"–":"VS",scored?54:37,Muted,TextAnchor.MiddleCenter);
        }

        void RematchButton(DollFightDemo demo)
        {
            var paper=demo.SelectionScreen.Artwork;
            var frame=demo.CurrentFrame;
            float u=FoyerArt.Out((ResultAge(demo,frame)-ButtonsAt)/ButtonReveal);
            var old=GUI.color;
            GUI.color=old*Alpha(Color.white,u);
            bool change=ResultAction(paper,FoyerArt.Center(851,708,272,86),"更换角色","T",false,u);
            bool rematch=ResultAction(paper,FoyerArt.Center(1174,708,330,86),"再来一局","R",true,u);
            GUI.color=old;
            if(rematch) demo.Restart();
            else if(change) demo.OpenCharacterSelection();
        }

        bool ResultAction(FoyerArt paper,Rect rect,string action,string key,bool primary,float reveal)
        {
            bool chosen=GUI.Button(rect,GUIContent.none,GUIStyle.none);
            if(!IsRepaint) return chosen;
            bool focus=GUI.enabled && rect.Contains(Event.current.mousePosition);
            float dx=focus?9:0;
            float x=rect.center.x,y=rect.center.y;
            var face=primary||focus?Ink:White;
            float w=(rect.width+22+dx)*reveal;
            if(primary)
                paper.Print(FoyerArt.Center(x-8,y+6,w+10,107),FoyerArt.Swipe,new Color32(203,60,27,255),-2);
            paper.Print(FoyerArt.Center(x,y,w,112),FoyerArt.Swipe,
                focus?White:primary?Gold:new Color32(42,61,79,255),-1);
            var old=GUI.color;
            GUI.color=old*Alpha(Color.white,FoyerArt.Ease((reveal-.51f)/.48f));
            Text(FoyerArt.Center(x-19,y,rect.width-74,60),action,primary?30:25,face,TextAnchor.MiddleCenter,true);
            Display(FoyerArt.Center(x+(primary?81:69)+dx,y-1,44,48),key,28,Alpha(face,.75f),TextAnchor.MiddleCenter);
            if(primary) FoyerArt.Chevron(x+112+dx,y,9,1,face);
            GUI.color=old;
            return chosen;
        }

        static string AccuracyLabel(DuelMatchStats stats) => stats.PunchAttempts == 0
            ? "未出拳"
            : $"{Mathf.RoundToInt(stats.PunchAccuracy*100f)}% ({stats.PunchHits}/{stats.PunchAttempts})";

        void ComparisonRow(float y,string name,float left,float right,float u,string labelL=null,string labelR=null)
        {
            float max=labelL!=null ? 1 : Mathf.Max(1,Mathf.Max(left,right));
            for(int p=0;p<2;p++)
            {
                int dir=p==0?-1:1;
                float value=p==0?left:right;
                float tx=1025+dir*198;
                float w=121*Mathf.Clamp01(value/max)*u;
                float edge=1025+dir*76;
                Fill(FoyerArt.Center(edge+dir*60.5f,y,121,3),Alpha(Muted,.13f));
                if(w>0) Slash(FoyerArt.Center(edge+dir*w*.5f,y,w,6),PlayerColor(p),Mathf.Min(3,w*.5f));
                var box=FoyerArt.Center(tx+dir*70,y,120,39);
                var align=p==0?TextAnchor.MiddleRight:TextAnchor.MiddleLeft;
                string custom=p==0?labelL:labelR;
                if(custom==null) Number(box,value.ToString("0"),29,PlayerLight(p),align);
                else Text(box,custom,17,PlayerLight(p),align);
            }
            Text(FoyerArt.Center(1025,y,140,40),name,20,White,TextAnchor.MiddleCenter);
        }

        void RoundResult(DollFightDemo demo,DuelFrame frame)
        {
            float age=Mathf.Max(0,roundAge-(frame.IsRoundKnockout?DuelCameraDirector.RoundKnockoutSeconds:0));
            float appear=FoyerArt.Out(age/.31f);
            float trail=FoyerArt.Out((age-.09f)/.32f);
            float release=demo.LiveMode?FoyerArt.Ease(1-frame.roundRemaining/.25f):0;
            float vis=appear*(1-release);
            if(vis<.001f) return;
            var paper=demo.SelectionScreen.Artwork;
            int p=frame.roundWinner;
            Color accent=Lacquer(p);
            float dir=p==1?-1:1;
            var old=GUI.color;
            var matrix=GUI.matrix;
            GUI.color=old*Alpha(Color.white,vis);
            Fill(screen,Alpha(Ink,.23f));
            float x=720+dir*(431*(appear-1)+211*release);
            float y=screen.center.y-11;
            GUI.matrix=DuelUiArt.RotateLocal(matrix,new Vector2(x,y),-5);
            paper.Print(FoyerArt.Center(x-27*dir,y+21,1297*appear,247),FoyerArt.Banner,accent,-3);
            paper.Print(FoyerArt.Center(x,y,1210*appear,264),FoyerArt.Banner,Ink);
            paper.Print(FoyerArt.Center(x+91*dir,y-82,833*appear,35),FoyerArt.Banner,Gold);
            if(p<0)
                paper.Print(FoyerArt.Center(x,y,410,122),FoyerArt.Drawn,Color.white);
            else
            {
                Display(FoyerArt.Center(x-215,y-14,221,186),Slot(p),164,PlayerLight(p),TextAnchor.MiddleCenter);
                paper.Print(FoyerArt.Center(x+78,y-6,427,123),FoyerArt.Wins,Color.white);
            }
            GUI.matrix=matrix;
            GUI.color=old*Alpha(Color.white,trail*(1-release));
            string score=frame.wins?.Length==2 ? frame.wins[0]+"  –  "+frame.wins[1] : "";
            float ty=y+142+14*(1-trail);
            paper.Print(FoyerArt.Center(720,ty,717*trail,96),FoyerArt.Banner,Alpha(Ink,.9f));
            string sub=p<0?frame.roundLabel:demo.SelectedCharacter(p).displayName+"   /   "+VerdictReason(frame);
            Display(FoyerArt.Center(502,ty,132,62),score,41,Gold,TextAnchor.MiddleCenter);
            Text(FoyerArt.Center(779,ty,458,49),sub,sub?.Length>24?18:22,White,TextAnchor.MiddleCenter,true);
            GUI.color=old;
        }

        void Loading(DollFightDemo demo, float viewH)
        {
            Fill(screen,Ink);
            float u=Mathf.PingPong(Time.unscaledTime*1.5f,1);
            DuelUiArt.Rotated(FoyerArt.Center(720,viewH*.5f,44,44),Texture2D.whiteTexture,Alpha(Gold,.55f+.45f*u),45);
            DuelUiArt.Rotated(FoyerArt.Center(720,viewH*.5f,33,33),Texture2D.whiteTexture,Ink,45);
        }

        void Settings(DollFightDemo demo)
        {
            Matrix4x4 old = GUI.matrix; Color oldColor = GUI.color; bool enabled = GUI.enabled;
            float width = 456, height = demo.LiveMode ? 752 : debugOpen ? 912 : 600;
            float available = Screen.height - 36;
            float scale = Mathf.Min(1, (Screen.width - 32) / width, available / height);
            GUI.color = oldColor * new Color(1, 1, 1, settingsFade);
            Fill(new Rect(0, 0, Screen.width, Screen.height), Alpha(Ink, .40f));

            float slide = (1 - settingsFade) * 28;
            GUI.matrix = Matrix4x4.TRS(new Vector3(Screen.width - (width + 20 - slide) * scale,
                Screen.height - (height + 18) * scale, 0), Quaternion.identity, new Vector3(scale, scale, 1));
            GUI.enabled = enabled && SettingsOpen;

            Fill(new Rect(0,0,width,height),Alpha(Ink,.97f));
            Text(new Rect(26,13,330,47),"对战设置",26,White,bold:true);
            if (Button(new Rect(390, 20, 40, 36), "×")) SettingsOpen = false;

            // Match controls formerly in the removed bottom toolbar
            bool running = demo.LiveMode ? !demo.LivePaused : demo.playing;
            if (Button(new Rect(26, 78, 128, 34), running ? "暂停  Space" : "继续  Space", running)) demo.TogglePlayback();
            if (Button(new Rect(164, 78, 128, 34), "重新开始  R")) demo.Restart();
            if (Button(new Rect(302, 78, 128, 34), "玩家视角  V", demo.showPlayerViews)) demo.TogglePlayerViews();

            var feedback = demo.Feedback;
            if (feedback != null)
            {
                if (Button(new Rect(26, 124, 196, 36), "声音  M    " + (feedback.soundEnabled ? "开" : "关"), feedback.soundEnabled))
                    feedback.soundEnabled = !feedback.soundEnabled;
                if (Button(new Rect(234, 124, 196, 36), "震屏  N    " + (feedback.shakeEnabled ? "开" : "关"), feedback.shakeEnabled))
                    feedback.shakeEnabled = !feedback.shakeEnabled;
                if (Button(new Rect(26, 168, 196, 36), "粒子  P    " + (DuelParticleDirector.Enabled ? "开" : "关"), DuelParticleDirector.Enabled))
                    DuelParticleDirector.Enabled = !DuelParticleDirector.Enabled;
                if (Button(new Rect(234, 168, 196, 36), "动漫后期  G    " + (DuelScreenEffects.Enabled ? "开" : "关"), DuelScreenEffects.Enabled))
                    DuelScreenEffects.Enabled = !DuelScreenEffects.Enabled;

                Text(new Rect(26, 209, 112, 26), "总音量", 14, Muted);
                Number(new Rect(366, 209, 64, 26), $"{feedback.volume * 100:0}%", 19, White, TextAnchor.MiddleRight);
                feedback.volume = Slider(new Rect(144, 212, 206, 24), feedback.volume, 1);

                Text(new Rect(26, 241, 112, 26), "背景音乐  − / +", 14, Muted);
                Number(new Rect(366, 241, 64, 26), $"{DuelSoundscape.MusicLevel * 100:0}%", 19, White, TextAnchor.MiddleRight);
                DuelSoundscape.MusicLevel = Slider(new Rect(144, 244, 206, 24), DuelSoundscape.MusicLevel, 1);

                Text(new Rect(26, 273, 112, 26), "打击与粒子强度", 14, Muted);
                Number(new Rect(366, 273, 64, 26), $"{feedback.intensity:0.0}×", 19, Gold, TextAnchor.MiddleRight);
                feedback.intensity = Slider(new Rect(144, 276, 206, 24), feedback.intensity, 1.5f);
            }

            Fill(new Rect(26, 308, 404, 1), Alpha(Muted,.21f));
            if (demo.Ready)
            {
                if (Button(new Rect(26, 324, 404, 44), "选择角色", primary: true))
                    demo.OpenCharacterSelection();
                if (Button(new Rect(26, 378, 404, 42), "切换场地"))
                    demo.OpenStageSelection();
                Text(new Rect(26, 426, 404, 24), "按 T 可随时返回选角", 12, Muted);
            }

            Fill(new Rect(26, 462, 404, 1), Alpha(Muted,.21f));
            if (demo.LiveMode)
            {
                Text(new Rect(26, 474, 404, 24), "赛制与规则  ·  修改后自动重新开局", 13, Gold);
                if (Button(new Rect(26, 506, 196, 38), "标准 · 三局两胜", !demo.LivePartyMode) && demo.LivePartyMode)
                    demo.SetLiveOptions(false, demo.LiveRingOut);
                if (Button(new Rect(234, 506, 196, 38), "派对 · 单局快打", demo.LivePartyMode) && !demo.LivePartyMode)
                    demo.SetLiveOptions(true, demo.LiveRingOut);

                bool canEdit = GUI.enabled, cloud = demo.SelectedStageId == "cloud";
                GUI.enabled = canEdit && cloud;
                if (Button(new Rect(26, 554, 196, 38), cloud ? "推落出界    " + (demo.LiveRingOut ? "开" : "关") : "推落出界 · 云台专用", cloud && demo.LiveRingOut))
                    demo.SetLiveOptions(demo.LivePartyMode, !demo.LiveRingOut);
                GUI.enabled = canEdit;
                if (Button(new Rect(234, 554, 196, 38),
                    demo.LiveSkillTestMode ? "技能测试 · 开" : "技能测试 · 关", demo.LiveSkillTestMode))
                    demo.SetLiveSkillTestMode(!demo.LiveSkillTestMode);

                if (Button(new Rect(26, 614, 196, 38), "判定体  B", demo.showHitboxes)) demo.showHitboxes = !demo.showHitboxes;
                if (Button(new Rect(234, 614, 196, 38), "自身手脚  H", demo.showSelf)) demo.showSelf = !demo.showSelf;
            }
            else if (Button(new Rect(26, 478, 404, 38), debugOpen ? "排练工具    −" : "排练工具    +", debugOpen))
            {
                debugOpen = !debugOpen;
            }

            if (!demo.LiveMode && debugOpen)
            {
                if (Button(new Rect(26, 532, 196, 36), "下一次交锋")) demo.SkipToNextContact();
                if (Button(new Rect(234, 532, 196, 36), "下一次命中")) demo.SkipToNextContact(true);
                if (Button(new Rect(26, 578, 404, 36), "跳至终局")) demo.SkipToFinish();
                if (Button(new Rect(26, 624, 196, 36), "判定体  B", demo.showHitboxes)) demo.showHitboxes = !demo.showHitboxes;
                if (Button(new Rect(234, 624, 196, 36), "自身手脚  H", demo.showSelf)) demo.showSelf = !demo.showSelf;
                if (Button(new Rect(26, 670, 196, 36), "播放速度  " + demo.speed.ToString("0.##") + "×")) demo.CycleSpeed();
                if (feedback != null && Button(new Rect(234, 670, 196, 36), "手柄震动  " + (feedback.hapticsEnabled ? "开" : "关"), feedback.hapticsEnabled))
                    feedback.hapticsEnabled = !feedback.hapticsEnabled;

                Text(new Rect(26, 722, 404, 26), $"调试时间轴   {demo.DisplaySeconds(demo.time):0.0} / {demo.DisplaySeconds(demo.Duration):0.0}s", 14, Muted);
                float next = Slider(new Rect(26, 758, 404, 24), demo.time, demo.Duration);
                if (Mathf.Abs(next - demo.time) > .001f) demo.Seek(next);
                Text(new Rect(26, 790, 404, 28), demo.CurrentFrame?.intent, 12, Muted);
            }

            if (Button(new Rect(26,height-66,196,40),"返回封面"))
            {
                SettingsOpen=false;
                demo.ShowHome();
            }
            if (Button(new Rect(234,height-66,196,40),"退出游戏")) Application.Quit();
            GUI.color = oldColor; GUI.matrix = old; GUI.enabled = enabled;
        }
    }
}
