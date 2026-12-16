using System;
using System.IO;
using UnityEngine;

namespace DollFight
{
    // Printed layers shared by the menu, round verdict and match podium.
    // All coordinates are on a 1920x1080 safe canvas. The artwork bleeds to the device edges.
    internal sealed class FoyerArt : IDisposable
    {
        public static readonly Color Ink = new Color32(8, 14, 25, 255);
        public static readonly Color Ivory = new Color32(255, 249, 234, 255);
        public static readonly Color Amber = new Color32(247, 205, 142, 255);
        public static readonly Color Ash = new Color32(203, 211, 220, 255);
        public static readonly Color Copper = new Color32(255, 171, 138, 255);
        public static readonly Color Ice = new Color32(142, 222, 231, 255);
        public static Color Side(int slot) => slot == 0 ? Copper : Ice;
        public static Color Alpha(Color c, float a) { c.a = Mathf.Clamp01(a); return c; }
        public static float Ease(float x) { x = Mathf.Clamp01(x); return x * x * (3 - 2 * x); }
        public static float Out(float x) => 1 - Mathf.Pow(1 - Mathf.Clamp01(x), 3);
        public static float Scale => Mathf.Min(DuelPresentationLayout.GamePixels.width / 1920f, Screen.height / 1080f);
        public static Rect Canvas
        {
            get
            {
                float w = DuelPresentationLayout.GamePixels.width / Scale, h = Screen.height / Scale;
                return new Rect(960 - w * .5f, 540 - h * .5f, w, h);
            }
        }
        public static Vector2 Pointer => new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y) / Scale + Canvas.position;
        public static Matrix4x4 Matrix => Matrix4x4.TRS(-Canvas.position * Scale, Quaternion.identity, Vector3.one * Scale);
        public static Rect Center(float x, float y, float w, float h) => new Rect(x - w/2, y - h/2, w, h);
        public static void Draw(Rect rect, Texture tex, Color tint) => DuelUiArt.Draw(rect, tex, tint);
        public static void Fill(Rect rect, Color tint) => DuelUiArt.Fill(rect, tint);

        readonly Font text, display, numbers;
        static Font battleFace;
        internal static Font BattleFace => battleFace ? battleFace :
            battleFace=Resources.Load<Font>("DollFight/Fonts/BarlowCondensed-ExtraBoldItalic");
        readonly GUIStyle style = new GUIStyle { clipping = TextClipping.Overflow, wordWrap = false };
        readonly GUIContent content = new GUIContent();
        readonly Texture2D[] brand = new Texture2D[6];
        public Texture Sky => brand[0] ?? (brand[0] = Load("Valley"));
        public Texture Logo => brand[1] ?? (brand[1] = Load("Wordmark"));
        public Texture Mark => brand[2] ?? (brand[2] = Load("Mark"));

        public Texture Flight => brand[3] ?? (brand[3] = Load("Flight"));
        public Texture Ridge => brand[4] ?? (brand[4]=Load("Ridge"));
        public Texture Silk => brand[5] ?? (brand[5]=Load("Silk"));
        public static readonly Rect Disc = new Rect(4,4,496,496);
        public static readonly Rect MapleBranch = new Rect(515,3,506,347);
        public static readonly Rect Swipe = new Rect(509,354,512,145);
        public static readonly Rect Banner = new Rect(1,849,803,174);
        public static readonly Rect Victory = new Rect(5,504,1016,182);
        public static readonly Rect Drawn = new Rect(3,697,495,145);
        public static readonly Rect Wins = new Rect(508,697,513,145);

        public void Print(Rect target,Rect tile,Color tint,float rotation=0)
        {
            if(tint.a<=.001f || target.width<.01f || !Silk) return;
            var saved=GUI.color;
            var matrix=GUI.matrix;
            if(rotation!=0) GUI.matrix=DuelUiArt.RotateLocal(matrix,target.center,rotation);
            GUI.color=saved*tint;
            GUI.DrawTextureWithTexCoords(target,Silk,
                new Rect(tile.x/1024,1-tile.yMax/1024,tile.width/1024,tile.height/1024));
            GUI.matrix=matrix;
            GUI.color=saved;
        }

        public void Leaves(Rect field,float t,float strength,float wind,int count)
        {
            if (!DuelParticleDirector.Enabled || strength<=0) return;
            for(int i=0;i<count;i++)
            {
                float z=Noise(17+i),v=t*(.051f+.048f*z);
                float fall=Mathf.Repeat(Noise(50+i)+v,1);
                float wave=t*(1.4f+z)+i*5;
                float u=Mathf.Repeat(Noise(221+i)-v*.58f+.026f*Mathf.Cos(wave)-wind*(.36f+.63f*z),1);
                float x=field.x+u*field.width;
                float y=field.y+field.height*fall+19*Mathf.Sin(wave);
                float size=14+58*z*z*z;
                float a=strength*Mathf.Min(1,Mathf.Sin(fall*Mathf.PI)*5)*Mathf.Min(1,Mathf.Sin(u*Mathf.PI)*8);
                Print(Center(x,y,size,size*(.25f+.64f*Mathf.Abs(Mathf.Cos(wave)))),
                    new Rect(i%3==0?909:800,894,109,96),Alpha(Color.white,a),38*wave+wind*179);
            }
        }

        public void Bird(float x,float y,float size,float time,float opacity)
        {
            if (opacity<=.001f) return;
            int frame=(int)(Mathf.Repeat(time*.82f,1)*32);
            var box=Center(x,y-7*Mathf.Cos(time*5.15f),size,size);
            if (!Flight) { Draw(box,Mark,Alpha(Color.white,opacity)); return; }
            var saved=GUI.color;
            GUI.color=saved*Alpha(Color.white,opacity);
            GUI.DrawTextureWithTexCoords(box,Flight,new Rect((frame%8)/8f,(3-frame/8)/4f,1/8f,1/4f));
            GUI.color=saved;
        }

        public FoyerArt()
        {
            text = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Arial" }, 34);
            display = Font.CreateDynamicFontFromOSFont(new[]{"Times New Roman","Georgia","Cambria","Arial"},80);
            numbers = Resources.Load<Font>("DollFight/Fonts/Rajdhani-SemiBold") ?? text;
        }

        internal static Texture2D Load(string name)
        {
            var path = Path.Combine(Application.streamingAssetsPath, "DollFight", "Interface", name + ".png");
            if (!File.Exists(path)) return null;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true) {
                name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            if (texture.LoadImage(File.ReadAllBytes(path), true)) return texture;
            UnityEngine.Object.Destroy(texture);
            return null;
        }

        public void Dispose()
        {
            if (display != null) UnityEngine.Object.Destroy(display);
            if (text != null) UnityEngine.Object.Destroy(text);
            foreach (var t in brand) if (t != null) UnityEngine.Object.Destroy(t);
        }

        public void Label(Rect r, string value, int size, Color color, TextAnchor align = TextAnchor.MiddleCenter,
            bool bold = false, bool headline = false, bool numeric = false, bool battle = false)
        {
            style.font = battle && BattleFace ? BattleFace : headline ? display : numeric ? numbers : text;
            style.fontSize = size;
            style.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            style.alignment = align;
            style.normal.textColor = color;
            content.text = value;
            GUI.Label(r, content, style);
        }

        public void Display(Rect r, string value, int size, Color c, TextAnchor align = TextAnchor.MiddleCenter)
            => Label(r, value, size, c, align, false, true);

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr GetActiveWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
        static extern bool SetWindowText(IntPtr window, string title);
        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
        static extern uint ExtractIconEx(string file, int index, out IntPtr large, out IntPtr small, uint count);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
        static bool branded;
#endif
        // Keep the Windows task switcher consistent with the launcher, including older players.
        public static void BrandPlayerWindow()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (branded || Application.isBatchMode) return;
            var window=GetActiveWindow();
            if (window==IntPtr.Zero) return;
            SetWindowText(window,"Doll Fight");
            var file=Path.GetFullPath(Path.Combine(Application.dataPath,"../../DollFight.exe"));
            if (!File.Exists(file)) file=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../DollFight.exe"));
            if (File.Exists(file) && ExtractIconEx(file,0,out var large,out var small,1)>0)
            {
                // These two handles are shared by the player window for its whole lifetime.
                if (large!=IntPtr.Zero) SendMessage(window,0x80,new IntPtr(1),large);
                if (small!=IntPtr.Zero) SendMessage(window,0x80,IntPtr.Zero,small);
            }
            branded=true;
#endif
        }

        public static void Backdrop(Texture texture, float zoom = 1, float offset = 0, float alpha = 1)
        {
            if (texture == null) return;
            var full = Canvas;
            float k = Mathf.Max(full.width / texture.width, full.height / texture.height) * zoom;
            Draw(Center(960 + offset, 540, k * texture.width, k * texture.height), texture, Alpha(Color.white, alpha));
        }

        public static void Shade(float bottom, float top = 0)
        {
            Rect full = Canvas;
            Draw(new Rect(full.x, full.y, full.width, full.height * .55f), DuelUiArt.Fade, Alpha(Ink, top));
            DuelUiArt.Rotated(new Rect(full.x, full.yMax - full.height * .68f, full.width, full.height * .68f), DuelUiArt.Fade, Alpha(Ink, bottom), 180);
        }

        public static void Stroke(Vector2 a, Vector2 b, float thickness, Color tint)
        {
            var d = b - a;
            var mid = (a + b) * .5f;
            DuelUiArt.Rotated(Center(mid.x, mid.y, d.magnitude, thickness), Texture2D.whiteTexture,
                tint, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        }

        public static void Chevron(float x, float y, float size, int dir, Color c)
        {
            Stroke(new Vector2(x-dir*size*.45f, y-size), new Vector2(x+dir*size*.48f, y+1), 4, c);
            Stroke(new Vector2(x+dir*size*.48f, y-1), new Vector2(x-dir*size*.45f, y+size), 4, c);
        }

        public static void Gleam(float x,float y,float radius,Color color)
        {
            Draw(Center(x,y,radius*3,radius*3),DuelUiArt.Glow,Alpha(color,.34f*color.a));
            Draw(Center(x,y,radius*6,3),DuelUiArt.Glow,color);
            Draw(Center(x,y,radius*1.1f,radius*1.6f),DuelUiArt.Sparkle,color);
        }

        public static void Filigree(float x,float y,float length,int direction,Color color)
        {
            float a=x+length*direction*.5f;
            DuelUiArt.Rotated(Center(a,y,length,1.8f),DuelUiArt.FadeH,color,direction>0?0:180);
            Draw(Center(x,y,10,10),DuelUiArt.Diamond,color);
            Draw(Center(x+direction*11,y,5,5),DuelUiArt.Diamond,color);
        }

        public void Action(Rect r,string value,bool solid=true)
        {
            bool over=r.Contains(Pointer);
            var c=r.center;
            float x=c.x,y=c.y;
            var spaced=string.Join(" ",Array.ConvertAll(value.ToCharArray(),a=>a.ToString()));
            float pulse=.5f+.5f*Mathf.Sin(Time.unscaledTime*2.65f);
            Draw(Center(x,y,r.width*1.21f,108),DuelUiArt.Glow,Alpha(Ink,.82f));
            Label(Center(x,y+2,r.width,58),spaced,30,Alpha(Ink,.87f),bold:true);
            Label(Center(x,y,r.width,58),spaced,30,over ? Amber : Alpha(Ivory,.86f+.14f*pulse),bold:true);
            Chevron(x+value.Length*19+21+(over?8:3*pulse),y,9,1,Amber);
        }

        public static float Noise(int seed)
        {
            unchecked
            {
                uint h = (uint)(seed * 747796405 + 2891336453);
                h = ((h >> (int)((h >> 28) + 4)) ^ h) * 277803737u;
                return ((h >> 22) ^ h) / (float)uint.MaxValue;
            }
        }

        public static void Embers(float t, int count, float alpha)
        {
            if (!DuelParticleDirector.Enabled) return;
            var full = Canvas;
            for (int i = 0; i < count; i++)
            {
                float z = Noise(i + 73), phase = Mathf.Repeat(Noise(i) + t * (.035f + .07f * z), 1);
                float x = full.x + full.width * Mathf.Repeat(Noise(179 + i) + phase * .24f, 1);
                float y = full.yMax - phase * full.height;
                float radius = 2 + z*z*4;
                float a = alpha * Mathf.Sin(Mathf.PI * phase) * (.6f + .4f * Mathf.Sin(4*t+i));
                Draw(Center(x,y,radius*6,radius*6), DuelUiArt.Glow, Alpha(Amber,a*.4f));
                DuelUiArt.Rotated(Center(x,y,radius * 1.7f,radius * .55f), Texture2D.whiteTexture, Alpha(Ivory,a), -51);
            }
        }
    }
}
