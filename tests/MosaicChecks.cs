using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace LumiSnap
{
    internal static partial class Checks
    {
        static void MosaicChecks()
        {
            using(var image=new Bitmap(164,112,PixelFormat.Format32bppRgb))
            {
                for(int y=0;y<image.Height;y++)for(int x=0;x<image.Width;x++)
                    image.SetPixel(x,y,Color.FromArgb(x,y,(x+y)%256));
                var scene=new Canvas {Area=new Rectangle(27,14,104,77)};
                scene.Draft=new Mark {Kind=Tool.Mosaic,Start=new Point(119,79),End=new Point(36,24)};
                scene.Commit();
                using(var result=scene.Export(image))
                {
                    bool exact=true;
                    for(int y=14;y<91;y++)for(int x=27;x<131;x++)
                    {
                        var pixel=result.GetPixel(x-27,y-14);
                        int r=x,g=y;
                        if(x>=36 && x<120 && y>=24 && y<80)
                        {
                            r=36+14*((x-36)/14)+6;g=24+14*((y-24)/14)+6;
                        }
                        if(pixel.R!=r || pixel.G!=g)exact=false;
                    }
                    Check(exact,"mosaic block averages, inclusive edges and unchanged surroundings");
                    Check(image.GetPixel(40,30).R==40,"mosaic leaves source pixels unchanged");
                    using(var ocr=scene.PrepareForOcr(image))
                        Check(ocr.GetPixel(9,10).R==255 && ocr.GetPixel(92,65).R==255 &&
                            ocr.GetPixel(93,65).R==120,"OCR receives no mosaic pixels, including at the edges");
                    using(var preview=new Bitmap(90,70))
                    {
                        using(var g=Graphics.FromImage(preview))
                        {
                            g.TranslateTransform(-32,-23);
                            g.SetClip(new Rectangle(61,33,35,31));
                            scene.DrawMarks(g,image);
                        }
                        bool same=true;
                        for(int y=33;y<64;y++)for(int x=61;x<96;x++)
                            same &= preview.GetPixel(x-32,y-23).ToArgb()==result.GetPixel(x-27,y-14).ToArgb();
                        Check(same,"partially repainted translated viewport matches exported pixels");
                    }
                }
                scene.Undo();
                using(var b=scene.Export(image))
                    Check(b.GetPixel(9,10).R==36,"undo removes mosaic");
                scene.Redo();
                scene.Area=new Rectangle(38,29,69,43);
                using(var recent=new RecentShot(image,scene))
                using(var crop=recent.Open())
                using(var first=scene.Export(image))
                {
                    var restored=new Canvas{Area=new Rectangle(Point.Empty,crop.Size)};
                    restored.Restore(recent.Marks);
                    using(var second=restored.Export(crop))
                        Check(EqualPixels(first,second) && restored.At(0).Kind==Tool.Mosaic,
                            "cropped mosaic reopens as an independent, pixel-identical mark");
                }
                scene.Draft=new Mark{Kind=Tool.Mask,Start=new Point(40,30),End=new Point(57,39)};
                scene.Commit();
                using(var covered=scene.Export(image))
                {
                    using(var g=Graphics.FromImage(image))g.FillRectangle(Brushes.Red,40,30,18,10);
                    using(var again=scene.Export(image))
                        Check(EqualPixels(covered,again) && again.GetPixel(2,1).ToArgb()==Ui.Dark.ToArgb(),
                            "covered data cannot affect mosaic color, including adjacent blocks");
                }
                scene.Draft=new Mark{Kind=Tool.Mosaic,Start=new Point(38,29),End=new Point(79,61),MosaicLevel=0};
                scene.Commit();
                using(var b=scene.Export(image))
                    Check(b.GetPixel(19,10).ToArgb()==Ui.Dark.ToArgb(),"newer mosaic never reveals a solid mask");
            }

            using(var ui=new Overlay(Example(),new Rectangle(0,0,960,570),Point.Empty,1f,SystemIcons.Application))
            {
                var handle=ui.Handle;
                NativeDrag(ui,100,55,848,455);
                var area=ui.Scene.Area;
                Click(ui,Tool.Box);
                NativeDrag(ui,290,220,389,265);
                NativeDrag(ui,314,235,366,250);
                Check(ui.Scene.At(1).Kind==Tool.Box && ui.Scene.At(0).Start.X==290,
                    "drag in an unfilled rectangle can draw a nested one");
                NativeDrag(ui,307,230,307,230);
                Check(ui.Shelf.Target==Tool.Box && ui.Scene.At(2)==null,"click inside a rectangle selects it directly");
                NativeDrag(ui,310,220,315,226);
                Check(ui.Scene.At(0).Start==new Point(295,226) && ui.Shelf.Active==Tool.Box,
                    "move directly with the rectangle tool and preserve the tool");
                NativeDrag(ui,394,271,406,278);
                Check(ui.Scene.At(0).End==new Point(406,278),"resize directly using the selected corner");
                Keyboard(ui,Keys.Escape);
                Check(ui.Shelf.Target==Tool.None && !ui.IsDisposed,"Escape clears the mark selection first");
                Click(ui,Tool.Arrow);
                NativeDrag(ui,510,245,430,245);
                Click(ui,Tool.Number);
                NativeDrag(ui,256,244,256,244);
                Click(ui,Tool.Ink);
                NativeDrag(ui,548,300,610,322);
                Click(ui,Tool.Mask);
                NativeDrag(ui,658,290,732,324);
                Click(ui,Tool.Type);
                NativeDrag(ui,525,220,525,220);
                ui.Controls[0].Text="请补一张照片";
                Keyboard(ui.Controls[0],Keys.Enter);
                Check(Keyboard(ui,Keys.B) && ui.Shelf.Active==Tool.Mosaic,"B activates mosaic independently of M");
                NativeDrag(ui,391,193,297,156);
                NativeDrag(ui,470,338,582,382);
                Check(ui.Scene.At(7).Kind==Tool.Mosaic && ui.Scene.At(8).Kind==Tool.Mosaic,
                    "multiple pixelated regions, reverse and forward");
                NativeDrag(ui,450,245,450,256);
                Check(ui.Scene.At(2).Start.Y==256 && ui.Scene.At(9)==null,"directly move an arrow with mosaic active");
                NativeDrag(ui,430,256,424,253);
                Check(ui.Scene.At(2).End==new Point(424,253),"adjust a selected arrow endpoint");
                NativeDrag(ui,256,244,252,251);
                Check(ui.Scene.At(3).End==new Point(252,251),"directly move a number");
                NativeDrag(ui,579,311,594,311);
                Check(ui.Scene.At(4).Start.X==563,"directly move freehand ink");
                NativeDrag(ui,690,304,697,304);
                Check(ui.Scene.At(5).Start.X==665,"directly move a solid mask");
                NativeDrag(ui,531,227,533,228);
                Check(ui.Shelf.Target==Tool.Type && ui.Scene.At(6).Start.X==525,"slight jitter selects without moving text");
                var target=new IntPtr(531|(228<<16));
                SendMessage(ui.Handle,0x203,(IntPtr)1,target);
                SendMessage(ui.Handle,0x202,IntPtr.Zero,target);
                Check(ui.Controls.Count==1 && ui.Controls[0].Text=="请补一张照片","directly double-click text while drawing");
                ui.Controls[0].Text="请补一张近照";
                Keyboard(ui.Controls[0],Keys.Enter);
                Check(ui.Scene.At(6).Content=="请补一张近照","direct text changes replace the original");
                Click(ui,Tool.Mosaic);
                NativeDrag(ui,340,173,340,173);
                Check(ui.Shelf.Target==Tool.Mosaic && ui.Scene.At(9)==null,"toolbar mosaic selects an existing block");
                Click(ui,Tool.Style);
                var option=Center(ui.Shelf.Option(0));
                NativeDrag(ui,option.X,option.Y,option.X,option.Y);
                Check(ui.Scene.At(7).MosaicLevel==0 && ui.Scene.At(8).MosaicLevel==1,"change only selected mosaic granularity");
                Shot(ui,"mosaic-picker");
                Keyboard(ui,Keys.Escape);
                Keyboard(ui,Keys.Control|Keys.Z);
                Check(ui.Scene.At(7).MosaicLevel==1,"undo granular change");
                Click(ui,Tool.Type);
                NativeDrag(ui,504,366,516,370);
                Check(ui.Scene.At(8).Start==new Point(482,342) && ui.Controls.Count==0 && ui.Shelf.Active==Tool.Type,
                    "dragging a mosaic from text mode does not start a new text box");
                NativeDrag(ui,594,386,615,397);
                Check(ui.Scene.At(8).End==new Point(615,397),"resize selected mosaic");
                Keyboard(ui,Keys.Delete);
                Check(ui.Scene.At(8)==null,"delete selected mosaic");
                Keyboard(ui,Keys.Control|Keys.Z);
                Check(ui.Scene.At(8).End.X==615,"undo mosaic deletion");
                Click(ui,Tool.Move);
                NativeDrag(ui,354,171,354,171);
                Check(ui.Shelf.Target==Tool.Mosaic && ui.Scene.Area==area,"selection tool also picks a mosaic");
                Check((int)Invoke(ui,"MarkAt",new Point(354,171),true,Edge.None)==-1,"shift bypass permits overlapping annotations");
                NativeDrag(ui,352,174,352,174);
                Shot(ui,"mosaic-selected");
                NativeDrag(ui,147,382,157,387);
                Check(ui.Scene.Area.Location==new Point(110,60) && ui.Shelf.Target==Tool.None,
                    "empty space still moves the crop");
            }
            using(var longView=new Overlay(TestPage(620,1900),new Rectangle(0,0,1040,700),Point.Empty,1f,SystemIcons.Application))
            {
                var hwnd=longView.Handle;
                longView.OpenDocument(null);
                Keyboard(longView,Keys.End);
                Click(longView,Tool.Mosaic);
                NativeDrag(longView,330,408,548,470);
                var before=longView.Scene.At(0);
                Click(longView,Tool.Move);
                NativeDrag(longView,365,422,375,435);
                var after=longView.Scene.At(0);
                Check(before.Start.Y>1200 && after.Start.X==before.Start.X+10 && after.Start.Y==before.Start.Y+13,
                    "direct edit in scrolled document uses source coordinates instead of panning");
                Shot(longView,"mosaic-long");
            }

            using(var ui=new Overlay(Example(),new Rectangle(0,0,960,570),Point.Empty,1f,SystemIcons.Application))
            {
                var hwnd=ui.Handle;
                NativeDrag(ui,100,55,848,430);
                Keyboard(ui,Keys.R);
                NativeDrag(ui,292,222,383,267);
                NativeDrag(ui,292,373,401,417);
                Keyboard(ui,Keys.A);
                NativeDrag(ui,512,206,398,240);
                Keyboard(ui,Keys.T);
                NativeDrag(ui,519,183,519,183);
                ui.Controls[0].Text="请补一张近照";
                Keyboard(ui.Controls[0],Keys.Enter);
                Keyboard(ui,Keys.N);
                NativeDrag(ui,254,244,254,244);
                NativeDrag(ui,254,394,254,394);
                Keyboard(ui,Keys.B);
                NativeDrag(ui,297,155,392,194);
                NativeDrag(ui,335,172,335,172);
                Click(ui,Tool.Style);
                var grain=Center(ui.Shelf.Option(0));
                NativeDrag(ui,grain.X,grain.Y,grain.X,grain.Y);
                Shot(ui,"mosaic-demo");
                Keyboard(ui,Keys.Escape);
                NativeDrag(ui,310,222,310,222);
                Check(ui.Shelf.Target==Tool.Box && ui.Shelf.Active==Tool.Mosaic,
                    "select previous frame even when the pixelation tool is active");
                Shot(ui,"direct-edit-demo");
                Keyboard(ui,Keys.Control|Keys.Z);
                Check(ui.Scene.At(6).MosaicLevel==1,"selecting a previous object does not add an undo step");
            }
            using(var screen=new Bitmap(1920,1080,PixelFormat.Format32bppRgb))
            {
                using(var g=Graphics.FromImage(screen))g.Clear(Color.Navy);
                var full=new Canvas {Area=new Rectangle(Point.Empty,screen.Size)};
                full.Draft=new Mark {Kind=Tool.Mosaic,Start=Point.Empty,End=new Point(1919,1079)};
                full.Commit();
                var sw=System.Diagnostics.Stopwatch.StartNew();
                using(var output=full.Export(screen))
                {
                    Console.WriteLine("1080p full mosaic export {0} ms",sw.ElapsedMilliseconds);
                    Check(output.GetPixel(1919,1079).ToArgb()==Color.Navy.ToArgb(),"full-screen mosaic reaches the last pixel");
                }
            }
        }
    }
}
