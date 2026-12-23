using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LumiSnap
{
    // Invoke Windows' own clipboard history. No clipboard read, listener or store.
    internal sealed class ClipboardHistory : IDisposable
    {
        // The app is compiled for x64. INPUT is 40 bytes, with KEYBDINPUT at byte 8.
        [StructLayout(LayoutKind.Explicit,Size=40)]
        internal struct Input
        {
            [FieldOffset(0)] internal uint Type;
            [FieldOffset(8)] internal ushort Key;
            [FieldOffset(12)] internal uint Flags;
        }
        [DllImport("user32.dll",SetLastError=true)]
        static extern uint SendInput(uint count,Input[] inputs,int size);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(Keys key);
        static Input KeyEvent(Keys key,bool up)
        {
            return new Input { Type=1,Key=(ushort)key,Flags=(key==Keys.LWin?1u:0u)|(up?2u:0u) };
        }
        static bool OpenWindowsPanel(Input[] keys)
        {
            int size=Marshal.SizeOf(typeof(Input));
            uint sent=SendInput((uint)keys.Length,keys,size);
            if(sent==keys.Length) return true;
            // Release only keys we injected if the input queue accepted a prefix.
            if(sent>0)
            {
                Input[] releases=sent==2?new[]{keys[2],keys[3]}:new[]{keys[3]};
                SendInput((uint)releases.Length,releases,size);
            }
            return false;
        }

        readonly Timer release=new Timer {Interval=30};
        readonly Func<Keys,bool> held;
        readonly Func<Input[],bool> send;
        readonly Action failed;
        Keys trigger;
        int ticks;
        public ClipboardHistory(Action onError):this(k=>GetAsyncKeyState(k)<0,OpenWindowsPanel,onError) {}
        internal ClipboardHistory(Func<Keys,bool> isDown,Func<Input[],bool> emit,Action onError)
        {
            held=isDown;send=emit;failed=onError;
            release.Tick+=delegate { TryOpen(); };
        }

        public void Request(Keys key)
        {
            if(release.Enabled) return;
            trigger=key;
            ticks=0;
            release.Start();
        }
        internal bool Pending {get {return release.Enabled;}}
        internal void TryOpen()
        {
            if(!release.Enabled) return;
            // Wait for the user's shortcut to be released; never release physical
            // modifiers on their behalf, and never poll while idle.
            if((trigger!=Keys.None && held(trigger)) || held(Keys.V) || held(Keys.ControlKey) ||
                held(Keys.Menu) || held(Keys.ShiftKey) || held(Keys.LWin) || held(Keys.RWin))
            {
                if(++ticks>=120) release.Stop();
                return;
            }
            release.Stop();
            if(!send(new[]{KeyEvent(Keys.LWin,false),KeyEvent(Keys.V,false),
                           KeyEvent(Keys.V,true),KeyEvent(Keys.LWin,true)})) failed();
        }
        public void Dispose() {release.Dispose();}
    }
}
