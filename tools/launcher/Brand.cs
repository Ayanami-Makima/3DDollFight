using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Source artwork for the Windows icon, aperture and two-line in-game title.
static class Brand
{
    static readonly Brush Ink = Paint("#0B1220"), Paper = Paint("#FFF8E9"), Fire = Paint("#FFAE51");
    static Brush Paint(string hex) { return (Brush)new BrushConverter().ConvertFromString(hex); }
    static void Shape(DrawingContext dc, Brush brush, string path)
    {
        dc.DrawGeometry(brush, null, Geometry.Parse(path));
    }
    static void Mark(DrawingContext dc)
    {
        Shape(dc, Ink, "M128,2 L254,128 128,254 2,128Z");
        Shape(dc, Fire, "M128,3 L215,90 178,90 128,40 64,104 111,104 96,126 13,126Z");
        Shape(dc, Paper, "M243,130 L128,253 44,169 80,169 128,217 191,153 140,153 155,130Z");
        Shape(dc, Paper, "M152,62 L88,143 121,143 101,197 172,110 137,110Z");
    }
    static void Title(DrawingContext dc)
    {
        // Each glyph is cut separately so the two baselines meet at the central slash.
        dc.PushTransform(new MatrixTransform(1, -.045, -.24, 1, 70, 25));
        Shape(dc, Paper, "M0,0 H77 L99,19 V94 L77,114 H0Z M32,25 V89 H59 L67,81 V33 L58,25Z");
        Shape(dc, Paper, "M127,0 H190 L209,18 V95 L190,114 H127 L107,96 V19Z M147,25 L140,32 V82 L147,89 H170 L177,82 V32 L170,25Z");
        Shape(dc, Paper, "M218,0 H252 V86 H310 L291,114 H218Z M312,0 H346 V86 H405 L387,114 H312Z");
        Shape(dc, Fire, "M-1,123 H87 L83,148 H31 V167 H76 L72,192 H31 V235 H-1Z M94,123 H125 V235 H94Z");
        Shape(dc, Fire, "M152,123 H234 V149 H173 L166,156 V203 L173,210 H204 V191 H184 V169 H234 V235 H152 L134,217 V141Z");
        Shape(dc, Fire, "M243,123 H275 V165 H307 V123 H339 V235 H307 V192 H275 V235 H243Z M348,123 H455 L437,150 H409 V235 H375 V150 H348Z");
        Shape(dc, Paper, "M349,67 L379,20 425,20 395,67Z");
        Shape(dc, Fire, "M390,104 L445,17 462,17 415,104Z M423,104 L450,62 461,62 439,104Z");
        Shape(dc, Paper, "M-12,0 H-5 L-9,55Z M-25,0 H-16 L-20,28Z");
        dc.Pop();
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
        File.WriteAllBytes(Path.Combine(args[0], "Wordmark.png"), Png(1590, 792, Title, 3));
        using (var writer = new BinaryWriter(File.Create(args[1])))
        {
            writer.Write(new byte[] {0,0,1,0,1,0,0,0,0,0,1,0,32,0});
            writer.Write(mark.Length);
            writer.Write(22);
            writer.Write(mark);
        }
    }
}
