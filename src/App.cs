using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using System.Web.Script.Serialization;

namespace QuestHud
{
    internal static class App
    {
        [STAThread]
        public static int Main() {
            // A second launch raises the running tracker instead of opening a second copy.
            bool first;
            using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\QuestHUD_Show_6879888a",out first)) {
                if(!first) { signal.Set();return 0; }
                try {
                    var app=new Application{ ShutdownMode=ShutdownMode.OnMainWindowClose };
                    var window=new Hud();
                    var poll=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(450)};
                    poll.Tick+=(o,e)=>{
                        if(signal.WaitOne(0))window.RestoreFromTray();
                        window.Refresh();
                    };
                    using(var tray=new Tray(window)) {
                        poll.Start();
                        try {return app.Run(window);}
                        finally {poll.Stop();}
                    }
                } catch(Exception ex) {
                    MessageBox.Show(ex.GetBaseException().Message,"任务追踪 · 无法启动",MessageBoxButton.OK,MessageBoxImage.Error);return 1;
                }
            }
        }
    }
    internal class Prefs
    {
        public bool Top {get;set;}
        public bool Compact {get;set;}
        public Dictionary<string,bool> Expanded {get;set;}
        public double Alpha {get;set;}
        public double? X {get;set;}
        public double? Y {get;set;}
        public string Dock {get;set;}
        public Prefs(){Top=true;Alpha=.88;}
    }

    internal partial class Hud : Window
    {
        readonly Grid root=new Grid{Width=W,ClipToBounds=true};
        readonly FrameArt frame=new FrameArt{IsHitTestVisible=false};
        readonly Grid headerBox=new Grid();
        readonly StackPanel body=new StackPanel();
        readonly Canvas fx=new Canvas{IsHitTestVisible=false,ClipToBounds=true};
        readonly string prefsFile=Path.Combine(Path.GetDirectoryName(Store.FilePath),"window.json");
        readonly ScrollViewer content;
        Dictionary<string,bool> expanded;
        readonly Dictionary<string,HashSet<string>> advances=new Dictionary<string,HashSet<string>>();
        ScrollViewer listView;
        double scrollPosition;
        string scene="home";
        Board board;
        bool compact;
        DateTime readTime;
        int failures;
        public Hud() {
            Title="任务日志 · QuestHUD";
            ShowInTaskbar=false;
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;
            Background=Brushes.Transparent; Width=W; SizeToContent=SizeToContent.Height;
            WindowStartupLocation=WindowStartupLocation.Manual;ShowActivated=false;
            Resources[typeof(ScrollBar)]=ScrollStyle;
            FontFamily=new FontFamily("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            RenderOptions.SetBitmapScalingMode(frame,BitmapScalingMode.HighQuality);
            Add(root,frame);
            var page=Add(root,new StackPanel());
            Add(page,headerBox);
            content=Add(page,Scroller(body,Math.Max(150,SystemParameters.WorkArea.Height-124)));
            Add(root,fx);
            var area=SystemParameters.WorkArea;
            var pref=new Prefs();
            try {
                if(File.Exists(prefsFile)) pref=new JavaScriptSerializer().Deserialize<Prefs>(File.ReadAllText(prefsFile))??new Prefs();
            } catch(Exception) { /* A damaged preference file must not block the task list. */ }
            frame.Alpha=Math.Max(.64,Math.Min(.99,pref.Alpha));
            Topmost=pref.Top; compact=pref.Compact;expanded=pref.Expanded??new Dictionary<string,bool>();
            Left=pref.X??(area.Right-W-24);Top=pref.Y??(area.Top+64);
            SetupDocking(pref);
            readTime=File.GetLastWriteTimeUtc(Store.FilePath);
            board=Store.Read();Draw();
            SizeChanged+=(s,e)=>Clamp();
            Closing+=(s,e)=>{ if(!IsDirty()||Discard())SavePrefs();else e.Cancel=true;};
            PreviewKeyDown+=(s,e)=>{
                if(folded)return;
                if(e.Key==Key.Escape) {
                    if(scene!="home")Home();
                    else {compact=!compact;Draw();SavePrefs();}
                    e.Handled=true;
                } else if(e.KeyboardDevice.Modifiers==ModifierKeys.Control) {
                    if(e.Key==Key.N && scene=="home") { compact=false; Edit(null);e.Handled=true;}
                    if(e.Key==Key.Enter && scene=="edit") {SaveEdit();e.Handled=true;}
                }
            };
        }
        void SavePrefs() {
            if(!IsLoaded)return;
            try {
                var prefs=new Prefs{Top=Topmost,Alpha=Math.Round(frame.Alpha,2),Compact=compact,Expanded=expanded,X=Left,Y=Top,Dock=edge.ToString()};
                File.WriteAllText(prefsFile,Store.Json(prefs),Store.Utf8);
            } catch(IOException){Toast("窗口偏好保存失败");}
              catch(UnauthorizedAccessException){Toast("设置目录不可写");}
        }
        bool IsOpen(Quest q) {
            bool open;
            if(expanded.TryGetValue(q.Id,out open))return open;
            return board.Quests.Count==1;
        }
        void ToggleDetails(Quest q) {
            expanded[q.Id]=!IsOpen(q);
            Draw();SavePrefs();
        }
        bool Advanced(Quest q,Step step=null) {
            HashSet<string> ids;
            return advances.TryGetValue(q.Id,out ids) && (step==null||ids.Contains(step.Id));
        }
        void Draw(bool reset=false) {
            if(scene=="home"&&!folded)KeepOpen(650);
            if(listView!=null)scrollPosition=listView.VerticalOffset;
            if(reset)scrollPosition=0;
            listView=null;
            fx.Children.Clear();body.Children.Clear();headerBox.Children.Clear();
            frame.Compact=compact;frame.InvalidateVisual();
            Add(headerBox,Header());
            content.ScrollToTop();
            if(compact) {
                var entries=board.DisplayOrder().ToList();
                var q=entries.FirstOrDefault();
                if(q!=null) {
                    var g=Gauge(q,Advanced(q));
                    g.Margin=new Thickness(18,0,18,9);
                    g.VerticalAlignment=VerticalAlignment.Bottom;
                    g.IsHitTestVisible=false;
                    Add(headerBox,g);
                    var remaining=entries.Skip(1).TakeWhile(item=>item.Steps.Any(s=>!s.Done)).ToList();
                    if(remaining.Count>0)MiniRows(remaining);
                }
            }
            else if(scene=="settings")Options();
            else if(scene=="edit")Form();
            else if(scene=="closed")ClosedPage();
            else if(scene=="link")LinkPage();
            else Tasks();
            advances.Clear();
        }
        void Home() {
            if(IsDirty() && !Discard())return;
            scene="home";Draw();SavePrefs();Refresh();
        }
        void Check(Quest q,Step step) {
            try {
                var updated=Store.Update(b=>{
                    var group=b.Quests.Find(t=>t.Id==q.Id);
                    var item=group==null?null:group.Steps.Find(s=>s.Id==step.Id);
                    if(item==null||item.Title!=step.Title)throw new InvalidOperationException("任务有变动，请重试");
                    item.Done=!step.Done;
                });
                ApplyBoard(updated);
            } catch(Exception ex){Toast(ex.Message);}
        }
        public void Refresh() {
            if(scene!="home" || dragging)return;
            try {
                DateTime stamp=File.GetLastWriteTimeUtc(Store.FilePath);
                if(stamp==readTime)return;
                Board fresh=Store.Read();
                readTime=stamp;failures=0;
                if(Store.Json(fresh)==Store.Json(board))return;
                ApplyBoard(fresh);
            } catch(Exception) {
                if(failures++==0)Toast("读取失败，正在重试");
            }
        }
        // Several windows may complete steps between two polls. Step IDs are
        // unique within one quest only, so match both keys before animating.
        void ApplyBoard(Board fresh) {
            var changed=new List<Quest>();
            var added=new List<Quest>();
            var appended=new List<Step>();
            foreach(var q in fresh.Quests) {
                var old=board.Quests.Find(t=>t.Id==q.Id);
                if(old==null) {
                    // A short task can be added and finished within a single poll.
                    if(q.Steps.All(t=>t.Done))changed.Add(q);
                    else added.Add(q);
                    continue;
                }
                var previous=old.Steps.ToDictionary(s=>s.Id,s=>s.Done);
                var delta=new HashSet<string>();
                foreach(var step in q.Steps) {
                    bool wasDone;
                    bool known=previous.TryGetValue(step.Id,out wasDone);
                    if(step.Done&&!wasDone)delta.Add(step.Id);
                    else if(!step.Done&&!known)appended.Add(step);
                }
                if(delta.Count==0)continue;
                advances[q.Id]=delta;
                changed.Add(q);
            }
            foreach(var id in expanded.Keys.ToList())
                if(!fresh.Quests.Any(q=>q.Id==id))expanded.Remove(id);
            board=fresh;Draw();
            int total=added.Count+appended.Count+changed.Count;
            if(total==0)return;
            RevealNotice();
            if(total==1) {
                if(changed.Count==1)Celebrate(changed[0]);
                else Toast(added.Count==1?"新任务 · "+added[0].Title:"新步骤 · "+appended[0].Title,false,1900);
                return;
            }
            var parts=new List<string>();
            if(added.Count>0)parts.Add("新增 "+added.Count+" 项");
            if(appended.Count>0)parts.Add("新增 "+appended.Count+" 步");
            int finished=changed.Count(t=>t.Steps.All(s=>s.Done));
            if(finished>0)parts.Add("完成 "+finished+" 项");
            if(changed.Count>finished)parts.Add((changed.Count-finished)+" 项有进度");
            Toast(string.Join(" · ",parts),changed.Count>0,1900);
        }
    }
}
