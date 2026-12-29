using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LumiSnap
{
    // Layout and hit testing use the same pixel rectangles, including at fractional DPI.
    internal sealed class ToolShelf : IDisposable
    {
        static readonly string[] tips = {
            "调整选区  V", "选择标注  E  ·  直接拖动可移动，按住 Shift 叠画", "矩形框  R", "箭头  A", "画笔  P", "文字  T",
            "连续编号  N", "实心遮挡  M", "马赛克  B  ·  拖动框选", "颜色和粗细", "撤销  Ctrl + Z", "重做  Ctrl + Y",
            "滚动长截图  L", "识别文字  O", "贴到屏幕  F  ·  双击关闭",
            "另存为 PNG  Ctrl + S", "取消  Esc", "复制图片  Enter"
        };
        internal static readonly Color[] Colors = {
            Color.FromArgb(238,55,57), Color.FromArgb(255,177,28), Color.FromArgb(23,194,127),
            Color.FromArgb(39,137,255), Color.FromArgb(161,105,255),Color.White,Color.FromArgb(20,20,24)
        };
        readonly Rectangle[] cells=new Rectangle[(int)Tool.None], options=new Rectangle[10];
        readonly Rectangle[] grains=new Rectangle[3];
        static readonly string[] grainNames={"细","中","粗"};
        Rectangle bar, palette, grainBar, display;
        float scale;
        Font label;
        public bool Expanded, Docked;
        public int ColorIndex, Weight=1, MosaicLevel=1;
        public Tool Active=Tool.Move,Target=Tool.None;
        bool PixelStyle {get{return (Target==Tool.None?Active:Target)==Tool.Mosaic;}}
        public Rectangle Bounds { get { return bar; } }
        public Rectangle Cell(Tool tool) { return cells[(int)tool]; }
        public Rectangle Option(int i) { return PixelStyle?grains[i]:options[i]; }
        int D(int v) { return (int)Math.Round(scale*v); }
        public int Stroke { get { return D(new[]{2,3,5}[Weight]); } }
        public int TextSize { get { return D(new[]{16,21,29}[Weight]); } }
        public Color ColorValue { get { return Colors[ColorIndex]; } }

        static bool StartsGroup(Tool tool) { return tool==Tool.Undo || tool==Tool.Scroll || tool==Tool.Cancel; }
        static int CellWidth(Tool tool)
        {
            return tool==Tool.Style?45:tool==Tool.Ocr?51:tool==Tool.Copy?78:36;
        }
        public void Place(Rectangle area, Rectangle monitor, float targetScale)
        {
            display=monitor;
            int width=12;
            for(int i=0;i<cells.Length;i++) width+=CellWidth((Tool)i)+(StartsGroup((Tool)i)?10:0);
            float next=Math.Max(0.36f,Math.Min(targetScale,(monitor.Width-12f)/width));
            if (label==null || scale!=next)
            {
                scale=next;
                if (label!=null) label.Dispose();
                label=Ui.FontPx(13*scale,true);
            }
            int x=Geometry.Clamp(area.Right-D(width),monitor.Left+D(4),monitor.Right-D(width+4));
            int y=area.Bottom+D(10);
            if (y+D(50)>monitor.Bottom) y=area.Top-D(56);
            if (y<monitor.Top+D(4)) y=Math.Min(area.Bottom,monitor.Bottom)-D(58);
            y=Geometry.Clamp(y,monitor.Top+D(4),monitor.Bottom-D(50));
            if(Docked) { x=monitor.Left+(monitor.Width-D(width))/2; y=monitor.Bottom-D(55); }
            bar=new Rectangle(x,y,D(width),D(46));
            int offset=6;
            for (int i=0;i<cells.Length;i++)
            {
                if (StartsGroup((Tool)i)) offset+=10;
                int w=CellWidth((Tool)i);
                cells[i]=new Rectangle(x+D(offset),y+D(5),D(w),D(36));
                offset+=w;
            }
            int px=Geometry.Clamp(Cell(Tool.Style).Left-D(125),monitor.Left+D(4),monitor.Right-D(338));
            int py=bar.Bottom+D(52)<monitor.Bottom && bar.Top>=area.Bottom ? bar.Bottom+D(6):bar.Top-D(50);
            if (py<monitor.Top) py=bar.Bottom+D(6);
            palette=new Rectangle(px,py,D(330),D(44));
            for (int i=0;i<10;i++)
                options[i]=new Rectangle(px+D(9+i*30+(i>=7?12:0)),py+D(5),D(30),D(34));
            int gx=Geometry.Clamp(Cell(Tool.Style).Left-D(82),monitor.Left+D(4),monitor.Right-D(212));
            grainBar=new Rectangle(gx,py,D(208),D(44));
            for(int i=0;i<3;i++)grains[i]=new Rectangle(gx+D(6+66*i),py+D(5),D(64),D(34));
        }

        public bool Contains(Point p) { return bar.Contains(p) || (Expanded && (PixelStyle?grainBar:palette).Contains(p)); }
        public Tool Hit(Point p)
        {
            for (int i=0;i<cells.Length;i++) if (cells[i].Contains(p)) return (Tool)i;
            return Tool.None;
        }
        public bool Pick(Point p)
        {
            if(Expanded && PixelStyle)
            {
                if(!grainBar.Contains(p))return false;
                for(int i=0;i<grains.Length;i++)if(grains[i].Contains(p))MosaicLevel=i;
                return true;
            }
            if (!Expanded || !palette.Contains(p)) return false;
            for (int i=0;i<options.Length;i++)
                if (options[i].Contains(p))
                {
                    if (i<7) ColorIndex=i;
                    else Weight=i-7;
                }
            return true;
        }

        public void Paint(Graphics g, Canvas canvas, Point mouse)
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            Ui.Fill(g,bar,D(10),Ui.Dark);
            Tool hover=Hit(mouse);
            using (var divider=new Pen(Color.FromArgb(72,84,94),scale))
            {
                for (int i=0;i<cells.Length;i++)
                    if(StartsGroup((Tool)i))
                    g.DrawLine(divider,cells[i].Left-D(5),bar.Top+D(12),cells[i].Left-D(5),bar.Bottom-D(12));
            }
            for (int i=0;i<cells.Length;i++)
            {
                Tool tool=(Tool)i;
                var r=cells[i];
                bool enabled=!(tool==Tool.Undo&&!canvas.CanUndo || tool==Tool.Redo&&!canvas.CanRedo ||
                    Docked && tool==Tool.Scroll);
                bool selected=tool==Active || (tool==Tool.Style && Expanded);
                Color fg=selected?Ui.Accent:enabled?Color.White:Color.FromArgb(128,142,151);
                if (tool==Tool.Copy)
                {
                    Ui.Fill(g,r,D(6),hover==tool?Color.FromArgb(149,249,223):Ui.Accent);
                    fg=Ui.Dark;
                }
                else if (selected || (tool==hover && enabled))
                    Ui.Fill(g,Rectangle.Inflate(r,-D(1),0),D(6),selected?Color.FromArgb(40,79,79):Color.FromArgb(59,72,83));
                if (tool==Tool.Ocr) Ui.Text(g,r,"OCR",label,fg);
                else
                {
                    if(tool==Tool.Style && PixelStyle)
                        Ui.Text(g,new Rectangle(r.X+D(2),r.Y,D(27),r.Height),grainNames[MosaicLevel],label,fg);
                    if (tool==Tool.Copy)
                    {
                        Ui.Text(g,new Rectangle(r.Left+D(29),r.Top,r.Width-D(34),r.Height),"复制",label,fg);
                        r.Width=D(34);
                    }
                    Icon(g,tool,r,fg);
                }
            }
            if(Expanded && PixelStyle)
            {
                Ui.Fill(g,grainBar,D(9),Ui.Dark);
                for(int i=0;i<grains.Length;i++)
                {
                    var r=grains[i];
                    if(i==MosaicLevel || r.Contains(mouse))
                        Ui.Fill(g,r,D(5),i==MosaicLevel?Color.FromArgb(40,79,79):Color.FromArgb(59,72,83));
                    Color fg=i==MosaicLevel?Ui.Accent:Color.White;
                    var state=g.Save();
                    g.TranslateTransform(r.X+D(18),r.Y+r.Height/2f);
                    g.ScaleTransform(scale,scale);
                    Grid(g,fg,i);
                    g.Restore(state);
                    Ui.Text(g,new Rectangle(r.Left+D(30),r.Top,D(26),r.Height),grainNames[i],label,fg);
                }
            }
            else if (Expanded)
            {
                Ui.Fill(g,palette,D(9),Ui.Dark);
                for (int i=0;i<options.Length;i++)
                {
                    var r=options[i];
                    int x=r.Left+r.Width/2,y=r.Top+r.Height/2;
                    if (r.Contains(mouse)) Ui.Fill(g,r,D(4),Color.FromArgb(59,72,83));
                    if (i<7)
                    {
                        using (var b=new SolidBrush(Colors[i])) g.FillEllipse(b,x-D(8),y-D(8),D(16),D(16));
                        if (ColorIndex==i || i==6)
                            using (var p=new Pen(ColorIndex==i?Ui.Accent:Ui.Muted,1.5f*scale))
                                g.DrawEllipse(p,x-D(11),y-D(11),D(22),D(22));
                    }
                    else
                    {
                        if (Weight==i-7) Ui.Fill(g,r,D(5),Color.FromArgb(40,79,79));
                        using (var p=new Pen(Weight==i-7?Ui.Accent:Color.White,D(new[]{2,3,5}[i-7])))
                        {
                            p.StartCap=p.EndCap=LineCap.Round;
                            g.DrawLine(p,x-D(7),y,x+D(7),y);
                        }
                    }
                }
            }
            else if (hover!=Tool.None)
            {
                Rectangle r=Cell(hover);
                string text=tips[(int)hover];
                if(hover==Tool.Style && PixelStyle)text="马赛克颗粒大小";
                if(Docked && hover==Tool.Scroll) text="请在屏幕框选后开始滚动截图";
                if(Docked && hover==Tool.Move) text="拖动浏览  V";
                int w=TextRenderer.MeasureText(text,label).Width+D(12);
                int x=Geometry.Clamp(r.Left+r.Width/2-w/2,display.Left+2,display.Right-w-2);
                int y=bar.Bottom+D(39)<display.Bottom ? bar.Bottom+D(5) : bar.Top-D(34);
                var tip=new Rectangle(x,y,w,D(29));
                Ui.Fill(g,tip,D(5),Ui.Dark);
                Ui.Text(g,tip,text,label,Color.White);
            }
        }

        static void Grid(Graphics g,Color color,int level)
        {
            int count=4-level;
            float step=18f/count;
            using(var light=new SolidBrush(color))
            using(var shade=new SolidBrush(Color.FromArgb(96,color)))
                for(int y=0;y<count;y++)for(int x=0;x<count;x++)
                    g.FillRectangle((x+y)%2==0?light:shade,-9+step*x,-9+step*y,step-0.6f,step-0.6f);
        }

        private void Icon(Graphics g,Tool tool,Rectangle r,Color color)
        {
            var state=g.Save();
            g.TranslateTransform(r.Left+r.Width/2f,r.Top+r.Height/2f);
            g.ScaleTransform(scale,scale);
            using (var p=new Pen(color,1.85f))
            {
                p.LineJoin=LineJoin.Round;
                p.StartCap=p.EndCap=LineCap.Round;
                switch (tool)
                {
                    case Tool.Move:
                        for (int i=0;i<4;i++)
                        {
                            g.DrawLine(p,0,0,0,-9);
                            g.DrawLines(p,new[]{new Point(-3,-6),new Point(0,-9),new Point(3,-6)});
                            g.RotateTransform(90);
                        }
                        break;
                    case Tool.Edit:
                        g.DrawPolygon(p,new[]{new Point(-6,-9),new Point(8,1),new Point(2,2),
                            new Point(5,8),new Point(1,10),new Point(-2,4),new Point(-6,8)});
                        break;
                    case Tool.Scroll:
                        g.DrawLines(p,new[]{new Point(-6,-5),new Point(-6,-9),new Point(6,-9),new Point(6,-5)});
                        g.DrawLines(p,new[]{new Point(-6,5),new Point(-6,9),new Point(6,9),new Point(6,5)});
                        g.DrawLine(p,0,-5,0,4);
                        g.DrawLines(p,new[]{new Point(-3,1),new Point(0,4),new Point(3,1)});
                        break;
                    case Tool.Box: g.DrawRectangle(p,-8,-7,16,14); break;
                    case Tool.Arrow: g.DrawLine(p,-7,7,7,-7); g.DrawLine(p,-2,-7,7,-7); g.DrawLine(p,7,2,7,-7); break;
                    case Tool.Ink:
                        g.DrawPolygon(p,new[]{new Point(-8,8),new Point(-7,3),new Point(5,-9),new Point(9,-5),new Point(-3,7)});
                        g.DrawLine(p,2,-6,6,-2);
                        break;
                    case Tool.Type:
                        g.DrawLines(p,new[]{new Point(-7,-5),new Point(-7,-8),new Point(7,-8),new Point(7,-5)});
                        g.DrawLine(p,0,-8,0,8); g.DrawLine(p,-3,8,3,8);
                        break;
                    case Tool.Number:
                        g.DrawEllipse(p,-9,-9,18,18);
                        g.DrawLines(p,new[]{new Point(-2,-2),new Point(1,-4),new Point(1,4)});
                        g.DrawLine(p,-2,4,3,4);
                        break;
                    case Tool.Mask:
                        g.DrawLine(p,-8,-7,4,-7);
                        g.DrawLine(p,-8,7,6,7);
                        using(var block=new SolidBrush(color)) g.FillRectangle(block,-9,-3,18,6);
                        break;
                    case Tool.Mosaic:
                        Grid(g,color,1);
                        break;
                    case Tool.Pin:
                        g.RotateTransform(38);
                        g.DrawLine(p,-5,-8,5,-8);
                        g.DrawLines(p,new[]{new Point(-4,-8),new Point(-4,-2),new Point(-7,2),
                            new Point(7,2),new Point(4,-2),new Point(4,-8)});
                        g.DrawLine(p,0,2,0,10);
                        break;
                    case Tool.Style:
                        if(!PixelStyle)
                        {
                            using (var b=new SolidBrush(ColorValue)) g.FillEllipse(b,-14,-8,16,16);
                            p.Width=1; g.DrawEllipse(p,-14,-8,16,16);
                        }
                        p.Width=1.7f;
                        g.DrawLines(p,new[]{new Point(7,-1),new Point(10,2),new Point(13,-1)}); break;
                    case Tool.Redo:
                    case Tool.Undo:
                        if (tool==Tool.Redo) g.ScaleTransform(-1,1);
                        g.DrawLines(p,new[]{new Point(-3,-8),new Point(-8,-3),new Point(-3,2)});
                        g.DrawLine(p,-8,-3,3,-3);
                        g.DrawArc(p,-2,-3,10,10,-90,180);
                        g.DrawLine(p,3,7,-3,7);
                        break;
                    case Tool.Save:
                        g.DrawLine(p,0,-9,0,3);
                        g.DrawLines(p,new[]{new Point(-4,-1),new Point(0,3),new Point(4,-1)});
                        g.DrawLines(p,new[]{new Point(-8,4),new Point(-8,8),new Point(8,8),new Point(8,4)});
                        break;
                    case Tool.Cancel: g.DrawLine(p,-6,-6,6,6); g.DrawLine(p,-6,6,6,-6); break;
                    case Tool.Copy:
                        p.Width=2.3f;
                        g.DrawLines(p,new[]{new Point(-7,0),new Point(-2,5),new Point(7,-5)});
                        break;
                }
            }
            g.Restore(state);
        }
        public void Dispose() { if (label!=null) label.Dispose(); }
    }
}
