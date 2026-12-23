using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LumiSnap
{
    internal enum JoinResult { Same, Added, NoMatch, Limit }

    // A sampled luminance profile finds the vertical overlap. Retain the latest
    // full viewport and only the finalized strips from earlier views.
    internal sealed class Stitcher : IDisposable
    {
        const int Samples=144;
        internal const int MaxPixels=24000000, MaxHeight=30000;
        readonly List<Bitmap> strips=new List<Bitmap>();
        Bitmap tail;
        byte[] prior;
        int start;
        public int Height {get;private set;}
        public int Segments {get { return strips.Count+1; }}
        public static bool Supported(Size size)
        {
            return size.Width>=72 && size.Height>=96 && size.Height<MaxHeight &&
                (long)size.Width*size.Height<MaxPixels;
        }
        public Stitcher(Bitmap first)
        {
            if(!Supported(first.Size)) throw new ArgumentException("请框选至少 72 × 96 像素的滚动内容区域。");
            prior=Profile(first);
            tail=first;
            Height=first.Height;
        }

        static byte[] Profile(Bitmap frame)
        {
            // Avoid the scrollbar and outer borders. Sampling uses fixed memory
            // per row, independent of display width.
            int w=frame.Width,h=frame.Height;
            int[] x=new int[Samples], row=new int[w];
            for(int k=0;k<Samples;k++) x[k]=(int)(w*(.016+.95*(k+.5)/Samples));
            var result=new byte[Samples*h];
            var data=frame.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try
            {
                for(int y=0;y<h;y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0,data.Stride*y),row,0,w);
                    for(int i=0;i<Samples;i++)
                    {
                        int c=row[x[i]];
                        result[y*Samples+i]=(byte)((((c>>16)&255)*3+((c>>8)&255)*5+(c&255)*2)/10);
                    }
                }
            }
            finally{frame.UnlockBits(data);}
            return result;
        }

        // Error is relative to real changes at the same screen coordinates.
        // Matching white space or a fixed sidebar alone cannot win.
        static double Cost(byte[] a,byte[] b,int[] change,int top,int end,int shift,bool full)
        {
            int step=full?1:Math.Max(1,(end-top)/60);
            int error=0,signal=0,rows=0;
            for(int y=top;y<end;y+=step)
            {
                int activity=change[y]+change[y+shift];
                if(activity<3) continue;
                rows++;
                signal+=activity;
                int i=y*Samples,j=i+shift*Samples;
                for(int k=0;k<Samples;k++)
                {
                    int delta=a[j+k]-b[i+k];
                    if(delta>18 || delta< -18) ++error;
                }
                if(!full && rows>=14 && error*2>signal*1.4) return 2;
            }
            if(rows<Math.Min(10,(end-top)/step/3) || signal<54) return 2;
            return (2.0*error)/signal;
        }
        internal static int Offset(byte[] a,byte[] b,out int top,out int bottom)
        {
            int h=a.Length/Samples;
            var change=new int[h];
            top=h;bottom=0;
            int rows=0;
            for(int y=0;y<h;y++)
            {
                int n=0;
                for(int x=0,k=y*Samples;x<Samples;x++,k++)
                {
                    int delta=a[k]-b[k];
                    if(delta>18 || delta< -18) n++;
                }
                change[y]=n;
                if(n>=2) { top=Math.Min(top,y);bottom=y+1;rows++; }
            }
            if(rows<6) return 0;
            // Exclude stationary rows above and below the scrolling content.
            int min=Math.Max(24,Math.Min(144,(bottom-top)/5));
            double best=1,second=1;
            int winner=0,runner=0;
            for(int dy=1;dy<=bottom-top-min;dy++)
            {
                double score=Cost(a,b,change,top,bottom-dy,dy,false);
                if(score<best)
                {
                    second=best;runner=winner;best=score;winner=dy;
                }
                else if(score<second) {second=score;runner=dy;}
            }
            if(winner==0 || best>.29) return -1;
            double refined=Cost(a,b,change,top,bottom-winner,winner,true);
            if(refined>.16) return -1;
            if(Math.Abs(runner-winner)>2 && second<best+.035)
            {
                double alternative=Cost(a,b,change,top,bottom-runner,runner,true);
                if(alternative+.01<refined) {winner=runner;refined=alternative;}
                else if(Math.Abs(alternative-refined)<.012+refined*.25) return -1;
            }
            // With similar rows, an upward step can look like a downward
            // jump by a whole row. Prefer stopping to inventing an extra row.
            for(int back=1;back<=bottom-top-min;back++)
            {
                double reverse=Cost(b,a,change,top,bottom-back,back,false);
                if(reverse<=refined+.022 &&
                   Cost(b,a,change,top,bottom-back,back,true)<=refined+.012) return -1;
            }
            return winner;
        }

        // The caller always hands over ownership, including for rejected frames.
        public JoinResult Add(Bitmap frame)
        {
            try
            {
                if(frame.Size!=tail.Size) return JoinResult.NoMatch;
                byte[] current=Profile(frame);
                int top,bottom;
                int shift=Offset(prior,current,out top,out bottom);
                if(shift==0) return JoinResult.Same;
                if(shift<0) return JoinResult.NoMatch;
                if(Height+shift>MaxHeight || (long)(Height+shift)*frame.Width>MaxPixels) return JoinResult.Limit;
                // Cut in the matched region so fixed headers and footers occur once.
                int cut=Math.Max(start,(top+bottom+shift)/2);
                if(cut>bottom || cut-shift<top) return JoinResult.NoMatch;
                if(cut>start)
                    strips.Add(tail.Clone(new Rectangle(0,start,tail.Width,cut-start),PixelFormat.Format24bppRgb));
                tail.Dispose();
                tail=frame;
                frame=null;
                prior=current;
                start=cut-shift;
                Height+=shift;
                return JoinResult.Added;
            }
            finally {if(frame!=null) frame.Dispose();}
        }
        public Bitmap Render()
        {
            Bitmap joined=new Bitmap(tail.Width,Height,PixelFormat.Format24bppRgb);
            try
            {
                using(var g=Graphics.FromImage(joined))
                {
                    int y=0;
                    foreach(var strip in strips)
                    {
                        g.DrawImageUnscaled(strip,0,y);
                        y+=strip.Height;
                    }
                    g.DrawImage(tail,new Rectangle(0,y,tail.Width,tail.Height-start),
                        new Rectangle(0,start,tail.Width,tail.Height-start),GraphicsUnit.Pixel);
                }
                return joined;
            }
            catch {joined.Dispose();throw;}
        }
        public void Dispose()
        {
            foreach(var strip in strips) strip.Dispose();
            strips.Clear();
            if(tail!=null) tail.Dispose();
            tail=null;prior=null;
        }
    }
}
