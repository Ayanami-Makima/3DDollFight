using System;
using System.Windows;
using System.Windows.Media;

// The title is assembled at runtime. Sky, ridges, disc, ink, cuttings and
// the two studio cameras can all travel independently, at different depths.
static class PaperPrint
{
    static readonly Random dice = new Random(1309);
    static double R(double extent) { return dice.NextDouble()*extent; }
    static Color C(uint v) { return Color.FromArgb((byte)(v>0xffffff?v>>24:255),(byte)(v>>16),(byte)(v>>8),(byte)v); }
    static Brush Solid(uint v) { var b=new SolidColorBrush(C(v)); b.Freeze(); return b; }
    static Brush Wash(double dx,double dy,params uint[] colors)
    {
        var b=new LinearGradientBrush { StartPoint=new Point(0,0),EndPoint=new Point(dx,dy) };
        for(int i=0;i<colors.Length;++i) b.GradientStops.Add(new GradientStop(C(colors[i]),(double)i/(colors.Length-1)));
        b.Freeze(); return b;
    }
    static void Cut(DrawingContext dc,Brush b,params double[] xy)
    {
        var path=new StreamGeometry();
        using(var p=path.Open())
        {
            p.BeginFigure(new Point(xy[0],xy[1]),true,true);
            for(int i=2;i<xy.Length;i+=2) p.LineTo(new Point(xy[i],xy[i+1]),true,false);
        }
        path.Freeze();
        dc.DrawGeometry(b,null,path);
    }
    static void Swash(DrawingContext dc,Brush b,string shape)
    {
        dc.DrawGeometry(b,null,Geometry.Parse(shape));
    }
    static void Fleck(DrawingContext dc,Brush paint,Rect area,int count,double size)
    {
        for(int i=0;i<count;i++)
        {
            double x=area.X+R(area.Width),y=area.Y+R(area.Height),s=R(1);
            double r=.24+s*s*s*s*size;
            Cut(dc,paint,x,y,x+r*.7,y-r,x+r*1.61,y-r*.7,x+r*1.36,y+r*.6,x+r*.55,y+r);
        }
    }
    // Split a skyline into irregular, progressively smaller broken ridges.
    static void Crags(double[] h,int a,int b,double strength)
    {
        if(b-a<2) return;
        int m=(a+b)/2;
        h[m]=(h[a]+h[b])*.5+strength*(R(2)-1);
        Crags(h,a,m,strength*.63); Crags(h,m,b,strength*.63);
    }
    static void Pines(DrawingContext dc,Brush paint,double x,double y,double height)
    {
        double sway=(R(.23)-.115)*height;
        Cut(dc,paint,x-1,y,x+sway,y-height,x+1,y);
        for(int i=0;i<8;i++)
        {
            double t=.2+i*.097,h=y-t*height,u=x+t*sway,l=height*(1-t)*(.08+R(.19));
            Cut(dc,paint,u-l,h,u,h-height*.14,u+l*.8,h-height*.04,u,h-height*.02);
        }
    }
    static void Range(DrawingContext dc,int width,double baseY,Brush color,Brush light,Brush shade,double trees,params double[] peaks)
    {
        const int count=1024;
        double[] h=new double[count+1];
        int a=0;
        h[0]=peaks[0];
        for(int i=1;i<peaks.Length;++i)
        {
            int b=i*count/(peaks.Length-1);
            h[b]=peaks[i];
            Crags(h,a,b,(b-a)*.30);
            a=b;
        }
        double step=(double)width/count;
        var outline=new StreamGeometry();
        using(var path=outline.Open())
        {
            path.BeginFigure(new Point(0,baseY),true,true);
            for(int j=0;j<=count;j++) path.LineTo(new Point(j*step,h[j]),true,false);
            path.LineTo(new Point(width,baseY),true,false);
        }
        outline.Freeze(); dc.DrawGeometry(color,null,outline);
        dc.PushClip(outline);
        for(int i=0;i<count-8;i++)
        {
            double x=i*step,y=h[i];
            double l=(baseY-y)*(.12+R(.62)),s=R(1);
            if(h[i+2]>y && h[i+5]>y && s>.5)
                Cut(dc,shade,x,y,x+step*5,h[i+5],x+l*.61,y+l,x+l*.19,y+l*.41);
            if(h[i+1]<h[i] && s>.38)
                Cut(dc,light,x+step,y-3,x-2,y,x-l*.43,y+l,x-l*.21,y+l*.37);
        }
        dc.Pop();
        if(trees>0)
            for(int i=0;i<count;i++)
            {
                double x=step*i;
                double scale=(.56+.37*Math.Sin(i*.043)+.3*Math.Cos(i*.11))*(.27+R(.73));
                if(scale>.12) Pines(dc,color,x,h[i]+7,trees*scale+5);
            }
    }

    // Long banks of mist, with the turned-back ends of a cloud scroll.
    static void Cloud(DrawingContext dc,Brush pigment,double x,double y,double k)
    {
        dc.PushTransform(new TranslateTransform(x,y));
        dc.PushTransform(new ScaleTransform(k,k));
        Swash(dc,pigment,"M0 32 L182 29 Q196 29 182 24 L128 24 Q113 18 127 13 L237 11 Q247 10 233 6 L185 5 L391 0 L253 4 Q262 16 242 16 L141 20 L213 20 Q222 24 212 28 L421 28 L548 30 L198 34 Z");
        Cut(dc,pigment,221,39,529,38,310,42);
        dc.Pop(); dc.Pop();
    }

    public static void Valley(DrawingContext dc)
    {
        dc.DrawRectangle(Wash(.46,.84,0xDFC29E,0xF9E7C4,0xFFF6DE,0xF8D59E),null,new Rect(0,0,1920,1080));
        var veil=new RadialGradientBrush(C(0xFFFFF7E6),Colors.Transparent);
        dc.DrawEllipse(veil,null,new Point(440,392),917,730);
        var rice=Solid(0x46FFFEEC);
        var tea=Solid(0x1AB27544);
        for(int i=0;i<12500;i++)
        {
            double x=R(1920),y=R(1080),l=R(13),s=R(1.65)-.83;
            Cut(dc,i%3==0?tea:rice,x,y,x+l,y+s,x+R(l),y+R(2));
        }
        Fleck(dc,tea,new Rect(0,0,1920,1080),8700,1.6);
        Cloud(dc,tea,-265,89,1.25);
        Cloud(dc,rice,251,99,.76);
        Cloud(dc,tea,605,162,.94);
        Cloud(dc,rice,874,225,1.36);
        Cloud(dc,tea,1501,189,1.1);
        Cloud(dc,rice,-436,526,1.4);
        Cloud(dc,tea,457,652,.79);
        Cloud(dc,rice,624,700,1.47);
        Range(dc,1920,1080,Wash(0,1,0xC8A77E,0xFFECC8,0xF6D9A4),rice,tea,0,
            485,691,734,776,672,714,592,677,473,584,405,515,432);
        Range(dc,1920,1080,Wash(.05,.9,0xAD9F88,0xF8DFB7,0xF4D4A3),rice,tea,0,
            617,749,832,873,792,779,682,745,659,604,710,583,667,528);
        Cloud(dc,rice,-208,737,1.32);
        Cloud(dc,rice,514,810,1.6);
        Range(dc,1920,1080,Wash(0,.88,0x606F72,0xC1B9A0,0xF6D9AB),Solid(0x35FFDA9B),Solid(0x23112331),0,
            648,801,957,934,872,790,845,688,639,720,602,584,657);
        Cloud(dc,rice,674,864,.8);
        Cloud(dc,rice,1426,813,1.17);
        Fleck(dc,Solid(0x4AC58C45),new Rect(0,0,1920,1080),820,2.8);
    }

    public static void Ridge(DrawingContext dc)
    {
        var shine=Solid(0x26E3BE7F);
        var dusk=Solid(0x52162436);
        Range(dc,2048,512,Wash(.12,1,0x354E58,0xAE9B76,0x283C48),shine,dusk,35,
            147,292,403,388,369,267,326,362,400,331,277,241,180);
        Range(dc,2048,512,Solid(0x243747),Solid(0x29B5915C),dusk,78,
            229,367,442,458,422,366,401,421,418,385,343,268);
        Range(dc,2048,512,Solid(0x111C2C),Solid(0x3A557884),dusk,43,
            248,433,490,499,486,441,457,500,437,405,372);
        Fleck(dc,Solid(0xB3F6C379),new Rect(0,300,2048,212),305,3);
        Fleck(dc,Solid(0xD9FFE8A4),new Rect(0,360,2048,156),66,7);
    }

    // A shared hand-cut alphabet. Notch and shear the uprights like folded
    // card. The same G, I, T and tails appear again on the victory screen.
    static string Glyph(char ch)
    {
        switch(ch)
        {
            case 'D':return "M0 0 L59 0 Q98 0 98 38 L98 87 Q98 135 54 135 L0 135 3 124 0 126Z M36 26 L36 108 47 108 Q61 108 61 91 L61 42 Q61 26 50 26Z";
            case 'O':return "M0 35 Q0 -2 51 -2 Q100 -2 100 37 L100 97 Q100 137 50 137 Q0 137 0 101Z M37 38 L37 97 Q37 109 50 109 Q63 109 63 96 L63 39 Q63 26 50 26 Q37 26 37 38 Z";
            case 'L':return "M0 0 L40 0 36 9 36 104 82 104 73 122 79 117 69 135 0 135Z";
            case 'F':return "M-5 0 L95 0 82 29 37 29 37 54 79 54 68 82 37 82 37 131 0 145 0 11Z";
            case 'I':return "M0 0 L37 0 37 126 41 135 0 135Z";
            case 'G':return "M0 40 Q0 -2 50 -2 Q99 -2 99 36 L99 43 62 50 62 38 Q62 25 50 25 Q37 25 37 40 L37 96 Q37 111 50 111 Q63 111 63 97 L63 83 49 83 49 59 99 59 99 121 Q78 137 47 137 Q0 137 0 98Z";
            case 'H':return "M0 0 L36 0 36 49 61 49 61 0 97 0 97 135 61 135 61 80 36 80 36 135 0 135Z";
            case 'T':return "M0 0 L109 0 91 30 63 30 63 135 26 139 26 30 0 30Z";
            case 'V':return "M0 0 L39 0 52 93 65 0 107 0 75 135 27 135Z";
            case 'C':return "M0 38 Q0 -2 50 -2 Q100 -2 100 37 L100 48 62 55 62 38 Q62 26 50 26 Q37 26 37 39 L37 97 Q37 110 50 110 Q63 110 63 97 L63 80 100 72 100 98 Q100 137 50 137 Q0 137 0 97 Z";
            case 'R':return "M0 0 L61 0 Q99 0 99 37 L99 52 Q99 76 79 82 L105 135 64 135 47 90 36 90 36 135 0 135Z M36 25 L36 63 49 63 Q62 63 62 50 L62 38 Q62 25 49 25Z";
            case 'Y':return "M0 0 L41 0 57 49 73 0 115 0 76 83 76 135 38 135 38 83 Z";
            case 'A':return "M0 135 L28 0 81 0 111 135 73 135 68 110 42 110 37 135Z M46 84 L64 84 55 33Z";
            case 'W':return "M0 0 L37 0 46 84 61 0 91 0 105 84 116 0 153 0 130 135 87 135 76 69 64 135 21 135Z";
            case 'N':return "M0 0 L36 0 65 67 65 0 99 0 99 135 64 135 34 67 34 135 0 135Z";
            case 'S':return "M94 38 L60 45 Q58 21 44 25 Q26 34 49 48 L77 67 Q97 81 95 101 Q93 138 48 138 Q1 138 0 98 L33 90 Q37 119 55 109 Q66 100 45 87 L22 72 Q-2 57 0 34 Q4 -3 48 -2 Q93 -2 94 38Z";
            default:throw new ArgumentException("Unknown cut "+ch);
        }
    }

    static void Type(DrawingContext dc,string letters,Rect box,Brush face,Brush edge)
    {
        double at=0;
        var line=new GeometryGroup {FillRule=FillRule.EvenOdd};
        foreach(char ch in letters)
        {
            var letter=Geometry.Parse(Glyph(ch)).Clone();
            double width=letter.Bounds.Width;
            letter.Transform=new TranslateTransform(at-letter.Bounds.Left,0);
            line.Children.Add(letter);
            at+=width+6;
        }
        var shear=new Matrix();
        shear.Skew(-12,0);
        var b=new MatrixTransform(shear).TransformBounds(line.Bounds);
        shear.Translate(-b.Left,-b.Top);
        shear.Scale(box.Width/b.Width,box.Height/b.Height);
        shear.Translate(box.Left,box.Top);
        line.Transform=new MatrixTransform(shear);
        if(edge!=null)
        {
            dc.PushTransform(new TranslateTransform(-3,4));
            dc.DrawGeometry(edge,new Pen(edge,1.6),line);
            dc.Pop();
        }
        dc.DrawGeometry(face,null,line);
        dc.PushClip(line);
        double x=box.X,y=box.Y,w=box.Width,h=box.Height;
        Cut(dc,Solid(0x22FFFFFF),x,y+h*.72,x+w,y+h*.12,x+w,y+h*.32,x,y+h*.78);
        Cut(dc,Solid(0x17061329),x,y+h*.94,x+w,y+h*.48,x+w,y+h,x,y+h);
        var wear=Solid(0x8FFFE8BF);
        Fleck(dc,wear,box,1050,1.3);
        for(int i=0;i<110;i++)
        {
            double px=x+R(w),py=y+R(h),s=R(45);
            Cut(dc,wear,px,py,px+s,py-s*.16,px+R(7),py+R(1.3));
        }
        dc.Pop();
    }

    static void Brushstroke(DrawingContext dc,Brush pigment,double x,double y,double w,double h)
    {
        dc.PushTransform(new TranslateTransform(x,y));
        dc.PushTransform(new ScaleTransform(w/500,h/100));
        Swash(dc,pigment,"M24 26 Q131 12 460 14 L442 20 480 21 441 29 467 30 452 36 476 39 441 44 457 45 431 57 470 59 450 65 479 66 430 73 447 77 Q166 76 10 89 L45 77 14 78 24 57 6 55 39 44 17 44Z");
        for(int j=0;j<115;j++)
        {
            double v=9+R(80),u=R(75),l=282+R(140),s=R(4);
            Cut(dc,pigment,u,v+s+2,u+R(71),v,u+l,v*.84+s,u+R(170),v+s);
        }
        for(int j=0;j<38;j++)
        {
            double y0=R(73)+9;
            Cut(dc,pigment,407,y0,447+R(53),y0-R(6),395+R(55),y0+R(2));
        }
        Fleck(dc,pigment,new Rect(4,9,488,82),144,2);
        dc.Pop(); dc.Pop();
    }

    public static void Logo(DrawingContext dc)
    {
        var pigment=Wash(.39,.95,0x233D4B,0x101E30,0x081324);
        var gold=Wash(.19,1,0xFFEAAD,0xC88D44,0xF9D289);
        var red=Wash(1,.22,0x951427,0xE63120,0xFF6929);
        dc.PushTransform(new TranslateTransform(16,12));
        dc.PushTransform(new ScaleTransform(.96,.95));
        dc.PushTransform(new RotateTransform(-6.8,400,250));
        Cut(dc,gold,69,247,664,198,545,252,31,266);
        Cut(dc,red,103,461,731,400,614,434,41,479);
        dc.PushTransform(new RotateTransform(-3,400,248));
        Brushstroke(dc,red,30,207,741,62);
        dc.Pop();
        Type(dc,"DOLL",new Rect(103,45,544,189),pigment,gold);
        Type(dc,"FIGHT",new Rect(62,246,675,206),pigment,gold);
        Cut(dc,red,30,259,492,223,542,238,74,269);
        Cut(dc,Solid(0xFFF0D0),153,250,516,229,474,235);
        Cut(dc,red,287,462,556,444,475,455);
        Cut(dc,gold,545,146,794,34,633,131);
        Cut(dc,red,569,152,795,34,710,125);
        Cut(dc,Solid(0x92202D),569,152,710,125,620,159);
        Cut(dc,red,601,162,729,129,677,163);
        dc.Pop(); dc.Pop(); dc.Pop();
    }

    static void Maple(DrawingContext dc,double x,double y,double k,double angle,bool gold)
    {
        dc.PushTransform(new TranslateTransform(x,y));
        dc.PushTransform(new RotateTransform(angle));
        dc.PushTransform(new ScaleTransform(k,k));
        var light=gold ? Solid(0xFFD483):Solid(0xFE562C);
        var deep=gold ? Solid(0xCE833B):Solid(0xAB1F26);
        var red=gold ? Solid(0xFFEEAD):Solid(0xDF3123);
        Cut(dc,deep,-1,16,0,-9,1,14);
        Cut(dc,light,0,0,-5,-11,-3,-11,1,-29,5,-12,7,-14,3,-4,13,-12,12,-9,24,-13,17,-2,13,-3,16,-1,6,0,18,6,2,5,-6,4,-18,6,-10,0,-16,-1,-21,-13,-11,-10,-12,-14,-5,-7);
        Cut(dc,deep,0,2,1,-29,5,-12,7,-14,3,-4,13,-12,12,-9,24,-13);
        Cut(dc,red,0,2,-21,-13,-11,-10,-12,-14,-5,-7,-1,-3);
        Cut(dc,deep,0,2,12,2,18,6);
        dc.Pop();dc.Pop();dc.Pop();
    }
    static void Limb(DrawingContext dc,double x,double y,double degrees,double length,int depth)
    {
        dc.PushTransform(new TranslateTransform(x,y));
        dc.PushTransform(new RotateTransform(degrees));
        var branch=Solid(0x151D28);
        double h=length*(.056+R(.029));
        Cut(dc,branch,4,-h,-length*.49,-h*.8,-length,-h*1.76,-length-3,-h*.96,-length*.55,h*.25,3,h);
        Cut(dc,Solid(0xCF9450),3,h*.75,-length*.66,-h*.2,3,h*.28);
        if(depth>0)
        {
            Limb(dc,-length,-h*1.31,R(52)-22,length*.70,depth-1);
            Limb(dc,-length*.56,-h*.22,-36+R(16),length*.61,depth-1);
            Limb(dc,-length,-h*1.31,31+R(26),length*.45,depth-1);
        }
        else for(int i=0;i<5;i++)
            Maple(dc,-length*.5-R(length),R(43)-28,.33+R(.54),R(270)-130,R(1)>.86);
        dc.Pop();dc.Pop();
    }

    public static void Silk(DrawingContext dc)
    {
        var disc=new EllipseGeometry(new Point(252,252),245,245);
        dc.DrawGeometry(Wash(.04,1,0xFFEBDA,0xFFFFFF,0xFAD2BB,0xE1AB9A),null,disc);
        dc.PushClip(disc);
        var grain=Solid(0x38986764);
        Fleck(dc,grain,new Rect(5,7,494,492),11920,2);
        for(int j=0;j<690;j++)
        {
            double v=R(500),u=R(482);
            Cut(dc,grain,u,v,u+R(133),v-R(1),u+R(18),v+R(1.25));
        }
        dc.Pop();
        dc.PushClip(new RectangleGeometry(new Rect(516,4,504,345)));
        Limb(dc,1023,38,-17,156,4);
        Limb(dc,1007,6,-66,106,3);
        dc.Pop();
        Brushstroke(dc,Brushes.White,514,357,502,137);
        var ivory=Wash(.16,.9,0xFFF0C4,0xFFFAEF,0xFFF8D5,0xFFCD73);
        var gilt=Wash(.2,.94,0xFED374,0xAE4426,0xE89F51);
        Type(dc,"VICTORY",new Rect(18,512,998,162),ivory,gilt);
        Type(dc,"DRAW",new Rect(14,701,477,130),ivory,gilt);
        Type(dc,"WINS",new Rect(521,701,489,130),ivory,gilt);
        Brushstroke(dc,Brushes.White,4,853,799,166);
        Maple(dc,854,955,2.02,-3,false);
        Maple(dc,965,955,2.02,-3,true);
    }
}
