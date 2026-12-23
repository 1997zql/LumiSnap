using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LumiSnap
{
    internal static partial class Checks
    {
        static void HistoryShortcut()
        {
            Check(Hotkey.HistoryDefault.ToString()=="Alt + V","history default Alt+V");
            using(var shot=new HotkeyWindow())
            using(var history=new HotkeyWindow(true))
            {
                var a=new Hotkey(Keys.F20,Mods.Ctrl|Mods.Alt|Mods.Shift);
                var b=new Hotkey(Keys.F19,Mods.Ctrl|Mods.Alt|Mods.Shift);
                Check(shot.Change(a,null)==null && history.Change(b,null)==null,"simultaneous native registrations");
                Check(history.Change(a,null)!=null && history.Value.Equals(b) && shot.Value.Equals(a),
                    "conflict keeps both original keys");
                Check(history.Change(new Hotkey(Keys.V,Mods.Win),null)!=null,"avoid registering Windows-owned Win+V");
                int screenshots=0,panels=0;
                shot.Triggered+=delegate{screenshots++;};
                history.Triggered+=delegate{panels++;};
                SendMessage(history.Handle,0x312,(IntPtr)1,IntPtr.Zero);
                Check(screenshots==0 && panels==1,"history message never starts a screenshot");
                SendMessage(shot.Handle,0x312,(IntPtr)1,IntPtr.Zero);
                Check(screenshots==1 && panels==1,"screenshot message never opens history");
            }
            // Verify the native sequence without opening or inspecting personal history.
            bool down=true;
            int attempts=0;
            ClipboardHistory.Input[] sent=null;
            using(var history=new ClipboardHistory(k=>down && k==Keys.Menu,events=>{
                sent=events;attempts++;return true;
            },()=>{throw new Exception("unexpected failure");}))
            {
                history.Request(Keys.V);
                history.TryOpen();
                Check(attempts==0 && history.Pending,"wait for release of physical Alt");
                down=false;
                history.TryOpen();
                history.TryOpen();
                Check(!history.Pending && attempts==1 && sent.Length==4 && sent[0].Key==(ushort)Keys.LWin &&
                    sent[0].Flags==1 && sent[1].Key==(ushort)Keys.V && sent[1].Flags==0 &&
                    sent[2].Key==(ushort)Keys.V && sent[2].Flags==2 && sent[3].Key==(ushort)Keys.LWin &&
                    sent[3].Flags==3 && Marshal.SizeOf(typeof(ClipboardHistory.Input))==40,
                    "Win+V is the only requested native sequence and timer stops");
                down=true;
                history.Request(Keys.V);
                for(int i=0;i<150;i++) history.TryOpen();
                Check(attempts==1 && !history.Pending,"held modifiers time out without input");
            }
        }
    }
}
