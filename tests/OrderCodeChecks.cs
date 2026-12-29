using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LumiSnap
{
    internal static partial class Checks
    {
        private static Bitmap CodeSample(string[] values, bool dark)
        {
            var image=new Bitmap(310,values.Length*25+8,PixelFormat.Format32bppRgb);
            using(var g=Graphics.FromImage(image))
            using(var font=Ui.FontPx(14,false))
            {
                g.Clear(dark?Color.FromArgb(28,36,44):Color.White);
                g.TextRenderingHint=TextRenderingHint.ClearTypeGridFit;
                for(int i=0;i<values.Length;i++)
                    g.DrawString(values[i],font,dark?Brushes.White:Brushes.Black,8,4+i*25);
            }
            return image;
        }

        private static Reading ReadSample(Bitmap crop)
        {
            var job=Task.Run(()=>LocalOcr.ReadAsync(crop));
            if(!job.Wait(20000)) throw new Exception("Order OCR timed out");
            return job.Result;
        }

        private static void OrderCodes()
        {
            string[] values={"RQ-8013-95-27067","00076412038","AB0O1IL9Z58Q","Order ID: XH1027804","1,234.58"};
            foreach(bool dark in new[]{false,true})
            using(var image=CodeSample(values,dark))
            using(var crop=LocalOcr.Prepare(image,new Rectangle(Point.Empty,image.Size)))
            {
                var read=ReadSample(crop);
                foreach(string v in values)
                    Check(read.Text.Contains(v),"local OCR "+(dark?"dark":"light")+" "+v);
                var split=new List<LatinReader.Line> {
                    new LatinReader.Line {Middle=15,Text="left"},
                    new LatinReader.Line {Middle=16,Text="right"}
                };
                Check(new LatinReader(crop).Refine(split)==null,"avoid combining two table cells");
            }
            using(var image=CodeSample(new[]{"订单号：XY2208057169"},false))
            using(var crop=LocalOcr.Prepare(image,new Rectangle(Point.Empty,image.Size)))
            {
                var result=ReadSample(crop);
                Check(result.Text.Contains("订单号") && result.Text.Contains("XY2208057169"),
                    "preserve the Chinese order label and read the alphanumeric suffix");
            }
            using(var image=CodeSample(new[]{"RQ-8013-95-27067","00076412038"},false))
            {
                var scene=new Canvas {Area=new Rectangle(Point.Empty,image.Size)};
                scene.Draft=new Mark {Kind=Tool.Mask,Start=new Point(0,27),End=new Point(309,57)};
                scene.Commit();
                using(var crop=scene.PrepareForOcr(image))
                {
                    var read=ReadSample(crop);
                    Check(read.Text.Contains("RQ-8013-95-27067") && !read.Text.Contains("7641") &&
                        !(read.Original??"").Contains("7641") && crop.GetPixel(34,40).ToArgb()==Color.White.ToArgb(),
                        "enhancement, original reading and preview all use masked pixels");
                }
            }
            using(var icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath))
            using(var sample=CodeSample(new[]{values[0]},false))
            foreach(float scale in new[]{1f,1.5f})
            using(var form=new ResultDialog(new Reading {Text=values[0],Original="RQ·8013·95·27067",
                Language="简体中文(中国大陆)"},Point.Empty,scale,icon,sample))
            {
                Dialog(form,"order-result-"+(int)(100*scale));
                var toggle=(FlatButton)FindButton(form,"查看系统结果");
                var input=FindEditor(form);
                input.Text="edited code";
                Invoke(toggle,"OnClick",EventArgs.Empty);
                Check(input.Text=="RQ·8013·95·27067" && toggle.Text=="查看增强结果","show native OCR "+scale);
                input.Text="edited original";
                Invoke(toggle,"OnClick",EventArgs.Empty);
                Check(input.Text=="edited code","preserve corrected code "+scale);
                Invoke(toggle,"OnClick",EventArgs.Empty);
                Check(input.Text=="edited original","preserve corrected original "+scale);
            }
        }

        private static Button FindButton(Control parent,string title)
        {
            foreach(Control item in parent.Controls) if(item is Button && item.Text==title)return (Button)item;
            throw new Exception("Missing button "+title);
        }

        private static TextBox FindEditor(Control parent)
        {
            foreach(Control item in parent.Controls)
            {
                if(item is TextBox)return (TextBox)item;
                var found=FindEditor(item);
                if(found!=null)return found;
            }
            return null;
        }
    }
}
