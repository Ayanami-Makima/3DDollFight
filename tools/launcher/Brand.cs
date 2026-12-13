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
    static void Mark(DrawingContext dc)
    {
        dc.PushTransform(new TranslateTransform(0,19));
        PaperCrane.Draw(dc,0);
        dc.Pop();
    }
    static void Flight(DrawingContext dc)
    {
        for(int i=0;i<32;i++)
        {
            dc.PushTransform(new TranslateTransform((i%8)*256,(i/8)*256+19));
            PaperCrane.Draw(dc,i/32.0);
            dc.Pop();
        }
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
        dc.PushTransform(new TranslateTransform(242,11)); dc.PushTransform(new ScaleTransform(.45,.45));
        PaperCrane.Draw(dc,0); dc.Pop(); dc.Pop();
        Row(dc,"DOLL",88,128,424,94,12);
        Row(dc,"FIGHT",47,241,506,109,7);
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
        File.WriteAllBytes(Path.Combine(args[0], "DuelPrint.png"), Png(2048,2048,DuelPrint.Draw,2));
        var mark = Png(256, 256, Mark, 1);
        File.WriteAllBytes(Path.Combine(args[0], "Mark.png"), mark);
        File.WriteAllBytes(Path.Combine(args[0], "Flight.png"), Png(2048, 1024, Flight, 1));
        File.WriteAllBytes(Path.Combine(args[0], "Wordmark.png"), Png(1800, 1200, Title, 3));
        using (var writer = new BinaryWriter(File.Create(args[1])))
        {
            int[] sizes={16,24,32,48,64,128,256};
            var icons=new byte[sizes.Length][];
            writer.Write(new byte[] {0,0,1,0,(byte)sizes.Length,0});
            int offset=6+16*sizes.Length;
            for(int i=0;i<sizes.Length;i++)
            {
                int n=sizes[i];
                icons[i]=n==256 ? mark : Png(n,n,Mark,n/256.0);
                writer.Write(new byte[]{(byte)n,(byte)n,0,0,1,0,32,0});
                writer.Write(icons[i].Length); writer.Write(offset); offset+=icons[i].Length;
            }
            foreach(var icon in icons) writer.Write(icon);
        }
    }
}
