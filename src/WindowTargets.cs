using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;

namespace LumiSnap
{
    internal static class WindowTargets
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Bounds { public int Left,Top,Right,Bottom; }
        delegate bool Callback(IntPtr hwnd,IntPtr arg);
        [DllImport("user32.dll")] static extern bool EnumWindows(Callback callback,IntPtr arg);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Bounds rect);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,int flags);
        [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")]
        static extern int Frame(IntPtr hwnd,int attribute,out Bounds bounds,int bytes);
        [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")]
        static extern int State(IntPtr hwnd,int attribute,out int result,int bytes);

        public static IntPtr RootAt(Point point)
        {
            return GetAncestor(WindowFromPoint(point),2);
        }

        // Take geometry in front-to-back order exactly once, before the overlay
        // exists. No window text, process information or screen contents are queried.
        public static Rectangle[] Read(Rectangle world)
        {
            var list=new List<Rectangle>();
            var shell=GetShellWindow();
            EnumWindows(delegate(IntPtr hwnd,IntPtr ignored)
            {
                int cloaked;
                if(hwnd==shell || !IsWindowVisible(hwnd) || IsIconic(hwnd) ||
                   State(hwnd,14,out cloaked,4)==0 && cloaked!=0) return true;
                Bounds r;
                if(Frame(hwnd,9,out r,16)!=0 && !GetWindowRect(hwnd,out r)) return true;
                Rectangle clipped=Rectangle.Intersect(world,Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom));
                if(clipped.Width>=32 && clipped.Height>=22)
                {
                    clipped.Offset(-world.X,-world.Y);
                    list.Add(clipped);
                }
                return true;
            },IntPtr.Zero);
            return list.ToArray();
        }

        public static Rectangle Pick(Rectangle[] windows,Point p)
        {
            if(windows!=null)
                foreach(var window in windows) if(window.Contains(p)) return window;
            return Rectangle.Empty;
        }
    }
}
