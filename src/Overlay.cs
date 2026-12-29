using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LumiSnap
{
    internal sealed partial class Overlay : Form
    {
        private enum Drag { Idle, Select, Move, Resize, Mark, Edit, Pan }
        private Bitmap desktop;
        private Rectangle world;
        private readonly float scale;
        private readonly Font note;
        private readonly Icon appIcon;
        internal readonly Canvas Scene = new Canvas();
        internal readonly ToolShelf Shelf = new ToolShelf();
        private Drag drag;
        private Edge edge;
        private Point anchor, mouse;
        private Rectangle previous, display;
        private readonly Rectangle[] windows;
        private Rectangle hoverWindow;
        private bool hideTools, busy;
        private TextBox editor;
        private Mark typing;
        private bool HasArea { get { return Scene.Area.Width>=2 && Scene.Area.Height>=2; } }
        private bool ShowTools { get { return !busy && HasArea && drag==Drag.Idle && !hideTools; } }
        private int D(int n) { return Math.Max(1,(int)Math.Round(n*scale)); }

        public Overlay(Bitmap frozen, Rectangle bounds, Point pointer, float dpi, Icon icon,Rectangle[] targets=null)
        {
            world=bounds;
            desktop=frozen;
            scale=dpi;
            appIcon=icon;
            note=Ui.FontPx(13*dpi,true);
            Text="轻截 · 框选截图";
            FormBorderStyle=FormBorderStyle.None;
            ShowInTaskbar=false;
            TopMost=true;
            StartPosition=FormStartPosition.Manual;
            AutoScaleMode=AutoScaleMode.None;
            KeyPreview=true;
            Bounds=bounds;
            mouse=new Point(pointer.X-world.X,pointer.Y-world.Y);
            windows=targets;
            hoverWindow=WindowTargets.Pick(windows,mouse);
            display=MonitorAt(mouse);
            Cursor=Cursors.Cross;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque,true);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Bounds=world;
            Activate();
            Focus();
        }

        private Rectangle MonitorAt(Point p)
        {
            var monitor=Screen.FromPoint(new Point(p.X+world.Left,p.Y+world.Top)).Bounds;
            monitor.Offset(-world.X,-world.Y);
            monitor.Intersect(new Rectangle(Point.Empty,world.Size));
            return monitor.Width>=300 && monitor.Height>=130 ? monitor : new Rectangle(Point.Empty,world.Size);
        }

        private void PlaceTools()
        {
            if (!HasArea) return;
            if(Document) { Shelf.Place(ClientRectangle,ClientRectangle,scale);return; }
            var end=Geometry.Inside(mouse,Scene.Area);
            display=MonitorAt(end);
            var screenPoint=new Point(world.Left+end.X,world.Top+end.Y);
            Shelf.Place(Scene.Area,display,Ui.ScaleAt(screenPoint));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g=e.Graphics;
            if(Document) { PaintDocument(g);return; }
            Rectangle clip=Rectangle.Intersect(e.ClipRectangle,new Rectangle(Point.Empty,desktop.Size));
            if (clip.Width<=0 || clip.Height<=0) return;
            g.DrawImage(desktop,clip,clip,GraphicsUnit.Pixel);
            bool preview=!HasArea && drag==Drag.Idle && !hoverWindow.IsEmpty;
            var area=preview?hoverWindow:Scene.Area;
            var state=g.Save();
            if (HasArea || preview) g.ExcludeClip(area);
            using (var dim=new SolidBrush(Color.FromArgb(104,5,13,20))) g.FillRectangle(dim,clip);
            g.Restore(state);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            if (!HasArea)
            {
                if(preview)
                {
                    using(var line=new Pen(Ui.Accent,D(2)))
                        g.DrawRectangle(line,area.X+1,area.Y+1,area.Width-2,area.Height-2);
                    if(area.Top>=D(34)) SizeNote(g,area);
                }
                if (drag==Drag.Idle) Banner(g,"单击选窗口    ·    拖动框选    ·    Ctrl + A 全屏    ·    Esc 取消");
                return;
            }
            Scene.DrawMarks(g,desktop);
            PaintSelection(g);
            if (!hideTools || drag!=Drag.Idle)
            {
                using (var border=new Pen(Ui.Accent,Math.Max(1,scale)))
                    g.DrawRectangle(border,area.Left-1,area.Top-1,area.Width+1,area.Height+1);
                if (drag!=Drag.Mark && !busy)
                {
                    if (selected<0 && (drag!=Drag.Idle || Shelf.Active==Tool.Move)) DrawHandles(g,area);
                    if (drag!=Drag.Idle || area.Top>=D(32)) SizeNote(g,area);
                }
            }
            if (busy) Banner(g,"正在识别选区文字…     Esc 关闭");
            else if (ShowTools) Shelf.Paint(g,Scene,mouse);
        }

        private void Banner(Graphics g,string text)
        {
            int w=TextRenderer.MeasureText(text,note).Width+D(30);
            var r=new Rectangle(display.Left+(display.Width-w)/2,display.Top+D(35),w,D(38));
            Ui.Fill(g,r,D(8),Ui.Dark);
            Ui.Text(g,r,text,note,Color.White);
        }
        private void SizeNote(Graphics g,Rectangle area)
        {
            string text=area.Width+" × "+area.Height;
            int w=TextRenderer.MeasureText(text,note).Width+D(14);
            var r=new Rectangle(Math.Min(area.Left,ClientSize.Width-w),Math.Max(0,area.Top-D(32)),w,D(25));
            if (ShowTools && Shelf.Bounds.IntersectsWith(r)) return;
            Ui.Fill(g,r,D(5),Ui.Dark);
            Ui.Text(g,r,text,note,Color.White);
        }

        private void DrawHandles(Graphics g,Rectangle r)
        {
            int m=D(4);
            using (var line=new Pen(Ui.Teal,Math.Max(1,scale)))
            {
                for (int i=0;i<3;i++) for (int j=0;j<3;j++)
                {
                    if (i==1 && (j==1 || r.Width<D(40)) || j==1 && r.Height<D(40)) continue;
                    var dot=new Rectangle(r.Left+i*r.Width/2-m,r.Top+j*r.Height/2-m,2*m,2*m);
                    g.FillEllipse(Brushes.White,dot);
                    g.DrawEllipse(line,dot);
                }
            }
        }

        private Edge HitEdge(Point p)
        {
            if(Document) return Edge.None;
            var r=Scene.Area;
            int d=D(5);
            if (!HasArea || !Rectangle.Inflate(r,d,d).Contains(p)) return Edge.None;
            if (Shelf.Active!=Tool.Move && r.Contains(p)) return Edge.None;
            Edge hit=Edge.None;
            if (Math.Abs(p.X-r.Left)<=d) hit|=Edge.Left;
            else if (Math.Abs(p.X-r.Right)<=d) hit|=Edge.Right;
            if (Math.Abs(p.Y-r.Top)<=d) hit|=Edge.Top;
            else if (Math.Abs(p.Y-r.Bottom)<=d) hit|=Edge.Bottom;
            return hit;
        }

        private bool BypassMarks { get {return Shelf.Active!=Tool.Edit && (ModifierKeys&Keys.Shift)!=0;} }

        private Cursor CursorAt(Point p)
        {
            if (busy) return Cursors.WaitCursor;
            if (ShowTools && Shelf.Contains(p)) return Cursors.Hand;
            if(Document && !viewport.Contains(p))return Cursors.Default;
            Point source=SourcePoint(p);
            Edge handle;
            int hit=MarkAt(source,BypassMarks,out handle);
            if(handle!=Edge.None)
            {
                if(handle==Edge.Left || handle==Edge.Right)return Cursors.Cross;
                return handle==(Edge.Top|Edge.Left) || handle==(Edge.Bottom|Edge.Right)
                    ? Cursors.SizeNWSE:Cursors.SizeNESW;
            }
            switch(HitEdge(p))
            {
                case Edge.Top: case Edge.Bottom: return Cursors.SizeNS;
                case Edge.Left: case Edge.Right: return Cursors.SizeWE;
                case Edge.Top|Edge.Left: case Edge.Bottom|Edge.Right: return Cursors.SizeNWSE;
                case Edge.Top|Edge.Right: case Edge.Bottom|Edge.Left: return Cursors.SizeNESW;
            }
            if (Scene.Area.Contains(source))
            {
                if(hit>=0)return Cursors.SizeAll;
                if(Shelf.Active==Tool.Edit) return Cursors.Default;
                if (Shelf.Active==Tool.Move) return Cursors.SizeAll;
                if (Shelf.Active==Tool.Type) return Cursors.IBeam;
            }
            return Cursors.Cross;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button==MouseButtons.Right) { Escape(); return; }
            if (busy || e.Button!=MouseButtons.Left || drag!=Drag.Idle) return;
            bool hadEditor=editor!=null;
            FinishText(true);
            mouse=anchor=e.Location;
            if (ShowTools && Shelf.Contains(mouse))
            {
                int lastColor=Shelf.ColorIndex,lastWeight=Shelf.Weight;
                if (Shelf.Pick(mouse)) ApplyStyle(lastColor,lastWeight);
                else
                {
                    Tool action=Shelf.Hit(mouse);
                    if (action!=Tool.None) Run(action);
                }
                if (!IsDisposed) Invalidate();
                return;
            }
            Shelf.Expanded=false;
            if(Document && !viewport.Contains(mouse)) return;
            Point source=SourcePoint(mouse);
            edge=HitEdge(mouse);
            previous=Scene.Area;
            pendingBox=-1;
            bool bypass=BypassMarks;
            int hit=MarkAt(source,bypass,out grip);
            if(hit>=0 && (edge==Edge.None || grip!=Edge.None))
            {
                if(!StartEdit(hit,e.Clicks))return;
                Capture=true;
                return;
            }
            Deselect();
            Invalidate();
            if(hadEditor)return;
            if(Document && Shelf.Active==Tool.Move)
            {
                panStart=new Point(horizontal.Value,vertical.Value);
                drag=Drag.Pan;
            }
            else if (edge!=Edge.None) drag=Drag.Resize;
            else if (!Scene.Area.Contains(source))
            {
                if(Document) return;
                drag=Drag.Select;
                Scene.Area=Rectangle.Empty;
                display=MonitorAt(mouse);
            }
            else if (Shelf.Active==Tool.Edit) return;
            else if (Shelf.Active==Tool.Move)
            {
                if (e.Clicks>=2) { Run(Tool.Copy); return; }
                drag=Drag.Move;
            }
            else if (Shelf.Active==Tool.Type) { BeginText(source); return; }
            else
            {
                // A click inside a hollow box selects it. A drag can still
                // start a nested box or a stroke on the unpainted interior.
                if(!bypass && Shelf.Active!=Tool.Number)pendingBox=Scene.BoxAt(source);
                Scene.Draft=NewMark(source);
                drag=Drag.Mark;
            }
            Capture=true;
        }

        private Mark NewMark(Point p)
        {
            var m=new Mark { Kind=Shelf.Active,Start=p,Stroke=Shelf.Stroke,
                Color=Shelf.ColorValue,FontSize=Shelf.TextSize };
            if (m.Kind==Tool.Number) m.Serial=Scene.NextNumber;
            if (m.Kind==Tool.Mosaic) m.MosaicLevel=Shelf.MosaicLevel;
            m.Extend(MarkPoint(m,p));
            return m;
        }

        private Point MarkPoint(Mark mark,Point p)
        {
            Rectangle r=Scene.Area;
            if(mark.Kind==Tool.Number)
            {
                int pad=(int)Math.Ceiling(mark.FontSize*.76);
                r.Inflate(-Math.Min(pad,(r.Width-1)/2),-Math.Min(pad,(r.Height-1)/2));
            }
            return Geometry.Inside(p,r);
        }

        private void UpdateDrag(Point p)
        {
            p=Geometry.Inside(p,ClientRectangle);
            Point delta=new Point(p.X-anchor.X,p.Y-anchor.Y);
            switch (drag)
            {
                case Drag.Select: Scene.Area=Geometry.Between(anchor,p); break;
                case Drag.Move: Scene.Area=Geometry.Move(previous,delta.X,delta.Y,ClientRectangle); break;
                case Drag.Resize: Scene.Area=Geometry.Resize(previous,edge,delta,ClientRectangle); break;
                case Drag.Mark: Scene.Draft.Extend(MarkPoint(Scene.Draft,SourcePoint(p))); break;
                case Drag.Edit: DragEdit(SourcePoint(p),delta);break;
                case Drag.Pan: ScrollTo(panStart.X-delta.X,panStart.Y-delta.Y);break;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point before=mouse;
            mouse=e.Location;
            if (busy) return;
            if (drag==Drag.Idle)
            {
                Cursor=CursorAt(mouse);
                if(!HasArea)
                {
                    var hit=WindowTargets.Pick(windows,mouse);
                    if(hit!=hoverWindow || !display.Contains(mouse))
                    {
                        hoverWindow=hit;
                        display=MonitorAt(mouse);
                        Invalidate();
                    }
                    return;
                }
                if (ShowTools && (Shelf.Contains(mouse) || Shelf.Contains(before)))
                {
                    Rectangle dirty=Rectangle.Inflate(Shelf.Bounds,D(120),D(140));
                    Invalidate(dirty);
                }
                return;
            }
            Rectangle last=Scene.Area;
            UpdateDrag(mouse);
            if(drag==Drag.Edit || drag==Drag.Pan) Invalidate();
            else if (drag==Drag.Mark)
            {
                Rectangle region=Geometry.Between(mouse,before);
                if (Shelf.Active!=Tool.Ink) region=Rectangle.Union(region,Geometry.Between(anchor,mouse));
                Invalidate(Rectangle.Inflate(region,D(32),D(32)));
            }
            else if (last.IsEmpty || !HasArea) Invalidate();
            else Invalidate(Rectangle.Inflate(Rectangle.Union(last,Scene.Area),D(155),D(45)));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (drag!=Drag.Idle && e.Button==MouseButtons.Left)
            {
                mouse=e.Location;
                UpdateDrag(mouse);
                if (drag==Drag.Mark)
                {
                    if(pendingBox>=0 && Math.Abs(mouse.X-anchor.X)<D(3) && Math.Abs(mouse.Y-anchor.Y)<D(3))
                    {
                        Scene.Draft=null;
                        SelectMark(pendingBox);
                    }
                    else Scene.Commit();
                }
                if (drag==Drag.Edit)
                {
                    if(Scene.Draft!=Scene.At(selected)) Scene.Commit();
                    else {Scene.Replacing=-1;Scene.Draft=null;}
                }
                if(drag==Drag.Select && previous.IsEmpty &&
                    Math.Abs(anchor.X-mouse.X)<D(4) && Math.Abs(anchor.Y-mouse.Y)<D(4))
                    Scene.Area=WindowTargets.Pick(windows,anchor);
                if (!HasArea) Scene.Area=previous;
                else if (drag==Drag.Select) { Shelf.Active=Tool.Move; hideTools=false; }
                drag=Drag.Idle;
                Capture=false;
                PlaceTools();
                Cursor=CursorAt(mouse);
                Invalidate();
            }
            base.OnMouseUp(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (drag!=Drag.Idle && !Capture && !Disposing) CancelDrag();
        }

        private void CancelDrag()
        {
            drag=Drag.Idle;
            Scene.Draft=null;
            Scene.Replacing=-1;
            if(Document) { Invalidate();Capture=false;return; }
            Scene.Area=previous;
            Capture=false;
            PlaceTools();
            Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            // Exit cleanly if the monitor topology changes while selecting.
            if (m.Msg==0x7e && Visible) { Close(); return; }
            base.WndProc(ref m);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if(scroller!=null) { scroller.Dispose();scroller=null; }
                FinishText(false);
                Shelf.Dispose();
                note.Dispose();
                desktop.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
