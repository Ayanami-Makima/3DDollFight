using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

sealed class LaunchWindow : Window
{
    readonly Stopwatch clock = new Stopwatch();
    readonly string player, options;
    readonly string ticket = Guid.NewGuid().ToString("N");
    readonly ImageSource key, mark, title;
    readonly DispatcherTimer check = new DispatcherTimer();
    Process game;
    double fading = -1;
    bool closing;
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr handle);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    public LaunchWindow(string exe, string arguments)
    {
        player = exe;
        options = arguments;
        Title = "Doll Fight";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        Left = Top = 0;
        Width = SystemParameters.PrimaryScreenWidth;
        Height = SystemParameters.PrimaryScreenHeight;
        string art = Path.Combine(Path.GetDirectoryName(exe), "DollFight_Data", "StreamingAssets", "DollFight", "Interface");
        key = Image(art, "KeyArt");
        mark = Image(art, "Mark");
        title = Image(art, "Wordmark");
        Loaded += delegate {
            clock.Start();
            CompositionTarget.Rendering += Animate;
            check.Interval = TimeSpan.FromMilliseconds(45);
            check.Tick += CheckPlayer;
            check.Start();
        };
        Closed += delegate {
            check.Stop();
            CompositionTarget.Rendering -= Animate;
            if (game != null) game.Dispose();
            try { File.Delete(ReadyFile); } catch (IOException) { }
        };
        KeyDown += delegate(object sender, KeyEventArgs e) { if (e.Key == Key.Escape && game == null) Close(); };
    }
    string ReadyFile { get { return Path.Combine(Path.GetTempPath(), "DollFight-" + ticket + ".ready"); } }
    static BitmapImage Image(string path, string name)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri(Path.Combine(path, name + ".png"));
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        return image;
    }
    static double Clamp(double t) { return Math.Max(0, Math.Min(1, t)); }
    static double Ease(double t) { t = Clamp(t); return t*t*(3-2*t); }
    void Animate(object sender, EventArgs args)
    {
        if (closing) return;
        double time = clock.Elapsed.TotalSeconds;
        if (fading >= 0)
        {
            Opacity = 1 - Ease((time - fading) / .38);
            if (Opacity <= 0)
            {
                closing = true;
                if (game != null && !game.HasExited) SetForegroundWindow(game.MainWindowHandle);
                Close();
                return;
            }
        }
        if (time < 1.65 || fading >= 0) InvalidateVisual();
    }
    void CheckPlayer(object sender, EventArgs args)
    {
        double time = clock.Elapsed.TotalSeconds;
        if (game == null)
        {
            if (time < 1.05) return;
            try
            {
                var info = new ProcessStartInfo(player, options);
                info.UseShellExecute = false;
                info.WorkingDirectory = Path.GetDirectoryName(player);
                info.EnvironmentVariables["DOLLFIGHT_START_TICKET"] = ticket;
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "-dollfightCameraPreview") < 0)
                    info.EnvironmentVariables["DOLLFIGHT_HIDE_CAMERA_PREVIEW"] = "1";
                game = Process.Start(info);
            }
            catch (Exception error)
            {
                check.Stop(); Close(); MessageBox.Show(error.Message, "Doll Fight");
            }
            return;
        }
        if (game.HasExited) { Close(); return; }
        if (time >= 1.65) InvalidateVisual();
        if (fading < 0 && (File.Exists(ReadyFile) || time > 35)) fading = time;
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        DrawOpening(dc, clock.Elapsed.TotalSeconds, ActualWidth, ActualHeight);
    }
    internal void DrawOpening(DrawingContext dc, double time, double w, double h)
    {
        double s = Math.Min(w / 1920, h / 1080);
        double x = w / 2, y = h / 2;
        double expand = Ease((time - .38) / .73);
        double r = 60*s + (x + y)*expand;
        var shape = new StreamGeometry();
        using (var p = shape.Open())
        {
            p.BeginFigure(new Point(x, y-r), true, true);
            p.LineTo(new Point(x+r,y), true, false);
            p.LineTo(new Point(x,y+r), true, false);
            p.LineTo(new Point(x-r,y), true, false);
        }
        if (time > .38)
        {
            dc.PushClip(shape);
            double zoom = Math.Max(w / key.Width, h / key.Height) * (1.0 + .08*(1-expand));
            dc.DrawImage(key, new Rect(x-key.Width*zoom/2,y-key.Height*zoom/2,key.Width*zoom,key.Height*zoom));
            var shade = new LinearGradientBrush(Color.FromArgb(159,4,11,20), Color.FromArgb(0,4,11,20), 0);
            dc.DrawRectangle(shade, null, new Rect(0,0,w*.61,h));
            dc.PushOpacity(Ease((time-.81)/.57));
            dc.DrawImage(title, new Rect(x-850*s,y-202*s,686*s,342*s));
            dc.Pop();
            dc.Pop();
            if (expand < 1) dc.DrawGeometry(null, new Pen(Brushes.Wheat, 2*s), shape);
        }
        double size = (90 + 48*Ease(time/.24) + 170*expand)*s;
        dc.PushOpacity(Ease(time/.13)*(1-Ease((time-.39)/.31)));
        dc.PushTransform(new RotateTransform(-18*(1-Ease(time/.28))+45*expand,x,y));
        dc.DrawImage(mark, new Rect(x-size/2,y-size/2,size,size));
        dc.Pop(); dc.Pop();
    }
    // Keep the original command line intact, including quoted paths.
    [STAThread]
    public static int Main(string[] args)
    {
        SetProcessDPIAware();
        string player = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "outputs", "arcade-select", "DollFight.exe");
        if (!File.Exists(player)) { MessageBox.Show("找不到游戏文件 " + player, "Doll Fight"); return 1; }
        string tail = Regex.Replace(Environment.CommandLine, "^\\s*(\"[^\"]*\"|\\S+)\\s*", "");
        bool direct = Array.Exists(args, a => a == "-batchmode" || a == "-dollfightSkipSelection" ||
            a == "-dollfightStage" || a.EndsWith("Review") || a == "-dollfightBenchmark" || a == "-dollfightCapture");
        string options = "-dollfightDualCamera ";
        if (Array.IndexOf(args, "-force-d3d11") < 0 && Array.IndexOf(args, "-force-d3d12") < 0)
            options += "-force-d3d12 ";
        if (!direct && Array.IndexOf(args, "-screen-fullscreen") < 0)
            options += "-screen-fullscreen 1 -window-mode borderless -popupwindow ";
        options += tail;
        if (direct) { Process.Start(new ProcessStartInfo(player, options) { WorkingDirectory=Path.GetDirectoryName(player) }); return 0; }
        try { return new Application().Run(new LaunchWindow(player, options)); }
        catch (Exception error) { MessageBox.Show(error.Message, "Doll Fight"); return 1; }
    }
}
