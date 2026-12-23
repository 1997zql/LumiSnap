using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LumiSnap
{
    internal sealed partial class Overlay
    {
        ScrollPanel scroller;
        internal bool IsScrolling { get { return scroller!=null; } }
        internal string FinishKey;
        internal bool FinishScrolling()
        {
            if(scroller==null) return false;
            scroller.Finish(true);
            return true;
        }
        void BeginScroll()
        {
            if(scroller!=null) return;
            if(!Stitcher.Supported(Scene.Area.Size))
            {
                Ui.ErrorBox(this,"请框选可滚动内容，宽至少 72 像素、高至少 96 像素，面积小于 2400 万像素。");
                return;
            }
            var region=Scene.Area;
            region.Offset(world.Location);
            Bitmap initial=null;
            try
            {
                initial=desktop.Clone(Scene.Area,PixelFormat.Format32bppRgb);
                Capture=false;
                Hide();
                ScrollPanel.Flush();
                scroller=new ScrollPanel(region,initial,FinishKey,EndScroll);
                initial=null;
                scroller.Start();
            }
            catch(Exception ex)
            {
                if(initial!=null) initial.Dispose();
                if(scroller!=null) {scroller.Dispose();scroller=null;}
                Show();Activate();
                Ui.ErrorBox(this,"无法启动滚动截图。\n"+ex.Message);
            }
        }
        void EndScroll(Bitmap result,string message)
        {
            var old=scroller;
            scroller=null;
            if(old!=null) old.Dispose();
            if(result!=null)
            {
                var marks=Scene.CroppedMarks();
                var focus=new Point(world.Left+Scene.Area.Left+Scene.Area.Width/2,
                                    world.Top+Scene.Area.Top+Scene.Area.Height/2);
                desktop.Dispose();
                desktop=result;
                world=Screen.FromPoint(focus).Bounds;
                Bounds=world;
                Shelf.Expanded=hideTools=false;
                selected=-1;
                OpenDocument(marks);
            }
            Show();Activate();Focus();
            if(!string.IsNullOrEmpty(message)) Ui.ErrorBox(this,message);
        }
    }

    // Native scrolling stays entirely with the target application. No wheel
    // hooks, synthesized input, or screen polling outside an active session.
    internal sealed class ScrollPanel : Form
    {
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        public static void Flush() {DwmFlush();}
        readonly Timer tick=new Timer {Interval=240};
        readonly Rectangle area;
        readonly Point center;
        readonly IntPtr target;
        readonly Func<Rectangle,Bitmap> capture;
        readonly Func<Point,IntPtr> findRoot;
        readonly Stitcher join;
        readonly Action<Bitmap,string> done;
        readonly Label status;
        readonly Font normal;
        readonly bool overlaps;
        readonly string prompt;
        readonly Form outline;
        DateTime last=DateTime.UtcNow;
        bool ending,limit;
        int missed;
        string warning;
        protected override bool ShowWithoutActivation {get {return true;}}
        static void Configure(Form form)
        {
            form.FormBorderStyle=FormBorderStyle.None;
            form.AutoScaleMode=AutoScaleMode.None;
            form.StartPosition=FormStartPosition.Manual;
            form.ShowInTaskbar=false;
            form.TopMost=true;
        }
        sealed class Frame : Form
        {
            protected override bool ShowWithoutActivation {get {return true;}}
            public Frame(Rectangle area)
            {
                Configure(this);
                BackColor=Ui.Teal;
                Bounds=Rectangle.Inflate(area,2,2);
                var border=new Region(ClientRectangle);
                border.Exclude(new Rectangle(2,2,area.Width,area.Height));
                Region=border;
            }
        }

        internal static Rectangle Place(Rectangle area,Rectangle monitor,Size size)
        {
            int gap=5;
            int x=Geometry.Clamp(area.Left+(area.Width-size.Width)/2,monitor.Left,monitor.Right-size.Width);
            int y=Geometry.Clamp(area.Top,monitor.Top,monitor.Bottom-size.Height);
            if(area.Bottom+gap+size.Height<=monitor.Bottom) y=area.Bottom+gap;
            else if(area.Top-gap-size.Height>=monitor.Top) y=area.Top-gap-size.Height;
            else if(area.Right+gap+size.Width<=monitor.Right) x=area.Right+gap;
            else if(area.Left-gap-size.Width>=monitor.Left) x=area.Left-gap-size.Width;
            else y=monitor.Top;
            return new Rectangle(x,y,size.Width,size.Height);
        }
        public ScrollPanel(Rectangle region,Bitmap initial,string finishKey,Action<Bitmap,string> callback)
            :this(region,initial,finishKey,callback,Desktop.Freeze,WindowTargets.RootAt) { }

        internal ScrollPanel(Rectangle region,Bitmap initial,string finishKey,Action<Bitmap,string> callback,
            Func<Rectangle,Bitmap> grab,Func<Point,IntPtr> rootAt)
        {
            Configure(this);
            area=region;done=callback;
            center=new Point(area.Left+area.Width/2,area.Top+area.Height/2);
            capture=grab;findRoot=rootAt;
            target=findRoot(center);
            var mon=Screen.FromPoint(center).Bounds;
            float scale=Math.Min(Ui.ScaleAt(center),mon.Width/510f);
            Func<int,int> d=n=>(int)Math.Round(n*scale);
            normal=Ui.FontPx(13*scale,false);
            Font=normal;
            BackColor=Ui.Dark;
            Text="轻截 · 滚动截图";
            Bounds=Place(area,mon,new Size(d(508),d(50)));
            overlaps=Bounds.IntersectsWith(area);
            prompt=string.IsNullOrEmpty(finishKey)?"单击完成":finishKey+" 完成";
            status=new Label { Bounds=new Rectangle(d(12),0,d(328),Height),
                ForeColor=Color.White,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false };
            var cancel=new FlatButton(ButtonKind.Quiet,scale) {Text="取消",Bounds=new Rectangle(d(345),d(7),d(66),d(36))};
            var finish=new FlatButton(ButtonKind.Primary,scale) {Text="完成",Bounds=new Rectangle(d(419),d(7),d(80),d(36))};
            cancel.Click+=delegate {Finish(false);};
            finish.Click+=delegate {Finish(true);};
            Controls.AddRange(new Control[]{status,cancel,finish});
            tick.Tick+=delegate {Step();};
            outline=new Frame(area);
            join=new Stitcher(initial);
        }

        public void Start()
        {
            status.Text=overlaps?"向下滚动，顶部找回工具栏  ·  "+prompt:"在框内慢慢向下滚动  ·  "+prompt;
            outline.Show();
            Show();
            tick.Start();
        }
        void Step()
        {
            if(ending) return;
            if((DateTime.UtcNow-last).TotalSeconds>120)
            {
                Finish(false,"滚动截图已暂停超过两分钟，已返回选区。");
                return;
            }
            if(overlaps)
            {
                // Never composite our own status bar into a full-screen grab.
                // It reappears at the top edge; the registered hotkey also finishes.
                var pt=Cursor.Position;
                bool reveal=(pt.Y>=Top && pt.Y<Bottom+8 && pt.X>=Left-8 && pt.X<Right+8)
                    || (join.Segments==1 && (DateTime.UtcNow-last).TotalMilliseconds<650);
                if(reveal) {if(!Visible) Show();return;}
                if(Visible) {Hide();Flush();}
            }
            if(limit) return;
            try { Sample(); }
            catch(Exception ex){ Finish(false,"已停止截取。\n"+ex.Message); }
        }
        void Sample()
        {
            if(target==IntPtr.Zero || findRoot(center)!=target)
            {
                warning="窗口已切换，已暂停取图";
                status.Text=warning+"  ·  "+prompt;
                return;
            }
            var result=join.Add(capture(area));
            if(result==JoinResult.Limit)
            {
                limit=true;
                warning="已达长图上限，只保留已拼接部分";
                status.Text=warning+"  ·  "+prompt;
                return;
            }
            if(result==JoinResult.NoMatch)
            {
                if(++missed>=2) warning="没有可靠重叠，请向上滚回一点";
            }
            else
            {
                missed=0;warning=null;
                if(result==JoinResult.Added) last=DateTime.UtcNow;
            }
            status.Text=(warning??(join.Height+" px  ·  "+join.Segments+" 段，向下滚动"))+"  ·  "+prompt;
        }
        public void Finish(bool accept,string error=null)
        {
            if(ending) return;
            ending=true;
            tick.Stop();
            Hide();
            Bitmap result=null;
            try
            {
                if(accept)
                {
                    Flush();
                    if(!limit) Sample();
                    if(join.Segments>1)
                    {
                        result=join.Render();
                        if(limit || !string.IsNullOrEmpty(warning) || missed>0)
                            error="只合并了已匹配的内容，请核对长图末尾。";
                    }
                    else error="没有检测到可拼接的滚动。请只框选滚动内容，向下滚动后稍停，每次保留至少三分之一重叠。";
                }
            }
            catch(Exception ex){error="无法合成长图。\n"+ex.Message;}
            done(result,error);
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys key)
        {
            if(key==Keys.Escape) {Finish(false);return true;}
            if(key==Keys.Enter) {Finish(true);return true;}
            return base.ProcessCmdKey(ref msg,key);
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if(!ending && e.CloseReason==CloseReason.UserClosing)
            {
                e.Cancel=true;
                BeginInvoke((Action)delegate {Finish(false);});
            }
            base.OnFormClosing(e);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing && !IsDisposed)
            {
                tick.Dispose();
                if(join!=null) join.Dispose();
                if(outline!=null) outline.Dispose();
                if(normal!=null) normal.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
