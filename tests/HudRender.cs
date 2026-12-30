using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Collections.Generic;
using System.Windows.Threading;
using System.Windows.Automation;

namespace QuestHud
{
    internal partial class Hud
    {
        static void Assert(bool condition,string label) {
            if(!condition)throw new Exception(label);
            Console.WriteLine("PASS "+label);
        }
        static byte[] Encode(Visual v,double w,double h,double scale) {
            var bmp=new RenderTargetBitmap((int)Math.Ceiling(w*scale),(int)Math.Ceiling(h*scale),96*scale,96*scale,PixelFormats.Pbgra32);
            bmp.Render(v);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using(var ms=new MemoryStream()){ encoder.Save(ms);return ms.ToArray(); }
        }
        static void IconFile(string target) {
            var d=new DrawingVisual();
            using(var dc=d.RenderOpen()){
                Art.Book(dc,32,32,64);
            }
            using(var stream=File.Create(target))
            using(var writer=new BinaryWriter(stream)) {
                int[] sizes={16,24,32,48,64,128,256};
                writer.Write((short)0);writer.Write((short)1);writer.Write((short)sizes.Length);
                int start=6+sizes.Length*16;
                var images=sizes.Select(size=>Encode(d,64,64,size/64.0)).ToArray();
                for(int i=0;i<sizes.Length;i++) {
                    writer.Write((byte)sizes[i]);writer.Write((byte)sizes[i]);writer.Write((short)0);
                    writer.Write((short)1);writer.Write((short)32);writer.Write(images[i].Length);
                    writer.Write(start);start+=images[i].Length;
                }
                foreach(var bytes in images)writer.Write(bytes);
            }
        }
        static string dest;
        void Shot(string name) {
            viewport.Measure(new Size(W,Double.PositiveInfinity));viewport.Arrange(new Rect(viewport.DesiredSize));viewport.UpdateLayout();
            var bytes=Encode(viewport,W,viewport.ActualHeight,1.5);
            File.WriteAllBytes(Path.Combine(dest,name+".png"),bytes);
            Console.WriteLine(name+" "+W+" x "+root.ActualHeight);
        }
        Quest Current(){return board.DisplayOrder().FirstOrDefault();}
        static void Pump(int ms) {
            var temporary=new DispatcherFrame();
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};
            timer.Tick+=(s,e)=>{timer.Stop();temporary.Continue=false;};
            timer.Start();Dispatcher.PushFrame(temporary);
        }
        Button FindButton(DependencyObject parent,string label) {
            var b=parent as Button;
            if(b!=null && AutomationProperties.GetName(b)==label)return b;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
                var hit=FindButton(VisualTreeHelper.GetChild(parent,i),label);
                if(hit!=null)return hit;
            }
            return null;
        }
        void TestEdges(){
            var a=new Rect(0,0,1600,900);
            Assert(DropEdge(a,W,new Point(430,6),new Vector(20,-200))==Edge.Top,"dock at top");
            Assert(DropEdge(a,W,new Point(1233,270),new Vector(120,5))==Edge.Right,"dock at right");
            Assert(DropEdge(a,W,new Point(1236,0),new Vector(150,-40))==Edge.Right &&
                DropEdge(a,W,new Point(1236,0),new Vector(20,-140))==Edge.Top,"top right corner follows direction");
            Assert(DropEdge(a,W,new Point(1100,45),new Vector(-145,25))==Edge.None,"drag away detaches");
            var release=new Point(800,6);
            Assert(!AllowHover(release,release) && !AllowHover(release,new Point(801,6))
                && AllowHover(null,release) && AllowHover(release,new Point(850,6)),"drop over tab waits for a fresh hover");
            Assert(Fit(new Rect(-1600,0,1600,900),W,400,new Point(-1200,800),Edge.Right)==new Point(-W,500),"offset monitor");
            foreach(Edge side in new[]{Edge.Top,Edge.Right}){
                SetEdge(side);Fold();Pump(370);Shot(side+"-tab");
                Assert(folded && !root.IsHitTestVisible && root.Visibility==Visibility.Hidden &&
                    tab.Visibility==Visibility.Visible && tab.ActualWidth>0,side+" folds to handle");
                Draw();Shot(side+"-updated");
                Assert(folded && root.Visibility==Visibility.Hidden,"stay folded on refresh");
                Reveal(300);Pump(310);
                Assert(!folded && root.Visibility==Visibility.Visible && root.IsHitTestVisible &&
                    tab.Visibility==Visibility.Collapsed && slide.X==0 && slide.Y==0,side+" unfolds");
                Fold();Reveal(20);Pump(320);
                Assert(root.Visibility==Visibility.Visible,"cancel interrupted animation");
            }
            Settings();Fold();Assert(!folded,"settings do not fold");Home();SetEdge(Edge.None);
        }
        IEnumerable<string> Labels(DependencyObject v) {
            var t=v as TextBlock;
            if(t!=null)yield return t.Text;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(v);i++)
                foreach(var val in Labels(VisualTreeHelper.GetChild(v,i)))yield return val;
        }
        void Test() {
            Assert(!ShowInTaskbar,"no taskbar button");
            Assert(board.Quests.Count==0,"empty first run");
            Shot("empty");
            board=Store.Update(b=>b.Quests.AddRange(new[]{
                new Quest{Id="paper",Title="完成论文初稿",Steps={
                    new Step{Id="data",Title="整理实验数据",Done=true}, new Step{Id="figures",Title="绘制对比图",Done=true},
                    new Step{Id="analysis",Title="撰写结果分析"}, new Step{Id="refs",Title="检查参考文献"}}},
                new Quest{Id="meeting",Title="准备组会汇报",Steps={
                    new Step{Id="data",Title="列出汇报提纲",Done=true},new Step{Id="slides",Title="制作汇报幻灯片"},new Step{Id="rehearsal",Title="计时演练"}}},
                new Quest{Id="library",Title="整理文献库",Steps={new Step{Id="data",Title="导入新文献"},new Step{Id="tags",Title="补充分类标签"}}}
            }));
            Draw();
            Shot("board");
            TestEdges();Shot("after-docking");
            Assert(board.Quests.All(q=>Labels(body).Contains(q.Steps.First(t=>!t.Done).Title)), "every current step visible");
            ToggleDetails(board.Quests[0]);ToggleDetails(board.Quests[1]);
            Shot("expanded");
            Assert(IsOpen(board.Quests[0]) && IsOpen(board.Quests[1]) && !IsOpen(board.Quests[2]),"independent expansion");
            Store.Update(b=>{
                b.Quests[0].Steps[2].Done=true;
                b.Quests[1].Steps[1].Done=true;
                b.Quests[2].Steps[0].Done=true;
            });
            readTime=DateTime.MinValue;Refresh();Shot("simultaneous");
            Assert(board.DisplayOrder().Select(q=>q.Id).SequenceEqual(new[]{"library","meeting","paper"}),"stable order");
            Assert(board.Quests.All(q=>Labels(body).Contains(q.Steps.First(t=>!t.Done).Title)),"parallel progress");
            Assert(IsOpen(board.Quests[0])&&IsOpen(board.Quests[1]),"preserve open entries");
            ToggleDetails(board.Quests[0]);ToggleDetails(board.Quests[1]);
            compact=true;Draw();Shot("compact");
            Assert(board.Quests.All(q=>Labels(root).Contains(q.Steps.First(t=>!t.Done).Title)),"parallel compact mode");
            compact=false;Draw();
            var prev=Current().Title;
            Current().Title="Demo 第三章 C 节文字精校"; Draw();Shot("mixed-title");
            Current().Title="对照数据检查报告末尾各部分的图题与单位";Draw();Shot("two-lines");
            Current().Title=prev;Draw();
            compact=false; Settings();Shot("settings");Home();
            Edit(null);titleInput.Text="整理实验数据";
            linesInput.Text="核查单位\r\n更新表格\r\n导出对比图";Shot("create");SaveEdit();
            var created=Current();Assert(created.Steps.Count==3 && Store.Read().Quests.Count==4,"editor create");
            Check(created,created.Steps[0]);Assert(Current().Steps.First().Done,"step toggle");
            Check(Current(),Current().Steps[0]); Assert(!Current().Steps.First().Done,"undo");
            Edit(Current());
            Store.Update(b=>b.Quests.Last().Steps[1].Done=true);
            linesInput.Text="核查单位\r\n更正表格\r\n导出对比图";SaveEdit();
            Assert(Current().Steps[1].Done && Current().Steps[1].Id==created.Steps[1].Id,"preserve concurrent completion");
            Check(Current(),Current().Steps[0]);Check(Current(),Current().Steps[2]);
            var done=board.Quests.Single(item=>item.Id==created.Id);
            Assert(done.Steps.All(s=>s.Done) && fx.Children.Count>0,"completion");
            Assert(board.DisplayOrder().Select(item=>item.Id).SequenceEqual(new[]{"library","meeting","paper",done.Id}),
                "unfinished goals precede the newest completed goal");
            Check(done,done.Steps[2]);
            Assert(Current().Id==created.Id && !Current().Steps[2].Done,"undo returns goal to active group");
            Check(Current(),Current().Steps[2]);
            done=board.DisplayOrder().Last();
            Draw();
            var v=Add(fx,Reward(done,true));Canvas.SetTop(v,107);Shot("completed");Home();
            Assert(Store.Read().Quests.Count==4 && done.Id==created.Id && done.Steps[2].Done,"completion saved");
            Draw();Shot("finished-row");
            var dismiss=FindButton(root,"关闭已完成任务 · "+done.Title);
            Assert(dismiss!=null && FindButton(root,"关闭已完成任务 · 整理文献库")==null,"only completed goals have a close cross");
            dismiss.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(Store.Read().Quests.Count==3 && Store.ReadClosed().Quests.Single().Id==done.Id,"cross archives the correct goal");
            ClosedList();Shot("closed");
            FindButton(root,"恢复").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var restored=board.DisplayOrder().Last();
            Assert(restored.Id==done.Id && Store.ReadClosed().Quests.Count==0 && IsOpen(restored),"restored goal stays completed and expanded");
            Draw();Shot("unbound");
            FindButton(root,"关联 Codex 对话").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Shot("link");
            Assert(scene=="link","link action below steps");
            Home();
            var id=Guid.NewGuid().ToString("D");
            Assert(ParseLink("codex://threads/"+id+"?view=review")==id && ParseLink(id)==id &&
                ParseLink("https://example.com/"+id)==null && ParseLink(id+"/extra")==null,"only valid Codex thread IDs");
            board=Store.Update(b=>b.Quests.Last().ThreadId=id);
            Draw();Shot("linked");
            Assert(FindButton(root,"回到 Codex 对话")!=null,"source action under expanded steps");
            Store.Update(b=>b.Quests.Add(new Quest{Id="client",Title="来自测试",Steps={new Step{Id="c",Title="检查"}}}));
            readTime=DateTime.MinValue;Refresh();Assert(Current().Id=="client","receive external task");
            Store.Update(b=>b.Quests.Last().Steps[0].Done=true);
            readTime=DateTime.MinValue;Refresh();
            Assert(board.DisplayOrder().Select(item=>item.Id).SequenceEqual(new[]{"library","meeting","paper","client",done.Id})
                && fx.Children.Count>0,"external completion keeps newest first within groups");
            Store.Update(b=>b.Quests.Last().Steps.Add(new Step{Id="next",Title="再次检查"}));
            readTime=DateTime.MinValue;Refresh();
            Assert(Current().Id=="client" && !Current().Steps.Last().Done,"appended work returns to active group");
            Store.Update(b=>b.Quests.Clear());
            readTime=DateTime.MinValue;Refresh();Assert(Current()==null,"empty board");
            Edit(null);titleInput.Text=new string('长',80);
            linesInput.Text=string.Join("\r\n",Enumerable.Repeat(new string('文',80),50));SaveEdit();
            Shot("long"); Assert(Current().Steps.Count==50&&root.ActualHeight<=SystemParameters.WorkArea.Height,"50 long steps");
        }
        void ApplyExternal(Action<Board> change) {
            Store.Update(change);
            readTime=DateTime.MinValue;
            Refresh();
        }
        void TestNotices() {
            // Run the window lifecycle and dispatcher on a private board, without
            // showing test data on the desktop or taking focus from another app.
            Topmost=false;Opacity=0;ShowActivated=false;
            Show();Pump(150);
            Assert(IsVisible&&!IsActive && !ShowInTaskbar,"native window never focused");
            SetEdge(Edge.Top);Clamp();Fold();Pump(320);
            ApplyExternal(b=>b.Quests.Add(new Quest{Id="report",Title="汇总本周实验结果",Steps={
                new Step{Id="a",Title="整理数据"},new Step{Id="b",Title="导出图表"}}}));
            Pump(420);Shot("notice-new");
            Assert(ExpandedOnDesktop && !IsActive && root.Visibility==Visibility.Visible &&
                Labels(fx).Any(t=>t.Contains("新任务")&&t.Contains("汇总")),"top opens with new task title");
            var first=keepUntil;
            Assert(first>DateTime.UtcNow.AddMilliseconds(1800),"enough dwell for the banner");
            var start=new Point(Left+45,Top+40);
            restingPointer=start;
            Assert(!Hovering(start) && Hovering(new Point(start.X+6,start.Y)),"distinguish resting cursor from deliberate hover");
            ApplyExternal(b=>b.Quests[0].Steps[0].Done=true);
            Pump(320);Shot("notice-progress");
            Assert(keepUntil>first && fx.Children.Count==1 && !IsActive,"new progress extends a single opening");
            restingPointer=Pointer();
            Pump(3230);
            Assert(folded && tab.Visibility==Visibility.Visible,"timer automatically refolds");
            ApplyExternal(b=>b.Quests[0].Title="实验报告终稿");
            Assert(folded && fx.Children.Count==0,"rename does not wake");
            ApplyExternal(b=>b.Quests[0].Steps[0].Done=false);
            Assert(folded,"undo does not wake");
            SetEdge(Edge.Right);Clamp();
            ApplyExternal(b=>b.Quests[0].Steps.ForEach(t=>t.Done=true));
            Pump(500);Shot("notice-done");
            Assert(!folded&&!IsActive && Labels(fx).Contains("任务完成"),"right opens on completion without stealing focus");
            Fold();Pump(80);
            ApplyExternal(b=>b.Quests[0].Steps.Add(new Step{Id="c",Title="核对单位"}));
            Pump(350);Shot("notice-added-step");
            Assert(!folded && tab.Visibility==Visibility.Collapsed && Labels(fx).Any(t=>t.Contains("核对单位")),"append reverses in-flight fold");
            Fold();Pump(330);
            ApplyExternal(b=>{
                b.Quests[0].Steps.Last().Done=true;
                b.Quests.Add(new Quest{Id="talk",Title="准备组会",Steps={new Step{Id="a",Title="列出演示提纲"}}});
            });
            Pump(320);Shot("notice-batch");
            Assert(!folded && fx.Children.Count==1 && Labels(fx).Any(t=>t.Contains("新增")&&t.Contains("完成")),"batch reports both added and finished");
            compact=true;Draw();Pump(60);Fold();Pump(300);
            ApplyExternal(b=>b.Quests.Last().Steps[0].Done=true);
            Pump(380);Shot("notice-compact");
            Assert(!folded && compact && Labels(fx).Any(t=>t.Contains("完成")),"compact mode stays compact");
            Fold();Pump(300);
            ApplyExternal(b=>b.Quests.Add(new Quest{Id="quick",Title="生成目录",Steps={new Step{Id="a",Title="导出",Done=true}}}));
            Assert(!folded,"add and finish within one poll");
            SetEdge(Edge.None);Draw();ApplyExternal(b=>b.Quests[0].Steps.Add(new Step{Id="d",Title="附录"}));
            Assert(!folded&&!foldClock.IsEnabled,"floating mode stays open");
            SetEdge(Edge.Top);Fold();Pump(320);HideToTray();
            ApplyExternal(b=>b.Quests[0].Steps.Last().Done=true);
            Assert(!IsVisible && folded && !foldClock.IsEnabled && !IsActive,"tray stays hidden while receiving progress");
            Close();
        }
        [STAThread]
        public static int Main(string[] args) {
            try {
                var app=new Application();
                dest=Path.GetFullPath("build");
                string folder=Path.Combine(dest,"ui-"+Guid.NewGuid().ToString("N"));
                Environment.SetEnvironmentVariable("QUESTHUD_DATA_DIR",folder);
                IconFile(Path.Combine(dest,"Quill.ico"));
                var window=new Hud();
                if(args.Contains("--notices"))window.TestNotices();else window.Test();
                return 0;
            } catch(Exception ex) {Console.Error.WriteLine(ex);return 1;}
        }
    }
}
