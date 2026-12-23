using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace LumiSnap
{
    internal static partial class Checks
    {
        // Run the released assembly's tray context with a separate settings file.
        // Never issue a capture request and never touch the user's clipboard.
        static int Tray(string path)
        {
            var assembly=Assembly.LoadFile(Path.GetFullPath(path));
            var type=assembly.GetType("LumiSnap.TrayApp",true);
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var config=FileAt("tray.keys");
            var testkey=new Hotkey(Keys.F21,Mods.Ctrl|Mods.Alt|Mods.Shift);
            testkey.Save(config);
            var altHistory=new Hotkey(Keys.F20,Mods.Ctrl|Mods.Alt|Mods.Shift);
            altHistory.Save(FileAt("clipboard-hotkey.txt"));
            if (Process.GetCurrentProcess().Threads.Count<1) return 1;
            bool iconShown=false, noForm=false, noPendingTimer=false, scheduled=false, cancelled=false;
            bool retained=false,cleared=false;
            using (var p=Process.GetCurrentProcess())
            using (var quit=new Timer{Interval=1150})
            using (var app=(ApplicationContext)Activator.CreateInstance(type,flags,null,new object[]{config},null))
            {
                var tray=(NotifyIcon)type.GetField("tray",flags).GetValue(app);
                var delay=(Timer)type.GetField("delay",flags).GetValue(app);
                var timed=tray.ContextMenuStrip.Items[1];
                timed.PerformClick();
                scheduled=delay.Enabled && delay.Interval==3000 && timed.Text=="取消延时截图";
                timed.PerformClick();
                cancelled=!delay.Enabled && timed.Text=="3 秒后截图";
                delay.Stop();
                p.Refresh();
                TimeSpan before=p.TotalProcessorTime;
                var watch=Stopwatch.StartNew();
                quit.Tick+=delegate
                {
                    quit.Stop();
                    watch.Stop();
                    p.Refresh();
                    Console.WriteLine("Release tray in test host. Working set {0:F1} MiB, private bytes {1:F1} MiB, CPU {2:F1} ms over {3} ms",
                        p.WorkingSet64/1048576.0,p.PrivateMemorySize64/1048576.0,
                        (p.TotalProcessorTime-before).TotalMilliseconds,watch.ElapsedMilliseconds);
                    iconShown=tray.Visible && tray.ContextMenuStrip.Items.Count==8 &&
                        ((ToolStripMenuItem)tray.ContextMenuStrip.Items[4]).ShortcutKeyDisplayString==altHistory.ToString();
                    noForm=Application.OpenForms.Count==0;
                    noPendingTimer=!delay.Enabled;
                    var sceneType=assembly.GetType("LumiSnap.Canvas",true);
                    var scene=Activator.CreateInstance(sceneType,true);
                    sceneType.GetField("Area").SetValue(scene,new System.Drawing.Rectangle(100,60,288,160));
                    var expiry=(Timer)type.GetField("expire",flags).GetValue(app);
                    using(var sample=Example()) type.GetMethod("RememberLast",flags).Invoke(app,new object[]{sample,scene});
                    retained=tray.ContextMenuStrip.Items[2].Enabled && tray.ContextMenuStrip.Items[3].Enabled &&
                        expiry.Enabled && expiry.Interval==300000;
                    tray.ContextMenuStrip.Items[3].PerformClick();
                    cleared=!expiry.Enabled && !tray.ContextMenuStrip.Items[2].Enabled &&
                        type.GetField("recent",flags).GetValue(app)==null;
                    app.ExitThread();
                };
                quit.Start();
                Application.Run(app);
            }
            Check(iconShown && noForm && noPendingTimer,"release tray initialized, no idle windows or polling timer");
            Check(scheduled && cancelled,"3-second screenshot starts and cancels through tray menu");
            Check(retained && cleared,"tray keeps one editable copy with 5-minute expiry and manual clear");
            using (var keys=new HotkeyWindow())
            {
                Check(keys.Change(testkey,null)==null,"clean shutdown releases the shortcut");
                Check(keys.Change(altHistory,null)==null,"clean shutdown releases clipboard shortcut");
            }
            return 0;
        }
    }
}
