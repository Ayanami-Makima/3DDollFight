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

        Rect screen;
        Font fallback, displayFont, numberFont;
        GUIStyle label, button, slider, thumb;
        GUIStyleState[] buttonStates;
        readonly GUIContent labelContent = new GUIContent();
        DuelArtDirection cachedArt;
        DollFightDemo cachedArtDemo;
        bool debugOpen, wasFinished;
        float settingsFade, finishAge, powerSparkClock, victoryPetalClock;

        public bool SettingsOpen { get; set; }
        public bool DebugOpen { get => debugOpen; set => debugOpen = value; }

        // Rails, portraits and first-person windows follow the player slots throughout the match.
        public int DisplaySide(DollFightDemo demo, int player) => player;

        public void Reset(DuelFrame frame)
        {
            for (int i = 0; i < 2; i++) { trail[i] = previous[i] = Value(frame?.health, i); hold[i] = hitFlash[i] = 0; }
            wasFinished = false; finishAge = 0;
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
                        float barX = right ? 805f : 52f;
                        float ratio = Mathf.Clamp01(health / maxHp);
                        float tipX = right ? barX + 583f * (1f - ratio) : barX + 583f * ratio;
                        hudParticles.EmitBurst(new Vector2(tipX, 69f), 14, PlayerColor(i), Gold, 190f, .85f);
                    }
                }
                if (health > previous[i]) trail[i] = health;
                hold[i] -= dt;
                hitFlash[i] = Mathf.Max(0f, hitFlash[i] - dt);
                if (hold[i] <= 0) trail[i] = Mathf.MoveTowards(trail[i], health, 42 * dt);
                previous[i] = health;
            }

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
                if (frame != null && frame.power != null)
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
                            float railX = right ? 1225f : 52f;
                            hudParticles.Emit(hudParticles.Range(0f, 1f) < .55f ? DuelUiParticles.Kind.Spark : DuelUiParticles.Kind.Sparkle,
                                new Vector2(railX + hudParticles.Range(4f, 164f), 93f),
                                new Vector2(hudParticles.Range(-14f, 14f), hudParticles.Range(-56f, -22f)),
                                hudParticles.Range(4.5f, 9f), hudParticles.Range(.40f, .82f),
                                Color.Lerp(Gold, new Color(1f, .52f, .14f), hudParticles.Range(0f, .45f)));
                        }
                    }
                }
                if (finished && finishAge < 8f)
                {
                    victoryPetalClock += dt * 14f;
                    Color winTint = frame?.matchWinner >= 0 ? PlayerColor(frame.matchWinner) : Gold;
                    while (victoryPetalClock >= 1f)
                    {
                        victoryPetalClock -= 1f;
                        bool petal = hudParticles.Range(0f, 1f) < .58f;
                        hudParticles.Emit(petal ? DuelUiParticles.Kind.Petal : DuelUiParticles.Kind.Sparkle,
                            new Vector2(hudParticles.Range(120f, 1320f), -16f),
                            new Vector2(hudParticles.Range(-28f, 28f), hudParticles.Range(55f, 110f)),
                            hudParticles.Range(7f, 13f), hudParticles.Range(3.2f, 5.5f),
                            Color.Lerp(winTint, Gold, hudParticles.Range(0f, .55f)),
                            spin: hudParticles.Range(-90f, 90f));
                    }
                }
                hudParticles.Update(dt);
            }
        }

        public void Dispose()
        {
            if (displayFont != null) Object.Destroy(displayFont);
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
            displayFont = Font.CreateDynamicFontFromOSFont(new[]{"Times New Roman","Georgia","Cambria","Arial"},72);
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

        static string Clock(float seconds, bool countdown = true)
        {
            int whole = Mathf.Max(0, countdown ? Mathf.CeilToInt(seconds) : Mathf.FloorToInt(seconds));
            return $"{whole / 60:00}:{whole % 60:00}";
        }

        bool IsRematchVisible(DollFightDemo demo)
        {
            var frame = demo.CurrentFrame;
            bool finished = demo.LiveMode ? frame?.matchState == "finished" : demo.MatchFinished;
            if (!finished || frame == null) return false;
            bool knockout = frame.IsRoundKnockout || (!demo.LiveMode && demo.KnockoutMode);
            return !(knockout && finishAge < 1.15f);
        }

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

                if (demo.Ready && DuelParticleDirector.Enabled)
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
            bool live = demo.LiveMode;
            float countIn = DuelSceneTransition.ReplayCountdown(demo);
            bool ready = countIn>0 || (live && frame.roundState == "ready");
            bool waiting = live && (frame.roundState == "waiting" || !demo.LivePlayerTracked(0) || !demo.LivePlayerTracked(1));
            float remaining = !live && demo.KnockoutMode ? demo.RegulationDuration - demo.time : frame.roundRemaining;
            float seconds = live ? remaining : demo.DisplaySeconds(remaining);

            DuelUiArt.Draw(new Rect(screen.x,0,screen.width,180), DuelUiArt.Fade, Alpha(Ink,.84f));
            for (int p=0;p<2;p++) Fighter(demo,frame,p);
            string clock = waiting || ready ? "" : frame.overtime && demo.LivePartyMode ? "OT" :
                seconds >= 60 ? Clock(seconds) : Mathf.CeilToInt(Mathf.Max(0,seconds)).ToString("00");
            string title = frame.overtime ? "OVERTIME" : demo.KnockoutMode ? "KNOCKOUT" : "ROUND  " + frame.round;
            Display(new Rect(630,clock.Length>0 ? 6 : 34,180,32),title,19,Gold,TextAnchor.MiddleCenter);
            Display(new Rect(635,23,170,76),clock,clock.Length>3 ? 41:63,
                seconds <= 10 || frame.overtime ? DangerCoral : White,TextAnchor.MiddleCenter);

            if (frame.roundState == "finished")
            {
                if (!demo.ShowingRoundKnockout) RoundResult(frame);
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
            if (!frame.overtime && cue>=0 && cue<.72f) Impact("FIGHT",cue/.72f,Gold);
            Contact(demo);
            if (demo.ActiveUltimateArt != null)
            {
                DuelUiArt.Draw(new Rect(290,500,860,235),DuelUiArt.Glow,Alpha(Ink,.91f));
                Text(new Rect(120,567,1200,80),demo.ActiveUltimateArt.displayName,45,White,TextAnchor.MiddleCenter,true);
            }
            else if (live && !string.IsNullOrEmpty(frame.intent) && cue>1)
            {
                float y = demo.PlayerViewsVisible ? 563 : viewH-64;
                DuelUiArt.Draw(new Rect(200,y-35,1040,104),DuelUiArt.Glow,Alpha(Ink,.79f));
                Text(new Rect(245,y,950,38),frame.intent,18,White,TextAnchor.MiddleCenter);
            }
            if (frame.upperBody) Text(new Rect(593,107,254,34),"上半身模式",16,Muted,TextAnchor.MiddleCenter);
        }

        void Fighter(DollFightDemo demo, DuelFrame frame, int p)
        {
            bool right=p==1, live=demo.LiveMode;
            Color tint=PlayerColor(p);
            var align=right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
            float hp=Value(frame.health,p);
            float max=live ? Mathf.Max(1,Value(frame.maxHealth,p)) : 100;
            float amount=Mathf.Clamp01(hp/max);
            float hit=hitFlash[p]/.22f;
            float x=right?805:52;
            const float width=583;
            var old=GUI.matrix;
            if (hit>0) GUI.matrix=old*Matrix4x4.Translate(new Vector3(0,Mathf.Sin(Time.unscaledTime*112)*hit*3,0));
            Display(new Rect(x,11,width,48),"P"+(p+1),20,tint,align);
            var name=demo.SelectedCharacter(p).displayName.ToUpperInvariant();
            Display(new Rect(x+38,9,width-76,49),name,26,White,align);
            if (hit>0 || amount<=.2f)
                Number(new Rect(x,11,width,48),Mathf.CeilToInt(hp).ToString(),26,White,
                    right ? TextAnchor.MiddleLeft:TextAnchor.MiddleRight);

            float cut=right?-9:9;
            float last=Mathf.Clamp01(trail[p]/max)*width;
            Fill(new Rect(x,57,width,17),Alpha(Ink,.9f));
            Fill(new Rect(x,54,width,1.3f),Alpha(Gold,.69f));
            Fill(new Rect(x,76,width,1.3f),Alpha(Gold,.52f));
            if (last>0) Fill(new Rect(right ? x+width-last : x,58,last,15),Alpha(Gold,.9f));
            float w=width*amount;
            if (w>0)
            {
                float start=right ? x+width-w:x;
                var hue=Color.Lerp(amount<=.2f?DangerCoral:tint,White,hit);
                DuelUiArt.Gradient(new Rect(start,58,w,15),Color.Lerp(hue,White,.56f),hue*.86f);
                Fill(new Rect(start,58,w,2),Alpha(White,.69f));
                FoyerArt.Gleam(right?start:start+w,65,19,Alpha(White,.89f));
            }
            DuelUiArt.Draw(FoyerArt.Center(right?x+width:x,65,21,26),DuelUiArt.Diamond,Gold);
            DuelUiArt.Draw(FoyerArt.Center(right?x+width:x,65,12,17),DuelUiArt.Diamond,Ink);
            int wins = frame.wins?.Length>p ? frame.wins[p] : 0;
            for (int j=0; !demo.KnockoutMode && j<(live?2:3);j++)
            {
                float pos=right?x+j*18+5:x+width-j*18-16;
                DuelUiArt.Rotated(new Rect(pos,88,10,10),Texture2D.whiteTexture,j<wins?Gold:Alpha(White,.34f),45);
            }
            if (live && frame.power?.Length>p)
            {
                int power=frame.power[p];
                bool charged=power>=LiveCombat.FullPower && !frame.ultimateUsed[p] && frame.ultimateCooldown[p]<=0;
                for (int j=0;j<LiveCombat.FullPower;j++)
                {
                    float pos=right ? x+width-30-j*34 : x+j*34;
                    Slash(new Rect(pos,89,30,7),j<power ? (charged?Gold:tint) : Alpha(White,.24f),cut*.45f);
                }
                string tip = charged ? "双臂摆出 W 释放奥义" : frame.ultimateCooldown[p]>0 ?
                    "奥义  "+Mathf.CeilToInt(frame.ultimateCooldown[p])+"s" :
                    power>=LiveCombat.ComboCost && frame.comboCooldown[p]<=0 ? "连招就绪" : "";
                if (tip.Length>0 && frame.roundState=="fighting")
                    Text(new Rect(x+(right?76:184),77,width-260,32),tip,16,charged?White:Muted,align);
            }
            else
            {
                float guard=Mathf.Clamp01(Value(frame.guardEnergy,p)/100)*198;
                Fill(new Rect(right ? x+width-198 : x,89,198,5),Alpha(Ink,.6f));
                Fill(new Rect(right ? x+width-guard : x,89,guard,5),White);
            }
            GUI.matrix=old;
        }

        // Driven by the round clock so the pulse pauses with tracking, without a second timer.
        void Impact(string word,float u,Color accent,bool stanceHint=false)
        {
            u=Mathf.Clamp01(u);
            float a=1-FoyerArt.Ease((u-.70f)/.30f);
            float burst=FoyerArt.Out(u*2.2f);
            float kick=1-FoyerArt.Out(u*6);
            bool number=word.Length==1;
            var old=GUI.matrix;
            var pivot=new Vector3(720,363,0);
            float size=1f+.68f*kick-.13f*u;
            float radius=178+505*burst;
            if(number)
            {
                FoyerArt.Filigree(576,367,421,-1,Alpha(Gold,.75f*a));
                FoyerArt.Filigree(864,367,421,1,Alpha(Gold,.75f*a));
            }
            DuelUiArt.Draw(screen,Texture2D.whiteTexture,Alpha(Ink,(.21f+.31f*kick)*a));
            DuelUiArt.Draw(FoyerArt.Center(720,369,890,731),DuelUiArt.Glow,Alpha(Ink,.78f*a));
            if (DuelParticleDirector.Enabled)
            {
                DuelUiArt.Draw(FoyerArt.Center(720,363,radius,radius),DuelUiArt.Ring,Alpha(accent,.28f*(1-u)*a));
                for(int i=0;i<45;i++)
                {
                    float theta=FoyerArt.Noise(i)*Mathf.PI*2;
                    float ray=108+burst*(156+FoyerArt.Noise(i+200)*505);
                    float len=(10+FoyerArt.Noise(i+68)*193)*(1-u);
                    var center=new Vector2(720,363);
                    var d=new Vector2(Mathf.Cos(theta),Mathf.Sin(theta));
                    FoyerArt.Stroke(center+d*ray,center+d*(ray+len),1+i%4,Alpha(i%4==0?White:accent,(1-u)*a*.77f));
                }
            }
            GUI.matrix=old*Matrix4x4.Translate(pivot)*Matrix4x4.Scale(new Vector3(size,size,1))*Matrix4x4.Translate(-pivot);
            float shift=kick*22+2;
            int font=number?337:word.Length>6?137:212;
            var align=TextAnchor.MiddleCenter;
            Display(FoyerArt.Center(720+shift,373,1300,504),word,font,Alpha(accent,.87f*a),align);
            Display(FoyerArt.Center(720,366,1300,504),word,font,Alpha(White,a),align);
            GUI.matrix=old;
            float sweep=FoyerArt.Out(u*1.67f);
            float offset=number?184:513;
            FoyerArt.Gleam(720+offset*(sweep*2-1),471,84,Alpha(White,Mathf.Sin(sweep*Mathf.PI)*a));
            if (stanceHint && word=="3") Text(new Rect(0,603,1440,42),"回到格斗站姿",21,Alpha(White,a),align,true);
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
            Text(new Rect(x,148,410,47),title,25,White,align,true);
            string detail = contact.comboCount > 1 ? contact.comboCount+"  HITS" :
                contact.damage > 0 ? "−"+contact.damage.ToString("0.#") : "";
            Display(new Rect(x,192,410,80),detail,62,contact.critical ? Gold:PlayerColor(player),align);
            GUI.color=old;
        }

        void Result(DollFightDemo demo, DuelFrame frame)
        {
            if (!IsRematchVisible(demo))
            {
                Impact(frame.roundReason=="double_ko"?"DOUBLE K.O.":"K.O.",finishAge/1.15f,Gold);
                return;
            }
            var old=GUI.color;
            float enter=FoyerArt.Out(finishAge/.3f);
            GUI.color=old*new Color(1,1,1,enter);
            Fill(screen,Alpha(Ink,.86f));
            var matrix=GUI.matrix;
            GUI.matrix *= Matrix4x4.Translate(Vector3.up * ((screen.height-810)*.5f));
            var left=demo.MatchStats(0); var right=demo.MatchStats(1);
            var art=ArtDirection(demo);
            string verdict=frame.matchWinner<0 ? "DRAW" : "P"+(frame.matchWinner+1)+" WINS";
            Display(new Rect(0,28,1440,136),verdict,111,White,TextAnchor.MiddleCenter);
            if (frame.wins?.Length==2) Number(new Rect(570,155,300,72),frame.wins[0]+"   –   "+frame.wins[1],64,Gold);
            Text(new Rect(300,233,840,42),frame.roundLabel,19,Muted,TextAnchor.MiddleCenter);
            for (int p=0;p<2;p++)
            {
                float x=p==0 ? 202:1238;
                var tint=PlayerColor(p);
                var portrait=art?.Portrait(p);
                DuelUiArt.Draw(FoyerArt.Center(x,366,638,745),DuelUiArt.Glow,Alpha(tint,.28f));
                if (portrait!=null) DuelUiArt.Draw(FoyerArt.Center(x,364,306,380),portrait,Color.white,ScaleMode.ScaleToFit);
                var stats=p==0?left:right;
                Display(FoyerArt.Center(x,600,383,74),demo.SelectedCharacter(p).displayName.ToUpperInvariant(),39,White,TextAnchor.MiddleCenter);
                if (stats!=null) Text(FoyerArt.Center(x,661,362,39),stats.Title(p==frame.matchWinner),22,tint,TextAnchor.MiddleCenter,true);
            }
            if (left!=null && right!=null)
            {
                ComparisonRow(298,"最高连击",left.MaxCombo,right.MaxCombo,0);
                ComparisonRow(342,"精准拨挡",left.Parries,right.Parries,0);
                ComparisonRow(386,"完美闪避",left.PerfectDodges,right.PerfectDodges,0);
                ComparisonRow(430,"头部命中",left.Headshots,right.Headshots,0);
                ComparisonRow(474,"破防次数",left.GuardBreaks,right.GuardBreaks,0);
                ComparisonRow(518,"总伤害",left.TotalDamage,right.TotalDamage,0);
                ComparisonRow(562,"出拳命中率",left.PunchAccuracy,right.PunchAccuracy,0,AccuracyLabel(left),AccuracyLabel(right),1);
            }
            RematchButton(demo);
            GUI.matrix=matrix;
            GUI.color=old;
        }

        void RematchButton(DollFightDemo demo)
        {
            if (Button(new Rect(456,672,249,60),"更换角色    T")) demo.OpenCharacterSelection();
            if (Button(new Rect(734,672,249,60),"再战一局    R",primary:true)) demo.Restart();
        }

        static string AccuracyLabel(DuelMatchStats stats) => stats.PunchAttempts == 0
            ? "未出拳"
            : $"{Mathf.RoundToInt(stats.PunchAccuracy * 100f)}% ({stats.PunchHits}/{stats.PunchAttempts})";

        void ComparisonRow(float y, string name, float left, float right, int leftPlayer,
            string leftLabel = null, string rightLabel = null, float scale = 0)
        {
            float maximum = scale > 0 ? scale : Mathf.Max(1f, Mathf.Max(left, right));
            float leftWidth = 154f * Mathf.Clamp01(left / maximum);
            float rightWidth = 154f * Mathf.Clamp01(right / maximum);
            float barY = y + 14;
            Fill(new Rect(500, barY, 154, 6), Alpha(White, .14f));
            Fill(new Rect(786, barY, 154, 6), Alpha(White, .14f));
            if (leftWidth > 0) Fill(new Rect(654 - leftWidth, barY, leftWidth, 6), PlayerColor(leftPlayer));
            if (rightWidth > 0) Fill(new Rect(786, barY, rightWidth, 6), PlayerColor(1 - leftPlayer));
            Text(new Rect(655, y, 130, 33), name, 17, White, TextAnchor.MiddleCenter);
            Text(new Rect(375, y, 115, 33), leftLabel ?? left.ToString("0"), leftLabel == null ? 21 : 15,
                PlayerLight(leftPlayer), TextAnchor.MiddleRight, true);
            Text(new Rect(950, y, 115, 33), rightLabel ?? right.ToString("0"), rightLabel == null ? 21 : 15,
                PlayerLight(1 - leftPlayer), TextAnchor.MiddleLeft, true);
        }

        void RoundResult(DuelFrame frame)
        {
            Fill(screen,Alpha(Ink,.4f));
            string verdict = frame.roundReason=="double_ko" ? "DOUBLE K.O." :
                frame.roundWinner<0 ? "DRAW" : "P"+(frame.roundWinner+1)+" WINS";
            Display(new Rect(0,240,1440,198),verdict,145,White,TextAnchor.MiddleCenter);
            Text(new Rect(0,460,1440,55),frame.roundLabel,27,Gold,TextAnchor.MiddleCenter,true);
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

                Text(new Rect(26, 241, 112, 26), "背景音乐", 14, Muted);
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
