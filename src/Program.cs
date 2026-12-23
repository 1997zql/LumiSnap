using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("轻截")]
[assembly: AssemblyDescription("轻截 · 截屏、标注与本机文字识别")]
[assembly: AssemblyProduct("LumiSnap")]
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyFileVersion("1.3.0.0")]

namespace LumiSnap
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool first;
            using (var mutex=new Mutex(true,@"Local\LumiSnap.Single.8BC33738",out first))
            {
                if (!first) { HotkeyWindow.NotifyFirstInstance(); return; }
                try
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using (var app=new TrayApp()) Application.Run(app);
                }
                catch (Exception ex) { Ui.ErrorBox(null,"轻截未能正常运行。\n"+ex.Message); }
                finally { mutex.ReleaseMutex(); }
            }
        }
    }

    internal sealed class TrayApp : ApplicationContext
    {
        private readonly string file;
        private readonly HotkeyWindow keys=new HotkeyWindow();
        private readonly HotkeyWindow historyKeys=new HotkeyWindow(true);
        private readonly ClipboardHistory history;
        private readonly ToolStripMenuItem historyItem=new ToolStripMenuItem("剪贴板历史");
        private readonly string historyFile;
        private Hotkey historyValue;
        private string historyConflict;
        private readonly Icon icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        private readonly NotifyIcon tray=new NotifyIcon();
        private readonly ContextMenuStrip menu=new ContextMenuStrip();
        private readonly ToolStripMenuItem timedShot=new ToolStripMenuItem("3 秒后截图");
        private readonly ToolStripMenuItem reopen=new ToolStripMenuItem("重新编辑上一张") { Enabled=false };
        private readonly ToolStripMenuItem forget=new ToolStripMenuItem("清除上一张") { Enabled=false };
        private readonly System.Windows.Forms.Timer expire=new System.Windows.Forms.Timer {Interval=300000};
        private RecentShot recent;
        private readonly System.Windows.Forms.Timer delay=new System.Windows.Forms.Timer();
        private Settings settings;
        private Overlay overlay;
        private Hotkey value;
        private string conflict;

        public TrayApp() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LumiSnap","hotkey.txt")) { }

        internal TrayApp(string configPath)
        {
            file=configPath;
            bool existing;
            value=Hotkey.Load(file,out existing);
            conflict=keys.Change(value,null);
            bool hasHistory;
            historyFile=Path.Combine(Path.GetDirectoryName(file),"clipboard-hotkey.txt");
            historyValue=Hotkey.Load(historyFile,Hotkey.HistoryDefault,out hasHistory);
            historyConflict=historyKeys.Change(historyValue,hasHistory?null:historyFile);
            history=new ClipboardHistory(delegate {
                tray.ShowBalloonTip(2500,"轻截","请按 Win + V 打开系统剪贴板历史。",ToolTipIcon.Info);
            });
            historyKeys.Triggered+=delegate {ShowHistory(historyValue.Key);};
            // The default still works for this run if the configuration location is read-only.
            if (conflict==null && !existing)
            {
                try { value.Save(file); }
                catch (Exception) { conflict="无法保存本地配置，本次仍可使用默认快捷键。"; }
            }
            keys.Triggered+=delegate
            {
                if (overlay!=null && overlay.FinishScrolling()) return;
                if (settings!=null && settings.Recording) { settings.RegisteredPressed(false); return; }
                if (settings==null && !menu.Visible && !delay.Enabled && overlay==null) Capture();
                else RequestShot();
            };
            keys.OpenSettings+=ShowSettings;
            delay.Tick+=delegate { CancelPending(); Capture(); };
            menu.ShowImageMargin=false;
            menu.Items.Add("开始截图",null,delegate { RequestShot(); });
            timedShot.Click+=delegate
            {
                if(delay.Enabled) CancelPending();
                else Schedule(3000);
            };
            menu.Items.Add(timedShot);
            reopen.Click+=delegate { Reopen(); };
            forget.Click+=delegate { ClearRecent(); };
            expire.Tick+=delegate { ClearRecent(); };
            menu.Items.Add(reopen);
            menu.Items.Add(forget);
            historyItem.Click+=delegate {ShowHistory(Keys.None);};
            menu.Items.Add(historyItem);
            menu.Items.Add("快捷键设置",null,delegate { ShowSettings(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出轻截",null,delegate { ExitThread(); });
            tray.Icon=icon;
            tray.ContextMenuStrip=menu;
            tray.MouseClick+=delegate(object sender, MouseEventArgs e)
            {
                if (e.Button==MouseButtons.Left) RequestShot();
            };
            UpdateTray();
            tray.Visible=true;
            if (!existing || conflict!=null || historyConflict!=null) ShowSettings();
        }

        private void ShowHistory(Keys trigger)
        {
            if(settings!=null && settings.Recording) {settings.RegisteredPressed(true);return;}
            if(overlay!=null && overlay.IsScrolling) return;
            CancelPending();
            if(menu.Visible) menu.Close();
            history.Request(trigger);
        }

        private void ClearRecent()
        {
            expire.Stop();
            if(recent!=null) recent.Dispose();
            recent=null;
            reopen.Enabled=forget.Enabled=false;
        }
        private void RememberLast(Bitmap original,Canvas scene)
        {
            ClearRecent();
            try
            {
                recent=new RecentShot(original,scene);
                reopen.Enabled=forget.Enabled=true;
                expire.Start();
            }
            catch(Exception)
            {
                ClearRecent();
                tray.ShowBalloonTip(2500,"轻截","已输出图片，内存暂不足以保留可编辑副本。",ToolTipIcon.Warning);
            }
        }
        private void Reopen()
        {
            if(recent==null || overlay!=null) return;
            CancelPending();
            if(settings!=null) settings.Close();
            var pt=Cursor.Position;
            Bitmap raw=null;
            try
            {
                raw=recent.Open();
                overlay=new Overlay(raw,Screen.FromPoint(pt).Bounds,pt,Ui.ScaleAt(pt),icon);
                raw=null;
                overlay.OpenDocument(recent.Marks);
                ShowOverlay();
            }
            catch(Exception ex)
            {
                if(raw!=null) raw.Dispose();
                if(overlay!=null) {overlay.Dispose();overlay=null;}
                Ui.ErrorBox(null,"无法打开上一张。\n"+ex.Message);
            }
        }
        private void ShowOverlay()
        {
            overlay.Completed=RememberLast;
            overlay.FinishKey=keys.Registered?value.ToString():null;
            overlay.FormClosed+=delegate {overlay=null;};
            overlay.Show();
        }
        private void UpdateTray()
        {
            tray.Text=keys.Registered ? "轻截  ·  "+value : "轻截  ·  请设置快捷键";
            ((ToolStripMenuItem)menu.Items[0]).ShortcutKeyDisplayString=keys.Registered ? value.ToString() : "";
            historyItem.ShortcutKeyDisplayString=historyKeys.Registered?historyValue.ToString():"Win + V";
        }

        private string ChangeHistory(Hotkey next)
        {
            string error=historyKeys.Change(next,historyFile);
            if(error==null)
            {
                historyValue=next;
                historyConflict=null;
                UpdateTray();
            }
            return error;
        }

        private string Change(Hotkey combination)
        {
            string error=keys.Change(combination,file);
            if (error==null)
            {
                value=combination;
                conflict=null;
                UpdateTray();
            }
            return error;
        }
        private void ShowSettings()
        {
            if (overlay!=null) return;
            CancelPending();
            if (settings==null)
            {
                Point pt=Cursor.Position;
                settings=new Settings(value,conflict,Change,RequestShot,pt,Ui.ScaleAt(pt),icon,
                    historyValue,historyConflict,ChangeHistory);
                settings.FormClosed+=delegate { settings=null; };
                settings.Show();
            }
            settings.Activate();
        }
        private void RequestShot()
        {
            if(delay.Enabled && delay.Interval==145) return;
            Schedule(145);
        }
        private void CancelPending()
        {
            delay.Stop();
            timedShot.Text="3 秒后截图";
        }
        private void Schedule(int ms)
        {
            if (overlay!=null) return;
            CancelPending();
            if (settings!=null) settings.Close();
            if (menu.Visible) menu.Close();
            // Allow desktop composition to remove a closing menu or settings window.
            if(ms==3000) timedShot.Text="取消延时截图";
            delay.Interval=ms;
            delay.Start();
        }
        private void Capture()
        {
            if (overlay!=null) return;
            Bitmap image=null;
            try
            {
                Point pt=Cursor.Position;
                Rectangle bounds=SystemInformation.VirtualScreen;
                var targets=WindowTargets.Read(bounds);
                image=Desktop.Freeze(bounds);
                overlay=new Overlay(image,bounds,pt,Ui.ScaleAt(pt),icon,targets);
                image=null; // ownership transferred to the overlay
                ShowOverlay();
            }
            catch (Exception ex)
            {
                if (image!=null) image.Dispose();
                if (overlay!=null) { overlay.Dispose(); overlay=null; }
                Ui.ErrorBox(null,"截图失败，请检查当前显示器或桌面状态。\n"+ex.Message);
            }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ClearRecent();
                expire.Dispose();
                delay.Dispose();
                if (overlay!=null) overlay.Close();
                if (settings!=null) settings.Close();
                tray.Visible=false;
                tray.Dispose();
                menu.Dispose();
                history.Dispose();
                historyKeys.Dispose();
                keys.Dispose();
                icon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
