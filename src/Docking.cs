using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Automation;
using Forms=System.Windows.Forms;

namespace QuestHud
{
    internal enum Edge { None, Top, Right }

    internal partial class Hud
    {
        // Left and Top always refer to the fully visible journal. Only its ink and
        // paper move, so the hidden part cannot spill onto a neighbouring monitor.
        const double SnapRange=14;
        const int LeaveDelay=620;
        const int NoticeDelay=3000;
        readonly Grid viewport=new Grid{ClipToBounds=true};
        readonly TranslateTransform slide=new TranslateTransform();
        readonly DispatcherTimer foldClock=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(95)};
        readonly DispatcherTimer hoverClock=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(110)};
        readonly Border tab=new Border{Visibility=Visibility.Collapsed,Cursor=Cursors.Hand,
            BorderBrush=B("#CAAA69"),BorderThickness=new Thickness(1)};
        Edge edge;
        bool folded, dragging, moved;
        Point? dropPoint, restingPointer;
        int animationId;
        Point grab, dragStart;
        Rect dragArea;
        DateTime keepUntil;
        public bool ExpandedOnDesktop {get{return IsVisible&&!folded;}}

        void SetupDocking(Prefs prefs) {
            Content=viewport;
            Add(viewport,root);Add(viewport,tab);
            root.RenderTransform=slide;
            tab.MouseEnter+=(s,e)=>{
                if(!folded)return;
                // The tab may have appeared immediately under the cursor on release.
                // Only a fresh entry (or an explicit click) should open it again.
                if(AllowHover(dropPoint,Pointer()))hoverClock.Start();
            };
            tab.MouseLeave+=(s,e)=>{dropPoint=null;hoverClock.Stop();};
            tab.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;Reveal(1200);};
            hoverClock.Tick+=(s,e)=>{
                hoverClock.Stop();
                if(folded && IsVisible && tab.IsMouseOver && Mouse.LeftButton==MouseButtonState.Released)Reveal(820);
            };
            PreviewMouseDown+=(s,e)=>restingPointer=null;
            foldClock.Tick+=(s,e)=>{
                if(edge==Edge.None || folded || !IsVisible){foldClock.Stop();return;}
                if(dragging || scene!="home" || Mouse.Captured!=null || Mouse.LeftButton==MouseButtonState.Pressed || Hovering(Pointer())) {
                    KeepOpen(LeaveDelay);
                } else if(DateTime.UtcNow>=keepUntil)Fold();
            };
            PreviewMouseMove+=(s,e)=>{
                if(!dragging)return;
                if(e.LeftButton!=MouseButtonState.Pressed)EndDrag();
                else UpdateDrag();
                e.Handled=true;
            };
            PreviewMouseLeftButtonUp+=(s,e)=>{
                if(!dragging)return;
                UpdateDrag();EndDrag();e.Handled=true;
            };
            LostMouseCapture+=(s,e)=>{if(dragging && !IsMouseCaptured)EndDrag();};
            Closed+=(s,e)=>{foldClock.Stop();hoverClock.Stop();};
            Loaded+=(s,e)=>{
                Edge remembered;
                if(!Enum.TryParse<Edge>(prefs.Dock,out remembered) || !Enum.IsDefined(typeof(Edge),remembered)) {
                    // Prior versions stored only coordinates. Migrate an exact edge placement.
                    Rect bounds=WorkArea();
                    remembered=prefs.Y.HasValue && Math.Abs(Top-bounds.Top)<1 ? Edge.Top :
                        prefs.X.HasValue && Math.Abs(Left+W-bounds.Right)<1 ? Edge.Right : Edge.None;
                }
                SetEdge(remembered);
                Clamp();
                if(edge!=Edge.None)KeepOpen(1900);
            };
        }
        void SetEdge(Edge value) {
            edge=value;
            if(edge==Edge.None){foldClock.Stop();return;}
            bool top=edge==Edge.Top;
            tab.Width=top?78:12;tab.Height=top?12:55;
            tab.HorizontalAlignment=top?HorizontalAlignment.Center:HorizontalAlignment.Right;
            tab.VerticalAlignment=VerticalAlignment.Top;
            tab.Margin=top?new Thickness(0):new Thickness(0,7,0,0);
            tab.CornerRadius=top?new CornerRadius(0,0,6,6):new CornerRadius(6,0,0,6);
            tab.Background=Art.Fade("#4D2718","#823624",top);
            var glyph=Art.Icon(top?"big":"go",13,"#FFE5A9",2.5);
            if(!top){glyph.RenderTransformOrigin=new Point(.5,.5);glyph.RenderTransform=new RotateTransform(180);}
            tab.Child=glyph;
            AutomationProperties.SetName(tab,"展开任务日志");
        }
        Matrix DeviceToDip() {
            var source=PresentationSource.FromVisual(this);
            return source==null ? Matrix.Identity : source.CompositionTarget.TransformFromDevice;
        }
        Rect AreaAt(System.Drawing.Point pixel) {
            var r=Forms.Screen.FromPoint(pixel).WorkingArea;
            Rect a=new Rect(r.Left,r.Top,r.Width,r.Height);
            a.Transform(DeviceToDip());
            return a;
        }
        Rect WorkArea() {
            if(PresentationSource.FromVisual(this)==null)return SystemParameters.WorkArea;
            var m=DeviceToDip();m.Invert();
            Point p=m.Transform(new Point(Left+W/2,Top+32));
            return AreaAt(new System.Drawing.Point((int)p.X,(int)p.Y));
        }
        Point Pointer() {
            var p=Forms.Cursor.Position;
            return DeviceToDip().Transform(new Point(p.X,p.Y));
        }
        bool Hovering(Point p) {
            // A page sliding underneath a stationary pointer is not a hover.
            if(!AllowHover(restingPointer,p))return false;
            restingPointer=null;
            return p.X>=Left-1 && p.X<=Left+W+1 && p.Y>=Top-1 && p.Y<=Top+ActualHeight+1;
        }
        internal static Point Fit(Rect area,double w,double h,Point pos,Edge side) {
            double x=side==Edge.Right?area.Right-w:Math.Min(pos.X,area.Right-w);
            double y=side==Edge.Top?area.Top:Math.Min(pos.Y,area.Bottom-h);
            return new Point(Math.Max(area.Left,x),Math.Max(area.Top,y));
        }
        internal static Edge DropEdge(Rect area,double w,Point pos,Vector motion) {
            bool top=pos.Y<=area.Top+SnapRange;
            bool right=pos.X+w>=area.Right-SnapRange;
            if(top && right)return Math.Abs(motion.X)>Math.Abs(motion.Y)?Edge.Right:Edge.Top;
            return top?Edge.Top:right?Edge.Right:Edge.None;
        }
        internal static bool AllowHover(Point? dropped,Point cursor) {
            return !dropped.HasValue || (dropped.Value-cursor).Length>2;
        }
        void Position(Rect area,Point desired,Edge dock) {
            var p=Fit(area,W,Math.Max(68,ActualHeight),desired,dock);
            if(Math.Abs(Left-p.X)>.01)Left=p.X;
            if(Math.Abs(Top-p.Y)>.01)Top=p.Y;
        }
        public void Clamp() {
            if(!dragging)Position(WorkArea(),new Point(Left,Top),edge);
        }
        void StartDrag() {
            if(folded||dragging)return;
            StopSlide();
            dragStart=Pointer();
            grab=new Point(dragStart.X-Left,dragStart.Y-Top);
            moved=false;
            dragging=Mouse.Capture(this,CaptureMode.Element);
        }
        void UpdateDrag() {
            Point now=Pointer();
            if(!moved && (now-dragStart).Length<4)return;
            moved=true;
            dragArea=AreaAt(Forms.Cursor.Position);
            Position(dragArea,new Point(now.X-grab.X,now.Y-grab.Y),Edge.None);
        }
        void EndDrag() {
            dragging=false;
            if(IsMouseCaptured)ReleaseMouseCapture();
            if(!moved)return;
            SetEdge(DropEdge(dragArea,W,new Point(Left,Top),Pointer()-dragStart));
            Position(dragArea,new Point(Left,Top),edge);
            SavePrefs();
            if(edge!=Edge.None && scene=="home"){
                dropPoint=Pointer();
                Fold();
            }
        }
        void KeepOpen(int ms) {
            if(edge==Edge.None||folded||!IsVisible)return;
            var until=DateTime.UtcNow.AddMilliseconds(ms);
            if(until>keepUntil)keepUntil=until;
            if(!foldClock.IsEnabled)foldClock.Start();
        }
        void StopSlide() {
            animationId++;
            slide.BeginAnimation(TranslateTransform.XProperty,null);
            slide.BeginAnimation(TranslateTransform.YProperty,null);
            slide.X=slide.Y=0;
        }
        void MovePage(bool hide) {
            bool right=edge==Edge.Right;
            double end=right?W+2:-(Math.Max(ActualHeight,root.ActualHeight)+2);
            var property=right?TranslateTransform.XProperty:TranslateTransform.YProperty;
            double from=folded && root.Visibility==Visibility.Hidden?end:(double)slide.GetValue(property);
            StopSlide();
            int token=animationId;
            root.Visibility=Visibility.Visible;
            root.IsHitTestVisible=!hide;
            folded=hide;
            tab.Visibility=hide?Visibility.Visible:Visibility.Collapsed;
            if(!Motion) {
                root.Visibility=hide?Visibility.Hidden:Visibility.Visible;
                return;
            }
            var anim=Ease(from,hide?end:0,hide?240:205);
            anim.Completed+=(s,e)=>{
                if(token!=animationId)return;
                if(hide)root.Visibility=Visibility.Hidden;
                StopSlide();
            };
            slide.BeginAnimation(property,anim);
        }
        void Fold() {
            if(edge==Edge.None||scene!="home"||dragging||folded)return;
            foldClock.Stop();hoverClock.Stop();
            if(IsKeyboardFocusWithin)Keyboard.ClearFocus();
            MovePage(true);
        }
        void Reveal(int grace) {
            dropPoint=null;restingPointer=null;
            hoverClock.Stop();
            if(folded)MovePage(false);
            KeepOpen(grace);
        }
        void RevealNotice() {
            // Reuse the hover timer. A burst extends one opening, and an
            // explicit hide to the tray never calls Show or Activate.
            if(!IsVisible || edge==Edge.None || dragging || scene!="home")return;
            if(!folded){KeepOpen(NoticeDelay);return;}
            viewport.UpdateLayout();
            var initial=Pointer();
            Reveal(NoticeDelay);
            restingPointer=initial;
        }
    }
}
