using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LumiSnap
{
    internal sealed partial class Overlay
    {
        int selected=-1,pendingBox=-1;
        int savedColor,savedWeight,savedLevel;
        Edge grip;
        static bool Resizable(Mark m) { return m.Kind==Tool.Box || m.Kind==Tool.Mask || m.Kind==Tool.Mosaic || m.Kind==Tool.Arrow; }

        void Deselect()
        {
            if(selected<0)return;
            selected=-1;
            Shelf.Target=Tool.None;
            Shelf.ColorIndex=savedColor;
            Shelf.Weight=savedWeight;
            Shelf.MosaicLevel=savedLevel;
        }
        void SelectMark(int index)
        {
            var mark=Scene.At(index);
            if(mark==null)return;
            if(selected<0)
            {
                savedColor=Shelf.ColorIndex;
                savedWeight=Shelf.Weight;
                savedLevel=Shelf.MosaicLevel;
            }
            selected=index;
            Shelf.Target=mark.Kind;
            if(mark.Kind==Tool.Mosaic)Shelf.MosaicLevel=mark.MosaicLevel;
            else if(mark.Kind!=Tool.Mask)
            {
                int color=Array.IndexOf(ToolShelf.Colors,mark.Color);
                if(color>=0)Shelf.ColorIndex=color;
                Shelf.Weight=mark.FontSize<D(19)?0:mark.FontSize>D(25)?2:1;
            }
        }

        // The drawing tool stays armed. Shift deliberately starts a new mark
        // where an existing one would otherwise intercept the press.
        int MarkAt(Point source,bool bypass,out Edge handle)
        {
            handle=Edge.None;
            if(bypass || !Scene.Area.Contains(source))return -1;
            handle=GripAt(Scene.At(selected),source);
            if(handle!=Edge.None)return selected;
            int hit=Scene.Hit(source,D(4),Shelf.Active==Tool.Move || Shelf.Active==Tool.Edit);
            if(hit>=0)return hit;
            var current=Scene.At(selected);
            if(current!=null && current.Kind==Tool.Box && current.Frame().Contains(source))return selected;
            return -1;
        }

        Edge GripAt(Mark m,Point p)
        {
            if(m==null || !Resizable(m)) return Edge.None;
            int t=D(7);
            if(m.Kind==Tool.Arrow)
            {
                if(Math.Abs(m.Start.X-p.X)<=t && Math.Abs(m.Start.Y-p.Y)<=t) return Edge.Left;
                if(Math.Abs(m.End.X-p.X)<=t && Math.Abs(m.End.Y-p.Y)<=t) return Edge.Right;
                return Edge.None;
            }
            var r=m.Frame();
            Edge x=Math.Abs(r.Left-p.X)<=t?Edge.Left:Math.Abs(r.Right-1-p.X)<=t?Edge.Right:Edge.None;
            Edge y=Math.Abs(r.Top-p.Y)<=t?Edge.Top:Math.Abs(r.Bottom-1-p.Y)<=t?Edge.Bottom:Edge.None;
            return x!=Edge.None && y!=Edge.None ? x|y : Edge.None;
        }
        bool StartEdit(int index,int clicks)
        {
            SelectMark(index);
            var mark=Scene.At(selected);
            Invalidate();
            if(mark==null) return false;
            if(clicks>=2 && mark.Kind==Tool.Type) { BeginText(mark.Start,mark); return false; }
            Scene.Replacing=selected;
            Scene.Draft=mark;
            drag=Drag.Edit;
            return true;
        }
        void DragEdit(Point p,Point delta)
        {
            Mark original=Scene.At(selected);
            if(original==null) return;
            if(Math.Abs(delta.X)<D(3) && Math.Abs(delta.Y)<D(3))
            {
                Scene.Draft=original;
                return;
            }
            if(grip==Edge.None)
            {
                var box=original.Frame();
                int dx=Geometry.Clamp(delta.X,Math.Min(0,Scene.Area.Left-box.Left),Math.Max(0,Scene.Area.Right-box.Right));
                int dy=Geometry.Clamp(delta.Y,Math.Min(0,Scene.Area.Top-box.Top),Math.Max(0,Scene.Area.Bottom-box.Bottom));
                Scene.Draft=dx==0 && dy==0?original:original.Shifted(dx,dy);
                return;
            }
            var next=original.Shifted(0,0);
            if(original.Kind==Tool.Arrow)
            {
                if(grip==Edge.Left) next.Start=Geometry.Inside(p,Scene.Area);
                else next.End=Geometry.Inside(p,Scene.Area);
            }
            else
            {
                var box=Geometry.Resize(original.Frame(),grip,delta,Scene.Area);
                next.Start=box.Location;
                next.End=new Point(box.Right-1,box.Bottom-1);
            }
            Scene.Draft=next;
        }
        void ApplyStyle(int oldColor,int oldWeight)
        {
            var current=Scene.At(selected);
            if(current==null || current.Kind==Tool.Mask)return;
            if(current.Kind==Tool.Mosaic)
            {
                if(current.MosaicLevel==Shelf.MosaicLevel)return;
                var changed=current.Shifted(0,0);
                changed.MosaicLevel=Shelf.MosaicLevel;
                Scene.Replace(selected,changed);
                return;
            }
            if(oldColor==Shelf.ColorIndex && oldWeight==Shelf.Weight)return;
            var next=current.Shifted(0,0);
            if(oldColor!=Shelf.ColorIndex) next.Color=Shelf.ColorValue;
            if(oldWeight!=Shelf.Weight) {next.FontSize=Shelf.TextSize;next.Stroke=Shelf.Stroke;}
            Scene.Replace(selected,next);
        }
        void PaintSelection(Graphics g)
        {
            if(hideTools || busy || editor!=null) return;
            Mark mark=drag==Drag.Edit?Scene.Draft:Scene.At(selected);
            if(mark==null) return;
            var r=mark.Frame();
            var state=g.Save();
            g.SetClip(Scene.Area,CombineMode.Intersect);
            using(var dark=new Pen(Ui.Teal,D(1)))
            using(var white=new Pen(Color.White,D(1)))
            {
                var boundary=Rectangle.Inflate(r,D(3),D(3));
                g.DrawRectangle(white,boundary);
                dark.DashStyle=DashStyle.Dash;
                g.DrawRectangle(dark,boundary);
                dark.DashStyle=DashStyle.Solid;
                if(Resizable(mark))
                {
                    Point[] anchors=mark.Kind==Tool.Arrow?new[]{mark.Start,mark.End}:
                        new[]{r.Location,new Point(r.Right-1,r.Top),new Point(r.Right-1,r.Bottom-1),new Point(r.Left,r.Bottom-1)};
                    foreach(Point a in anchors)
                    {
                        var dot=new Rectangle(a.X-D(4),a.Y-D(4),D(8),D(8));
                        g.FillRectangle(Brushes.White,dot);
                        g.DrawRectangle(dark,dot);
                    }
                }
            }
            g.Restore(state);
        }
    }
}
