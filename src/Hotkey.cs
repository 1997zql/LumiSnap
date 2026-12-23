using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LumiSnap
{
    [Flags]
    internal enum Mods : uint { None = 0, Alt = 1, Ctrl = 2, Shift = 4, Win = 8 }

    internal struct Hotkey
    {
        public readonly Keys Key;
        public readonly Mods Modifiers;
        public static readonly Hotkey Default = new Hotkey(Keys.A, Mods.Alt);
        public static readonly Hotkey HistoryDefault = new Hotkey(Keys.V, Mods.Alt);

        public Hotkey(Keys key, Mods modifiers) { Key = key; Modifiers = modifiers; }

        public bool IsValid
        {
            get
            {
                if ((uint)Modifiers > 15) return false;
                if ((Key >= Keys.F1 && Key <= Keys.F24) || Key == Keys.PrintScreen) return true;
                if ((Modifiers & (Mods.Alt | Mods.Ctrl | Mods.Win)) == 0) return false;
                return (Key >= Keys.A && Key <= Keys.Z) || (Key >= Keys.D0 && Key <= Keys.D9)
                    || (Key >= Keys.NumPad0 && Key <= Keys.Divide) || Key == Keys.Space
                    || Key == Keys.Insert || Key == Keys.Home || Key == Keys.End
                    || Key == Keys.PageDown || Key == Keys.PageUp || Key == Keys.Pause
                    || (Key >= Keys.OemSemicolon && Key <= Keys.Oemtilde)
                    || (Key >= Keys.OemOpenBrackets && Key <= Keys.OemQuotes);
            }
        }

        public static Hotkey FromKeys(Keys keys, bool win)
        {
            Mods mods = win ? Mods.Win : 0;
            if ((keys & Keys.Control) != 0) mods |= Mods.Ctrl;
            if ((keys & Keys.Alt) != 0) mods |= Mods.Alt;
            if ((keys & Keys.Shift) != 0) mods |= Mods.Shift;
            return new Hotkey(keys & Keys.KeyCode, mods);
        }

        public override string ToString()
        {
            var keys = new List<string>();
            if ((Modifiers & Mods.Ctrl) != 0) keys.Add("Ctrl");
            if ((Modifiers & Mods.Alt) != 0) keys.Add("Alt");
            if ((Modifiers & Mods.Shift) != 0) keys.Add("Shift");
            if ((Modifiers & Mods.Win) != 0) keys.Add("Win");
            string label = Key.ToString();
            if (Key >= Keys.D0 && Key <= Keys.D9) label = ((int)(Key - Keys.D0)).ToString();
            if (Key == Keys.PrintScreen) label = "PrtSc";
            if (Key >= Keys.OemSemicolon && Key <= Keys.Oemtilde)
                label = ";=,-./\u0060"[(int)Key - (int)Keys.OemSemicolon].ToString();
            if (Key >= Keys.OemOpenBrackets && Key <= Keys.OemQuotes)
                label = "[\\]'"[(int)Key - (int)Keys.OemOpenBrackets].ToString();
            keys.Add(label);
            return string.Join(" + ", keys);
        }

        public static Hotkey Load(string file, out bool valid)
        {
            return Load(file,Default,out valid);
        }

        public static Hotkey Load(string file,Hotkey fallback,out bool valid)
        {
            valid = false;
            try
            {
                if (File.Exists(file))
                {
                    string[] fields = File.ReadAllText(file).Trim().Split(',');
                    uint mods;
                    int key;
                    if (fields.Length == 2 && uint.TryParse(fields[0], out mods) && int.TryParse(fields[1], out key))
                    {
                        var value = new Hotkey((Keys)key, (Mods)mods);
                        if (value.IsValid) { valid = true; return value; }
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return fallback;
        }

        public void Save(string file)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string tmp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tmp, ((uint)Modifiers) + "," + (int)Key);
                if (File.Exists(file)) File.Replace(tmp, file, null);
                else File.Move(tmp, file);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
    }

    // A message-only window receives the registered key. No keyboard hook or polling.
    internal sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        private const string Caption = "LumiSnap.Message.8BC33738";
        private static readonly IntPtr MessageOnly = new IntPtr(-3);
        private const int WM_HOTKEY = 0x312, ShowSettings = 0x8011;
        private int id;
        public Hotkey Value { get; private set; }
        public bool Registered { get { return id != 0; } }
        public event Action Triggered;
        public event Action OpenSettings;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr handle, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")]
        private static extern short GetKeyState(Keys key);

        public static bool WinDown { get { return GetKeyState(Keys.LWin) < 0 || GetKeyState(Keys.RWin) < 0; } }

        public HotkeyWindow(bool history=false)
        {
            CreateHandle(new CreateParams { Parent = MessageOnly, Caption = history ? "LumiSnap.Clipboard.8BC33738" : Caption });
        }
        public static void NotifyFirstInstance()
        {
            var handle = FindWindowEx(MessageOnly, IntPtr.Zero, null, Caption);
            if (handle != IntPtr.Zero) PostMessage(handle, ShowSettings, IntPtr.Zero, IntPtr.Zero);
        }

        // Reserve the new combination first. A conflict or write error must not
        // take away the working shortcut.
        public string Change(Hotkey next, string path)
        {
            if (next.Key==Keys.V && next.Modifiers==Mods.Win)
                return "Win + V 是系统剪贴板快捷键，请换一组。";
            if (!next.IsValid) return "请按 Ctrl、Alt 或 Win 加字母，或使用功能键。";
            bool changed = !Registered || !next.Equals(Value);
            int nextId = id == 1 ? 2 : 1;
            if (changed && !RegisterHotKey(Handle, nextId, 0x4000u | (uint)next.Modifiers, (uint)next.Key))
                return "快捷键已被占用或被系统保留，请换一组。";
            try { if (path != null) next.Save(path); }
            catch (Exception)
            {
                if (changed) UnregisterHotKey(Handle, nextId);
                return "无法保存，请检查本地应用数据目录的写入权限。";
            }
            if (changed)
            {
                if (Registered) UnregisterHotKey(Handle, id);
                id = nextId;
                Value = next;
            }
            return null;
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == WM_HOTKEY && Registered && message.WParam.ToInt32() == id)
            {
                if (Triggered != null) Triggered();
            }
            else if (message.Msg == ShowSettings)
            {
                if (OpenSettings != null) OpenSettings();
            }
            else base.WndProc(ref message);
        }

        public void Dispose()
        {
            if (Registered) UnregisterHotKey(Handle, id);
            id = 0;
            if (Handle != IntPtr.Zero) DestroyHandle();
        }
    }
}
