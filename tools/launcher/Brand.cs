using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Source artwork for the Windows icon, aperture and two-line in-game title.
static class Brand
{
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
        File.WriteAllBytes(Path.Combine(args[0], "Wordmark.png"), Png(1600, 1040, PaperPrint.Logo, 2));
        File.WriteAllBytes(Path.Combine(args[0], "Valley.png"), Png(1920, 1080, PaperPrint.Valley, 1));
        File.WriteAllBytes(Path.Combine(args[0], "Ridge.png"), Png(2048, 512, PaperPrint.Ridge, 1));
        File.WriteAllBytes(Path.Combine(args[0], "Silk.png"), Png(2048, 2048, PaperPrint.Silk, 2));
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
