using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LumiSnap
{
    internal sealed partial class Overlay
    {
        internal Action<Bitmap,Canvas> Completed;
        private void BeginText(Point p,Mark existing=null)
        {
            int font=existing==null?Shelf.TextSize:existing.FontSize;
            var area=Scene.Area;
            int minWidth=font+D(14), minHeight=(int)(font*1.7)+D(6);
            if (area.Width<minWidth || area.Height<minHeight)
            {
                Ui.ErrorBox(this,"选区放不下文字，请扩大选区或调小字号。");
                return;
            }
            p.X=Math.Min(p.X,area.Right-minWidth);
            p.Y=Math.Min(p.Y,area.Bottom-minHeight);
            typing=existing==null?NewMark(p):existing.Shifted(0,0);
            if(existing==null) typing.TextWidth=area.Right-p.X-D(6);
            else Scene.Replacing=selected;
            p.Offset(origin);
            if(Document)
            {
                p.X=Geometry.Clamp(p.X,viewport.Left,viewport.Right-minWidth);
                p.Y=Geometry.Clamp(p.Y,viewport.Top,viewport.Bottom-minHeight);
            }
            editor=new TextBox { Multiline=true,AcceptsReturn=true,WordWrap=true,Location=p,
                BorderStyle=BorderStyle.FixedSingle, ForeColor=typing.Color, MaxLength=6000,
                BackColor=typing.Color.GetBrightness()>0.65?Ui.Dark:Color.White,
                Font=Ui.FontPx(font,true), Text=typing.Content??"" };
            editor.TextChanged+=SizeEditor;
            Controls.Add(editor);
            SizeEditor(this,EventArgs.Empty);
            editor.Focus();
            if(existing!=null) editor.SelectAll();
        }

        private void SizeEditor(object sender,EventArgs e)
        {
            var limit=Document?viewport:Scene.Area;
            int maxWidth=limit.Right-editor.Left;
            var sz=TextRenderer.MeasureText(editor.Text+" ",editor.Font,new Size(typing.TextWidth,50000),
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
            editor.Size=new Size(Math.Min(maxWidth,Math.Max(D(116),sz.Width+D(20))),
                Math.Min(limit.Bottom-editor.Top,Math.Max(editor.Font.Height,sz.Height)+D(10)));
        }

        internal void FinishText(bool commit)
        {
            if (editor==null) return;
            var box=editor;
            editor=null;
            if (commit)
            {
                typing.Content=box.Text.TrimEnd('\r','\n');
                if(Scene.Replacing>=0 && !typing.Visible)
                {
                    Scene.Replace(Scene.Replacing,null);
                    Deselect();
                }
                else { Scene.Draft=typing; Scene.Commit(); }
            }
            Scene.Replacing=-1;
            if(Scene.At(selected)==null) Deselect();
            typing=null;
            box.TextChanged-=SizeEditor;
            var font=box.Font;
            Controls.Remove(box);
            box.Dispose();
            font.Dispose();
            if (!Disposing && !IsDisposed) { Focus(); Invalidate(); }
        }

        private void Escape()
        {
            if (editor!=null) FinishText(false);
            else if (drag!=Drag.Idle) CancelDrag();
            else if (Shelf.Expanded) { Shelf.Expanded=false; Invalidate(); }
            else if (selected>=0) {Deselect();Invalidate();}
            else Close();
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys==Keys.Escape) { Escape(); return true; }
            if (busy || drag!=Drag.Idle) return true;
            if (editor!=null)
            {
                if (keys==Keys.Enter) { FinishText(true); return true; }
                if (keys==(Keys.Shift|Keys.Enter)) { editor.SelectedText=Environment.NewLine; return true; }
                return base.ProcessCmdKey(ref msg,keys);
            }
            if(Document && ScrollKey(keys)) return true;
            if (keys==(Keys.Control|Keys.A) && !Document)
            {
                Deselect();
                Scene.Area=MonitorAt(mouse);
                Shelf.Active=Tool.Move;
                hideTools=Shelf.Expanded=false;
                PlaceTools();
                Invalidate();
                return true;
            }
            if (!HasArea) return base.ProcessCmdKey(ref msg,keys);
            switch(keys)
            {
                case Keys.V: Run(Tool.Move); break;
                case Keys.E: Run(Tool.Edit);break;
                case Keys.L: Run(Tool.Scroll);break;
                case Keys.Delete:
                    if(selected>=0) {Scene.Replace(selected,null);Deselect();Invalidate();}
                    break;
                case Keys.F2:
                    var item=Scene.At(selected);
                    if(item!=null && item.Kind==Tool.Type) BeginText(item.Start,item);
                    break;
                case Keys.R: Run(Tool.Box); break;
                case Keys.A: Run(Tool.Arrow); break;
                case Keys.P: Run(Tool.Ink); break;
                case Keys.T: Run(Tool.Type); break;
                case Keys.N: Run(Tool.Number); break;
                case Keys.M: Run(Tool.Mask); break;
                case Keys.B: Run(Tool.Mosaic); break;
                case Keys.F: Run(Tool.Pin); break;
                case Keys.O: Run(Tool.Ocr); break;
                case Keys.Tab: hideTools=!hideTools; Shelf.Expanded=false; Invalidate(); break;
                case Keys.Control|Keys.Z: case Keys.Back: Run(Tool.Undo); break;
                case Keys.Control|Keys.Y: case Keys.Control|Keys.Shift|Keys.Z: Run(Tool.Redo); break;
                case Keys.Control|Keys.S: Run(Tool.Save); break;
                case Keys.Control|Keys.C: case Keys.Enter: Run(Tool.Copy); break;
                default: return base.ProcessCmdKey(ref msg,keys);
            }
            return true;
        }

        internal void Run(Tool action)
        {
            if (busy || !HasArea || drag!=Drag.Idle) return;
            FinishText(true);
            Shelf.Expanded=action==Tool.Style && !Shelf.Expanded;
            if(action!=Tool.Style && action!=Tool.Edit) Deselect();
            switch(action)
            {
                case Tool.Edit:
                case Tool.Move: case Tool.Box: case Tool.Arrow: case Tool.Ink: case Tool.Type:
                case Tool.Number: case Tool.Mask: case Tool.Mosaic:
                    Shelf.Active=action;
                    break;
                case Tool.Undo: Scene.Undo(); break;
                case Tool.Redo: Scene.Redo(); break;
                case Tool.Ocr: Recognize(); return;
                case Tool.Pin: Pin(); return;
                case Tool.Scroll: if(!Document) BeginScroll();return;
                case Tool.Cancel: Close(); return;
                case Tool.Copy: case Tool.Save: Output(action==Tool.Save); return;
            }
            Cursor=CursorAt(mouse);
            Invalidate();
        }

        internal static DataObject ImageData(Bitmap image, MemoryStream stream)
        {
            var data=new DataObject();
            data.SetImage(image);
            image.Save(stream,ImageFormat.Png);
            stream.Position=0;
            data.SetData("PNG",false,stream);
            return data;
        }

        internal static void CopyImage(Bitmap image)
        {
            using (var stream=new MemoryStream())
            {
                var data=ImageData(image,stream);
                Clipboard.SetDataObject(data,true,6,55);
            }
        }

        private void Pin()
        {
            Bitmap pixels=null;
            PinWindow pin=null;
            try
            {
                pixels=Scene.Export(desktop);
                Point location=Document?new Point(world.Left+viewport.Left,world.Top+viewport.Top):
                    new Point(world.Left+Scene.Area.Left,world.Top+Scene.Area.Top);
                pin=new PinWindow(pixels,location);
                pixels=null;
                pin.Show();
                if(Completed!=null) Completed(desktop,Scene);
                Close();
            }
            catch(Exception ex)
            {
                if(pin!=null) pin.Dispose();
                if(pixels!=null) pixels.Dispose();
                Ui.ErrorBox(this,"无法创建贴图。\n"+ex.Message);
            }
        }

        internal static string SelectPng(IWin32Window owner)
        {
            using (var dialog=new SaveFileDialog { Filter="PNG 图片 (*.png)|*.png",DefaultExt="png",
                FileName="截图_"+DateTime.Now.ToString("yyyyMMdd_HHmmss")+".png",
                AddExtension=true,OverwritePrompt=true,RestoreDirectory=true })
                return dialog.ShowDialog(owner)==DialogResult.OK ? dialog.FileName : null;
        }

        private void Output(bool save)
        {
            try
            {
                string path=save?SelectPng(this):null;
                if (save && path==null) return;
                using (Bitmap picture=Scene.Export(desktop))
                {
                    if (save) picture.Save(path,ImageFormat.Png);
                    else CopyImage(picture);
                }
                if(Completed!=null) Completed(desktop,Scene);
                Close();
            }
            catch (Exception ex)
            {
                Ui.ErrorBox(this,save?"保存失败，请换个位置再试。\n"+ex.Message :
                    "复制失败，请重试或另存为 PNG。\n"+ex.Message);
            }
        }

        private async void Recognize()
        {
            busy=true;
            Cursor=Cursors.WaitCursor;
            Invalidate();
            try
            {
                using (Bitmap image=Scene.PrepareForOcr(desktop))
                {
                    Reading result=await Task.Run(()=>LocalOcr.ReadAsync(image));
                    if (IsDisposed || Disposing) return;
                    Cursor=Cursors.Default;
                    if (string.IsNullOrWhiteSpace(result.Text))
                    {
                        Ui.ErrorBox(this,"未识别到文字，请框选更清晰的文字区域后重试。");
                        return;
                    }
                    var point=new Point(world.Left+display.Left+display.Width/2,world.Top+display.Top+display.Height/2);
                    // Only display the already masked pixels used for OCR.
                    Bitmap sample=image.Width<=1450 && image.Height<=140 ? image : null;
                    using (var dialog=new ResultDialog(result,point,Ui.ScaleAt(point),appIcon,sample))
                    {
                        if (dialog.ShowDialog(this)==DialogResult.OK) Close();
                    }
                }
            }
            catch (Exception ex)
            {
                if (!IsDisposed && !Disposing) Ui.ErrorBox(this,"本机文字识别失败。\n"+ex.Message);
            }
            finally
            {
                busy=false;
                if (!IsDisposed && !Disposing) { Cursor=CursorAt(mouse); Invalidate(); }
            }
        }
    }
}
