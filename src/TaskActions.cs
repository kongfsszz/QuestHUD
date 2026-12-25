using System;
using System.Linq;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace QuestHud
{
    internal partial class Hud
    {
        Board closed;
        Quest linking;

        void DismissQuest(Quest q) {
            try {
                board=Store.Dismiss(q.Id);
                expanded.Remove(q.Id);
                Draw();SavePrefs();
                Toast("已关闭，可在归档盒中恢复");
            } catch(Exception ex){Toast(ex.Message);}
        }
        void RestoreQuest(Quest q) {
            try {
                board=Store.Restore(q.Id);
                expanded[q.Id]=true;
                scene="home";Draw(true);SavePrefs();
                Toast("已恢复任务");
            } catch(Exception ex){Toast(ex.Message);}
        }
        void ClosedList() {
            try {
                closed=Store.ReadClosed();
                scene="closed";Draw();
            } catch(Exception ex){Toast(ex.Message);}
        }
        void ClosedPage() {
            var page=Add(body,Place(new StackPanel(),23,17,23,16));
            Add(page,T("已关闭任务",18,red,true));
            var rows=new StackPanel();
            if(closed.Quests.Count==0) {
                var text=Add(rows,Place(T("任务完成后，点标题左边的绿色对勾就能把它收进这里。",14,dim),0,14,0,14));
                text.TextWrapping=TextWrapping.Wrap;text.LineHeight=23;
            }
            foreach(var q in closed.Quests.AsEnumerable().Reverse()) {
                Add(rows,Place(Rule(),0,6,0,6));
                var item=Add(rows,Row(-1,74));
                var title=Add(item,Place(T(q.Title,15,light),1,2,8,2));title.TextWrapping=TextWrapping.Wrap;
                Add(item,Command("恢复","back",()=>RestoreQuest(q)),1);
            }
            Add(page,Place(Scroller(rows,365),0,9,0,12));
            Add(page,Command("返回任务","back",Home,dim));
        }

        const string ThreadPrefix="codex://threads/";
        internal static string ParseLink(string input) {
            string text=(input??"").Trim();
            if(text.StartsWith(ThreadPrefix,StringComparison.OrdinalIgnoreCase))
                text=text.Substring(ThreadPrefix.Length).Split('?','#')[0].TrimEnd('/');
            return Store.ValidThreadId(text);
        }
        void LinkSource(Quest q) {
            linking=q;scene="link";Draw();
        }
        void LinkPage() {
            var page=Add(body,Place(new StackPanel(),23,17,23,18));
            Add(page,T("关联 Codex 对话",17,red,true));
            var title=Add(page,Place(T(linking.Title,15,light,true),0,12));title.ToolTip=linking.Title;
            var text=Add(page,Place(T("粘贴这项任务的本机 Codex 对话链接或对话编号。",14,dim),0,9,0,9));
            text.TextWrapping=TextWrapping.Wrap;text.LineHeight=22;
            var address=Add(page,Input("本机 Codex 对话链接或编号","",false));address.MaxLength=1024;
            address.Loaded+=(s,e)=>address.Focus();
            var msg=Add(page,Place(T("codex://threads/…",12,dim),0,6,0,15));
            msg.TextWrapping=TextWrapping.Wrap;
            var row=Add(page,Row(-1,8,-1));
            Add(row,Command("取消","back",Home,dim));
            Add(row,Command("关联","link",()=>{
                string id=ParseLink(address.Text);
                if(id==null){msg.Text="请检查链接格式或对话编号。";msg.Foreground=B(red);return;}
                try {
                    board=Store.Update(b=>{
                        var current=b.Quests.Find(t=>t.Id==linking.Id);
                        if(current==null)throw new InvalidOperationException("任务已移除。");
                        if(current.ThreadId!=null && current.ThreadId!=id)
                            throw new InvalidOperationException("已有来源对话，请返回清单核对。");
                        current.ThreadId=id;
                    });
                    expanded[linking.Id]=true;
                    Home();Toast("已关联来源对话");
                } catch(Exception ex){msg.Text=ex.Message;msg.Foreground=B(red);}
            },red,true),2);
        }
        void OpenSource(Quest q) {
            // Never pass the input link or task text to the system. Construct a
            // single fixed protocol route from the validated local thread UUID.
            string id=Store.ValidThreadId(q.ThreadId);
            if(id==null){LinkSource(q);return;}
            try {
                Process.Start(new ProcessStartInfo(ThreadPrefix+id){UseShellExecute=true});
                if(edge!=Edge.None)Fold();
            } catch(Exception){Toast("无法打开对话，请检查 Codex 客户端");}
        }
    }
}
