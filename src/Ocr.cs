using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace LumiSnap
{
    internal sealed class Reading
    {
        public string Text;
        public string Language;
        public string Original;
    }

    internal static class LocalOcr
    {
        // Snapshot the unmarked source before starting the worker. Closing the overlay
        // during recognition can then safely release the full desktop bitmap.
        public static Bitmap Prepare(Bitmap screen, Rectangle area)
        {
            if (area.Width < 1 || area.Height < 1) throw new ArgumentException("请先框选文字。");
            // Retain actual screen pixels for glyph matching. Large selections
            // keep the existing memory cap before the worker takes ownership.
            if (LatinReader.Supports(area.Width,area.Height))
                return screen.Clone(area, PixelFormat.Format32bppRgb);
            double factor = Math.Min(1,Math.Min(8100.0 / Math.Max(area.Width, area.Height),
                Math.Sqrt(7000000.0 / area.Width / area.Height)));
            return Scale(screen,area,factor,Edge);
        }

        private const int Edge = 12;
        private static Bitmap Scale(Bitmap screen, Rectangle area, double factor, int edge)
        {
            int w = Math.Max(1, (int)Math.Round(area.Width * factor));
            int h = Math.Max(1, (int)Math.Round(area.Height * factor));
            var image = new Bitmap(w + 2 * edge, h + 2 * edge, PixelFormat.Format32bppArgb);
            try
            {
                using (Graphics g = Graphics.FromImage(image))
                {
                    g.Clear(Color.White);
                    g.InterpolationMode = factor == 1 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(screen, new Rectangle(edge, edge, w, h), area, GraphicsUnit.Pixel);
                }
                return image;
            }
            catch { image.Dispose(); throw; }
        }

        private static SoftwareBitmap ConvertPixels(Bitmap bitmap)
        {
            var data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                using (var writer = new DataWriter())
                {
                    // Bound the managed scratch space even for a full-screen crop.
                    int rows = Math.Min(32, bitmap.Height);
                    int stride = bitmap.Width * 4;
                    var chunk = new byte[stride * rows];
                    for (int y = 0; y < bitmap.Height; y += rows)
                    {
                        int count = Math.Min(rows, bitmap.Height - y);
                        if (count < rows) chunk = new byte[stride * count];
                        Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), chunk, 0, chunk.Length);
                        writer.WriteBytes(chunk);
                    }
                    return SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(),
                        BitmapPixelFormat.Bgra8, bitmap.Width, bitmap.Height, BitmapAlphaMode.Ignore);
                }
            }
            finally { bitmap.UnlockBits(data); }
        }

        private static SoftwareBitmap WindowsPixels(Bitmap image,int scale)
        {
            if (!LatinReader.Supports(image.Width,image.Height)) return ConvertPixels(image);
            using (var scaled=Scale(image,new Rectangle(Point.Empty,image.Size),scale,Edge))
                return ConvertPixels(scaled);
        }

        public static async Task<Reading> ReadAsync(Bitmap prepared)
        {
            OcrEngine engine = null;
            foreach (Language lang in OcrEngine.AvailableRecognizerLanguages)
            {
                if (lang.LanguageTag.StartsWith("zh-Hans", StringComparison.OrdinalIgnoreCase))
                {
                    engine = OcrEngine.TryCreateFromLanguage(lang);
                    break;
                }
            }
            engine = engine ?? OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine == null)
                foreach (Language lang in OcrEngine.AvailableRecognizerLanguages)
                {
                    engine = OcrEngine.TryCreateFromLanguage(lang);
                    if (engine != null) break;
                }
            if (engine == null)
                throw new InvalidOperationException("未找到本机 OCR 语言包。请在 Windows 语言选项中安装光学字符识别组件。");
            var lines = new List<LatinReader.Line>();
            int factor = prepared.Height <= 640 && prepared.Width <= 1800 ? 2 : 1;
            using (var pixels = WindowsPixels(prepared,factor))
            {
                var job = engine.RecognizeAsync(pixels);
                var done = new TaskCompletionSource<OcrResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                job.Completed = (operation, status) =>
                {
                    try { done.TrySetResult(operation.GetResults()); }
                    catch (Exception ex) { done.TrySetException(ex); }
                };
                var result = await done.Task.ConfigureAwait(false);
                foreach (OcrLine line in result.Lines)
                {
                    var text = new StringBuilder();
                    var item = new LatinReader.Line();
                    double top=double.MaxValue, bottom=0;
                    OcrWord previous = null;
                    foreach (var word in line.Words)
                    {
                        if (string.IsNullOrWhiteSpace(word.Text)) continue;
                        var box=word.BoundingRect;
                        top=Math.Min(top,box.Y);
                        bottom=Math.Max(bottom,box.Y+box.Height);
                        if (previous != null)
                        {
                            var left = previous.BoundingRect;
                            var right = word.BoundingRect;
                            double gap = right.X - left.X - left.Width;
                            double height = Math.Max(left.Height, right.Height);
                            char a = previous.Text[previous.Text.Length - 1], b = word.Text[0];
                            double spacing = a < 128 && b < 128 ? 0.17 : a < 128 || b < 128 ? 0.25 : 0.52;
                            if (gap > height * spacing)
                                text.Append(' ');
                        }
                        text.Append(word.Text);
                        if (word.Text.EndsWith("：") || word.Text.EndsWith(":"))
                        {
                            item.LabelEnd=(int)Math.Round((box.X+box.Width-Edge)/factor);
                            item.Prefix=text.ToString();
                        }
                        previous = word;
                    }
                    if (text.Length > 0)
                    {
                        item.Text=text.ToString();
                        item.Middle=(int)Math.Round(((top+bottom)*0.5-Edge)/factor);
                        lines.Add(item);
                    }
                }
            }
            string original=string.Join(Environment.NewLine, lines.ConvertAll(l=>l.Text));
            string enhanced=null;
            try
            {
                if (lines.Count<=48 && LatinReader.Supports(prepared.Width,prepared.Height))
                    enhanced=new LatinReader(prepared).Refine(lines);
            }
            catch (ArgumentException) { } // Missing or unusable font. Keep the system read.
            catch (ExternalException) { }
            return new Reading { Text = enhanced ?? original, Original = enhanced==null ? null : original,
                Language = engine.RecognizerLanguage.DisplayName };
        }
    }
}
