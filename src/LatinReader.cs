using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace LumiSnap
{
    // A second, local read of clean screen text. Fit one typeface per line. A
    // close fit is required: never infer a digit from an ambiguous letter alone.
    internal sealed class LatinReader
    {
        private const int Threshold=92;
        // Normalized squared raster error per foreground pixel, including
        // penalties for splitting and for mismatched vertical alignment.
        private const double MaxError=0.032;
        private const string Alphabet="0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz-_/.,:#@+()";
        private readonly int width, height;
        private readonly byte[] ink;
        private readonly Dictionary<int,List<Face>> faces=new Dictionary<int,List<Face>>();
        private Face preferred;
        private Color foreground=Color.Black,background=Color.White;
        private int remainingWidths=4200;

        private static int Luma(Color c) {return (c.B*29+c.G*150+c.R*77+128)>>8;}

        private byte[] Pixels(Bitmap b, bool normalize)
        {
            int w=b.Width,h=b.Height;
            byte[] pixels=new byte[w*h],line=new byte[w*4];
            var hist=new int[256];
            int bg=normalize?255:Luma(background);
            int contrast=normalize?255:Math.Max(1,Math.Abs(bg-Luma(foreground)));
            var map=new byte[256];
            if(!normalize)for(int i=0;i<256;i++)map[i]=(byte)Math.Min(255,Math.Abs(i-bg)*255/contrast);
            var data=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try
            {
                for(int y=0;y<h;y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),line,0,line.Length);
                    for(int x=0,i=0;x<w;x++,i+=4)
                    {
                        int gray=(line[i]*29+line[i+1]*150+line[i+2]*77+128)>>8;
                        if(normalize){pixels[y*w+x]=(byte)gray;hist[gray]++;}
                        else pixels[y*w+x]=map[gray];
                    }
                }
            }
            finally{b.UnlockBits(data);}
            if(!normalize)return pixels;
            for(int i=0;i<hist.Length;i++) if(hist[i]>hist[bg]) bg=i;
            {
                int n=0;
                for(contrast=255;contrast>=36;contrast--)
                {
                    if(bg-contrast>=0)n+=hist[bg-contrast];
                    if(bg+contrast<256)n+=hist[bg+contrast];
                    if(n>=Math.Max(2,pixels.Length/3000))break;
                }
                if(contrast<36 || hist[bg]<pixels.Length/6)return null;
                int fg=0,back=0;
                for(int i=0;i<pixels.Length;i++)
                {
                    if(pixels[i]==bg)back=i;
                    if(Math.Abs(pixels[i]-bg)==contrast)fg=i;
                }
                background=Color.FromArgb(255,b.GetPixel(back%w,back/w));
                foreground=Color.FromArgb(255,b.GetPixel(fg%w,fg/w));
            }
            for(int i=0;i<pixels.Length;i++)
                pixels[i]=(byte)Math.Min(255,Math.Abs(pixels[i]-bg)*255/contrast);
            return pixels;
        }

        public LatinReader(Bitmap crop)
        {
            width=crop.Width; height=crop.Height;
            if(Supports(width,height))ink=Pixels(crop,true);
        }

        public static bool Supports(int w,int h)
        {
            return w<=2600 && h<=1200 && w*h<=1100000;
        }

        private sealed class Glyph
        {
            public char Value;
            public int W,H,Bottom;
            public float Before,After;
            public byte[] Pixels;
        }
        private sealed class Face
        {
            public int Cap;
            public string Name;
            public int Size,Mode;
            public FontStyle Style;
            public bool Ready;
            public readonly List<Glyph> Letters=new List<Glyph>();
        }

        private static string MakeStrip()
        {
            var samples=new StringBuilder("H  H    H");
            foreach(char c in Alphabet) samples.Append("  ").Append(c).Append("  H");
            return samples.ToString();
        }
        private static readonly string Strip=MakeStrip();

        // Draw once per face. Repeated H anchors measure side bearings and the
        // space advance in the same renderer as the glyphs themselves.
        private void Render(Face face,float offset)
        {
            int px=face.Size,mode=face.Mode;
            int w=(int)(3.5*Alphabet.Length*px)+180,h=px*2+5;
            using(var font=new Font(face.Name,px,face.Style,GraphicsUnit.Pixel))
            using(var strip=new Bitmap(w,h,PixelFormat.Format32bppArgb))
            {
                using(var g=Graphics.FromImage(strip))
                using(var brush=new SolidBrush(foreground))
                {
                    g.Clear(background);
                    g.TextRenderingHint=mode==0 || mode==2?TextRenderingHint.AntiAliasGridFit:TextRenderingHint.ClearTypeGridFit;
                    if(mode>=2) TextRenderer.DrawText(g,Strip,font,new Point(3,1),foreground,background,
                        TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine);
                    else g.DrawString(Strip,font,brush,3+offset,1);
                }
                byte[] data=Pixels(strip,false);
                var boxes=new List<Rectangle>();
                for(int x=0;x<w;x++)
                {
                    int a=h,b=0;
                    for(int y=0;y<h;y++) if(data[y*w+x]>=Threshold){a=Math.Min(a,y);b=y+1;}
                    if(a>=b)continue;
                    if(boxes.Count==0 || x-boxes[boxes.Count-1].Right>px/4)
                        boxes.Add(new Rectangle(x,a,1,b-a));
                    else
                    {
                        var old=boxes[boxes.Count-1];
                        boxes[boxes.Count-1]=Rectangle.FromLTRB(old.X,Math.Min(old.Top,a),x+1,Math.Max(old.Bottom,b));
                    }
                }
                if(boxes.Count!=3+2*Alphabet.Length)return;
                int four=boxes[2].Left-boxes[1].Right;
                int baseline=boxes[3].Bottom;
                face.Cap=boxes[3].Height;
                for(int i=0;i<Alphabet.Length;i++)
                {
                    int k=3+2*i;
                    Rectangle r=boxes[k];
                    var glyph=new Glyph { Value=Alphabet[i],W=r.Width,H=r.Height,Bottom=r.Bottom-baseline,
                        Before=r.Left-boxes[k-1].Right-four/2f, After=boxes[k+1].Left-r.Right-four/2f };
                    glyph.Pixels=new byte[r.Width*r.Height];
                    for(int y=0;y<glyph.H;y++) Buffer.BlockCopy(data,(y+r.Top)*w+r.Left,glyph.Pixels,y*glyph.W,glyph.W);
                    face.Letters.Add(glyph);
                }
            }
        }
        private List<Face> Fonts(int cap)
        {
            List<Face> list;
            if(faces.TryGetValue(cap,out list))return list;
            if(faces.Count>=2)return null;
            list=new List<Face>();
            // Approximate capital height in em units. Nearby sizes account for
            // pixel rounding. Only render candidates that are actually needed.
            string[] names={"Microsoft YaHei UI","Arial","Segoe UI","Consolas","Calibri","Tahoma"};
            double[] ratio={0.77,0.72,0.71,0.65,0.65,0.73};
            foreach(int delta in new[]{0,1,-1})
            for(int n=0;n<names.Length;n++)
            {
                int size=(int)Math.Round(cap/ratio[n])+delta;
                for(int mode=0;mode<4;mode++)
                    list.Add(new Face {Name=names[n], Size=size, Mode=mode,Style=FontStyle.Regular});
                if(delta==0 && n<3)
                    foreach(int mode in new[]{0,3})list.Add(new Face {Name=names[n],Size=size,Mode=mode,Style=FontStyle.Bold});
            }
            faces.Add(cap,list);
            return list;
        }

        private struct Step
        {
            public int Start, End;
            public double Cost;
            public Glyph Letter;
        }

        // Dynamic programming permits neighbouring glyphs to touch. Skipping a
        // column of ink is never free, and a decode must explain the whole run.
        private string Match(int left,int right,int top,int bottom,int baseline,int cap,out double error)
        {
            error=1;
            var models=Fonts(cap);
            if(models==null)return null;
            int span=right-left;
            int[] first=new int[span],last=new int[span],next=new int[span+1];
            next[span]=span;
            int area=0;
            for(int x=span-1;x>=0;x--)
            {
                int a=bottom,b=top;
                for(int y=top;y<bottom;y++)
                    if(ink[y*width+left+x]>=Threshold){a=Math.Min(a,y);b=y+1;area++;}
                first[x]=a; last[x]=b; next[x]=a<b?x:next[x+1];
            }
            if(area<12)return null;
            var track=new Step[span+1];
            string best=null;
            Face choice=null;
            for(int index=-1;index<models.Count;index++)
            {
                Face face=index<0?preferred:models[index];
                if(face==null || (index>=0 && face==preferred))continue;
                if(!face.Ready)
                {
                    Render(face,0);
                    if(face.Name=="Consolas" && face.Mode<2)
                    {
                        Render(face,0.333f);
                        Render(face,0.667f);
                    }
                    face.Ready=true;
                }
                if(Math.Abs(face.Cap-cap)>1)continue;
                for(int i=0;i<=span;i++)track[i].Cost=double.MaxValue;
                track[next[0]].Cost=0;
                for(int x=next[0];x<span;x++)
                {
                    if(track[x].Cost>=Math.Min(error,MaxError)*area)continue;
                    foreach(var c in face.Letters)
                    {
                        int end=x+c.W;
                        if(end>span || last[end-1]<=first[end-1])continue;
                        int dest=next[end];
                        if(track[dest].Cost<=track[x].Cost)continue;
                        int a=first[x],b=last[x];
                        for(int j=x+1;j<end;j++){a=Math.Min(a,first[j]);b=Math.Max(b,last[j]);}
                        if(Math.Abs(b-a-c.H)>1 || Math.Abs(b-baseline-c.Bottom)>2)continue;
                        int limit=(int)(65025*(0.65+c.W*c.H*0.07)),diff=0;
                        for(int yy=0;yy<Math.Max(c.H,b-a);yy++)
                        {
                            int src=(yy+a)*width+left+x;
                            for(int dx=0;dx<c.W;dx++)
                            {
                                int d=(yy+a<b?ink[src+dx]:0)-(yy<c.H?c.Pixels[yy*c.W+dx]:0);
                                diff+=d*d;
                            }
                            if(diff>limit)break;
                        }
                        if(diff>limit)continue;
                        // A fragment of the preceding glyph can look like a
                        // decimal point. Only accept punctuation at its baseline.
                        if(!char.IsLetterOrDigit(c.Value) &&
                           (b!=baseline+c.Bottom || diff>65025*(0.15+c.W*c.H*0.025)))continue;
                        double cost=diff/65025.0+0.45*Math.Abs(b-baseline-c.Bottom)+0.13;
                        if(dest==end && end<span)cost+=0.17;
                        if(track[x].Cost+cost<track[dest].Cost)
                        {
                            track[dest].Cost=track[x].Cost+cost;
                            track[dest].Start=x;
                            track[dest].End=end;
                            track[dest].Letter=c;
                        }
                    }
                }
                double average=track[span].Cost/area;
                if(average>=Math.Min(error,MaxError))continue;
                var chars=new StringBuilder();
                int pending=span;
                float before=0;
                for(int pos=span;pos>next[0];)
                {
                    var p=track[pos];
                    if(pending<span && pending-p.End-p.Letter.After-before>Math.Max(2,cap*0.245))chars.Insert(0,' ');
                    before=p.Letter.Before;
                    chars.Insert(0,p.Letter.Value);
                    pending=p.Start;pos=p.Start;
                }
                best=chars.ToString(); error=average;
                choice=face;
                if(average<0.011)break;
            }
            if(choice!=null)preferred=choice;
            return best;
        }

        internal sealed class Line
        {
            public string Text,Prefix;
            public int Middle,LabelEnd;
        }

        private static int LatinCount(string text)
        {
            int n=0;
            foreach(char c in text) if(c<128 && char.IsLetterOrDigit(c))n++;
            return n;
        }

        private static bool HasHan(string s)
        {
            if(s!=null)foreach(char c in s)if(c>='\u3400' && c<='\u9fff')return true;
            return false;
        }

        // Pair rows geometrically rather than by index. If a table yields more
        // than one system line at the same height, keep its columns untouched.
        public string Refine(List<Line> lines)
        {
            if(ink==null || lines.Count>48)return null;
            var text=lines.ConvertAll(l=>l.Text);
            int changed=0, bands=0;
            int[] lo=new int[width],hi=new int[width];
            for(int y=0;y<height;)
            {
                int top=y, left=width,right=0;
                while(y<height)
                {
                    bool nonempty=false;
                    for(int x=0;x<width;x++)if(ink[y*width+x]>=Threshold)
                    {
                        if(hi[x]<=top)lo[x]=y+1;
                        hi[x]=y+1;
                        left=Math.Min(left,x);right=Math.Max(right,x+1);nonempty=true;
                    }
                    if(!nonempty)break;
                    y++;
                }
                int bottom=y++;
                if(bottom-top<6)continue;
                bands++;
                if(bottom-top>32 || right-left>1350)continue;
                int row=-1;
                for(int i=0;i<lines.Count;i++)if(lines[i].Middle>=top && lines[i].Middle<bottom)
                {
                    if(row!=-1){row=-2;break;}
                    row=i;
                }
                if(row<0 && lines.Count!=0)continue;
                if(lines.Count==0 && bands>1)return null;
                var source=row>=0?lines[row]:new Line {Text=""};
                if(row>=0 && LatinCount(source.Text)<2)continue;
                string prefix="";
                if(HasHan(source.Prefix) && source.LabelEnd>left && source.LabelEnd<right)
                {
                    int split=source.LabelEnd;
                    int radius=(bottom-top)/3;
                    while(split<Math.Min(right,source.LabelEnd+radius) && hi[split]>top)split++;
                    while(split<right && hi[split]<=top)split++;
                    if(split>=right)continue;
                    left=split;
                    prefix=source.Prefix;
                }
                int[] starts=new int[bottom-top],ends=new int[bottom-top];
                int first=0,last=0;
                for(int x=left;x<right;x++)if(hi[x]>top)
                {
                    int a=lo[x]-top-1,b=hi[x]-top-1;
                    if(++starts[a]>starts[first])first=a;
                    if(++ends[b]>ends[last])last=b;
                }
                int cap=last-first+1;
                if(cap<6 || cap>24 || bottom-top>cap+8 || right-left<cap*2)continue;
                if(remainingWidths<right-left)break;
                remainingWidths-=right-left;
                double error;
                string result=Match(left,right,top,bottom,top+last+1,cap,out error);
                if(result==null || LatinCount(result)<3 || result.Length>144)continue;
                if(error>0.026 && (HasHan(source.Text) || row<0))continue;
                string raw=source.Text.Substring(prefix.Length).Trim();
                if(raw.Length>0)
                {
                    // Prefer the native result when the only evidence of a
                    // separator is a weak new dot, or a run would be truncated.
                    if(error>0.012 && result.IndexOf('.')>=0 && result.Replace(".","")==raw)continue;
                    if(LatinCount(result)*4<LatinCount(raw)*3)continue;
                    if(result.Replace(" ","")==raw.Replace(" ","") && result.Length<raw.Length &&
                       raw.IndexOf(' ')>=0 && Array.Exists(raw.ToCharArray(),char.IsLower))continue;
                }
                if(row<0)text.Add(result);
                else text[row]=prefix+result;
                if(row<0 || text[row]!=source.Text)changed++;
            }
            return changed==0?null:string.Join(Environment.NewLine,text);
        }
    }
}
