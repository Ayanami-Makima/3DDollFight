using System;
using System.Windows;
using System.Windows.Media;

// Runtime uses one mipmapped texture. Coordinates below are half-resolution
// atlas pixels so the same print can be layered and cropped on a 1440p HUD.
static class DuelPrint
{
    static Color ColorOf(string value) { return (Color)ColorConverter.ConvertFromString("#"+value); }
    static SolidColorBrush Ink(string value) { return new SolidColorBrush(ColorOf(value)); }
    static Brush Ramp(double dx, double dy, params string[] values)
    {
        var result=new LinearGradientBrush { StartPoint=new Point(0,0), EndPoint=new Point(dx,dy) };
        for(int i=0;i<values.Length;i++)
            result.GradientStops.Add(new GradientStop(ColorOf(values[i]), (double)i/(values.Length-1)));
        return result;
    }
    static void Shape(DrawingContext dc,string path,Brush paint)
    {
        dc.DrawGeometry(paint,null,Geometry.Parse(path));
    }

    // Designed outlines, including the cuts in the terminals. Build the deep
    // edge first, then the gold lip, light face and two planes of reflection.
    static void Stamp(DrawingContext dc,string path,Rect frame)
    {
        var outline=Geometry.Parse(path).Clone();
        var b=outline.Bounds;
        var transform=new Matrix();
        transform.Translate(-b.X,-b.Y);
        transform.Scale(frame.Width/b.Width,frame.Height/b.Height);
        transform.Skew(-12,0);
        transform.Translate(frame.X+frame.Height*.106,frame.Y);
        outline.Transform=new MatrixTransform(transform);
        var bevel=Ramp(.21,1,"FFF7CE","D99954","915432","F4C081","BC7344");
        for(int i=9;i>=0;i--)
        {
            dc.PushTransform(new TranslateTransform(-i*.59,i*1.28));
            Brush edge=i==9 ? Ink("DE100E20") : i==8 ? Ink("522633") : i==0 ? Ink("FFF6DF") : bevel;
            var pen=new Pen(edge,i==9 ? 10 : i==8 ? 7 : 3) {LineJoin=PenLineJoin.Bevel};
            dc.DrawGeometry(edge,pen,outline);
            dc.Pop();
        }
        dc.DrawGeometry(Ramp(.18,1,"FFF8DF","FFFEFA","FFFAE5","FFDE97","FFFADE"),
            new Pen(Ink("FFFFF0"),1.6),outline);
        dc.PushClip(outline);
        dc.PushTransform(new TranslateTransform(frame.Left,frame.Top));
        dc.PushTransform(new ScaleTransform(frame.Width/200,frame.Height/260));
        Shape(dc,"M-80 202 L280 77 L270 143 L-80 256Z",Ramp(.9,.12,"36B66A31","16BA7127","00EBB362"));
        Shape(dc,"M-60 196 L241 91 256 99 -55 216Z",Ramp(1,0,"65FFFFFF","B6FFFFFF","15FFFFFF"));
        Shape(dc,"M-60 36 L140 -11 256 -2 18 115Z",Ink("40FFFFFF"));
        Shape(dc,"M33 260 L258 65 218 217Z",Ramp(.12,1,"00FFFFFF","49FFF3BD","7BFFFFFF"));
        Shape(dc,"M-19 256 L97 178 89 230 214 157 220 264 -24 284Z",Ramp(.02,1,"23B75724","0DC87618","40FFF6CF"));
        dc.Pop();dc.Pop();dc.Pop();
    }

    static void Titles(DrawingContext dc)
    {
        Stamp(dc,"M23 43 L53 0 189 0 183 16 214 0 194 43 131 104 Q202 106 187 184 Q173 261 73 261 Q9 258 0 200 L52 172 Q53 210 91 209 Q124 208 129 178 Q134 149 97 149 L53 149 70 113 144 50 32 50 42 43Z",new Rect(57,35,210,270));
        Stamp(dc,"M1 85 Q15 1 111 0 Q207 0 190 84 Q183 118 141 151 L69 206 189 205 178 219 201 210 180 259 0 259 0 211 109 122 Q148 86 130 62 Q98 30 62 81 L55 105Z",new Rect(374,35,201,270));
        Stamp(dc,"M0 66 L79 2 139 0 135 19 151 5 121 67 121 256 47 256 57 231 57 84 17 113Z",new Rect(722,35,151,270));
        const string fight="F1 M0 175 L0 0 177 0 158 40 57 40 57 73 142 73 122 114 57 114 57 175Z "+
            "M180 0 L239 0 239 175 180 175Z "+
            "M449 52 L395 60 Q396 37 365 37 Q322 37 322 91 Q322 144 367 139 L394 133 394 109 347 109 360 76 453 76 453 157 Q409 183 348 179 Q258 177 258 92 Q258 -1 367 -2 Q446 -2 449 52Z "+
            "M476 0 L535 0 535 65 598 65 598 0 657 0 657 175 598 175 598 109 535 109 535 175 476 175Z "+
            "M673 0 L866 0 834 42 780 42 780 175 720 175 720 42 660 42Z";
        Stamp(dc,fight,new Rect(78,372,846,164));
    }

    // Pair this half-wing with a rotated print of the opposing colour.
    static void Wing(DrawingContext dc)
    {
        dc.PushTransform(new TranslateTransform(8,588));
        Shape(dc,"M18 19 L341 67 287 27 711 81 534 173 123 173 200 148 15 128 196 118Z",
            Ramp(1,0,"000F193B","E909162D","FF14233B","080F1426"));
        Shape(dc,"M7 73 L454 52 741 80 523 176 27 197 179 143 0 121 251 83Z",
            Ramp(.96,.05,"00162340","CE172033","FF141628","121A1934"));
        Shape(dc,"M6 8 L452 67 619 92 408 121Z",Ramp(1,0,"00A7D2FF","FFF7FAFF","5B7D8CC2"));
        Shape(dc,"M83 32 L447 87 565 89 404 105Z",Ramp(1,.23,"36FFFFFF","D3FFF6E2","7794AFCD"));
        Shape(dc,"M170 12 L544 66 492 88Z",Ramp(1,0,"00FFFFFF","DEDEE6F5","1D8A99AE"));
        Shape(dc,"M71 194 L413 107 321 148Z",Ramp(1,0,"04DAD0FF","FFFEF5DE","609DB5EF"));
        Shape(dc,"M71 194 L321 148 473 120 395 154Z",Ramp(1,0,"00FFFFFF","907795AE","00FFFFFF"));
        Shape(dc,"M143 177 L681 49 932 12 467 106Z",Ramp(1,0,"00FFFFFF","BFFFFFFF","00A9E9FF"));
        Shape(dc,"M0 96 L371 85 733 94 355 104Z",Ramp(1,0,"00FFFFFF","8AFFFFFF","00FFFFFF"));
        Shape(dc,"M4 148 L389 116 369 131Z",Ramp(1,0,"00FFFFFF","8FC5D4EC","00FFFFFF"));
        Shape(dc,"M161 10 L449 55 402 54Z",Ink("8EFFFFFF"));
        Shape(dc,"M172 94 L209 83 269 90 236 94Z M111 64 L74 47 89 62Z M61 176 L128 164 98 173Z M291 29 L309 26 336 37Z M119 152 L176 137 163 146Z",Ink("A9FFFFFF"));
        dc.Pop();
    }

    static void Gauges(DrawingContext dc)
    {
        dc.PushTransform(new TranslateTransform(8,814));
        // Shell and lip. The two independent fills are clipped from opposite
        // ends at runtime, so the fine facets stay fixed when taking damage.
        Shape(dc,"M0 1 L512 1 568 16 554 43 47 43 19 52Z",Ramp(0,1,"2313213C","FF0D1429","D5121725"));
        Shape(dc,"M5 4 L524 4 569 12 553 42 32 42Z",Ramp(.01,1,"FFE4AF","CB9063","855644","FFE8BE"));
        Shape(dc,"M10 6 L541 6 566 13 551 40 34 40Z",Ink("0B1727"));
        Shape(dc,"M19 10 L559 10 546 36 35 36Z",Ink("381D29"));
        Shape(dc,"M27 45 L225 45 213 61 50 61Z",Ramp(0,1,"EC101C31","620C1019"));
        dc.PushTransform(new TranslateTransform(0,68));
        var gauge=Geometry.Parse("M19 10 L559 10 546 36 35 36Z");
        dc.DrawGeometry(Ramp(0,1,"EBEDFF","FFFEFC","DCE3EF","BFC8DF","F8FFFF"),null,gauge);
        dc.PushClip(gauge);
        Shape(dc,"M0 5 L577 6 577 16 12 23Z",Ink("77FFFFFF"));
        Shape(dc,"M0 44 L259 12 143 42Z M213 40 L361 17 318 41Z M322 40 L471 6 427 44Z M486 39 L568 4 551 49Z",Ink("32788DAB"));
        Shape(dc,"M181 9 L515 9 421 21 337 15 126 30Z",Ink("64FFFFFF"));
        for(int j=0;j<12;j++)
        {
            dc.PushTransform(new TranslateTransform(j*5+461,0));
            Shape(dc,"M0 42 L21 5 22 5 2 42Z",Ink("35FFFFFF"));
            dc.Pop();
        }
        dc.Pop();dc.Pop();
        dc.PushTransform(new TranslateTransform(602,1));
        Shape(dc,"M0 11 L109 0 218 11 185 89 109 106 34 89Z",Ramp(0,1,"64081022","FC091327","F3101931","500B1220"));
        Shape(dc,"M6 22 L42 78 106 102 52 90 32 85Z M212 22 L176 78 112 102 166 90 186 85Z",
            Ramp(0,1,"11FFF2C3","FFE1A6","AF6740","FFF3DA"));
        Shape(dc,"M28 56 L51 83 107 99 54 76Z M190 56 L167 83 111 99 164 76Z",Ink("4BBC894E"));
        dc.Pop();
        dc.PushTransform(new TranslateTransform(837,2));
        Shape(dc,"M0 7 L54 0 119 61 33 122Z",Ramp(.48,1,"00112A40","BC8394F7","EE101C39","080F132C"));
        Shape(dc,"M14 21 L62 35 125 60 35 119Z",Ramp(1,0,"00FFFFFF","C9FFFFFF","1CFEFCFF"));
        Shape(dc,"M78 69 L153 44 59 116Z",Ramp(1,0,"91A6C4F1","04FFFFFF"));
        dc.Pop();
        dc.PushTransform(new TranslateTransform(0,135));
        Shape(dc,"M0 38 L449 1 420 11 568 5 488 29 503 31 220 38 363 29Z",Ramp(1,0,"00FFECC1","98FFCB96","FFFFE1A0","00FFFFFF"));
        Shape(dc,"M169 44 L326 29 370 32Z M120 24 L389 11 369 15Z M388 24 L523 13 443 25Z",Ink("BFFFFCF3"));
        dc.Pop();
        dc.Pop();
    }

    public static void Draw(DrawingContext dc) { Titles(dc); Wing(dc); Gauges(dc); }
}
