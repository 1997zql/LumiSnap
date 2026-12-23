using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace LumiSnap
{
    internal static partial class Checks
    {
        sealed class InvisibleFixture:Form
        {
            protected override bool ShowWithoutActivation { get {return true;} }
            public InvisibleFixture()
            {
                ShowInTaskbar=false;
                StartPosition=FormStartPosition.Manual;
                FormBorderStyle=FormBorderStyle.None;
                Bounds=new Rectangle(51,61,341,239);
                Opacity=0;
            }
        }
        static void Editing()
        {
            using(var fixture=new InvisibleFixture())
            {
                fixture.Show();
                Application.DoEvents();
                var bounds=SystemInformation.VirtualScreen;
                var expected=fixture.Bounds;
                expected.Offset(-bounds.Left,-bounds.Top);
                var windows=WindowTargets.Read(bounds);
                Check(Array.IndexOf(windows,expected)>=0,"native Win32 window enumeration finds the test window at its pixel bounds");
                fixture.Close();
            }
            var targets=new [] {new Rectangle(160,90,550,360),new Rectangle(60,35,800,470)};
            Check(WindowTargets.Pick(targets,new Point(250,200))==targets[0] &&
                WindowTargets.Pick(targets,new Point(80,52))==targets[1] &&
                WindowTargets.Pick(targets,Point.Empty).IsEmpty,"window detection respects stacking and background");
            using(var ui=new Overlay(Example(),new Rectangle(0,0,960,570),new Point(300,210),1f,SystemIcons.Application,targets))
            {
                var handle=ui.Handle;
                Shot(ui,"window-preview");
                NativeDrag(ui,300,210,301,211);
                Check(ui.Scene.Area==targets[0],"single click with slight jitter selects hovered window");
            }
            using(var image=Example())
            using(var ui=new Overlay((Bitmap)image.Clone(),new Rectangle(0,0,960,570),new Point(300,210),1f,SystemIcons.Application,targets))
            {
                var handle=ui.Handle;
                NativeDrag(ui,100,60,849,442);
                Check(ui.Scene.Area==new Rectangle(100,60,750,383),"drag overrides window detection");
                Click(ui,Tool.Box);
                NativeDrag(ui,140,160,245,220);
                Check(Keyboard(ui,Keys.E) && ui.Shelf.Active==Tool.Edit,"E activates object editing");
                NativeDrag(ui,172,160,221,178);
                var moved=ui.Scene.At(0);
                Check(moved.Start==new Point(189,178) && moved.End==new Point(294,238),"drag an existing rectangle");
                NativeDrag(ui,294,238,365,270);
                Check(ui.Scene.At(0).End==new Point(365,270),"resize a mark by its corner");
                Click(ui,Tool.Style);
                var color=Center(ui.Shelf.Option(3));
                NativeDrag(ui,color.X,color.Y,color.X,color.Y);
                Check(ui.Scene.At(0).Color==ToolShelf.Colors[3],"recolor a selected object");
                Click(ui,Tool.Style);
                Keyboard(ui,Keys.Delete);
                Check(ui.Scene.At(0)==null,"delete selected annotation");
                Click(ui,Tool.Undo);
                Check(ui.Scene.At(0)!=null && ui.Scene.At(0).Color==ToolShelf.Colors[3],"undo restores a deleted mark");
                Click(ui,Tool.Redo);
                Check(ui.Scene.At(0)==null,"redo a deletion");
                Click(ui,Tool.Undo);
                Click(ui,Tool.Type);
                NativeDrag(ui,476,184,476,184);
                ui.Controls[0].Text="原备注";
                Keyboard(ui.Controls[0],Keys.Enter);
                Click(ui,Tool.Edit);
                Invoke(ui,"OnMouseDown",new MouseEventArgs(MouseButtons.Left,2,491,196,0));
                Check(ui.Controls.Count==1 && ui.Controls[0].Text=="原备注","double-click opens existing text");
                ui.Controls[0].Text="修改后的备注";
                Keyboard(ui.Controls[0],Keys.Enter);
                Check(ui.Scene.At(1).Content=="修改后的备注" && ui.Scene.At(2)==null,"editing text replaces the mark in place");
                Click(ui,Tool.Undo);
                Check(ui.Scene.At(1).Content=="原备注","undo text replacement");
                Click(ui,Tool.Redo);
                using(var recent=new RecentShot(image,ui.Scene))
                using(var original=ui.Scene.Export(image))
                using(var reopened=recent.Open())
                using(var doc=new Overlay(reopened,new Rectangle(0,0,1100,720),Point.Empty,1f,SystemIcons.Application))
                {
                    var hwnd=doc.Handle;
                    doc.OpenDocument(recent.Marks);
                    Check(reopened.Size==ui.Scene.Area.Size && doc.Scene.At(1).Content=="修改后的备注",
                        "reopen the cropped original with its editable layers");
                    using(var restored=doc.Scene.Export(reopened))
                        Check(EqualPixels(original,restored),"last-shot round trip preserves visible pixels");
                    var mark=doc.Scene.At(0);
                    Check(mark.Start==new Point(89,118),"recent marks are rebased to crop coordinates");
                    doc.Scene.Replace(0,null);
                    Check(recent.Marks.Count==2 && doc.Scene.At(0).Kind==Tool.Type,"reediting does not mutate the stored original");
                    doc.Scene.Undo();
                    Shot(doc,"reopened");
                    var center=Center(doc.ClientRectangle);
                    var origin=new Point(center.X-reopened.Width/2,
                        (doc.Shelf.Bounds.Top+36)/2-reopened.Height/2);
                    var text=doc.Scene.At(1);
                    Invoke(doc,"OnMouseDown",new MouseEventArgs(MouseButtons.Left,2,
                        origin.X+text.Start.X+9,origin.Y+text.Start.Y+11,0));
                    var box=doc.Controls[doc.Controls.Count-1] as TextBox;
                    Check(box!=null && box.Text=="修改后的备注","reopened text is still independently editable");
                    box.Text="确认";
                    Keyboard(box,Keys.Enter);
                    Check(doc.Scene.At(1).Content=="确认" && recent.Marks[1].Content=="修改后的备注",
                        "new edit commits independently of the original memory snapshot");
                }
            }
        }
    }
}
