using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace LumiSnap
{
    internal sealed partial class Mark
    {
        // Committed marks do not mutate. Reuse the measured bounds during
        // pointer movement, but always measure a new edit independently.
        private Rectangle hitBounds;
        public Mark Shifted(int dx,int dy)
        {
            Mark result=(Mark)MemberwiseClone();
            result.hitBounds=Rectangle.Empty;
            result.Start.Offset(dx,dy);
            result.End.Offset(dx,dy);
            result.Points=new List<Point>(Points.Count);
            foreach(var pt in Points) result.Points.Add(new Point(pt.X+dx,pt.Y+dy));
            return result;
        }

        public Rectangle Frame()
        {
            if(Kind==Tool.Number)
            {
                int r=(int)Math.Ceiling(FontSize*.78f);
                return new Rectangle(End.X-r,End.Y-r,2*r+1,2*r+1);
            }
            if(Kind==Tool.Type)
            {
                using(var f=Ui.FontPx(FontSize,true))
                {
                    var size=TextRenderer.MeasureText(Content,f,new Size(Math.Max(1,TextWidth),30000),
                        TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.WordBreak);
                    return new Rectangle(Start,size);
                }
            }
            var box=Geometry.Between(Start,End);
            if(Kind==Tool.Ink)
                foreach(var pt in Points) box=Rectangle.Union(box,new Rectangle(pt,new Size(1,1)));
            return box;
        }

        static bool NearLine(Point p,Point a,Point b,int tolerance)
        {
            double dx=b.X-a.X,dy=b.Y-a.Y;
            double t=((p.X-a.X)*dx+(p.Y-a.Y)*dy)/Math.Max(1,dx*dx+dy*dy);
            t=Math.Max(0,Math.Min(1,t));
            double x=a.X+t*dx-p.X,y=a.Y+t*dy-p.Y;
            return x*x+y*y<=tolerance*tolerance;
        }
        public bool Hit(Point p,int tolerance)
        {
            if(Kind==Tool.Mask || Kind==Tool.Mosaic)return Frame().Contains(p);
            tolerance+=Stroke/2;
            if(hitBounds.IsEmpty)hitBounds=Frame();
            var frame=hitBounds;
            if(!Rectangle.Inflate(frame,tolerance,tolerance).Contains(p)) return false;
            if(Kind==Tool.Box) return !Rectangle.Inflate(frame,-tolerance,-tolerance).Contains(p);
            if(Kind==Tool.Arrow) return NearLine(p,Start,End,tolerance);
            if(Kind==Tool.Ink && Points.Count>1)
            {
                for(int i=1;i<Points.Count;i++)
                    if(NearLine(p,Points[i-1],Points[i],tolerance)) return true;
                return false;
            }
            return true;
        }
    }

    internal sealed partial class Canvas
    {
        // History stores only affected vector objects, never a stack of bitmap copies.
        sealed class Change { public int At; public Mark Before,After; }
        readonly List<Change> changes=new List<Change>();
        int cursor;
        public int Replacing=-1;
        public Mark At(int index) { return index<0 || index>=count ? null : marks[index]; }
        public int Hit(Point p,int tolerance,bool includeBoxInterior=true)
        {
            int mosaic=-1;
            for(int i=count-1;i>=0;i--)
            {
                if(!marks[i].Hit(p,tolerance))continue;
                if(marks[i].Kind!=Tool.Mosaic)return i;
                if(mosaic<0)mosaic=i;
            }
            if(mosaic>=0)return mosaic;
            return includeBoxInterior?BoxAt(p):-1;
        }
        public int BoxAt(Point p)
        {
            for(int i=count-1;i>=0;i--) if(marks[i].Kind==Tool.Box && marks[i].Frame().Contains(p)) return i;
            return -1;
        }
        void Apply(int index,Mark oldValue,Mark newValue)
        {
            if(oldValue==null) marks.Insert(index,newValue);
            else if(newValue==null) marks.RemoveAt(index);
            else marks[index]=newValue;
        }
        public void Replace(int index,Mark next)
        {
            var old=At(index);
            if(index<0 || index>count || old==next) return;
            if(CanRedo) changes.RemoveRange(cursor,changes.Count-cursor);
            changes.Add(new Change {At=index,Before=old,After=next});
            Apply(index,old,next);
            cursor++;
        }
        public void Undo()
        {
            if(!CanUndo) return;
            var c=changes[--cursor];
            Apply(c.At,c.After,c.Before);
        }
        public void Redo()
        {
            if(!CanRedo) return;
            var c=changes[cursor++];
            Apply(c.At,c.Before,c.After);
        }
        public List<Mark> CroppedMarks()
        {
            var result=new List<Mark>();
            foreach(var mark in marks)
                if(Area.IntersectsWith(Rectangle.Inflate(mark.Frame(),mark.Stroke+2,mark.Stroke+2)))
                    result.Add(mark.Shifted(-Area.Left,-Area.Top));
            return result;
        }
        public void Restore(IEnumerable<Mark> source)
        {
            marks.Clear();
            changes.Clear();
            cursor=0; Replacing=-1; Draft=null;
            if(source!=null)
                foreach(var mark in source) marks.Add(mark.Shifted(0,0));
        }
    }

    // One short-lived in-memory original and its independent vector objects.
    // This data is never embedded in a PNG, clipboard image or pinned picture.
    internal sealed class RecentShot : IDisposable
    {
        readonly MemoryStream png=new MemoryStream();
        internal readonly List<Mark> Marks;
        public RecentShot(Bitmap source,Canvas scene)
        {
            using(var crop=source.Clone(scene.Area,PixelFormat.Format32bppRgb))
                crop.Save(png,ImageFormat.Png);
            Marks=scene.CroppedMarks();
        }
        public Bitmap Open()
        {
            png.Position=0;
            using(var decoded=new Bitmap(png))
                return decoded.Clone(new Rectangle(Point.Empty,decoded.Size),PixelFormat.Format32bppRgb);
        }
        public void Dispose()
        {
            if(!png.CanRead) return;
            Array.Clear(png.GetBuffer(),0,(int)png.Length);
            Marks.Clear();
            png.Dispose();
        }
    }
}
