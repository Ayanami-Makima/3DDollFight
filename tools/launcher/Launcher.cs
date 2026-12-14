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

// The launcher draws the crane and the paper fold. Only the player paints the menu.
sealed class LaunchWindow : Window
{
    readonly Stopwatch clock = new Stopwatch();
    readonly string player, options;
    readonly string ticket = Guid.NewGuid().ToString("N");
    readonly DispatcherTimer check = new DispatcherTimer();
    Process game;
    IntPtr playerWindow;
    double closingAt = -1, coveredAt = -1, openingAt = -1, shownAt = -1;
    bool done, leaveRunning;
    const double CloseDuration = .82, OpenDuration = .94;
    static readonly Brush Lacquer=Fold(0x7d1823,0xe23523,0xff7541);
    static readonly Brush Carmine=Fold(0xe63424,0x971527,0x59122a);
    static readonly Brush Paper=Fold(0xe8c696,0xfff4d8,0xfffbee);
    static readonly Brush Ochre=Fold(0xbd663a,0xffc55e,0xfff4cc);
    static readonly Brush Ink=Fold(0x0d182c,0x22354a,0x162133);
    static readonly Brush Tide=Fold(0x325361,0x192e45,0x0e192d);
    static Color Rgb(int c) { return Color.FromRgb((byte)(c>>16),(byte)(c>>8),(byte)c); }
    static Brush Fold(int a,int b,int c)
    {
        var paint=new LinearGradientBrush(Rgb(a),Rgb(c),22);
        paint.GradientStops.Add(new GradientStop(Rgb(b),.52));
        paint.Freeze(); return paint;
    }
    [DllImport("user32.dll",SetLastError=true)] static extern int SetWindowRgn(IntPtr h,IntPtr region,bool repaint);
    delegate bool VisitWindow(IntPtr h,IntPtr extra);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr handle);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] static extern bool EnumWindows(VisitWindow e,IntPtr data);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")] static extern int GetClassName(IntPtr h,StringBuilder name,int n);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool SetWindowText(IntPtr h,string text);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,int message,IntPtr a,IntPtr b);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);

    string Signal(string ext) { return Path.Combine(Path.GetTempPath(),"DollFight-"+ticket+ext); }

    public LaunchWindow(string exe, string arguments)
    {
        player=exe; options=arguments;
        Title="Doll Fight";
        WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true; Topmost=true; ShowInTaskbar=false;
        // The transparent overlay stays at native desktop size throughout.
        // No opaque placeholder or resizing of a child game window.
        Background=null;
        Left=Top=0;
        Width=SystemParameters.PrimaryScreenWidth;
        Height=SystemParameters.PrimaryScreenHeight;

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
            foreach(string ext in new[]{".ready",".shown",".live",".error"})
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
            var info=new ProcessStartInfo(player,options);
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
    void Present()
    {
        int pid;
        GetWindowThreadProcessId(playerWindow,out pid);
        if(pid!=game.Id || !IsWindowVisible(playerWindow))
            throw new InvalidOperationException("游戏窗口已关闭。");
        SetWindowText(playerWindow,"Doll Fight");
        // Both windows are already at the final size. Expose the live swap
        // chain behind the opaque paper fold, without touching the HWND style.
        if(SetWindowRgn(playerWindow,IntPtr.Zero,true)==0)
            throw new InvalidOperationException("无法显示游戏画面。");
        SetWindowPos(new WindowInteropHelper(this).Handle,new IntPtr(-1),0,0,0,0,0x13);
        File.WriteAllText(Signal(".shown"),"present");
    }
    void CheckPlayer(object sender,EventArgs args)
    {
        if(done || game==null) return;
        double now=clock.Elapsed.TotalSeconds;
        if(game.HasExited)
        {
            if(!leaveRunning && game.ExitCode!=0) Fail("游戏启动失败，请确认已完整解压游戏文件。");
            else Close();
            return;
        }
        if(playerWindow==IntPtr.Zero) FindPlayer();
        if(File.Exists(Signal(".error"))) { Fail("游戏资源加载失败，请检查游戏文件是否完整。"); return; }
        if(closingAt<0 && playerWindow!=IntPtr.Zero && File.Exists(Signal(".ready")))
        {
            closingAt=now;
        }
        if(coveredAt>=0 && shownAt<0 && now-coveredAt>=.035)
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
            Close();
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
        if(coveredAt<0 && closingAt>=0 && time-closingAt>=CloseDuration)
            coveredAt=time;
    }
    static void Panel(DrawingContext dc,Brush paint,double x,double y,double a,double b,double u,double v)
    {
        var g=new StreamGeometry();
        using(var p=g.Open())
        {
            p.BeginFigure(new Point(x,y),true,true);
            p.LineTo(new Point(a,b),true,false);
            p.LineTo(new Point(u,v),true,false);
        }
        g.Freeze(); dc.DrawGeometry(paint,null,g);
    }

    // Both leaves overlap at the crease until the player's first live frames
    // have arrived. The smaller facets follow the bend at different speeds.
    static void Leaf(DrawingContext dc,double r,double lift,double turn,bool upper)
    {
        double sign=upper?-1:1;
        double corner=upper?.24:-.31;
        double hinge=.18*Math.Sin(turn*1.7);
        dc.PushTransform(new TranslateTransform(sign*lift*.24,sign*lift));
        dc.PushTransform(new ScaleTransform(r,sign*r));
        double seam=-1.6/r;
        Panel(dc,upper?Paper:Ink,-1.5,seam,1.5,seam,corner,1);
        Panel(dc,upper?Ochre:Tide,-1.5,0,hinge-.21,0,corner,1);
        Panel(dc,upper?Lacquer:Paper,-1.5,0,hinge-.38,0,corner,1);
        Panel(dc,upper?Carmine:Ochre,-1.5,0,hinge-.38,0,hinge-.05,.44);
        Panel(dc,upper?Ink:Lacquer,hinge+.24,0,1.5,0,corner,1);
        Panel(dc,upper?Tide:Carmine,hinge+.24,0,1.5,0,hinge+.51,.42);
        Panel(dc,upper?Ochre:Paper,hinge+.44,0,1.5,0,hinge+.43,.033);
        Panel(dc,upper?Paper:Lacquer,-1.5,0,hinge,0,hinge-.02,.045);
        Panel(dc,upper?Lacquer:Ochre,hinge-.33,0,hinge+.12,0,hinge+.04,.134);
        dc.Pop(); dc.Pop();
    }

    internal void DrawOpening(DrawingContext dc,double time,double w,double h,double closing,double opening)
    {
        if(w<=0 || h<=0) return;
        double t=closing<0?0:Clamp((time-closing)/CloseDuration);
        double u=opening<0?0:Clamp((time-opening)/OpenDuration);
        double diagonal=Math.Sqrt(w*w+h*h);
        double fold=Ease(t);
        double lift=Ease(u);
        double phase=time*.82;
        double arc=2*Math.PI*phase;
        double beat=8*Math.Cos(arc);
        double x=w*.5,y=h*.5;
        // The vertex follows the crane through its short anticipation arc.
        double dip=Math.Sin(t*Math.PI);
        double dx=-dip*.043*Math.Min(w,h)+6*Math.Sin(time*2.3)*(1-fold);
        double dy=dip*.027*Math.Min(w,h)-beat*(1-fold);
        if(t>0)
        {
            double r=diagonal*.78*Math.Pow(fold,1.8);
            if(r>.5)
            {
                // In local coordinates the diamond is |x|/1.5 + |y| <= r.
                // The whole display fits inside for any rotation at full fold.
                double drift=Math.Sin((time-closing)*1.82);
                dc.PushTransform(new TranslateTransform(x+dx,y+dy));
                dc.PushTransform(new RotateTransform(-33+14*fold+5*drift+9*lift));
                double separation=lift*(diagonal*.56+4);
                Leaf(dc,r,separation,t+drift*.42+lift,true);
                Leaf(dc,r,separation,t+drift*.42+lift,false);
                dc.Pop(); dc.Pop();
            }
        }
        // No pause at the hand-off. A short bank carries the same crane up
        // the crease and out of view while the foreground paper peels back.
        double flight=u*u;
        double scale=Math.Min(w,h)/920;
        double size=(128+8*Math.Sin(arc)+fold*57+flight*180)*scale/256;
        double flyX=x+dx+w*.83*flight;
        double flyY=y+dy-h*(.28*u+.56*flight);
        // Loose tips in the slipstream carry a little of the paper's colour
        // into the newly exposed picture. All travel ends before the last frame.
        if(u>0 && u<1)
        {
            for(int i=0;i<17;i++)
            {
                double f=Clamp((u-i*.019)/.68);
                if(f<=0 || f>=1) continue;
                double side=i%2==0?-1:1;
                double speed=.67+.31*Math.Sin(i*4.4);
                double px=x+side*speed*f*w*.68;
                double py=y+side*f*h*(.34*Math.Sin(i*2.3)-.33)-h*.14*f;
                double angle=i*43+f*186;
                double k=(3+i%5)*scale*Math.Pow(Math.Sin(Math.PI*f),.72);
                dc.PushTransform(new TranslateTransform(px,py));
                dc.PushTransform(new RotateTransform(angle));
                Panel(dc,i%3==0?Lacquer:Ochre,-k*2,0,0,-k*.78,k*2,0);
                Panel(dc,i%3==0?Carmine:Paper,-k*2,0,k*.5,k*.44,k*2,0);
                dc.Pop(); dc.Pop();
            }
        }
        dc.PushOpacity(Ease(time/.24));
        dc.PushTransform(new TranslateTransform(flyX,flyY));
        dc.PushTransform(new RotateTransform(7*dip-17*fold+9*Math.Sin(u*Math.PI)));
        dc.PushTransform(new ScaleTransform(size,size));
        dc.PushTransform(new TranslateTransform(-128,-129));
        PaperCrane.Draw(dc,phase);
        dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop();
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
            options += "-screen-fullscreen 0 -popupwindow -screen-width "+GetSystemMetrics(0)+" -screen-height "+GetSystemMetrics(1)+" ";
        options += tail;
        if (direct) { Process.Start(new ProcessStartInfo(player, options) { WorkingDirectory=Path.GetDirectoryName(player) }); return 0; }
        player=Path.Combine(Path.GetDirectoryName(player),"DollFightHost.exe");
        try { return new Application().Run(new LaunchWindow(player, options)); }
        catch (Exception error) { MessageBox.Show(error.Message, "Doll Fight"); return 1; }
    }
}
