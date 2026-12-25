using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace QuestHud
{
    internal partial class Hud
    {
        static bool Motion {get{return SystemParameters.ClientAreaAnimation;}}
        static DoubleAnimation Ease(double start,double end,double ms) {
            return new DoubleAnimation(start,end,TimeSpan.FromMilliseconds(ms)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
        }
        static void Expand(FrameworkElement e) {
            if(!Motion)return;
            var s=new ScaleTransform(1,1);
            e.RenderTransform=s; s.BeginAnimation(ScaleTransform.ScaleXProperty,Ease(0,1,540));
        }
        const string CheckOnDark="#94E9A5";
        static FrameworkElement CheckMark(double size,bool write=false,string color="#146A38") {
            var mark=new InkCheck(size,color);
            if(!write || !Motion)return mark;
            var strokes=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
            strokes.KeyFrames.Add(new LinearDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.Zero)));
            strokes.KeyFrames.Add(new LinearDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(190))));
            // A short pen lift separates the two strokes.
            strokes.KeyFrames.Add(new LinearDoubleKeyFrame(1,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(245))));
            strokes.KeyFrames.Add(new LinearDoubleKeyFrame(2,KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(450))));
            mark.BeginAnimation(InkCheck.StrokesProperty,strokes);
            return mark;
        }
        void Temporary(FrameworkElement el,double x,double y,int ms) {
            Canvas.SetLeft(el,x); Canvas.SetTop(el,y);Add(fx,el);
            if(Motion) {
                var slide=new TranslateTransform();el.RenderTransform=slide;
                slide.BeginAnimation(TranslateTransform.YProperty,Ease(9,0,310));
            }
            var hide=Ease(1,0,Motion?450:1);hide.BeginTime=TimeSpan.FromMilliseconds(ms);
            hide.Completed+=(s,e)=>fx.Children.Remove(el);
            el.BeginAnimation(UIElement.OpacityProperty,hide);
        }
        void Toast(string text,bool completed=false,int hold=1280) {
            var txt=T(text,compact?13:14,Art.Paper,true);
            txt.MaxWidth=compact?(completed?150:174):262;
            if(compact){
                txt.TextWrapping=TextWrapping.Wrap;txt.LineHeight=19;txt.MaxHeight=38;
                txt.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
            }
            var b=new Border{Background=B("#4E2C19"),BorderBrush=B("#CDB78448"),BorderThickness=new Thickness(1),
                Padding=compact?new Thickness(6,1,6,1):new Thickness(14,4,14,4),
                Child=completed?Line(CheckMark(18,true,CheckOnDark),Place(txt,7)):(FrameworkElement)txt};
            // In compact mode, cover only the two text lines. Leave the pin,
            // expand and hide controls available while the notice is shown.
            if(compact){b.Width=196;b.Height=47;}
            b.Measure(new Size(W,58));
            Temporary(b,compact?60:(W-b.DesiredSize.Width)/2,compact?9:57,hold);
        }
        Grid Reward(Quest q,bool all) {
            double h=all?100:36;
            var g=new Grid{Width=W,Height=h};
            var band=Art.Shine("#002F170E","#FF382112");
            band.GradientStops.Add(new GradientStop(Art.C("#F6402114"),.085));
            band.GradientStops.Add(new GradientStop(Art.C("#F6402114"),.915));
            g.Background=band;
            foreach(var a in new[]{VerticalAlignment.Top,VerticalAlignment.Bottom})
                Add(g,new Border{Background=Art.Shine("#00F0C47A","#FFF1D396"),Height=1,VerticalAlignment=a,Margin=new Thickness(0,all?5:3,0,all?5:3)});
            if(all) {
                var center=Add(g,new StackPanel{VerticalAlignment=VerticalAlignment.Center});
                Add(center,T("任务完成",23,Art.Paper,true));
                var sub=Add(center,Place(T(q.Title,14.5,"#E7C990"),0,5));sub.MaxWidth=180;
                center.HorizontalAlignment=HorizontalAlignment.Center;center.Margin=new Thickness(73,0,0,0);
                var illustration=Add(g,new Image{Source=Art.Quill.Value,Width=75,Height=75,
                    HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(37,0,0,0),
                    RenderTransformOrigin=new Point(.5,.5)});
                RenderOptions.SetBitmapScalingMode(illustration,BitmapScalingMode.HighQuality);
            } else {
                var label=T(board.Quests.Count==1 && edge==Edge.None?"目标达成":q.Title,15,Art.Paper,true);
                label.MaxWidth=195;
                Add(g,Line(CheckMark(20,true,CheckOnDark),Place(label,9,0,16),
                    T(q.Steps.Count(s=>s.Done)+" / "+q.Steps.Count,14,"#E8CC99")));
            }
            return g;
        }
        void Celebrate(Quest q) {
            bool all=q.Steps.All(s=>s.Done);
            if(compact){Toast((all?"完成 · ":"")+q.Title+"  "+q.Steps.Count(s=>s.Done)+" / "+q.Steps.Count,true,1900);return;}
            var reward=Reward(q,all);
            Temporary(reward,0,all?107:56,all?1910:edge==Edge.None?950:1680);
            if(!Motion || !all)return;
            var drawing=(Image)reward.Children[reward.Children.Count-1];
            var ink=new LinearGradientBrush {StartPoint=new Point(0,1),EndPoint=new Point(.78,0)};
            var solid=new GradientStop(Colors.Black,-.28);
            var fadeEdge=new GradientStop(Colors.Transparent,0);
            ink.GradientStops.Add(solid);ink.GradientStops.Add(fadeEdge);
            drawing.OpacityMask=ink;
            solid.BeginAnimation(GradientStop.OffsetProperty,Ease(-.28,1.18,880));
            fadeEdge.BeginAnimation(GradientStop.OffsetProperty,Ease(0,1.46,880));
        }
    }
}
