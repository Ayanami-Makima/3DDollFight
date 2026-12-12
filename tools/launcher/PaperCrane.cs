using System;
using System.Windows;
using System.Windows.Media;

// The launcher, executable icon, wordmark and in-engine flight atlas share one
// piece of folded paper. Wing tips hinge at the shoulder, never scale the body.
internal static class PaperCrane
{
    static readonly Brush Red = Foil(0xff7b52,0xee2632,0x93072b);
    static readonly Brush Silk = Foil(0xfff5d9,0xffc059,0xd96927);
    static readonly Brush Edge = Foil(0xfffee7,0xffddd1,0xff855b);
    static readonly Brush Wine = Foil(0xd3233b,0x8e1336,0x510d2b);
    static readonly Brush Shadow = Foil(0xff9a3d,0xbe3325,0x710920);
    static Color Rgb(int c) { return Color.FromRgb((byte)(c>>16),(byte)(c>>8),(byte)c); }
    static Brush Foil(int a,int b,int c)
    {
        var fill = new LinearGradientBrush(Rgb(a),Rgb(c),62);
        fill.GradientStops.Add(new GradientStop(Rgb(b),.59));
        fill.Freeze();
        return fill;
    }
    static void Fold(DrawingContext dc,Brush paint,Point a,Point b,Point c)
    {
        var shape=new StreamGeometry();
        using(var g=shape.Open())
        {
            g.BeginFigure(a,true,true);
            g.LineTo(b,true,false); g.LineTo(c,true,false);
        }
        shape.Freeze();
        dc.DrawGeometry(paint,null,shape);
    }
    internal static void Draw(DrawingContext dc,double phase)
    {
        double v=2*Math.PI*phase;
        double flap=.5-.5*Math.Cos(v);
        var shoulder=new Point(140,155);
        var keel=new Point(105,193);
        var tail=new Point(4,126-12*flap);
        var far=new Point(177+31*flap,19+119*flap);
        var hinge=new Point(164,119+35*flap);
        var back=new Point(95,143);
        var chest=new Point(173,147);
        Fold(dc,Shadow,back,far,shoulder);
        Fold(dc,Silk,far,hinge,shoulder);
        Fold(dc,Wine,back,hinge,chest);
        Fold(dc,Edge,tail,new Point(113,151),keel);
        Fold(dc,Red,tail,new Point(107,163),keel);
        var head=new Point(212,79+5*flap);
        var cheek=new Point(215,99+5*flap);
        Fold(dc,Silk,shoulder,head,chest);
        Fold(dc,Edge,head,cheek,chest);
        Fold(dc,Red,head,cheek,new Point(253,106+5*flap));
        Fold(dc,Wine,keel,back,chest);
        Fold(dc,Silk,new Point(64,151),keel,chest);
        Fold(dc,Shadow,new Point(105,166),keel,chest);
        var tip=new Point(19+18*Math.Cos(v-.33),23+179*flap);
        var fold=new Point(87-25*flap,124+59*flap);
        var root=new Point(137,160);
        Fold(dc,Wine,tip,fold,keel);
        Fold(dc,Red,tip,root,fold);
        Fold(dc,Edge,tip,new Point(126,133+13*flap),root);
        Fold(dc,Silk,tip,new Point(100,88+43*flap),new Point(126,133+13*flap));
        Fold(dc,Red,fold,root,keel);
        Fold(dc,Edge,root,new Point(152,140),chest);
        Fold(dc,Silk,root,chest,new Point(139,174));
    }
}
