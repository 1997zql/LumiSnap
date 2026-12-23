using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LumiSnap
{
    internal sealed partial class Overlay
    {
        internal bool Document {get; private set;}
        Rectangle viewport;
        Point origin,panStart;
        HScrollBar horizontal;
        VScrollBar vertical;
        Point SourcePoint(Point client) { return new Point(client.X-origin.X,client.Y-origin.Y); }

        // All marks use original pixels. Only the portion within the monitor is painted.
        internal void OpenDocument(IEnumerable<Mark> marks)
        {
            Document=true;
            Text="轻截 · 编辑截图";
            display=ClientRectangle;
            Scene.Area=new Rectangle(Point.Empty,desktop.Size);
            Scene.Restore(marks);
            Shelf.Active=Tool.Edit;
            Shelf.Docked=true;
            PlaceTools();
            viewport=Rectangle.FromLTRB(D(12),D(46),Width-D(12),Shelf.Bounds.Top-D(10));
            int size=SystemInformation.VerticalScrollBarWidth;
            bool v=desktop.Height>viewport.Height;
            bool h=desktop.Width>viewport.Width-(v?size:0);
            if(h && desktop.Height>viewport.Height-size) v=true;
            if(v) viewport.Width-=size;
            if(h) viewport.Height-=size;
            horizontal=new HScrollBar {Visible=h, Bounds=new Rectangle(viewport.X,viewport.Bottom,viewport.Width,size)};
            vertical=new VScrollBar {Visible=v, Bounds=new Rectangle(viewport.Right,viewport.Y,size,viewport.Height)};
            SetupBar(horizontal,desktop.Width,viewport.Width);
            SetupBar(vertical,desktop.Height,viewport.Height);
            SyncView();
        }
        void SetupBar(ScrollBar bar,int length,int page)
        {
            bar.Maximum=Math.Max(page,length)-1;
            bar.LargeChange=page;
            bar.SmallChange=D(36);
            bar.TabStop=false;
            bar.ValueChanged+=delegate { FinishText(true);SyncView(); };
            Controls.Add(bar);
        }
        void SyncView()
        {
            origin=new Point(viewport.Left+Math.Max(0,(viewport.Width-desktop.Width)/2)-horizontal.Value,
                viewport.Top+Math.Max(0,(viewport.Height-desktop.Height)/2)-vertical.Value);
            Invalidate();
        }
        internal void ScrollTo(int x,int y)
        {
            horizontal.Value=Geometry.Clamp(x,0,Math.Max(0,desktop.Width-viewport.Width));
            vertical.Value=Geometry.Clamp(y,0,Math.Max(0,desktop.Height-viewport.Height));
        }
        bool ScrollKey(Keys key)
        {
            int x=horizontal.Value,y=vertical.Value;
            switch(key)
            {
                case Keys.PageDown:y+=viewport.Height-D(32);break;
                case Keys.PageUp:y-=viewport.Height-D(32);break;
                case Keys.Home:y=0;break;
                case Keys.End:y=desktop.Height;break;
                case Keys.Down:y+=D(40);break;
                case Keys.Up:y-=D(40);break;
                case Keys.Left:x-=D(40);break;
                case Keys.Right:x+=D(40);break;
                default:return false;
            }
            ScrollTo(x,y);return true;
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if(!Document || drag!=Drag.Idle || editor!=null) {base.OnMouseWheel(e);return;}
            int distance=e.Delta*D(112)/120;
            bool side=(ModifierKeys&Keys.Shift)!=0 || desktop.Height<=viewport.Height;
            ScrollTo(horizontal.Value-(side?distance:0),vertical.Value-(side?0:distance));
        }
        void PaintDocument(Graphics g)
        {
            g.Clear(Color.FromArgb(47,60,70));
            var state=g.Save();
            g.SetClip(viewport,CombineMode.Intersect);
            var destination=Rectangle.Intersect(viewport,new Rectangle(origin,desktop.Size));
            var source=destination;
            source.Offset(-origin.X,-origin.Y);
            g.DrawImage(desktop,destination,source,GraphicsUnit.Pixel);
            g.TranslateTransform(origin.X,origin.Y);
            Scene.DrawMarks(g);
            PaintSelection(g);
            g.Restore(state);
            string title=desktop.Width+" × "+desktop.Height+"      ";
            if(drag==Drag.Pan) title+="拖动浏览";
            else if(selected>=0) title+="拖动移动    ·    双击文字修改    ·    Delete 删除";
            else if(Shelf.Active==Tool.Edit) title+="点击标注编辑    ·    滚轮浏览    ·    Enter 复制";
            else title+="滚轮浏览    ·    E 编辑标注    ·    Enter 复制";
            Ui.Text(g,new Rectangle(0,0,Width,D(44)),title,note,Color.White);
            if(busy) Banner(g,"正在识别文字…");
            else if(ShowTools) Shelf.Paint(g,Scene,mouse);
        }
    }
}
