using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LumiSnap
{
    internal static partial class Checks
    {
        const int Head=50,Foot=30,View=516,Body=View-Head-Foot;
        static Bitmap TestPage(int w,int height)
        {
            var b=new Bitmap(w,height,PixelFormat.Format32bppRgb);
            var random=new Random(87);
            using(var g=Graphics.FromImage(b))
            using(var font=Ui.FontPx(16,false))
            using(var ink=new SolidBrush(Ui.Ink))
            using(var green=new SolidBrush(Ui.Teal))
            {
                g.Clear(Color.White);
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                for(int i=0,y=0;y<height;y+=49,++i)
                {
                    g.DrawString((i+1).ToString("D2")+"     测试记录     "+(20385+i*19),font,ink,25,y+11);
                    g.DrawString("第 "+(i+1)+" 项",font,green,322,y+11);
                    g.DrawString(random.Next(150,4999)+" 份",font,ink,440,y+11);
                    g.DrawLine(Pens.Gainsboro,24,y+47,w-25,y+47);
                }
            }
            return b;
        }
        static Bitmap Viewport(Bitmap page,int offset,int rows)
        {
            var b=new Bitmap(page.Width,Head+rows+Foot,PixelFormat.Format32bppRgb);
            using(var g=Graphics.FromImage(b))
            using(var font=Ui.FontPx(18,true))
            using(var bg=new SolidBrush(Ui.Teal))
            {
                g.Clear(Color.White);
                g.FillRectangle(bg,0,0,b.Width,Head);
                g.DrawString("滚动截图测试    /    资料清单",font,Brushes.White,22,11);
                g.DrawImage(page,new Rectangle(0,Head,b.Width,rows),new Rectangle(0,offset,b.Width,rows),GraphicsUnit.Pixel);
                g.FillRectangle(Brushes.AliceBlue,0,Head+rows,b.Width,Foot);
                g.DrawString("清单底部",font,Brushes.Black,22,Head+rows+1);
            }
            return b;
        }
        static bool EqualPixels(Bitmap a,Bitmap b)
        {
            if(a.Size!=b.Size) return false;
            var r=new Rectangle(Point.Empty,a.Size);
            var x=a.LockBits(r,ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
            var y=b.LockBits(r,ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
            try
            {
                byte[] p=new byte[r.Width*3],q=new byte[r.Width*3];
                for(int j=0;j<r.Height;j++)
                {
                    Marshal.Copy(IntPtr.Add(x.Scan0,x.Stride*j),p,0,p.Length);
                    Marshal.Copy(IntPtr.Add(y.Scan0,y.Stride*j),q,0,q.Length);
                    for(int k=0;k<p.Length;k++) if(p[k]!=q[k]) return false;
                }
                return true;
            }
            finally {a.UnlockBits(x);b.UnlockBits(y);}
        }

        static void Scrolling()
        {
            var sw=Stopwatch.StartNew();
            using(var page=TestPage(620,2500))
            using(var stitch=new Stitcher(Viewport(page,0,Body)))
            {
                Check(stitch.Add(Viewport(page,0,Body))==JoinResult.Same && stitch.Height==View,"duplicate scroll frame skipped");
                int[] shifts={69,154,298,493,707,922,934,1158,1409,1620,1781};
                foreach(int offset in shifts)
                {
                    var result=stitch.Add(Viewport(page,offset,Body));
                    Console.WriteLine("Scroll y="+offset+" -> "+result+" total="+stitch.Height);
                    if(stitch.Height!=View+offset || result!=JoinResult.Added)
                        throw new Exception("Scroll test failed at "+offset);
                }
                Check(stitch.Segments==shifts.Length+1,"variable and small scroll steps across repeated table rows");
                Check(stitch.Add(Viewport(page,1731,Body))!=JoinResult.Added,"backward motion cannot append a duplicate");
                Check(stitch.Add(Viewport(page,255,Body))==JoinResult.NoMatch,"reject a jump without reliable overlap");
                using(var combined=stitch.Render())
                using(var expected=Viewport(page,0,Body+1781))
                {
                    combined.Save(FileAt("long-export.png"),ImageFormat.Png);
                    Check(EqualPixels(combined,expected),"pixel-identical stitched image includes fixed header and footer once");
                    using(var overlay=new Overlay((Bitmap)combined.Clone(),new Rectangle(0,0,1040,700),Point.Empty,1f,SystemIcons.Application))
                    {
                        overlay.OpenDocument(null);
                        var hwnd=overlay.Handle;
                        Keyboard(overlay,Keys.End);
                        Click(overlay,Tool.Box);
                        NativeDrag(overlay,239,501,565,551);
                        var mark=overlay.Scene.At(0);
                        Check(mark!=null && mark.Start.Y>1900 && mark.End.Y<=combined.Height,"drawing after scrolling uses image pixel coordinates");
                        using(var annotated=overlay.Scene.Export(combined))
                            Check(annotated.Size==combined.Size && annotated.GetPixel(mark.Start.X,mark.Start.Y+10).R>180 &&
                                  annotated.GetPixel(mark.Start.X,mark.Start.Y+10).G<100,"long screenshot export retains resolution and annotation");
                        Shot(overlay,"long-editor");
                    }
                }
            }
            Console.WriteLine("Scrolling test took "+sw.ElapsedMilliseconds+" ms");
            using(var photo=new Bitmap(302,1000,PixelFormat.Format32bppRgb))
            {
                var rand=new Random(42);
                using(var g=Graphics.FromImage(photo))
                {
                    for(int i=0;i<1000;i++) using(var pen=new Pen(Color.FromArgb(rand.Next(0xffffff)|unchecked((int)0xff000000))))
                        g.DrawLine(pen,0,i,301,i);
                }
                using(var s=new Stitcher(photo.Clone(new Rectangle(0,0,302,400),photo.PixelFormat)))
                {
                    s.Add(photo.Clone(new Rectangle(0,233,302,400),photo.PixelFormat));
                    s.Add(photo.Clone(new Rectangle(0,400,302,400),photo.PixelFormat));
                    using(var output=s.Render())
                    using(var want=photo.Clone(new Rectangle(0,0,302,800),photo.PixelFormat))
                        Check(EqualPixels(output,want),"full-width raster without fixed bands stitched losslessly");
                }
            }
            Check(!Stitcher.Supported(new Size(50,60)) && !Stitcher.Supported(new Size(10000,5000)),"scroll dimension guards");
            var monitor=new Rectangle(0,0,1920,1080);
            var area=new Rectangle(120,240,1300,550);
            Check(!ScrollPanel.Place(area,monitor,new Size(500,50)).IntersectsWith(area),"scroll controls outside the selected content");
            SessionFlow();
        }

        static void SessionFlow()
        {
            using(var page=TestPage(620,1500))
            {
                var area=new Rectangle(40,60,620,View);
                int frames=0;IntPtr active=(IntPtr)5;
                Bitmap actual=null;
                string issue=null;
                using(var panel=new ScrollPanel(area,Viewport(page,0,Body),"Alt + A",
                    (b,s)=>{actual=b;issue=s;},r=>Viewport(page,++frames*105,Body),pt=>active))
                {
                    active=(IntPtr)6;
                    Invoke(panel,"Sample");
                    Check(frames==0,"scroll pauses sampling when another window covers the target");
                    active=(IntPtr)5;
                    Invoke(panel,"Sample");
                    Invoke(panel,"Sample");
                    Dialog(panel,"scroll-bar");
                    panel.Finish(true);
                    panel.Finish(true);
                    using(actual)
                    using(var expected=Viewport(page,0,Body+315))
                        Check(issue==null && frames==3 && actual!=null && EqualPixels(expected,actual),
                              "one finish event and last scroll frame included in full panel workflow");
                }
                int stopped=0;
                using(var panel=new ScrollPanel(area,Viewport(page,0,Body),"Alt + A",
                    (b,s)=>{if(b==null && s==null) stopped++;},r=>Viewport(page,++frames*105,Body),pt=>active))
                {
                    panel.Finish(false);
                    Check(stopped==1 && frames==3,"cancel scroll returns without taking a final frame");
                }
            }
        }
    }
}
