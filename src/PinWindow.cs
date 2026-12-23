using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace LumiSnap
{
    // An unowned, modeless window keeps just the flattened crop. It must never
    // retain the original desktop or the overlay's undo history.
    internal sealed class PinWindow : Form
    {
        readonly Bitmap picture;
        readonly ContextMenuStrip menu=new ContextMenuStrip();
        Point grip;
        bool dragging;
        double zoom=1;
        public PinWindow(Bitmap pixels,Point origin)
        {
            picture=pixels;
            Text="轻截 · 贴图";
            ShowInTaskbar=false;
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None;
            TopMost=true;
            Cursor=Cursors.SizeAll;
            SetStyle(ControlStyles.UserPaint|ControlStyles.Opaque|ControlStyles.AllPaintingInWmPaint|
                     ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            var monitor=Screen.FromPoint(origin).WorkingArea;
            zoom=Math.Min(1,Math.Min((monitor.Width-8.0)/picture.Width,(monitor.Height-8.0)/picture.Height));
            int w=(int)Math.Round(picture.Width*zoom)+2,h=(int)Math.Round(picture.Height*zoom)+2;
            Bounds=new Rectangle(Geometry.Clamp(origin.X-1,monitor.Left,monitor.Right-w),
                Geometry.Clamp(origin.Y-1,monitor.Top,monitor.Bottom-h),w,h);
            menu.ShowImageMargin=false;
            ActionItem("复制图片","Ctrl + C",Copy);
            ActionItem("另存为 PNG","Ctrl + S",Save);
            ActionItem("恢复原始大小","Ctrl + 0",ResetZoom);
            menu.Items.Add(new ToolStripSeparator());
            ActionItem("关闭贴图","Esc",Close);
            ContextMenuStrip=menu;
        }

        void ActionItem(string title,string key,Action action)
        {
            var item=new ToolStripMenuItem(title) {ShortcutKeyDisplayString=key};
            item.Click+=delegate {action();};
            menu.Items.Add(item);
        }
        void Copy()
        {
            try { Overlay.CopyImage(picture); }
            catch(Exception ex) { Ui.ErrorBox(this,"无法复制贴图，请重试。\n"+ex.Message); }
        }
        void Save()
        {
            try
            {
                string file=Overlay.SelectPng(this);
                if(file!=null) picture.Save(file,ImageFormat.Png);
            }
            catch(Exception ex) { Ui.ErrorBox(this,"无法保存贴图，请换个位置再试。\n"+ex.Message); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            var r=Rectangle.Inflate(ClientRectangle,-1,-1);
            if(r.Size==picture.Size) g.DrawImageUnscaled(picture,1,1);
            else if(r.Width>0 && r.Height>0)
            {
                g.InterpolationMode=InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                using(var attrs=new ImageAttributes())
                {
                    attrs.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(picture,r,0,0,picture.Width,picture.Height,GraphicsUnit.Pixel,attrs);
                }
            }
            using(var pen=new Pen(Ui.Teal)) g.DrawRectangle(pen,0,0,ClientSize.Width-1,ClientSize.Height-1);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(e.Button!=MouseButtons.Left) return;
            if(e.Clicks>=2) {Close();return;}
            grip=e.Location;
            dragging=true;
            Capture=true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if(!dragging) return;
            Location=new Point(Left+e.X-grip.X,Top+e.Y-grip.Y);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            dragging=false;
            Capture=false;
            base.OnMouseUp(e);
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if(!Capture) dragging=false;
            base.OnMouseCaptureChanged(e);
        }
        void ResetZoom() { ZoomAt(new Point(Width/2,Height/2),1); }
        internal void ZoomAt(Point focus,double requested)
        {
            // Keep the pixel under the pointer fixed. Limit surface size when
            // zooming large images so a huge back buffer is never allocated.
            var monitor=Screen.FromPoint(new Point(Left+focus.X,Top+focus.Y)).WorkingArea;
            double min=Math.Min(1,Math.Max(.1,24.0/Math.Min(picture.Width,picture.Height)));
            double max=Math.Max(1,Math.Min(6,Math.Min(monitor.Width*1.5/picture.Width,
                monitor.Height*1.5/picture.Height)));
            double next=Math.Max(min,Math.Min(max,requested));
            int w=(int)Math.Round(picture.Width*next)+2,h=(int)Math.Round(picture.Height*next)+2;
            int left=Left+focus.X-(int)Math.Round(focus.X*w/(double)Width);
            int top=Top+focus.Y-(int)Math.Round(focus.Y*h/(double)Height);
            int inset=Math.Min(20,Math.Min(w,h));
            Bounds=new Rectangle(Geometry.Clamp(left,monitor.Left-w+inset,monitor.Right-inset),
                Geometry.Clamp(top,monitor.Top-h+inset,monitor.Bottom-inset),w,h);
            zoom=next;
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if(!dragging) ZoomAt(e.Location,zoom*Math.Pow(1.15,e.Delta/120.0));
            base.OnMouseWheel(e);
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keys)
        {
            if(keys==Keys.Escape) { Close();return true; }
            if(keys==(Keys.Control|Keys.C)) { Copy();return true; }
            if(keys==(Keys.Control|Keys.S)) { Save();return true; }
            if(keys==(Keys.Control|Keys.D0) || keys==(Keys.Control|Keys.NumPad0)) { ResetZoom();return true; }
            return base.ProcessCmdKey(ref msg,keys);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing && !IsDisposed)
            {
                menu.Dispose();
                picture.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
