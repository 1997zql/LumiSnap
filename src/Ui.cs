using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LumiSnap
{
    internal static class Ui
    {
        public static readonly Color Ink = Color.FromArgb(25,39,47);
        public static readonly Color Muted = Color.FromArgb(78,96,105);
        public static readonly Color Line = Color.FromArgb(206,216,220);
        public static readonly Color Teal = Color.FromArgb(0,103,106);
        public static readonly Color Mint = Color.FromArgb(229,246,242);
        public static readonly Color Error = Color.FromArgb(174,45,38);
        public static readonly Color Dark = Color.FromArgb(27,38,47);
        public static readonly Color Accent = Color.FromArgb(94,234,198);

        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point pt, int flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr mon, int type, out uint dx, out uint dy);
        public static float ScaleAt(Point pt)
        {
            uint x,y;
            return GetDpiForMonitor(MonitorFromPoint(pt, 2), 0, out x, out y) == 0 ? x / 96f : 1f;
        }
        public static Font FontPx(float size, bool bold)
        {
            return new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        }
        public static GraphicsPath Round(RectangleF r, float radius)
        {
            float d = Math.Min(Math.Min(r.Width, r.Height), radius * 2f);
            var p = new GraphicsPath();
            p.AddArc(r.Left, r.Top, d,d,180,90);
            p.AddArc(r.Right-d, r.Top,d,d,270,90);
            p.AddArc(r.Right-d, r.Bottom-d,d,d,0,90);
            p.AddArc(r.Left, r.Bottom-d,d,d,90,90);
            p.CloseFigure();
            return p;
        }
        public static void Fill(Graphics g, Rectangle r, int radius, Color color)
        {
            if (r.Width < 1 || r.Height < 1) return;
            using (var shape = Round(r, radius))
            using (var brush = new SolidBrush(color)) g.FillPath(brush, shape);
        }
        public static void Text(Graphics g, Rectangle r, string text, Font font, Color color)
        {
            TextRenderer.DrawText(g, text, font, r, color, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter |
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
        public static void ErrorBox(IWin32Window owner, string msg)
        {
            MessageBox.Show(owner, msg, "轻截", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    internal enum ButtonKind { Quiet, Primary, Neutral, Keys }

    internal sealed class FlatButton : Button
    {
        private readonly ButtonKind kind;
        private readonly float scale;
        private bool hover, down;
        public bool Listening;
        public FlatButton(ButtonKind kind, float scale)
        {
            this.kind = kind;
            this.scale = scale;
            Cursor = Cursors.Hand;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            DoubleBuffered = true;
        }
        protected override void OnMouseEnter(EventArgs e) { hover=true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover=down=false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down=true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down=false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.Clear(Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = ClientRectangle;
            r.Inflate(-1,-1);
            bool primary = kind == ButtonKind.Primary;
            bool quiet = kind == ButtonKind.Quiet;
            bool field = kind == ButtonKind.Keys;
            Color bg = primary ? (down ? Color.FromArgb(0,65,68) : hover ? Color.FromArgb(0,83,85) : Ui.Teal)
                : (hover || Listening || down) ? Ui.Mint : Color.White;
            Color fg = primary ? Color.White : quiet || Listening ? Ui.Teal : Ui.Ink;
            if (!Enabled) { bg=Color.FromArgb(238,242,243); fg=Ui.Muted; }
            Ui.Fill(g,r,(int)(7*scale),bg);
            if (!quiet && !primary || Focused && ShowFocusCues)
            {
                using (var border=Ui.Round(r,7*scale))
                using (var p=new Pen(Listening || hover || Focused && ShowFocusCues ? Ui.Teal : Ui.Line,
                    Listening || Focused && ShowFocusCues ? 2*scale : scale))
                    g.DrawPath(p,border);
            }
            if (field && !Listening)
            {
                int x=(int)(14*scale);
                using (var keyFont=Ui.FontPx(14*scale,true))
                {
                    var labels=Text.Split(new[]{" + "},StringSplitOptions.None);
                    for (int i=0;i<labels.Length;i++)
                    {
                        if (i>0)
                        {
                            int gap=(int)(20*scale);
                            Ui.Text(g,new Rectangle(x,0,gap,Height),"+",Font,Ui.Muted);
                            x+=gap;
                        }
                        int w = Math.Max((int)(30*scale), TextRenderer.MeasureText(labels[i],keyFont,Size.Empty,
                            TextFormatFlags.NoPadding).Width+(int)(14*scale));
                        var key=new Rectangle(x,(Height-(int)(30*scale))/2,w,(int)(30*scale));
                        Ui.Fill(g,key,(int)(5*scale),Color.FromArgb(234,240,242));
                        Ui.Text(g,key,labels[i],keyFont,Ui.Ink);
                        x+=w;
                    }
                }
                if (r.Right-x>63*scale)
                    Ui.Text(g,new Rectangle(Width-(int)(68*scale),0,(int)(58*scale),Height),"更改",Font,Ui.Teal);
            }
            else Ui.Text(g,r,Text,Font,fg);
            if (Focused && ShowFocusCues && primary)
                ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(r,-4,-4),Color.White,bg);
        }
    }

    internal abstract class DialogBase : Form
    {
        protected readonly float scale;
        private readonly Font normal, heading;
        protected int D(int n) { return (int)Math.Round(n*scale); }
        protected Rectangle R(int x,int y,int w,int h) { return new Rectangle(D(x),D(y),D(w),D(h)); }
        protected DialogBase(string title, Size size, Point pt, float dpi, Icon icon)
        {
            scale=dpi;
            normal=Ui.FontPx(14*scale,false);
            heading=Ui.FontPx(17*scale,true);
            Font=normal;
            Icon=icon;
            Text=title;
            BackColor=Color.White;
            ForeColor=Ui.Ink;
            FormBorderStyle=FormBorderStyle.FixedSingle;
            MaximizeBox=MinimizeBox=false;
            AutoScaleMode=AutoScaleMode.None;
            StartPosition=FormStartPosition.Manual;
            ClientSize=new Size(D(size.Width),D(size.Height));
            Rectangle screen=Screen.FromPoint(pt).WorkingArea;
            Location=new Point(Math.Max(screen.Left,screen.Left+(screen.Width-Width)/2),
                Math.Max(screen.Top,screen.Top+(screen.Height-Height)/2));
        }
        protected FlatButton ActionButton(string label, ButtonKind kind, Rectangle rect, Action click)
        {
            var b=new FlatButton(kind,scale) {Text=label,Bounds=rect};
            b.Click+=delegate {click();};
            Controls.Add(b);
            return b;
        }
        protected Label Caption(string text, Rectangle rect, bool big)
        {
            var label=new Label {Text=text,Bounds=rect,TextAlign=ContentAlignment.MiddleLeft,
                ForeColor=big?Ui.Ink:Ui.Muted, Font=big?heading:normal, UseMnemonic=false};
            Controls.Add(label);
            return label;
        }
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { normal.Dispose(); heading.Dispose(); }
        }
    }

    internal sealed class Settings : DialogBase
    {
        sealed class Shortcut
        {
            internal Hotkey Key,Default;
            internal Func<Hotkey,string> Save;
            internal string Error,Hint;
            internal FlatButton Input;
            internal Label Status;
        }
        readonly Shortcut shot,history;
        Shortcut listening;
        public bool Recording { get { return listening!=null; } }

        public Settings(Hotkey key,string error,Func<Hotkey,string> save,Action start,Point pt,float scale,Icon icon,
            Hotkey historyKey,string historyError,Func<Hotkey,string> saveHistory)
            : base("轻截 · 快捷键设置",new Size(416,394),pt,scale,icon)
        {
            shot=Row(14,"截图",key,Hotkey.Default,error,save,"单击按键更改，保存后立即生效。");
            history=Row(146,"剪贴板历史",historyKey,Hotkey.HistoryDefault,historyError,saveHistory,
                "打开 Windows 剪贴板历史，也可使用 Win + V。");
            Caption("关闭窗口后仍在托盘运行，右键图标可退出。",R(24,287,376,27),false);
            ActionButton("收起到托盘",ButtonKind.Neutral,R(132,332,122,41),Close);
            var take=ActionButton("开始截图",ButtonKind.Primary,R(264,332,129,41),start);
            KeyPreview=true;
            ActiveControl=take;
            Deactivate+=delegate { StopListening(); };
        }
        Shortcut Row(int y,string title,Hotkey value,Hotkey fallback,string error,Func<Hotkey,string> save,string hint)
        {
            var row=new Shortcut {Key=value,Default=fallback,Save=save,Error=error,Hint=hint};
            Caption(title,R(24,y,236,34),true);
            row.Input=ActionButton(value.ToString(),ButtonKind.Keys,R(23,y+41,370,56),delegate {Listen(row);});
            row.Input.AccessibleName="更改"+title+"快捷键";
            row.Input.LostFocus+=delegate {if(listening==row) StopListening();};
            ActionButton("恢复默认",ButtonKind.Quiet,R(315,y+1,80,31),delegate {Apply(row,row.Default);});
            row.Status=Caption("",R(24,y+99,378,30),false);
            Reset(row);
            return row;
        }
        static void Reset(Shortcut row)
        {
            row.Input.Listening=false;
            row.Input.Text=row.Key.ToString();
            row.Status.ForeColor=row.Error==null?Ui.Muted:Ui.Error;
            row.Status.Text=row.Error??row.Hint;
            row.Input.Invalidate();
        }
        internal void BeginListening(bool clipboard=false) { Listen(clipboard?history:shot); }
        void Listen(Shortcut row)
        {
            StopListening();
            listening=row;
            row.Input.Listening=true;
            row.Input.Text="请按下新的组合键";
            row.Status.ForeColor=Ui.Teal;
            row.Status.Text="按下后自动保存，按 Esc 取消。";
        }
        public void StopListening()
        {
            if(listening!=null) Reset(listening);
            listening=null;
        }
        public void RegisteredPressed(bool clipboard)
        {
            if(listening!=null) Apply(listening,clipboard?history.Key:shot.Key);
        }
        void Apply(Shortcut row,Hotkey next)
        {
            var other=row==shot?history:shot;
            string reason=next.Equals(other.Key)?"截图和剪贴板历史需要使用不同的快捷键。":row.Save(next);
            StopListening();
            if(reason==null)
            {
                row.Key=next;
                row.Error=null;
                Reset(row);
                row.Status.Text="快捷键已生效。";
                row.Status.ForeColor=Ui.Teal;
            }
            else { row.Status.Text=reason;row.Status.ForeColor=Ui.Error; }
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keys)
        {
            var key=keys & Keys.KeyCode;
            if(key==Keys.Escape)
            {
                if(Recording) StopListening(); else Close();
                return true;
            }
            if(Recording && key!=Keys.Tab)
            {
                if(key==Keys.ControlKey || key==Keys.ShiftKey || key==Keys.Menu ||
                    key==Keys.LWin || key==Keys.RWin) return true;
                var next=Hotkey.FromKeys(keys,HotkeyWindow.WinDown);
                if(!next.IsValid)
                {
                    listening.Status.Text="请按 Ctrl、Alt 或 Win 加字母，或使用功能键。";
                    listening.Status.ForeColor=Ui.Error;
                }
                else Apply(listening,next);
                return true;
            }
            return base.ProcessCmdKey(ref msg,keys);
        }
    }

    internal sealed class ResultDialog : DialogBase
    {
        private readonly TextBox editor;
        private readonly FlatButton copy;
        public ResultDialog(Reading result, Point pt, float scale, Icon icon, Bitmap sample=null)
            : base("轻截 · 文字识别",new Size(516,380),pt,scale,icon)
        {
            ShowInTaskbar=false;
            TopMost=true;
            bool compare=!string.IsNullOrWhiteSpace(result.Original) && result.Text!=result.Original;
            var title=Caption(compare?"增强结果":"识别结果",R(22,13,122,34),true);
            var lang=Caption("本机 OCR  ·  "+result.Language,R(144,14,compare?226:350,32),false);
            lang.TextAlign=ContentAlignment.MiddleRight;
            int extra=sample==null?0:90;
            if(sample!=null)
            {
                var preview=new Panel {Bounds=R(22,55,472,80),BackColor=Ui.Line,Padding=new Padding(1)};
                preview.Controls.Add(new PictureBox {Image=sample,Dock=DockStyle.Fill,BackColor=Color.White,
                    SizeMode=PictureBoxSizeMode.Zoom,AccessibleName="已遮挡的识别选区预览"});
                Controls.Add(preview);
            }
            var frame=new Panel {Bounds=R(22,55+extra,472,250-extra),BackColor=Ui.Line};
            var inside=new Panel {Bounds=new Rectangle(1,1,frame.Width-2,frame.Height-2),BackColor=Color.White,Padding=new Padding(D(10))};
            editor=new TextBox {Text=result.Text,Multiline=true,AcceptsReturn=true,ScrollBars=ScrollBars.Vertical,
                Dock=DockStyle.Fill, ForeColor=Ui.Ink,BorderStyle=BorderStyle.None,MaxLength=0};
            inside.Controls.Add(editor);
            frame.Controls.Add(inside);
            Controls.Add(frame);
            if(compare)
            {
                // Keep edits in each view independent, including a deliberately cleared text box.
                bool original=false;
                string other=result.Original;
                var toggle=new FlatButton(ButtonKind.Neutral,scale){Text="查看系统结果",Bounds=R(382,12,112,34)};
                toggle.Click+=delegate
                {
                    string current=editor.Text;
                    editor.Text=other;
                    other=current;
                    original=!original;
                    title.Text=original?"系统结果":"增强结果";
                    toggle.Text=original?"查看增强结果":"查看系统结果";
                    editor.Focus();
                    editor.Select(0,0);
                };
                Controls.Add(toggle);
            }
            ActionButton("返回标注",ButtonKind.Neutral,R(246,320,116,40),Close);
            copy=ActionButton("复制文字",ButtonKind.Primary,R(372,320,122,40),Copy);
            editor.TextChanged+=delegate { copy.Enabled=!string.IsNullOrWhiteSpace(editor.Text); };
            Caption("可编辑，Ctrl + Enter 复制全部",R(22,320,222,40),false);
            Shown+=delegate { editor.Focus(); editor.Select(0,0); };
        }
        private void Copy()
        {
            if (string.IsNullOrWhiteSpace(editor.Text)) return;
            try
            {
                Clipboard.SetDataObject(editor.Text,true,6,55);
                DialogResult=DialogResult.OK;
                Close();
            }
            catch (ExternalException) { Ui.ErrorBox(this,"剪贴板正忙，请重试。"); }
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key==Keys.Escape) { Close(); return true; }
            if (key==(Keys.Control|Keys.Enter)) { Copy(); return true; }
            return base.ProcessCmdKey(ref msg,key);
        }
    }
}
