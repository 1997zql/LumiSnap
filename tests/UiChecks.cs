using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Windows.Forms;

namespace LumiSnap
{
    internal static partial class Checks
    {
        static Point Center(Rectangle r) { return new Point(r.Left+r.Width/2,r.Top+r.Height/2); }
        static object Invoke(Control c,string name,params object[] args)
        {
            var fn=c.GetType().GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance);
            return fn.Invoke(c,args);
        }
        static void Mouse(Overlay ui,string type,Point p)
        {
            Invoke(ui,"OnMouse"+type,new MouseEventArgs(MouseButtons.Left,1,p.X,p.Y,0));
        }
        static void Drag(Overlay ui,int x,int y,int x2,int y2)
        {
            Mouse(ui,"Down",new Point(x,y));
            Mouse(ui,"Move",new Point(x2,y2));
            Mouse(ui,"Up",new Point(x2,y2));
        }
        static void Click(Overlay ui, Tool tool)
        {
            var p=Center(ui.Shelf.Cell(tool));
            Mouse(ui,"Down",p);
            Mouse(ui,"Up",p);
        }
        static void CreateHandles(Control root)
        {
            var handle=root.Handle;
            foreach(Control child in root.Controls) CreateHandles(child);
        }
        static void Dialog(Form form,string name)
        {
            CreateHandles(form);
            using (var b=new Bitmap(form.Width,form.Height))
            {
                form.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));
                b.Save(FileAt(name+".png"),ImageFormat.Png);
            }
        }
        static void Shot(Overlay ui,string name)
        {
            using (var b=new Bitmap(ui.Width,ui.Height))
            using (var g=Graphics.FromImage(b))
            using (var e=new PaintEventArgs(g,ui.ClientRectangle))
            {
                Invoke(ui,"OnPaint",e);
                b.Save(FileAt(name+".png"),ImageFormat.Png);
            }
        }
        static Bitmap Example()
        {
            var b=new Bitmap(960,570,PixelFormat.Format32bppRgb);
            using (var g=Graphics.FromImage(b))
            using (var title=Ui.FontPx(25,true))
            using (var body=Ui.FontPx(18,false))
            using (var bold=Ui.FontPx(18,true))
            using (var muted=new SolidBrush(Ui.Muted))
            using (var ink=new SolidBrush(Ui.Ink))
            {
                g.Clear(Color.FromArgb(233,239,243));
                g.FillRectangle(Brushes.White,78,38,804,448);
                g.DrawString("资料检查记录",title,ink,135,79);
                g.DrawString("样例  /  12 月 23 日",body,muted,645,84);
                g.DrawLine(Pens.LightGray,137,139,821,139);
                string[] lines={"设备编号","现场照片","验收说明"};
                string[] values={"DW 1024","待补充","已确认"};
                for(int i=0;i<3;i++)
                {
                    g.DrawString(lines[i],body,muted,138,162+i*72);
                    g.DrawString(values[i],bold,ink,305,162+i*72);
                    g.DrawLine(Pens.Gainsboro,137,208+i*72,821,208+i*72);
                }
                g.DrawString("下一步",body,muted,138,383);
                g.DrawString("提交复核",body,ink,305,383);
            }
            return b;
        }

        static void NativeDrag(Overlay ui,int x,int y,int x2,int y2)
        {
            var start=new IntPtr(x|(y<<16));
            var end=new IntPtr(x2|(y2<<16));
            SendMessage(ui.Handle,0x201,(IntPtr)1,start);
            SendMessage(ui.Handle,0x200,(IntPtr)1,end);
            SendMessage(ui.Handle,0x202,IntPtr.Zero,end);
        }
        static bool Keyboard(Control ui,Keys key)
        {
            // PreProcessMessage includes the current modifier state. Only inject
            // an unmodified test key once physical modifiers have been released.
            for(int i=0;i<60 && Control.ModifierKeys!=Keys.None;i++)
            {
                System.Threading.Thread.Sleep(25);
                Application.DoEvents();
            }
            var message=Message.Create(ui.Handle,0x100,(IntPtr)(int)key,IntPtr.Zero);
            return ui.PreProcessMessage(ref message);
        }
        static void Screens()
        {
            using (var icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath))
            {
                foreach(float factor in new[]{1f,1.5f})
                using(var s=new Settings(Hotkey.Default,null,k=>null,delegate{},Point.Empty,factor,icon,
                    Hotkey.HistoryDefault,null,k=>null))
                {
                    Dialog(s,"settings"+(int)(100*factor));
                    s.BeginListening();
                    Invoke(s,"ProcessCmdKey",new Message(),Keys.Control|Keys.Alt|Keys.Z);
                    Check(!s.Recording && s.Controls[1].Text=="Ctrl + Alt + Z","shortcut recorder "+factor);
                    s.BeginListening(true);
                    s.RegisteredPressed(false);
                    Check(!s.Recording && s.Controls[5].Text=="Alt + V" && s.Controls[1].Text=="Ctrl + Alt + Z",
                        "history cannot take the capture shortcut "+factor);
                    s.BeginListening(true);
                    Invoke(s,"ProcessCmdKey",new Message(),Keys.Alt|Keys.H);
                    Check(!s.Recording && s.Controls[5].Text=="Alt + H" && s.Controls[1].Text=="Ctrl + Alt + Z",
                        "history recorder independent of screenshot "+factor);
                }
                using(var d=new ResultDialog(new Reading {Text="截图工具 2026\r\nWindows OCR 12345",Language="简体中文"},Point.Empty,1f,icon))
                    Dialog(d,"result");
                var example=Example();
                using(var ui=new Overlay(example,new Rectangle(Point.Empty,example.Size),new Point(180,50),1f,icon))
                {
                    var handle=ui.Handle;
                    Drag(ui,848,455,105,59);
                    Check(ui.Scene.Area==new Rectangle(105,59,744,397),"mouse selection on frozen test surface");
                    Drag(ui,105,59,100,55);
                    Check(ui.Scene.Area.Location==new Point(100,55),"resize via corner grip");
                    Click(ui,Tool.Box);
                    Drag(ui,292,222,383,267);
                    Drag(ui,292,373,401,417);
                    Click(ui,Tool.Arrow);
                    Drag(ui,512,206,398,240);
                    Click(ui,Tool.Type);
                    Mouse(ui,"Down",new Point(519,183));
                    Mouse(ui,"Up",new Point(519,183));
                    Check(ui.Controls.Count==1,"text tool creates local editor");
                    ui.Controls[0].Text="请补一张近照";
                    Invoke(ui,"ProcessCmdKey",new Message(),Keys.Enter);
                    Check(ui.Controls.Count==0,"Enter commits the label");
                    Click(ui,Tool.Ink);
                    Drag(ui,674,326,728,326);
                    Click(ui,Tool.Undo);
                    Check(ui.Scene.CanRedo,"pen stroke can be undone on toolbar");
                    Click(ui,Tool.Redo);
                    Check(!ui.Scene.CanRedo,"redo pen stroke on toolbar");
                    Click(ui,Tool.Undo);
                    Check(Keyboard(ui,Keys.M) && ui.Shelf.Active==Tool.Mask,"M selects opaque redaction");
                    NativeDrag(ui,396,190,301,158);
                    Click(ui,Tool.Number);
                    NativeDrag(ui,254,244,254,244);
                    NativeDrag(ui,254,394,254,394);
                    Check(ui.Scene.NextNumber==3,"numbering counts only numbered marks");
                    Click(ui,Tool.Undo);
                    Check(ui.Scene.NextNumber==2,"undo restores next step number");
                    Click(ui,Tool.Redo);
                    Check(ui.Scene.NextNumber==3,"redo restores numbered mark");
                    Click(ui,Tool.Undo);
                    Check(Keyboard(ui,Keys.N) && ui.Shelf.Active==Tool.Number,"N selects numbered marks");
                    NativeDrag(ui,254,394,254,394);
                    Check(ui.Scene.NextNumber==3 && !ui.Scene.CanRedo,"new step reuses undone number");
                    Invoke(ui,"OnMouseMove",new MouseEventArgs(MouseButtons.None,0,634,351,0));
                    Shot(ui,"overlay");
                    Click(ui,Tool.Style);
                    Shot(ui,"palette");
                    Keyboard(ui,Keys.Escape);
                    using(var exported=ui.Scene.Export(example))
                    {
                        exported.Save(FileAt("export.png"),ImageFormat.Png);
                        Check(Colored(exported,new Rectangle(188,162,104,58))>320 &&
                            Colored(exported,new Rectangle(188,312,119,58))>320 &&
                            Colored(exported,new Rectangle(414,124,170,38))>200,"two frames and typed label in PNG");
                        Check(Colored(exported,new Rectangle(136,169,40,40))>350 &&
                            Colored(exported,new Rectangle(136,319,40,40))>350,"both number badges exported at click positions");
                        bool opaque=true;
                        for(int x=201;x<=296;x++) for(int y=103;y<=135;y++)
                            opaque &= exported.GetPixel(x,y).ToArgb()==Ui.Dark.ToArgb();
                        Check(opaque,"every masked pixel including four edges is opaque after cropping");
                        PinTests(exported);
                    }
                    Check(Keyboard(ui,Keys.R) && ui.Shelf.Active==Tool.Box,"WinForms keyboard preprocessing selects rectangle");
                    NativeDrag(ui,604,275,750,325);
                    using (var b=ui.Scene.Export(example))
                        Check(Colored(b,new Rectangle(496,212,166,68))>450,"native Win32 mouse messages draw a new box");
                    Keyboard(ui,Keys.T);
                    NativeDrag(ui,133,333,133,333);
                    Check(ui.Controls.Count==1,"native click opens text input");
                    var edit=ui.Controls[0];
                    edit.Text="第一行";
                    Check(Keyboard(edit,Keys.Enter) && ui.Controls.Count==0,"textbox passes Enter to the parent command");
                    Keyboard(ui,Keys.V);
                    NativeDrag(ui,380,344,385,348);
                    Check(ui.Scene.Area.Location==new Point(105,59),"Win32 move adjusts the crop without scaling its contents");
                }
            }
        }
    }
}
