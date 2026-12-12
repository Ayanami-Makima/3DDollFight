using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Source artwork for the Windows icon, aperture and two-line in-game title.
static class Brand
{
    static Brush Paint(string hex) { return (Brush)new BrushConverter().ConvertFromInvariantString(hex); }
    static Brush Foil()
    {
        var brush=new LinearGradientBrush {StartPoint=new Point(0,0),EndPoint=new Point(.05,1)};
        string[] colors={"#FFEAB0","#FFFFF5","#FFF2C5","#C48E53","#FFEAC0","#FFF7DB"};
        double[] stops={0,.29,.54,.71,.93,1};
        for(int i=0;i<colors.Length;i++) brush.GradientStops.Add(new GradientStop(
            (Color)ColorConverter.ConvertFromString(colors[i]),stops[i]));
        return brush;
    }
    static void Shape(DrawingContext dc, Brush brush, string path)
    {
        dc.DrawGeometry(brush, null, Geometry.Parse(path));
    }
    // A folded bird rising out of the four-point star.
    static void Crane(DrawingContext dc)
    {
        for(int i=0;i<2;i++)
        {
            dc.PushTransform(new ScaleTransform(i==0 ? 1 : -1,1,128,128));
            Shape(dc,Foil(),"M128 170 L7 55 76 80 128 136Z M112 167 L33 117 73 121Z");
            Shape(dc,Paint(i==0?"#C08249":"#FDD283"),"M8 56 L96 106 128 169Z");
            Shape(dc,Paint("#FFFFF3"),"M128 26 L114 106 128 130Z");
            Shape(dc,Foil(),"M128 224 L111 148 128 163Z");
            Shape(dc,Paint("#FFE3A5"),"M128 6 L121 31 128 44Z");
            dc.Pop();
        }
        Shape(dc,Paint("#FFFFFF"),"M128 88 Q130 132 164 137 Q130 140 128 175 Q126 140 92 137 Q126 132 128 88Z");
    }
    static void Mark(DrawingContext dc)
    {
        dc.DrawEllipse(Paint("#071426"),new Pen(Foil(),4),new Point(128,128),122,122);
        dc.PushTransform(new ScaleTransform(.86,.86,128,128));
        Crane(dc);
        dc.Pop();
    }
    static void Row(DrawingContext dc,string text,double x,double y,double w,double h,double tracking)
    {
        var group=new GeometryGroup {FillRule=FillRule.Nonzero};
        double at=0;
        foreach(char letter in text)
        {
            var font=new FormattedText(letter.ToString(),System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,new Typeface("Times New Roman"),150,Brushes.White,1);
            var geometry=font.BuildGeometry(new Point(0,0));
            var rect=geometry.Bounds;
            geometry.Transform=new TranslateTransform(at-rect.Left,-rect.Top);
            group.Children.Add(geometry);
            at+=rect.Width+tracking;
        }
        var box=group.Bounds;
        dc.PushTransform(new TranslateTransform(x,y));
        dc.PushTransform(new ScaleTransform(w/box.Width,h/box.Height));
        dc.PushTransform(new TranslateTransform(0,3));
        dc.DrawGeometry(Paint("#86522B"),new Pen(Paint("#291928"),2),group);
        dc.Pop();
        dc.DrawGeometry(Foil(),new Pen(Paint("#FFF0CE"),.86),group);
        dc.Pop();dc.Pop();
    }
    static void Title(DrawingContext dc)
    {
        dc.PushTransform(new TranslateTransform(229,-3)); dc.PushTransform(new ScaleTransform(.555,.555));
        Crane(dc);dc.Pop();dc.Pop();
        Row(dc,"DOLL",89,125,422,92,9);
        Row(dc,"FIGHT",47,230,506,105,7);
        for(int i=0;i<2;i++)
        {
            dc.PushTransform(new ScaleTransform(i==0?1:-1,1,300,200));
            Shape(dc,Foil(),"M72 81 L257 79 268 81 257 83Z M198 81 L216 76 226 81 216 86Z M33 359 Q163 355 280 358 L292 359 280 361 Q189 363 33 359Z M20 223 L84 222 103 223 84 224Z");
            dc.Pop();
        }
        Shape(dc,Foil(),"M300 337 Q300 359 325 359 Q301 359 300 395 Q299 359 275 359 Q300 359 300 337Z");
    }
    static byte[] Png(int width, int height, Action<DrawingContext> draw, double scale)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(scale, scale));
            draw(dc);
            dc.Pop();
        }
        var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        image.Render(visual);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using (var stream = new MemoryStream()) { png.Save(stream); return stream.ToArray(); }
    }
    [STAThread]
    public static void Main(string[] args)
    {
        var mark = Png(256, 256, Mark, 1);
        File.WriteAllBytes(Path.Combine(args[0], "Mark.png"), mark);
        File.WriteAllBytes(Path.Combine(args[0], "Wordmark.png"), Png(1800, 1200, Title, 3));
        using (var writer = new BinaryWriter(File.Create(args[1])))
        {
            writer.Write(new byte[] {0,0,1,0,1,0,0,0,0,0,1,0,32,0});
            writer.Write(mark.Length);
            writer.Write(22);
            writer.Write(mark);
        }
    }
}
