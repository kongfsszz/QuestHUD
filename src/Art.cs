using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Windows.Media.Imaging;
using System.Collections.Generic;

namespace QuestHud
{
    internal static class Art
    {
        public const string Red="#7D2119", Dark="#301E12", Moss="#3D4726", Paper="#F8E6BA",
            Ink="#362316", Umber="#533A25";
        static readonly Dictionary<string, SolidColorBrush> palette = new Dictionary<string, SolidColorBrush>();
        public static Color C(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        public static SolidColorBrush B(string hex) {
            SolidColorBrush b;
            if (!palette.TryGetValue(hex,out b)) { b=new SolidColorBrush(C(hex)); b.Freeze(); palette[hex]=b; }
            return b;
        }
        public static LinearGradientBrush Fade(string left,string right,bool vertical=false) {
            return new LinearGradientBrush(C(left), C(right), vertical ? 90 : 0);
        }
        public static LinearGradientBrush Shine(string edge,string mid) {
            var b=Fade(edge,edge); b.GradientStops.Add(new GradientStop(C(mid),.5)); return b;
        }
        public static Pen P(string hex,double weight=1) {
            var pen=new Pen(B(hex),weight){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
            pen.Freeze(); return pen;
        }
        public static void Line(DrawingContext d,Pen p,double x,double y,double xx,double yy) {
            d.DrawLine(p,new Point(x,y),new Point(xx,yy));
        }
        public static StreamGeometry Poly(params double[] xy) {
            var g=new StreamGeometry();
            using(var s=g.Open()) {
                s.BeginFigure(new Point(xy[0],xy[1]),true,true);
                for(int i=2;i<xy.Length;i+=2) s.LineTo(new Point(xy[i],xy[i+1]),true,false);
            }
            g.Freeze(); return g;
        }
        static BitmapSource Resource(string name,int width) {
            var bitmap=new BitmapImage();
            using(var stream=typeof(Art).Assembly.GetManifestResourceStream(name+".png")) {
                if(stream==null)throw new InvalidOperationException("缺少美术素材 "+name);
                bitmap.BeginInit(); bitmap.CacheOption=BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth=width;bitmap.StreamSource=stream;bitmap.EndInit();bitmap.Freeze();
            }
            return bitmap;
        }
        internal static readonly Lazy<BitmapSource> Quill=new Lazy<BitmapSource>(()=>Resource("Quill",512));
        internal static readonly Lazy<BitmapSource> Page=new Lazy<BitmapSource>(()=>Resource("Vellum",1000));
        public static void Book(DrawingContext d,double x,double y,double size) {
            d.DrawImage(Quill.Value,new Rect(x-size/2,y-size/2,size,size));
        }
        public static void Ornament(DrawingContext dc,double x,double y,double scale) {
            dc.PushTransform(new TranslateTransform(x,y));
            dc.PushTransform(new ScaleTransform(scale,scale));
            dc.DrawGeometry(B(Red),null,Geometry.Parse("M0,-5 Q3,-2 0,2 Q-3,-2 0,-5 Z M0,2 Q2,4 0,5 Q-2,4 0,2 Z"));
            for(int i=0;i<2;i++){
                dc.PushTransform(new ScaleTransform(i==0?1:-1,1));
                dc.DrawGeometry(null,P("#723526",.8),Geometry.Parse("M0,2 C4,-4 11,-4 11,0 C11,3 7,3 7,1 C7,-2 15,-1 20,0 Q26,1 37,0"));
                dc.DrawGeometry(B("#773523"),null,Geometry.Parse("M4,1 Q13,5 19,2 Q10,7 4,1 Z M26,-1 Q31,-4 39,-1 Q32,-2 26,-1 Z"));
                dc.Pop();
            }
            dc.Pop();dc.Pop();
        }
        // All icons share the same 24-unit coordinate grid.
        static readonly Dictionary<string,string> paths=new Dictionary<string,string>{
            {"pin","M6,3 H18 M8,3 V10 L5,14 V15 H19 V14 L16,10 V3 M12,15 V22"},
            {"pinned","M6,3 H18 M8,3 V10 L5,14 V15 H19 V14 L16,10 V3 Z M12,15 V22"},
            {"close","M5,5 L19,19 M5,19 L19,5"},
            {"small","M4,16 L12,8 L20,16"},
            {"big","M4,8 L12,16 L20,8"},
            {"go","M9,5 L16,12 L9,19"},
            {"plus","M4,12 H20 M12,4 V20"},
            {"archive","M3,4 H21 V8 H3 Z M5,8 V20 H19 V8 M9,12 H15"},
            {"link","M10,7 L13,4 A5,5 0 0 1 20,11 L16,15 M14,17 L11,20 A5,5 0 0 1 4,13 L8,9 M8,16 L16,8"},
            {"edit","M4,16 L16,4 L20,8 L8,20 L3,21 Z M13,7 L17,11"},
            {"options","M3,7 H6 M10,7 H21 M3,17 H14 M18,17 H21 M6,7 A2,2 0 1 0 10,7 A2,2 0 1 0 6,7 M14,17 A2,2 0 1 0 18,17 A2,2 0 1 0 14,17"},
            {"flag","M6,22 V3 H20 L17,8 L20,13 H6 Z"},
            {"check","M3,12 L9,18 L21,5"},
            {"copy","M8,8 H20 V21 H8 Z M4,16 V3 H15"},
            {"quill","M2,22 L15,9 M6,17 Q6,8 20,3 L22,2 Q20,9 16,12 L12,13 L14,14 Q11,17 6,17 Z"},
            {"shield","M4,4 Q12,2 20,4 L19,13 Q18,18 12,22 Q6,18 5,13 Z M12,4 V21"},
            {"back","M10,5 L3,12 L10,19 M3,12 H21"},
            {"trash","M3,6 H21 M6,6 L7,21 H17 L18,6 M9,6 V3 H15 V6 M10,10 V17 M14,10 V17"}
        };
        public static FrameworkElement Icon(string name,double side,string color,double weight=1.8) {
            var g = new Canvas{ Width=24, Height=24 };
            g.Children.Add(new Path{Data=Geometry.Parse(paths[name]), Stroke=B(color),StrokeThickness=weight,
                StrokeLineJoin=PenLineJoin.Round, StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
                Fill=(name=="flag"||name=="pinned") ? B(color) : null});
            return new Viewbox {Width=side, Height=side, Child=g, VerticalAlignment=VerticalAlignment.Center, HorizontalAlignment=HorizontalAlignment.Center};
        }
    }


    internal sealed class FrameArt : FrameworkElement
    {
        public double Alpha=.90;
        public bool Compact;
        static StreamGeometry Edge(double w,double h,double inset) {
            var r=new Random(310);
            var g=new StreamGeometry();
            using(var ctx=g.Open()) {
                ctx.BeginFigure(new Point(inset+1,inset),true,true);
                for(double i=inset+3;i<w-inset;i+=2.7)ctx.LineTo(new Point(i,inset+r.NextDouble()*1.7),true,false);
                for(double i=inset;i<h-inset;i+=2.5)ctx.LineTo(new Point(w-inset-r.NextDouble()*1.8,i),true,false);
                for(double i=w-inset;i>inset;i-=2.4)ctx.LineTo(new Point(i,h-inset-r.NextDouble()*1.8),true,false);
                for(double i=h-inset;i>inset;i-=2.3)ctx.LineTo(new Point(inset+r.NextDouble()*1.8,i),true,false);
            }
            g.Freeze();return g;
        }
        protected override void OnRender(DrawingContext d) {
            double w=ActualWidth,h=ActualHeight;
            if(w<60||h<50)return;
            d.PushOpacity(Alpha);
            var leather=Edge(w,h,.4);
            var paper=Edge(w,h,4);
            d.DrawGeometry(Art.Fade("#462819","#24140F",true),Art.P("#4E301D",1.3),leather);
            d.PushClip(paper);
            var tex=Art.Page.Value;
            double full=w*tex.PixelHeight/tex.PixelWidth;
            // The blank part of the sheet can stretch. Keep the landscape at a
            // constant size, clear of the controls, even for a very long list.
            double span=Math.Max(full,h*1.29);
            d.DrawImage(tex,new Rect(0,h-span,w,span));
            if(!Compact) {
                d.PushClip(new RectangleGeometry(new Rect(84,17,w-84,78)));
                var mask=Art.Fade("#00000000","#00000000",true);
                mask.GradientStops.Add(new GradientStop(Colors.Black,.095));
                mask.GradientStops.Add(new GradientStop(Colors.Black,.89));
                d.PushOpacityMask(mask);
                d.DrawImage(tex,new Rect(56,23,w-56,418));
                d.Pop();d.Pop();
            }
            d.DrawRectangle(Art.Fade("#60402A14","#00381E0E"),null,new Rect(3,0,11,h));
            d.DrawRectangle(Art.Fade("#00381E0E","#60402A14"),null,new Rect(w-14,0,11,h));
            d.DrawRectangle(Art.Fade("#503F210F","#003F210F",true),null,new Rect(0,3,w,10));
            d.DrawRectangle(Art.Fade("#003F210F","#5340210F",true),null,new Rect(0,h-14,w,11));
            d.Pop();
            d.DrawGeometry(null,Art.P("#B2683C21",1.1),paper);
            d.DrawRectangle(null,Art.P("#94573519",.75),new Rect(10,10,w-20,h-20));
            foreach(double sx in new double[]{-1,1})foreach(double sy in new double[]{-1,1}){
                d.PushTransform(new MatrixTransform(sx,0,0,sy,sx>0?0:w,sy>0?0:h));
                d.DrawGeometry(null,Art.P("#A856311D",1.1),Geometry.Parse("M8,29 L8,8 L28,8 M13,23 Q14,15 23,13 M12,12 L16,12 L12,16 Z"));
                d.Pop();
            }
            d.Pop();
            if(!Compact) {
                Art.Book(d,48,47,61);
                Art.Ornament(d,130,65,1.1);
                Art.Line(d,Art.P("#B65C371C",.8),19,91,w-19,91);
                Art.Line(d,Art.P("#835C371C",.55),19,93,w-19,93);
            } else Art.Book(d,36,33,43);
        }
    }

    // Two tapered ink strokes meet at the bottom of the check.
    internal sealed class InkCheck : FrameworkElement
    {
        static readonly Geometry down = Geometry.Parse(
            "M-10.6,-1.1 Q-9.4,-2.2 -7.9,-1.1 Q-4.6,1.1 -2.7,4.2 " +
            "L-2,7.7 Q-3.2,9.6 -4.5,7.9 Q-7.4,2.5 -10.6,-1.1 Z");
        static readonly Geometry up = Geometry.Parse(
            "M-4.6,5.5 C-1.1,-.5 4.8,-7.3 10.5,-10.1 Q11.2,-10.2 10.4,-9.1 " +
            "C5.9,-4.6 1.3,1.6 -1.9,7.8 Q-3.3,9.7 -4.5,7.9 Z");
        internal static readonly DependencyProperty StrokesProperty=DependencyProperty.Register(
            "Strokes",typeof(double),typeof(InkCheck),new FrameworkPropertyMetadata(2d,FrameworkPropertyMetadataOptions.AffectsRender));
        public double Strokes { get{return (double)GetValue(StrokesProperty);} set{SetValue(StrokesProperty,value);} }
        readonly Brush ink;
        public InkCheck(double size,string color) {
            Width=Height=size; ink=Art.B(color);
            HorizontalAlignment=HorizontalAlignment.Center; VerticalAlignment=VerticalAlignment.Center;
        }
        void Stroke(DrawingContext d,Geometry shape,double fraction) {
            if(fraction<=0)return;
            if(fraction<1) {
                var bounds=shape.Bounds;
                d.PushClip(new RectangleGeometry(new Rect(bounds.Left,-12,bounds.Width*fraction,24)));
            }
            d.DrawGeometry(ink,null,shape);
            if(fraction<1)d.Pop();
        }
        protected override void OnRender(DrawingContext d) {
            d.PushTransform(new MatrixTransform(ActualWidth/24,0,0,ActualHeight/24,ActualWidth/2,ActualHeight/2));
            Stroke(d,down,Strokes);
            Stroke(d,up,Strokes-1);
            d.Pop();
        }
    }

    internal sealed class Marker : FrameworkElement
    {
        readonly bool active;
        public Marker(bool active) { Width=27; Height=32; this.active=active; VerticalAlignment=VerticalAlignment.Center; }
        protected override void OnRender(DrawingContext d) {
            d.PushTransform(new TranslateTransform(13,16));
            if(active) {
                d.DrawGeometry(Art.B(Art.Red),null,Geometry.Parse("M-12,-3 L6,-1 L2,-7 Q9,-2 13,0 Q7,2 2,7 L6,1 -12,3 -9,0 Z"));
            } else {
                d.DrawGeometry(null,Art.P("#92533724",1.25),Geometry.Parse("M-4,-5 C-10,-1 -6,7 0,6 C8,6 8,-6 1,-6 Q-3,-7 -5,-4"));
            }
            d.Pop();
        }
    }
}
