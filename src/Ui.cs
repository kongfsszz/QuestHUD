using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using System.Windows.Markup;
using System.Windows.Input;
using System.Linq;
using System.Collections.Generic;

namespace QuestHud
{
    internal partial class Hud : Window
    {
        const double W=364;
        const string red=Art.Red, dim=Art.Umber, moss=Art.Moss, light=Art.Ink;
        static SolidColorBrush B(string c) {return Art.B(c);}
        static readonly ControlTemplate ClickTemplate = (ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>
 <Border Background='{TemplateBinding Background}' CornerRadius='1' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'>
   <Grid>
    <Border Name='over' CornerRadius='1' Background='Transparent'/>
    <ContentPresenter Margin='{TemplateBinding Padding}' VerticalAlignment='Center' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'/>
   </Grid>
 </Border>
 <ControlTemplate.Triggers>
  <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='over' Property='Background' Value='#1F73411B'/></Trigger>
  <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='over' Property='BorderBrush' Value='#87281F'/><Setter TargetName='over' Property='BorderThickness' Value='1'/></Trigger>
  <Trigger Property='IsPressed' Value='True'><Setter TargetName='over' Property='Background' Value='#3F6A3011'/></Trigger>
  <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.5'/></Trigger>
 </ControlTemplate.Triggers>
</ControlTemplate>");
        static readonly Style ScrollStyle=(Style)XamlReader.Parse(@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ScrollBar'>
 <Setter Property='Width' Value='8'/><Setter Property='MinWidth' Value='0'/>
 <Setter Property='Template'><Setter.Value>
  <ControlTemplate TargetType='ScrollBar'>
   <Grid Background='#09000000'>
    <Track Name='PART_Track' IsDirectionReversed='True' Orientation='Vertical'>
     <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0'/></Track.DecreaseRepeatButton>
     <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='#99613D26' CornerRadius='2' Margin='2,0'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
     <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0'/></Track.IncreaseRepeatButton>
    </Track>
   </Grid>
  </ControlTemplate>
 </Setter.Value></Setter>
</Style>");

        static TextBlock T(string text,double size=14,string color=light,bool bold=false) {
            return new TextBlock{Text=text,FontFamily=new FontFamily("Noto Serif SC, STZhongsong, SimSun, Georgia"),
                FontWeight=bold?FontWeights.Bold:FontWeights.Normal,FontSize=size,Foreground=B(color),
                TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
        }
        static TEl Place<TEl>(TEl elem,double x=0,double y=0,double r=0,double b=0) where TEl:FrameworkElement {
            elem.Margin=new Thickness(x,y,r,b); return elem;
        }
        static Grid Row(params double[] widths) {
            var grid=new Grid();
            foreach(double w in widths)grid.ColumnDefinitions.Add(new ColumnDefinition{Width=w<0?new GridLength(1,GridUnitType.Star):(w==0?GridLength.Auto:new GridLength(w))});
            return grid;
        }
        static TEl Add<TEl>(Panel grid,TEl e,int col=0) where TEl:FrameworkElement {
            if(col!=0)Grid.SetColumn(e,col);grid.Children.Add(e);return e;
        }
        static StackPanel Line(params FrameworkElement[] items) {
            var s=new StackPanel{Orientation=Orientation.Horizontal, VerticalAlignment=VerticalAlignment.Center, HorizontalAlignment=HorizontalAlignment.Center};
            foreach(var e in items)s.Children.Add(e);return s;
        }
        static Button Btn(FrameworkElement body,string label,Action onClick,double height=32,Brush bg=null) {
            var b=new Button{Content=body,Background=bg??Brushes.Transparent,BorderThickness=new Thickness(0),
                HorizontalContentAlignment=HorizontalAlignment.Stretch, VerticalContentAlignment=VerticalAlignment.Center, Template=ClickTemplate,
                Cursor=Cursors.Hand,Padding=new Thickness(0),FocusVisualStyle=null, MinHeight=height};
            AutomationProperties.SetName(b,label);
            ToolTipService.SetInitialShowDelay(b,520); b.ToolTip=label;
            b.Click+=(s,e)=>{e.Handled=true; onClick();}; return b;
        }
        static Button Tool(string name,string label,Action click,string color=dim,double size=17) {
            return Btn(Art.Icon(name,size,color),label,click);
        }
        static Button Command(string text,string icon,Action click,string color=red,bool primary=false) {
            var inner=Line(Art.Icon(icon,16,primary?Art.Paper:color,2),Place(T(text,14,primary?Art.Paper:color,primary),6));
            var b=Btn(inner,text,click,34,primary?(Brush)Art.Fade("#792B1F","#5C2016"):null);
            return b;
        }
        static Border Rule(string color="#835B3620") {return new Border{Background=B(color),Height=1,VerticalAlignment=VerticalAlignment.Center};}
        static ScrollViewer Scroller(FrameworkElement item, double max) {
            return new ScrollViewer {Content=item,MaxHeight=max,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
               HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled, CanContentScroll=false, PanningMode=PanningMode.VerticalOnly,
               Focusable=false, IsTabStop=false};
        }
        static TextBlock Count(Quest q,double size=14) {
            int n=q.Steps.Count(s=>s.Done);
            var t=T(n+" / "+q.Steps.Count,size,n==q.Steps.Count?moss:dim);
            t.FontFamily=new FontFamily("Georgia");
            t.HorizontalAlignment=HorizontalAlignment.Center;return t;
        }
        IEnumerable<Quest> Entries() {
            // Preserve insertion order across progress updates, newest entry at top.
            return board.Quests.AsEnumerable().Reverse();
        }
        Grid Header() {
            var q=Entries().FirstOrDefault(t=>t.Steps.Any(s=>!s.Done))??Entries().FirstOrDefault();
            var row=Row(compact?63:83,-1,32,32,32,12);
            row.Background=Brushes.Transparent;
            row.Height=compact?68:94;
            var labels=Add(row,new StackPanel{VerticalAlignment=VerticalAlignment.Center},1);
            if(compact && q!=null) {
                var next=q.Steps.FirstOrDefault(s=>!s.Done);
                var header=Add(labels,Row(-1,49));
                Add(header,T(q.Title,13,dim));Add(header,Count(q,12),1);
                var step=Add(labels,Place(T(next!=null ? next.Title : "任务完成",16,next!=null?red:moss,true),0,2,4));
                step.ToolTip=step.Text;
            } else {
                var title=Add(labels,Place(T("任务日志",compact?18:23.5,Art.Dark,true),0,0,0,11));
                title.FontFamily=new FontFamily("Source Han Serif SC, Noto Serif SC, STZhongsong, SimSun");
            }
            bool home=scene=="home";
            var controls=Add(row,Row(32,32,32),2);Grid.SetColumnSpan(controls,3);
            controls.VerticalAlignment=compact?VerticalAlignment.Center:VerticalAlignment.Top;
            controls.Margin=new Thickness(0,compact?0:4,0,0);
            Add(controls,Tool(Topmost?"pinned":"pin",Topmost?"取消置顶":"置顶",TogglePin,Topmost?red:dim,16));
            if(home)Add(controls,Tool(compact?"big":"small",compact?"展开任务":"精简显示",()=>{compact=!compact;Draw();SavePrefs();},light),1);
            else Add(controls,Tool("back","返回任务",Home,light),1);
            Add(controls,Tool("close","隐藏到系统托盘",HideToTray,light,16),2);
            row.MouseLeftButtonDown+=(s,e)=>{
                if(e.Handled)return;
                if(e.ClickCount==2 && home) {compact=!compact;Draw();SavePrefs();}
                else if(e.LeftButton==MouseButtonState.Pressed) {StartDrag(); e.Handled=true;}
            };
            return row;
        }
        FrameworkElement Gauge(Quest q, bool celebrate) {
            int n=q.Steps.Count,i=0,done=q.Steps.Count(s=>s.Done);
            var g=new UniformGridEx(n);
            foreach(var step in q.Steps) {
                var mark=new Border { Height=3, Margin=new Thickness(0,0,++i<n?(n<18?3:1):0,0),
                    Background=i<=done?(Brush)Art.Fade(done==n?"#3D4726":"#752219",done==n?"#59642B":"#993E28"):B("#45673E1D") };
                g.Children.Add(mark);
                if(celebrate && i==done) Expand(mark);
            }
            return g;
        }
        sealed class UniformGridEx : System.Windows.Controls.Primitives.UniformGrid {
            public UniformGridEx(int cols){Rows=1;Columns=cols;}
        }
        Button StepButton(Quest q,Step step,Step next,bool detail) {
            bool active=next==step;
            var row=Row(39,-1,active&&detail?70:11);
            if(step.Done)Add(row,CheckMark(26,Advanced(q,step)));
            else Add(row,new Marker(active));
            var ink=Add(row,new Grid{HorizontalAlignment=HorizontalAlignment.Left},1);
            var text=Add(ink,Place(T(step.Title,16,step.Done?"#68513A":active?red:light,active),2,6,3,6));
            text.TextWrapping=TextWrapping.Wrap;
            if(step.Done) {
                var slash=Add(ink,new Border{Height=1.35,Background=Art.Fade("#C2482A16","#A0883626"),
                    VerticalAlignment=VerticalAlignment.Center,RenderTransform=new RotateTransform(-1.6),RenderTransformOrigin=new Point(.5,.5)});
                text.SizeChanged+=(o,e)=>{
                    if(text.ActualHeight>32){slash.Visibility=Visibility.Collapsed;text.TextDecorations=TextDecorations.Strikethrough;}
                };
                if(Advanced(q,step)) {
                    var wipe=Add(ink,new Grid());
                    ink.Children.Remove(slash);Add(wipe,slash);Expand(wipe);
                }
            }
            if(active&&detail) Add(row,Line(T("进行中",12.5,red,true)),2);
            return Btn(row,(step.Done?"撤销完成 · ":"完成 · ")+step.Title,()=>Check(q,step),39,
                active ? Art.Fade("#26A34820","#068A401C") : null);
        }
        void MiniRows(IEnumerable<Quest> remaining) {
            var rows=new StackPanel();
            foreach(var q in remaining) {
                var next=q.Steps.First(s=>!s.Done);
                Add(rows,Place(Rule("#66563319"),1,0,1,4));
                var r=Add(rows,Row(33,-1,52));
                Add(r,new Marker(true));
                var names=Add(r,new StackPanel(),1);
                var title=Add(names,T(q.Title,12.5,dim));title.ToolTip=q.Title;
                var step=Add(names,T(next.Title,15,red,true));step.ToolTip=next.Title;
                Add(r,Count(q,13),2);
                Add(rows,Place(Gauge(q,Advanced(q)),2,5,2,6));
            }
            listView=Add(body,Place(Scroller(rows,305),18,1,18,11));
            listView.ScrollToVerticalOffset(scrollPosition);
        }
        void Tasks() {
            if(board.Quests.Count==0) {
                Add(body,Place(T("暂时没有任务",17,red,true),24,24));
                Add(body,Place(T("新建一个大目标，或在 Codex 里交代任务。",14,dim),24,10,0,27));
            } else {
                var list=new StackPanel();
                foreach(var quest in Entries()) {
                    if(list.Children.Count!=0)Add(list,Place(Rule("#815A331B"),24,6,24,0));
                    Add(list,Entry(quest));
                }
                double max=Math.Min(505,Math.Max(130,SystemParameters.WorkArea.Height-190));
                listView=Add(body,Scroller(list,max));
                listView.ScrollToVerticalOffset(scrollPosition);
            }
            Footer();
        }
        StackPanel Entry(Quest q) {
            var main=new StackPanel();
            bool open=IsOpen(q);
            var next=q.Steps.FirstOrDefault(s=>!s.Done);
            bool all=next==null;
            var top=Add(main,Place(Row(27,-1,30),19,all&&!open?7:11,21,0));
            if(all)Add(top,Btn(CheckMark(22,Advanced(q)),"关闭已完成任务 · "+q.Title,()=>DismissQuest(q),33));
            else Add(top,Art.Icon("shield",21,red));
            var title=Row(-1,52,22);
            var label=Add(title,Place(T(q.Title,18,all?moss:Art.Dark,true),4,3,2,3));
            // Reserve enough width for both counters even when the scroll bar is visible.
            label.TextWrapping=TextWrapping.NoWrap;
            for(double size=18;size>=15;size-=.5) {
                label.FontSize=size;label.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
                if(label.DesiredSize.Width<=W-19-21-30-27-52-22-8)break;
                if(size==15)label.FontSize=17;
            }
            label.LineHeight=25;label.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
            label.MaxHeight=50;label.TextWrapping=TextWrapping.Wrap;label.ToolTip=q.Title;
            Add(title,Count(q,15),1);
            Add(title,Art.Icon(open?"small":"big",14,dim),2);
            Add(top,Btn(title,(open?"收起步骤 · ":"展开步骤 · ")+q.Title,()=>ToggleDetails(q),33),1);
            Add(top,Tool("quill","编辑 · "+q.Title,()=>Edit(q),dim,20),2);
            if(all&&!open) {main.Margin=new Thickness(0,0,0,3);return main;}
            Add(main,Place(Gauge(q,Advanced(q)),25,6,25,7));
            if(!open) {
                Add(main,Place(StepButton(q,next,next,false),21,0,21,1));
            } else {
                var steps=new StackPanel();
                Button focus=null;
                foreach(var s in q.Steps) {
                    var btn=Add(steps,StepButton(q,s,next,true));
                    if(s==next)focus=btn;
                }
                var scroll=Add(main,Place(Scroller(steps,235),21,0,21,3));
                if(focus!=null) {
                    // Only scroll this quest, never move a neighbouring entry.
                    scroll.Loaded+=(s,e)=>{
                        double y=focus.TranslatePoint(new Point(0,0),steps).Y;
                        if(y+focus.ActualHeight>scroll.ViewportHeight)
                            scroll.ScrollToVerticalOffset(Math.Max(0,y-45));
                    };
                }
                scroll.PreviewMouseWheel+=(s,e)=>{
                    if(listView==null)return;
                    if((e.Delta>0 && scroll.VerticalOffset<=0) ||
                       (e.Delta<0 && scroll.VerticalOffset>=scroll.ScrollableHeight)) {
                        listView.ScrollToVerticalOffset(listView.VerticalOffset-e.Delta*.55);
                        e.Handled=true;
                    }
                };
                var jump=Store.ValidThreadId(q.ThreadId)!=null;
                var nav=Command(jump?"回到 Codex 对话":"关联 Codex 对话",jump?"back":"link",
                    ()=>{if(jump)OpenSource(q);else LinkSource(q);},jump?red:dim);
                nav.HorizontalAlignment=HorizontalAlignment.Left;
                nav.Padding=new Thickness(9,0,9,0);
                Add(main,Place(nav,23,0,18,2));
            }
            return main;
        }
        void Footer() {
            Add(body,Place(Rule(),23,12,23));
            var r=Add(body,Place(Row(-1,5,39,38),24,11,21,21));
            var newBtn=Command("新建任务","plus",()=>Edit(null),red,true);
            newBtn.BorderThickness=new Thickness(1);newBtn.BorderBrush=B("#AF462417");
            Add(r,newBtn);
            Add(r,Tool("archive","查看已关闭任务",ClosedList,dim,20),2);
            Add(r,Tool("options","透明度与 Codex 联动",Settings,dim,20),3);
        }
    }
}
