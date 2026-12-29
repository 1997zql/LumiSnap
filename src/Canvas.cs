using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LumiSnap
{
    internal static class Desktop
    {
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll", SetLastError = true)]
        static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int left, int top, uint operation);

        public static Bitmap Freeze(Rectangle bounds)
        {
            IntPtr src = GetDC(IntPtr.Zero);
            if (src == IntPtr.Zero) throw new InvalidOperationException("当前桌面无法截取。");
            try { return CopyPixels(src, bounds, true); }
            finally { ReleaseDC(IntPtr.Zero, src); }
        }

        internal static Bitmap CopyPixels(IntPtr src, Rectangle bounds, bool layered)
        {
            var image = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppRgb);
            try
            {
                using (var g = Graphics.FromImage(image))
                {
                    IntPtr dst = g.GetHdc();
                    try
                    {
                        if (!BitBlt(dst, 0, 0, bounds.Width, bounds.Height, src,
                            bounds.Left, bounds.Top, layered ? 0x40CC0020u : 0x00CC0020u))
                            throw new Win32Exception(Marshal.GetLastWin32Error());
                    }
                    finally { g.ReleaseHdc(dst); }
                }
                return image;
            }
            catch { image.Dispose(); throw; }
        }
    }

    internal enum Tool { Move, Edit, Box, Arrow, Ink, Type, Number, Mask, Mosaic, Style, Undo, Redo, Scroll, Ocr, Pin, Save, Cancel, Copy, None }

    [Flags]
    internal enum Edge { None = 0, Left = 1, Top = 2, Right = 4, Bottom = 8 }

    internal static class Geometry
    {
        public static int Clamp(int n, int min, int max) { return Math.Max(min, Math.Min(n, max)); }
        public static Point Inside(Point p, Rectangle r)
        {
            return new Point(Clamp(p.X, r.Left, r.Right - 1), Clamp(p.Y, r.Top, r.Bottom - 1));
        }
        public static Rectangle Between(Point p, Point q)
        {
            return Rectangle.FromLTRB(Math.Min(p.X, q.X), Math.Min(p.Y, q.Y),
                Math.Max(p.X, q.X) + 1, Math.Max(p.Y, q.Y) + 1);
        }
        public static Rectangle Move(Rectangle initial, int dx, int dy, Rectangle limit)
        {
            return new Rectangle(Clamp(initial.Left + dx, limit.Left, limit.Right - initial.Width),
                Clamp(initial.Top + dy, limit.Top, limit.Bottom - initial.Height), initial.Width, initial.Height);
        }
        public static Rectangle Resize(Rectangle r, Edge side, Point delta, Rectangle limit)
        {
            int l = r.Left, t = r.Top, b = r.Bottom, x = r.Right;
            if ((side & Edge.Left) != 0) l = Clamp(l + delta.X, limit.Left, x - 2);
            if ((side & Edge.Right) != 0) x = Clamp(x + delta.X, l + 2, limit.Right);
            if ((side & Edge.Top) != 0) t = Clamp(t + delta.Y, limit.Top, b - 2);
            if ((side & Edge.Bottom) != 0) b = Clamp(b + delta.Y, t + 2, limit.Bottom);
            return Rectangle.FromLTRB(l, t, x, b);
        }
    }

    internal sealed partial class Mark
    {
        public Tool Kind;
        public Point Start, End;
        public Color Color;
        public int Stroke, FontSize, TextWidth, Serial;
        public int MosaicLevel=1;
        public string Content;
        public List<Point> Points = new List<Point>();

        public void Extend(Point p)
        {
            hitBounds=Rectangle.Empty;
            End = p;
            if (Kind == Tool.Ink && (Points.Count == 0 || p != Points[Points.Count - 1])) Points.Add(p);
        }

        public bool Visible
        {
            get
            {
                if (Kind == Tool.Type) return !string.IsNullOrWhiteSpace(Content);
                if (Kind == Tool.Number) return Serial>0;
                if (Kind == Tool.Ink) return Points.Count > 0;
                if (Kind == Tool.Box || Kind == Tool.Mosaic) return Start.X != End.X && Start.Y != End.Y;
                return Start != End;
            }
        }

        public void Draw(Graphics g)
        {
            if (!Visible) return;
            if (Kind==Tool.Mask)
            {
                // Use an opaque pixel-aligned fill, including all four edges.
                var old=g.SmoothingMode;
                g.SmoothingMode=SmoothingMode.None;
                using (var fill=new SolidBrush(Ui.Dark))
                    g.FillRectangle(fill,Geometry.Between(Start,End));
                g.SmoothingMode=old;
                return;
            }
            if (Kind==Tool.Number)
            {
                string value=Serial.ToString();
                float r=FontSize*0.70f;
                float size=FontSize*(value.Length==1 ? .89f : value.Length==2 ? .78f : 1.6f/value.Length);
                var rect=new RectangleF(End.X-r,End.Y-r,2*r,2*r);
                bool light=Color.R*299+Color.G*587+Color.B*114>153000;
                using (var fill=new SolidBrush(Color))
                using (var border=new Pen(light?Ui.Dark:Color.White,Math.Max(1f,FontSize*.073f)))
                using (var font=Ui.FontPx(size,true))
                using (var fmt=new StringFormat { Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,
                         FormatFlags=StringFormatFlags.NoWrap })
                {
                    g.FillEllipse(fill,rect);
                    g.DrawEllipse(border,rect);
                    g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    g.DrawString(value,font,light?Brushes.Black:Brushes.White,new PointF(End.X,End.Y),fmt);
                }
                return;
            }
            if (Kind == Tool.Type)
            {
                using (Font f = Ui.FontPx(FontSize, true))
                {
                    // Draw in the same GDI+ coordinates as the boxes. TextRenderer can
                    // apply a second viewport offset to a translated image DC.
                    var rect = new RectangleF(Start.X,Start.Y,TextWidth,30000);
                    g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    using (var halo=new SolidBrush(Color.GetBrightness()>0.67f?Color.FromArgb(26,32,36):Color.White))
                    using (var ink=new SolidBrush(Color))
                    using (var fmt=StringFormat.GenericTypographic)
                    {
                        foreach (Point d in new[] {new Point(-1,0), new Point(1,0), new Point(0,-1), new Point(0,1)})
                        {
                            var shadow = rect;
                            shadow.Offset(d);
                            g.DrawString(Content,f,halo,shadow,fmt);
                        }
                        g.DrawString(Content,f,ink,rect,fmt);
                    }
                }
                return;
            }
            using (var pen = new Pen(Color, Stroke))
            {
                pen.LineJoin = LineJoin.Round;
                pen.StartCap = pen.EndCap = LineCap.Round;
                if (Kind == Tool.Box)
                {
                    var r = Geometry.Between(Start, End);
                    g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
                }
                else if (Kind == Tool.Arrow)
                {
                    double dx = End.X - Start.X, dy = End.Y - Start.Y;
                    double distance = Math.Sqrt(dx * dx + dy * dy);
                    double size = Math.Min(distance * 0.54, Stroke * 3.3 + 4);
                    float x = (float)(size * dx / distance), y = (float)(size * dy / distance);
                    var basePoint = new PointF(End.X - x, End.Y - y);
                    g.DrawLine(pen, Start, basePoint);
                    using (var brush = new SolidBrush(Color))
                        g.FillPolygon(brush, new[] { (PointF)End, new PointF(basePoint.X + 0.48f*y, basePoint.Y - 0.48f*x),
                            new PointF(basePoint.X - 0.48f*y, basePoint.Y + 0.48f*x) });
                }
                else if (Kind == Tool.Ink)
                {
                    if (Points.Count > 1) g.DrawLines(pen, Points.ToArray());
                    else using (var brush = new SolidBrush(Color))
                        g.FillEllipse(brush, Start.X - Stroke / 2f, Start.Y - Stroke / 2f, Stroke, Stroke);
                }
            }
        }
    }

    internal sealed partial class Canvas
    {
        private readonly List<Mark> marks = new List<Mark>();
        private int count { get { return marks.Count; } }
        public Rectangle Area;
        public Mark Draft;
        public bool CanUndo { get { return cursor > 0; } }
        public bool CanRedo { get { return cursor < changes.Count; } }
        public int NextNumber
        {
            get
            {
                for(int i=count-1;i>=0;--i) if(marks[i].Kind==Tool.Number) return marks[i].Serial+1;
                return 1;
            }
        }

        public void Commit()
        {
            if (Draft != null && Draft.Visible) Replace(Replacing<0?count:Replacing,Draft);
            Replacing=-1;
            Draft = null;
        }

        private Mark PreviewAt(int i)
        {
            return i==Replacing || i==count ? Draft : marks[i];
        }

        public void DrawMarks(Graphics g,Bitmap source)
        {
            var state = g.Save();
            g.SetClip(Area, CombineMode.Intersect);
            int n=count+(Draft!=null && Replacing<0?1:0);
            // Mosaic filters the screenshot underneath the vector annotations.
            // Both preview and output sample the same masked source coordinates.
            List<Rectangle> covers=null;
            for(int i=0;i<n;i++)
            {
                var m=PreviewAt(i);
                if(m==null || m.Kind!=Tool.Mosaic || !m.Visible)continue;
                if(covers==null)
                {
                    covers=new List<Rectangle>();
                    for(int j=0;j<n;j++)
                    {
                        var mask=PreviewAt(j);
                        if(mask!=null && mask.Kind==Tool.Mask && mask.Visible) covers.Add(mask.Frame());
                    }
                    g.SmoothingMode=SmoothingMode.None;
                }
                MosaicFilter.Draw(g,source,Rectangle.Intersect(Area,m.Frame()),m.MosaicLevel,covers);
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for(int i=0;i<n;i++)
            {
                var m=PreviewAt(i);
                if(m!=null && m.Kind!=Tool.Mosaic)m.Draw(g);
            }
            g.Restore(state);
        }

        // OCR ignores decorative marks. Blank masked pixels before scaling so
        // interpolation cannot sample any of the concealed source characters.
        public Bitmap PrepareForOcr(Bitmap desktop)
        {
            List<Rectangle> covers=null;
            for(int i=0;i<count;i++)
            {
                var mark=marks[i];
                if(mark.Kind!=Tool.Mask && mark.Kind!=Tool.Mosaic) continue;
                Rectangle cover=Rectangle.Intersect(Area,Geometry.Between(mark.Start,mark.End));
                if(cover.Width==0 || cover.Height==0) continue;
                if(covers==null) covers=new List<Rectangle>();
                cover.Offset(-Area.Left,-Area.Top);
                covers.Add(cover);
            }
            if(covers==null) return LocalOcr.Prepare(desktop,Area);
            using(var safe=desktop.Clone(Area,PixelFormat.Format32bppRgb))
            {
                using(var g=Graphics.FromImage(safe))
                    foreach(var cover in covers) g.FillRectangle(Brushes.White,cover);
                return LocalOcr.Prepare(safe,new Rectangle(Point.Empty,safe.Size));
            }
        }

        public Bitmap Export(Bitmap desktop)
        {
            var result = new Bitmap(Area.Width, Area.Height, PixelFormat.Format24bppRgb);
            try
            {
                using (var g = Graphics.FromImage(result))
                {
                    g.DrawImage(desktop, new Rectangle(Point.Empty, Area.Size), Area, GraphicsUnit.Pixel);
                    g.TranslateTransform(-Area.Left, -Area.Top);
                    DrawMarks(g,desktop);
                }
                return result;
            }
            catch { result.Dispose(); throw; }
        }
    }
}
