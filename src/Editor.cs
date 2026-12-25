using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace QuestHud
{
    internal partial class Hud
    {
        Quest editing;
        TextBox titleInput, linesInput;
        TextBlock error;
        string oldTitle="",oldLines="";
        void Edit(Quest q) {
            editing=q;scene="edit";Draw();
            titleInput.Loaded+=(s,e)=>{titleInput.Focus(); titleInput.SelectAll();};
        }
        bool IsDirty(){return scene=="edit" && titleInput!=null && (titleInput.Text!=oldTitle || linesInput.Text!=oldLines);}
        bool Discard() {
            return MessageBox.Show(this,"放弃还未保存的修改？","任务追踪",MessageBoxButton.YesNo,
                MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
        }
        TextBox Input(string name,string value,bool many) {
            var t=new TextBox {Text=value,MinHeight=many?154:38,MaxHeight=many?185:38, Background=B("#65F9E9C6"),
               BorderBrush=B("#94643D20"), BorderThickness=new Thickness(1), Foreground=B(light),FontSize=14,
               CaretBrush=B(red),SelectionBrush=B("#BE965B"),Padding=new Thickness(9,7,9,7),AcceptsReturn=many,MaxLength=many?4200:80,
               VerticalScrollBarVisibility=many?ScrollBarVisibility.Auto:ScrollBarVisibility.Hidden, TextWrapping=many?TextWrapping.Wrap:TextWrapping.NoWrap};
            AutomationProperties.SetName(t,name);
            t.GotKeyboardFocus+=(s,e)=>t.BorderBrush=B(red);
            t.LostKeyboardFocus+=(s,e)=>t.BorderBrush=B("#7B8CAAAE");
            return t;
        }
        void Form() {
            var p=Add(body,Place(new StackPanel(),22,16,22,18));
            var row=Add(p,Row(-1,32));
            Add(row,T(editing==null?"新建任务":"编辑任务",18,red,true));
            if(editing!=null)Add(row,Tool("trash","删除此任务",Remove,"#882A13"),1);
            Add(p,Place(T("大目标",13,dim),0,13,0,7));
            titleInput=Add(p,Input("大目标",editing==null?"":editing.Title,false));
            Add(p,Place(T("小目标，每行一个",13,dim),0,16,0,7));
            linesInput=Add(p,Input("小目标",editing==null?"":string.Join(Environment.NewLine,editing.Steps.Select(s=>s.Title)),true));
            oldTitle=titleInput.Text;oldLines=linesInput.Text;
            error=Add(p,Place(T("Ctrl + Enter 保存",12,dim),0,9,0,13));error.TextWrapping=TextWrapping.Wrap;
            var actions=Add(p,Row(-1,12,-1));
            Add(actions,Command("取消","back",Home,dim));
            Add(actions,Command(editing==null?"开始追踪":"保存","check",SaveEdit,red,true),2);
        }
        void Error(string text){error.Text=text;error.Foreground=B("#821D0D");}
        void AssertUnchanged(Quest before,Quest live) {
            if(live==null || before.Title!=live.Title || !before.Steps.Select(s=>s.Id+" "+s.Title).SequenceEqual(live.Steps.Select(s=>s.Id+" "+s.Title)))
                throw new InvalidOperationException("任务已被更新，请返回后重新编辑。");
        }
        void SaveEdit() {
            var lines=linesInput.Text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)
                .Select(t=>t.Trim()).Where(t=>t.Length>0).ToList();
            var title=titleInput.Text.Trim();
            if(title=="" || lines.Count==0){Error("请填入大目标和至少一个小目标。");return;}
            var id=editing==null?Store.NewId():editing.Id;
            try {
                board=Store.Update(b=>{
                    var q=b.Quests.Find(t=>t.Id==id);
                    if(editing==null) {q=new Quest{Id=id};b.Quests.Add(q);}
                    else AssertUnchanged(editing,q);
                    q.Title=title;
                    // Match unchanged rows first. Preserve the ID and latest completion on a rename.
                    var available=q.Steps.ToList();
                    var matches=lines.Select(t=>{
                        var step=available.FirstOrDefault(s=>s.Title==t);
                        if(step!=null)available.Remove(step);
                        return step;
                    }).ToArray();
                    for(int i=0;i<lines.Count;i++) {
                        if(matches[i]!=null)continue;
                        Step s=lines.Count==q.Steps.Count && available.Contains(q.Steps[i]) ? q.Steps[i] : new Step{Id=Store.NewId()};
                        s.Title=lines[i];matches[i]=s;
                    }
                    q.Steps=matches.ToList();
                });
                scene="home"; Draw(editing==null);SavePrefs();Toast(editing==null?"已接取新任务":"任务已保存");
                if(editing==null)RevealNotice();
            } catch(Exception ex){Error(ex.Message);}
        }
        void Remove() {
            if(editing==null||MessageBox.Show(this,"删除「"+editing.Title+"」和其中的全部步骤？","删除任务",
                MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            try {
                board=Store.Update(b=>{
                    var q=b.Quests.Find(t=>t.Id==editing.Id);
                    AssertUnchanged(editing,q);b.Quests.Remove(q);
                });
                expanded.Remove(editing.Id);
                scene="home"; Draw();SavePrefs();Toast("任务已删除");
            } catch(Exception ex){Error(ex.Message);}
        }
        void Settings(){scene="settings"; Draw();}
        void Options() {
            var p=Add(body,Place(new StackPanel(),23,22,23,20));
            var row=Add(p,Row(-1,0));
            Add(row,T("纸张不透明度",15,light,true));
            var value=Add(row,T(Math.Round(frame.Alpha*100)+"%",15,red),1);
            var slider=Add(p,Place(new Slider{Minimum=64,Maximum=99,Value=Math.Round(frame.Alpha*100),TickFrequency=1,
                IsSnapToTickEnabled=true,IsMoveToPointEnabled=true, Foreground=B(red),Height=26},0,13,0,12));
            AutomationProperties.SetName(slider,"背景不透明度");
            slider.ValueChanged+=(s,e)=>{
                frame.Alpha=slider.Value/100;value.Text=slider.Value+"%";frame.InvalidateVisual();
            };
            Add(p,Rule());
            Add(p,Place(T("Codex 联动",17,red,true),0,18));
            var help=Add(p,Place(T("启用自动记录后，Codex 会拆分多步任务。每完成一步，日志会画上绿色对勾。",14,dim),0,9,0,8));
            help.TextWrapping=TextWrapping.Wrap;help.LineHeight=23;
            Add(p,Place(T("「这次不用」　只跳过当前任务",14,light),0,3));
            Add(p,Place(T("「本窗口暂停」只暂停这段对话",14,light),0,5));
            Add(p,Place(T("「恢复任务日志」继续追踪",14,light),0,5,0,17));
            var sync=Add(p,Command("复制备用联动指令","copy",CopyGuide,red,true));sync.Height=38;
            var actions=Add(p,Place(Row(-1,10,-1),0,12));
            Add(actions,Command("返回任务","back",Home,dim));
            Add(actions,Command("退出程序","close",ExitTracker,red),2);
        }
        void CopyGuide() {
            var cli=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"quest.exe").Replace("'","''");
            var prompt="本次请用 QuestHUD 跟踪任务。在 PowerShell 调用 & '"+cli+
                "' add '大目标' '步骤一' '步骤二' …，把示意文字换成工作计划，记录返回 JSON 的 Id 和 Steps[].Id。每实际完成并验证一步，立刻用同一程序的 set <大目标ID> <步骤ID> done 更新，未验证的保持待办。如果是继续已有任务，先 list 查看并复用相应编号。若无写权限，请说明。我的任务是：";
            try{Clipboard.SetText(prompt);Toast("联动指令已复制");}
            catch(Exception){Toast("剪贴板忙，请重试");}
        }
    }
}
