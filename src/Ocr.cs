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
    }

    internal static class LocalOcr
    {
        // Snapshot the unmarked source before starting the worker. Closing the overlay
        // during recognition can then safely release the full desktop bitmap.
        public static Bitmap Prepare(Bitmap screen, Rectangle area)
        {
            if (area.Width < 1 || area.Height < 1) throw new ArgumentException("请先框选文字。");
            const int edge = 12;
            double factor = area.Height <= 640 && area.Width <= 1800 ? 2.0 : 1.0;
            factor = Math.Min(factor, 8100.0 / Math.Max(area.Width, area.Height));
            factor = Math.Min(factor, Math.Sqrt(7000000.0 / area.Width / area.Height));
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
            var lines = new List<string>();
            using (var pixels = ConvertPixels(prepared))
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
                    OcrWord previous = null;
                    foreach (var word in line.Words)
                    {
                        if (string.IsNullOrWhiteSpace(word.Text)) continue;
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
                        previous = word;
                    }
                    if (text.Length > 0) lines.Add(text.ToString());
                }
            }
            return new Reading { Text = string.Join(Environment.NewLine, lines), Language = engine.RecognizerLanguage.DisplayName };
        }
    }
}
