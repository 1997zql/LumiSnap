using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LumiSnap
{
    internal static class MosaicFilter
    {
        static readonly int[] Sizes={8,14,24};

        // Fit whole blocks to the selected pixels. This avoids a one-pixel strip
        // at the right or bottom and never samples anything outside the crop.
        public static void Draw(Graphics g,Bitmap source,Rectangle area,int level,List<Rectangle> covers)
        {
            if(area.Width<=0 || area.Height<=0)return;
            Rectangle clip=Rectangle.Intersect(area,Rectangle.Ceiling(g.VisibleClipBounds));
            if(clip.Width<=0 || clip.Height<=0)return;
            int size=Sizes[Geometry.Clamp(level,0,2)];
            int cols=Math.Max(1,(area.Width+size/2)/size);
            int rows=Math.Max(1,(area.Height+size/2)/size);

            // Bound work to visible blocks when scrolling a long capture. Use the
            // original grid even for a small invalidated region or translated DC.
            int firstX=(clip.Left-area.Left)*cols/area.Width;
            int lastX=Math.Min(cols,1+(clip.Right-area.Left)*cols/area.Width);
            int firstY=(clip.Top-area.Top)*rows/area.Height;
            int lastY=Math.Min(rows,1+(clip.Bottom-area.Top)*rows/area.Height);
            int n=lastX-firstX;
            var x=new int[n+1];
            for(int i=0;i<=n;i++)x[i]=area.Left+(firstX+i)*area.Width/cols;
            int top=area.Top+firstY*area.Height/rows;
            var sample=Rectangle.FromLTRB(x[0],top,x[n],area.Top+lastY*area.Height/rows);
            var line=new int[sample.Width];
            var sums=new int[n*3];
            int dark=Ui.Dark.ToArgb();
            var pixels=source.LockBits(sample,ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try
            {
                using(var fill=new SolidBrush(Color.Black))
                for(int j=firstY;j<lastY;j++)
                {
                    int bottom=area.Top+(j+1)*area.Height/rows;
                    Array.Clear(sums,0,sums.Length);
                    for(int y=top;y<bottom;y++)
                    {
                        Marshal.Copy(IntPtr.Add(pixels.Scan0,(y-sample.Top)*pixels.Stride),line,0,line.Length);
                        // A solid cover must not contribute hidden colors to a neighbouring block.
                        foreach(var cover in covers)
                        {
                            if(y<cover.Top || y>=cover.Bottom)continue;
                            int stop=Math.Min(sample.Right,cover.Right);
                            for(int u=Math.Max(sample.Left,cover.Left);u<stop;u++)line[u-sample.Left]=dark;
                        }
                        int pos=0;
                        for(int i=0;i<n;i++)
                        {
                            int r=0,green=0,b=0,stop=x[i+1]-sample.Left;
                            while(pos<stop)
                            {
                                int pixel=line[pos++];
                                r+=(pixel>>16)&255;
                                green+=(pixel>>8)&255;
                                b+=pixel&255;
                            }
                            sums[3*i]+=r;
                            sums[3*i+1]+=green;
                            sums[3*i+2]+=b;
                        }
                    }
                    for(int i=0;i<n;i++)
                    {
                        int w=x[i+1]-x[i],h=bottom-top,divisor=w*h;
                        fill.Color=Color.FromArgb(sums[3*i]/divisor,sums[3*i+1]/divisor,sums[3*i+2]/divisor);
                        g.FillRectangle(fill,x[i],top,w,h);
                    }
                    top=bottom;
                }
            }
            finally {source.UnlockBits(pixels);}
        }
    }
}
