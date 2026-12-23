using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace LumiSnap
{
    internal static partial class Checks
    {
        static void PinTests(Bitmap crop)
        {
            var pixels=(Bitmap)crop.Clone();
            using(var pin=new PinWindow(pixels,new Point(80,110)))
            {
                var handle=pin.Handle;
                Check(pin.TopMost && !pin.ShowInTaskbar && pin.ClientSize==new Size(crop.Width+2,crop.Height+2),
                    "pin uses the cropped image and no taskbar button");
                Dialog(pin,"pin");
                Point oldPosition=pin.Location;
                Invoke(pin,"OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,50,50,0));
                Invoke(pin,"OnMouseMove",new MouseEventArgs(MouseButtons.Left,1,80,70,0));
                Invoke(pin,"OnMouseUp",new MouseEventArgs(MouseButtons.Left,1,80,70,0));
                Check(pin.Left==oldPosition.X+30 && pin.Top==oldPosition.Y+20,"drag translates pin by pointer delta");
                Size initial=pin.Size;
                Invoke(pin,"OnMouseWheel",new MouseEventArgs(MouseButtons.None,0,120,125,-120));
                Check(pin.Width<initial.Width && pin.Height<initial.Height &&
                    pixels.Size==crop.Size && pixels.GetPixel(218,117).ToArgb()==Ui.Dark.ToArgb(),
                    "pin zoom leaves full resolution and redaction intact");
                Invoke(pin,"ProcessCmdKey",new Message(),Keys.Control|Keys.D0);
                Check(pin.Size==initial,"reset zoom returns to native size");
                Invoke(pin,"OnMouseDown",new MouseEventArgs(MouseButtons.Left,2,40,50,0));
                Check(pin.IsDisposed,"double-click disposes pin");
            }
            using(var pin=new PinWindow((Bitmap)crop.Clone(),Point.Empty))
            {
                var handle=pin.Handle;
                Keyboard(pin,Keys.Escape);
                Check(pin.IsDisposed,"Esc disposes pin");
            }
        }
    }
}
