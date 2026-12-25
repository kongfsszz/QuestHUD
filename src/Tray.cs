using System;
using System.Windows;
using System.Windows.Interop;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace QuestHud
{
    // The tray lives for the application lifetime, including while its window is hidden.
    internal sealed class Tray : IDisposable
    {
        readonly Drawing.Icon icon;
        readonly Forms.NotifyIcon tray;
        readonly Forms.ContextMenu menu;
        readonly Forms.MenuItem show, pin, quit;
        readonly Hud window;

        internal Tray(Hud hud) {
            window=hud;
            icon=Drawing.Icon.ExtractAssociatedIcon(typeof(Tray).Assembly.Location);
            if(icon==null)throw new InvalidOperationException("无法加载任务日志图标");
            show=new Forms.MenuItem("显示任务日志",(s,e)=>Toggle());
            pin=new Forms.MenuItem("窗口置顶",(s,e)=>window.TogglePin());
            quit=new Forms.MenuItem("退出任务日志",(s,e)=>window.ExitTracker());
            menu=new Forms.ContextMenu(new[]{show,pin,new Forms.MenuItem("-"),quit});
            menu.Popup+=(s,e)=>UpdateMenu();
            tray=new Forms.NotifyIcon{Icon=icon,Text="任务日志 · QuestHUD",ContextMenu=menu};
            tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)Toggle();};
            tray.Visible=true;
        }
        void UpdateMenu() {
            show.Text=window.ExpandedOnDesktop?"隐藏任务日志":"显示任务日志";
            pin.Checked=window.Topmost;
        }
        void Toggle() {
            if(window.ExpandedOnDesktop)window.HideToTray();else window.RestoreFromTray();
        }
        public void Dispose() {
            tray.Visible=false;
            tray.Dispose();menu.Dispose();icon.Dispose();
        }
    }

    internal partial class Hud
    {
        public void TogglePin() {
            Topmost=!Topmost;SavePrefs();
            headerBox.Children.RemoveAt(0);headerBox.Children.Insert(0,Header());
        }
        public void HideToTray() {
            hoverClock.Stop();foldClock.Stop();
            SavePrefs();
            Hide();
        }
        public void RestoreFromTray() {
            if(!IsVisible)Show();
            WindowState=WindowState.Normal;
            Clamp();Reveal(2200);Refresh();Activate();
        }
        public void ExitTracker() {
            if(IsDirty()&&!IsVisible)RestoreFromTray();
            Close();
        }
    }
}
