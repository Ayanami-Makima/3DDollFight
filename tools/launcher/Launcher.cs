using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

// Only a small transparent window exists on the desktop until the player has
// actually presented the interactive menu. The launcher never paints key art.
sealed class LaunchWindow : Window
{
    readonly Stopwatch clock = new Stopwatch();
    readonly string player, options;
    readonly string ticket = Guid.NewGuid().ToString("N");
    readonly DispatcherTimer check = new DispatcherTimer();
    readonly bool windowed;
    Process game;
    IntPtr playerWindow;
    double closingAt = -1, openingAt = -1, shownAt = -1;
    bool done, leaveRunning;
    const double CloseDuration = .29, OpenDuration = .54;
    static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(6,13,26));
    static readonly Brush Blue = new SolidColorBrush(Color.FromRgb(16,31,52));
    [StructLayout(LayoutKind.Sequential)]
    struct Frame { public int left,top,right,bottom; }
    [DllImport("user32.dll")] static extern bool AdjustWindowRect(ref Frame rect,int style,bool menu);
    delegate bool VisitWindow(IntPtr h,IntPtr extra);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr handle);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] static extern bool EnumWindows(VisitWindow e,IntPtr data);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")] static extern int GetClassName(IntPtr h,StringBuilder name,int n);
    [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr h,IntPtr parent);
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h,int index,IntPtr value);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int index,int value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool SetWindowText(IntPtr h,string text);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,int message,IntPtr a,IntPtr b);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);

    string Signal(string ext) { return Path.Combine(Path.GetTempPath(),"DollFight-"+ticket+ext); }

    public LaunchWindow(string exe, string arguments)
    {
        player=exe; options=arguments;
        windowed=Regex.IsMatch(options,@"-screen-fullscreen\s+0(\s|$)");
        Title="Doll Fight";
        WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true; Topmost=true; ShowInTaskbar=false;
        Background=Brushes.Transparent;
        Width=Height=238;
        Left=(SystemParameters.PrimaryScreenWidth-Width)/2;
        Top=(SystemParameters.PrimaryScreenHeight-Height)/2;
        Loaded += delegate {
            clock.Start();
            CompositionTarget.Rendering+=Animate;
            check.Interval=TimeSpan.FromMilliseconds(25);
            check.Tick+=CheckPlayer;
            check.Start();
            Launch();
        };
        Closed += delegate {
            check.Stop();
            CompositionTarget.Rendering-=Animate;
            if(game!=null)
            {
                if(!leaveRunning && !game.HasExited)
                {
                    if(playerWindow==IntPtr.Zero) FindPlayer();
                    if(playerWindow!=IntPtr.Zero) PostMessage(playerWindow,0x10,IntPtr.Zero,IntPtr.Zero);
                }
                game.Dispose();
            }
            foreach(string ext in new[]{".ready",".showing",".shown",".live",".error"})
            {
                try { File.Delete(Signal(ext)); } catch(IOException) { } catch(UnauthorizedAccessException) { }
            }
        };
        KeyDown+=delegate(object sender,KeyEventArgs e) { if(e.Key==Key.Escape && shownAt<0) Close(); };
    }
    void Launch()
    {
        try
        {
            var handle=new WindowInteropHelper(this).Handle;
            var info=new ProcessStartInfo(player,options+" -parentHWND "+handle.ToInt64()+" delayed");
            info.UseShellExecute=false;
            info.WorkingDirectory=Path.GetDirectoryName(player);
            info.EnvironmentVariables["DOLLFIGHT_START_TICKET"]=ticket;
            info.EnvironmentVariables["DOLLFIGHT_WAIT_FOR_WINDOW"]="1";
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-dollfightCameraPreview")<0)
                info.EnvironmentVariables["DOLLFIGHT_HIDE_CAMERA_PREVIEW"]="1";
            game=Process.Start(info);
        }
        catch(Exception error) { Fail(error.Message); }
    }
    void FindPlayer()
    {
        EnumWindows(delegate(IntPtr h,IntPtr unused) {
            int pid; GetWindowThreadProcessId(h,out pid);
            if(pid!=game.Id) return true;
            var name=new StringBuilder(64); GetClassName(h,name,64);
            if(name.ToString()!="UnityWndClass") return true;
            playerWindow=h;
            return false;
        },IntPtr.Zero);
    }
    void Fail(string message)
    {
        if(done) return;
        done=true; check.Stop(); Topmost=false;
        MessageBox.Show(this,message,"Doll Fight",MessageBoxButton.OK,MessageBoxImage.Warning);
        Close();
    }
    int Dimension(string key,int fallback)
    {
        var match=Regex.Match(options,key+@"\s+(\d+)");
        int n;
        return match.Success && int.TryParse(match.Groups[1].Value,out n) && n>0 ? n : fallback;
    }
    void Present()
    {
        // Detach the delayed player as a normal top-level window before the
        // host is hidden. Never move or activate another instance of the game.
        SetParent(playerWindow,IntPtr.Zero);
        SetWindowLongPtr(playerWindow,-8,IntPtr.Zero); // GWLP_HWNDPARENT for owned popups
        SetWindowText(playerWindow,"Doll Fight");
        int style=windowed ? 0x06cf0000 : unchecked((int)0x86000000);
        SetWindowLong(playerWindow,-16,style);
        int desktopWidth=GetSystemMetrics(0),desktopHeight=GetSystemMetrics(1);
        int w=desktopWidth,h=desktopHeight;
        if(windowed)
        {
            // A delayed player may start with a placeholder client area.
            var bounds=new Frame {
                right=Dimension("-screen-width",desktopWidth*4/5),
                bottom=Dimension("-screen-height",desktopHeight*4/5)
            };
            AdjustWindowRect(ref bounds,style,false);
            w=bounds.right-bounds.left; h=bounds.bottom-bounds.top;
        }
        const uint flags=0x20|0x40|0x10; // FRAMECHANGED, SHOWWINDOW, NOACTIVATE
        if(!SetWindowPos(playerWindow,new IntPtr(-2),(desktopWidth-w)/2,(desktopHeight-h)/2,w,h,flags) ||
            !IsWindowVisible(playerWindow))
            throw new InvalidOperationException("无法显示游戏窗口。");
        // The veil stays above the game until the first two visible frames.
        SetWindowPos(new WindowInteropHelper(this).Handle,new IntPtr(-1),0,0,0,0,0x13);
        File.WriteAllText(Signal(".showing"),windowed ? "windowed" : w+"x"+h);
        File.Move(Signal(".showing"),Signal(".shown"));
    }
    void CheckPlayer(object sender,EventArgs args)
    {
        if(done || game==null) return;
        double now=clock.Elapsed.TotalSeconds;
        if(game.HasExited) { Close(); return; }
        if(playerWindow==IntPtr.Zero) FindPlayer();
        if(File.Exists(Signal(".error"))) { Fail("游戏资源加载失败，请检查游戏文件是否完整。"); return; }
        if(closingAt<0 && playerWindow!=IntPtr.Zero && File.Exists(Signal(".ready")))
        {
            // Commit all four bounds in one compositor update, including at high DPI.
            if(!SetWindowPos(new WindowInteropHelper(this).Handle,new IntPtr(-1),
                    0,0,GetSystemMetrics(0),GetSystemMetrics(1),0x10))
            { Fail("无法切换到游戏画面。"); return; }
            closingAt=now;
        }
        if(closingAt>=0 && shownAt<0 && now-closingAt >= CloseDuration+.04)
        {
            try { Present(); shownAt=now; }
            catch(Exception e) { Fail(e.Message); }
            return;
        }
        if(shownAt>=0 && openingAt<0 && File.Exists(Signal(".live")))
        {
            openingAt=now;
            leaveRunning=true;
            SetForegroundWindow(playerWindow);
            IsHitTestVisible=false;
        }
        if(openingAt<0 && now>100)
            Fail("游戏没有完成加载。请确认已完整解压游戏，并检查显卡和运行库。");
    }
    void Animate(object sender,EventArgs args)
    {
        if(done) return;
        if(openingAt>=0 && clock.Elapsed.TotalSeconds-openingAt>OpenDuration)
        {
            done=true;
            if(game!=null && !game.HasExited) SetForegroundWindow(playerWindow);
            // The delayed player monitors its original host even after
            // detaching. Stop all drawing, but keep that HWND valid until
            // the player has run its own shutdown path.
            check.Stop();
            CompositionTarget.Rendering-=Animate;
            Hide();
            game.Exited+=delegate { Dispatcher.BeginInvoke(new Action(Close)); };
            game.EnableRaisingEvents=true;
            return;
        }
        InvalidateVisual();
    }
    static double Clamp(double t) { return Math.Max(0,Math.Min(1,t)); }
    static double Ease(double t) { t=Clamp(t); return t*t*(3-2*t); }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double time=clock.Elapsed.TotalSeconds;
        DrawOpening(dc,time,ActualWidth,ActualHeight,closingAt,openingAt);
    }
    static void Field(DrawingContext dc,double x,double y,double r,Brush brush,bool hole)
    {
        var g=new StreamGeometry {FillRule=FillRule.EvenOdd};
        using(var p=g.Open())
        {
            if(hole)
            {
                p.BeginFigure(new Point(-1,-1),true,true);
                p.LineTo(new Point(x*2+1,-1),true,false);
                p.LineTo(new Point(x*2+1,y*2+1),true,false);
                p.LineTo(new Point(-1,y*2+1),true,false);
            }
            p.BeginFigure(new Point(x+r*.16,y-r),true,true);
            p.LineTo(new Point(x+r*1.6,y),true,false);
            p.LineTo(new Point(x-r*.16,y+r),true,false);
            p.LineTo(new Point(x-r*1.6,y),true,false);
        }
        g.Freeze(); dc.DrawGeometry(brush,null,g);
    }
    internal void DrawOpening(DrawingContext dc,double time,double w,double h,double closing,double opening)
    {
        double x=w*.5,y=h*.5;
        double close=closing<0?0:Ease((time-closing)/CloseDuration);
        double open=opening<0?0:1-Math.Pow(1-Clamp((time-opening)/OpenDuration),3);
        double radius=x*.79+y*1.36;
        if(close>0)
        {
            if(open==0)
            {
                Field(dc,x,y,radius*close,Blue,false);
                Field(dc,x,y,radius*Math.Pow(close,1.6),Ink,false);
            }
            else
            {
                Field(dc,x,y,radius*open,Blue,true);
                Field(dc,x,y,radius*Math.Min(1,open*1.24),Ink,true);
            }
        }
        double phase=time*.82;
        double size=(132+9*Math.Sin(phase*Math.PI*2)+close*48)*(1+1.2*open)/256;
        dc.PushOpacity(Ease(time/.21)*(1-Ease(open*1.7)));
        dc.PushTransform(new TranslateTransform(x+open*154,y-8*Math.Cos(phase*Math.PI*2)-open*150));
        dc.PushTransform(new ScaleTransform(size,size));
        dc.PushTransform(new TranslateTransform(-128,-118));
        PaperCrane.Draw(dc,phase);
        dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop();
    }
    // Keep the original command line intact, including quoted paths.
    [STAThread]
    public static int Main(string[] args)
    {
        SetProcessDPIAware();
        string root = AppDomain.CurrentDomain.BaseDirectory;
        string player = Path.Combine(root, "Game", "DollFight.exe");
        if (!File.Exists(player)) player=Path.Combine(root,"outputs","arcade-select","DollFight.exe");
        var licenseFolder=Path.Combine(root,"Licenses");
        if (File.Exists(Path.Combine(licenseFolder,"astra-body-license.txt")) &&
            String.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASTRA_LAB_ENV")))
            Environment.SetEnvironmentVariable("ASTRA_LAB_ENV",licenseFolder);
        if (!File.Exists(player)) { MessageBox.Show("找不到游戏文件 " + player, "Doll Fight"); return 1; }
        string tail = Regex.Replace(Environment.CommandLine, "^\\s*(\"[^\"]*\"|\\S+)\\s*", "");
        bool direct = Array.Exists(args, a => a == "-batchmode" || a == "-dollfightSkipSelection" ||
            a == "-dollfightStage" || a.EndsWith("Review") || a == "-dollfightBenchmark" || a == "-dollfightCapture");
        string options = "-dollfightDualCamera ";
        if (Array.IndexOf(args, "-force-d3d11") < 0 && Array.IndexOf(args, "-force-d3d12") < 0)
            options += "-force-d3d11 ";
        if (!direct && Array.IndexOf(args, "-screen-fullscreen") < 0)
            options += "-screen-fullscreen 1 -window-mode borderless -popupwindow ";
        options += tail;
        if (direct) { Process.Start(new ProcessStartInfo(player, options) { WorkingDirectory=Path.GetDirectoryName(player) }); return 0; }
        try { return new Application().Run(new LaunchWindow(player, options)); }
        catch (Exception error) { MessageBox.Show(error.Message, "Doll Fight"); return 1; }
    }
}
