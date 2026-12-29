using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LumiSnap
{
    internal static partial class Checks
    {
        static int passed;
        static readonly string Output=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"evidence");
        static void Check(bool ok,string name)
        {
            if (!ok) throw new Exception("Failed: "+name);
            ++passed;
            Console.WriteLine("PASS "+name);
        }
        static string FileAt(string name) { return Path.Combine(Output,name); }

        [STAThread]
        public static int Main(string[] args)
        {
            Console.OutputEncoding=new UTF8Encoding(false);
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Directory.CreateDirectory(Output);
                if (args.Length==2 && args[0]=="--tray") return Tray(args[1]);
                if (args.Length==1 && args[0]=="--mosaic")
                {
                    MosaicChecks();
                    Console.WriteLine("MOSAIC TESTS "+passed);
                    return 0;
                }
                if (args.Length==1 && args[0]=="--features")
                {
                    Scrolling();Editing();
                    Console.WriteLine("FEATURE TESTS "+passed);
                    return 0;
                }
                Hotkeys();
                HistoryShortcut();
                Raster();
                Sizes();
                Screens();
                Scrolling();
                Editing();
                MosaicChecks();
                Recognize();
                OrderCodes();
                Console.WriteLine("PASS TOTAL "+passed);
                return 0;
            }
            catch(Exception ex)
            {
                Console.WriteLine(ex);
                return 1;
            }
        }
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr window,int msg,IntPtr wparam,IntPtr lparam);
        static void Hotkeys()
        {
            var path=FileAt("test.keys");
            File.WriteAllText(path,"invalid");
            bool ok;
            Check(Hotkey.Load(path,out ok).Equals(Hotkey.Default) && !ok,"invalid config fallback");
            var first=Hotkey.FromKeys(Keys.Control|Keys.Shift|Keys.Alt|Keys.F23,false);
            var second=Hotkey.FromKeys(Keys.Control|Keys.Shift|Keys.Alt|Keys.F22,false);
            Check(!new Hotkey(Keys.A,Mods.None).IsValid && first.IsValid && new Hotkey(Keys.F7,0).IsValid,"hotkey validation");
            using(var one=new HotkeyWindow())
            using(var two=new HotkeyWindow())
            {
                Check(Hotkey.Default.Equals(Hotkey.FromKeys(Keys.Alt|Keys.A,false)) &&
                    Hotkey.Default.ToString()=="Alt + A","default shortcut is Alt + A");
                var error=one.Change(Hotkey.Default,null);
                Console.WriteLine(Hotkey.Default+" "+(error??"available"));
                Check(one.Change(first,path)==null && two.Change(second,null)==null,"register distinct native hotkeys");
                Check(Hotkey.Load(path,out ok).Equals(first) && ok,"persistent settings round-trip");
                Check(one.Change(second,path)!=null && one.Value.Equals(first) && two.Change(first,null)!=null,"conflict rollback holds original registration");
                var alternative=Hotkey.FromKeys(Keys.Control|Keys.Shift|Keys.Alt|Keys.F21,false);
                Check(one.Change(alternative,Path.Combine(path,"bad"))!=null &&
                    one.Value.Equals(first) && two.Change(alternative,null)==null,"write error rolls back native registration");
                Check(one.Change(second,path)==null && two.Change(first,null)==null,"rebind and release previous key");
                int hits=0;
                one.Triggered+=delegate{++hits;};
                SendMessage(one.Handle,0x312,(IntPtr)1,IntPtr.Zero);
                SendMessage(one.Handle,0x312,(IntPtr)2,IntPtr.Zero);
                Check(hits==1,"only current WM_HOTKEY dispatched");
            }
            using(var key=new HotkeyWindow())
            {
                Check(key.Change(first,null)==null,"native hotkey released on disposal");
                bool notified=false;
                key.OpenSettings+=delegate { notified=true; };
                HotkeyWindow.NotifyFirstInstance();
                Application.DoEvents();
                Check(notified,"second-instance notification delivered to message window");
            }
        }
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc,IntPtr bitmap);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        static void Raster()
        {
            using(var sample=new Bitmap(140,90,PixelFormat.Format32bppRgb))
            {
                using(var g=Graphics.FromImage(sample))
                {
                    g.Clear(Color.White);
                    g.FillRectangle(Brushes.DodgerBlue,40,20,20,16);
                }
                var bitmap=sample.GetHbitmap();
                var dc=CreateCompatibleDC(IntPtr.Zero);
                var old=SelectObject(dc,bitmap);
                try
                {
                    using(var grab=Desktop.CopyPixels(dc,new Rectangle(40,20,36,36),false))
                    {
                        Console.WriteLine("GDI = "+grab.GetPixel(0,0)+" / "+grab.GetPixel(20,16));
                        Check(grab.GetPixel(0,0).ToArgb()==Color.DodgerBlue.ToArgb() &&
                            grab.GetPixel(20,16).ToArgb()==Color.White.ToArgb(),"GDI capture from a controlled pixel source");
                    }
                }
                finally { SelectObject(dc,old); DeleteDC(dc); DeleteObject(bitmap); }
            }
            var bounds=new Rectangle(0,0,640,400);
            var rect=Geometry.Between(new Point(70,82),new Point(11,4));
            Check(rect==new Rectangle(11,4,60,79),"reverse selection, inclusive pixels");
            Check(Geometry.Move(rect,-45,500,bounds)==new Rectangle(0,321,60,79),"move clamped");
            Check(Geometry.Resize(rect,Edge.Left|Edge.Bottom,new Point(-99,999),bounds)==new Rectangle(0,4,71,396),"corner resize clamped");
            using (var white=new Bitmap(640,400))
            {
                using (var g=Graphics.FromImage(white)) g.Clear(Color.White);
                var model=new Canvas{Area=new Rectangle(70,50,300,200)};
                for (int i=0;i<2;i++)
                {
                    model.Draft=new Mark{Kind=Tool.Box,Start=new Point(95+100*i,66),
                        End=new Point(152+100*i,126),Color=Color.Red,Stroke=3};
                    model.Commit();
                }
                using (var b=model.Export(white))
                {
                    Check(b.Size==model.Area.Size && b.GetPixel(25,30).G<10 && b.GetPixel(125,30).G<10
                        && b.GetPixel(0,0).G==255,"two distinct frames and clean crop");
                    using (var ms=new MemoryStream())
                    {
                        var payload=Overlay.ImageData(b,ms);
                        using (var decoded=new Bitmap((Stream)payload.GetData("PNG")))
                            Check(payload.ContainsImage() && decoded.GetPixel(125,30).G<10,
                                "clipboard package includes Bitmap and decodable PNG");
                        CheckNativeClipboard(payload);
                    }
                }
                model.Undo();
                using (var b=model.Export(white))
                    Check(b.GetPixel(125,30).G==255 && b.GetPixel(25,30).G<10 && model.CanRedo,"undo only the latest mark");
                model.Redo();
                using (var b=model.Export(white)) Check(b.GetPixel(125,30).G<10,"redo");
                model.Undo();
                model.Draft=new Mark{Kind=Tool.Type,Color=Color.Red,Content="中文备注",FontSize=23,
                    TextWidth=140,Start=new Point(88,157)};
                model.Commit();
                using (var b=model.Export(white))
                {
                    Console.WriteLine("Label pixels "+Colored(b,new Rectangle(18,107,121,36))+" total "+Colored(b,new Rectangle(0,0,b.Width,b.Height)));
                    b.Save(FileAt("label.png"),ImageFormat.Png);
                    Check(!model.CanRedo && Colored(b,new Rectangle(18,107,121,36))>250,"render Chinese text and clear redo branch");
                }
            }
        }
        static int Colored(Bitmap b,Rectangle region)
        {
            int n=0;
            for (int y=region.Top;y<region.Bottom;y++)
                for(int x=region.Left;x<region.Right;x++)
                {
                    Color c=b.GetPixel(x,y);
                    if (c.R>160 && c.R>c.G+70) n++;
                }
            return n;
        }
        static void Sizes()
        {
            using (var bar=new ToolShelf())
            {
                int layouts=0;
                foreach (var monitor in new[]{new Rectangle(0,0,800,600),new Rectangle(1920,180,2560,1440),
                    new Rectangle(0,0,1280,720),new Rectangle(0,0,480,800)})
                foreach (var scale in new[]{1f,1.25f,1.5f,1.75f,2f,2.5f})
                foreach (var area in new[]{monitor,new Rectangle(monitor.Left,monitor.Top,3,4),
                    new Rectangle(monitor.Right-20,monitor.Bottom-30,20,30)})
                {
                    bar.Place(area,monitor,scale);
                    if (!monitor.Contains(bar.Bounds)) throw new Exception("outside display");
                    for (int i=0;i<(int)Tool.None;i++)
                    {
                        Rectangle r=bar.Cell((Tool)i);
                        if (!bar.Bounds.Contains(r) || bar.Hit(Center(r))!=(Tool)i) throw new Exception("button overflow "+i);
                    }
                    bar.Expanded=true;
                    for(int i=0;i<10;i++) if (!monitor.Contains(bar.Option(i)) || !bar.Pick(Center(bar.Option(i))))
                        throw new Exception("palette overflow");
                    bar.Active=Tool.Mosaic;
                    for(int i=0;i<3;i++)
                        if(!monitor.Contains(bar.Option(i)) || !bar.Pick(Center(bar.Option(i))) || bar.MosaicLevel!=i)
                            throw new Exception("mosaic palette overflow");
                    bar.Active=Tool.Move;
                    ++layouts;
                }
                Check(layouts==72,"72 toolbar layouts over edge cases and DPI");
            }
        }

        static void Recognize()
        {
            using (var source=new Bitmap(600,158,PixelFormat.Format32bppRgb))
            using (var font=Ui.FontPx(36,false))
            {
                using(var g=Graphics.FromImage(source))
                {
                    g.Clear(Color.White);
                    g.DrawString("截图工具 2026",font,Brushes.Black,18,12);
                    g.DrawString("Windows OCR 12345",font,Brushes.Black,18,78);
                }
                source.Save(FileAt("ocr-sample.png"),ImageFormat.Png);
                using (var image=LocalOcr.Prepare(source,new Rectangle(Point.Empty,source.Size)))
                {
                    var task=Task.Run(()=>LocalOcr.ReadAsync(image));
                    if (!task.Wait(20000)) throw new Exception("OCR timed out");
                    Reading result=task.Result;
                    Console.WriteLine(result.Language+" / "+result.Text);
                    string clean=result.Text.Replace(" ","");
                    File.WriteAllText(FileAt("ocr-result.txt"),result.Text);
                    Check(clean.Contains("截图工具") && clean.Contains("2026") && clean.Contains("12345"),"offline WinRT OCR Chinese and numbers");
                }
                using(var blank=LocalOcr.Prepare(source,new Rectangle(1,1,4,6)))
                {
                    var task=Task.Run(()=>LocalOcr.ReadAsync(blank));
                    Check(task.Wait(20000) && task.Result.Text.Trim().Length==0,"tiny blank OCR crop returns no text");
                }
                var crop=new Canvas { Area=new Rectangle(8,6,580,149) };
                crop.Draft=new Mark { Kind=Tool.Mask,Start=new Point(599,157),End=new Point(0,74) };
                crop.Commit();
                using(var masked=crop.PrepareForOcr(source))
                {
                    var task=Task.Run(()=>LocalOcr.ReadAsync(masked));
                    Check(task.Wait(20000) && task.Result.Text.Contains("2026") && !task.Result.Text.Contains("12345") &&
                          !task.Result.Text.Contains("Windows"),"mask clipped across a moved selection excludes hidden text from Windows OCR");
                    masked.Save(FileAt("masked-ocr.png"),ImageFormat.Png);
                }
                crop.Undo();
                using(var revealed=crop.PrepareForOcr(source))
                {
                    var task=Task.Run(()=>LocalOcr.ReadAsync(revealed));
                    Check(task.Wait(20000) && task.Result.Text.Contains("12345"),"undo mask restores text for OCR");
                }
            }
        }
    }
}
