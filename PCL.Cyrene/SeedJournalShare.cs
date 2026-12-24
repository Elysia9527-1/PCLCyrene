using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PCL.Cyrene;

/// <summary>把手账排成 1080 × 1440 的竖版 PNG 分享卡。</summary>
public static class SeedJournalShare
{
    private static readonly Typeface Font = new("Microsoft YaHei UI");
    private static readonly Brush Ink = Frozen("#FFF7FA");
    private static readonly Brush Muted = Frozen("#D8B7C6");
    private static readonly Brush Pink = Frozen("#FF8EBD");

    public static RenderTargetBitmap Render(SeedJournalEntry entry, BitmapSource? map)
    {
        const double width = 1080;
        const double height = 1440;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(
                Color.FromRgb(32, 18, 34), Color.FromRgb(91, 39, 70), 38),
                null, new Rect(0, 0, width, height));
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(45, 255, 174, 213)), null,
                new Point(960, 105), 250, 250);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(25, 255, 255, 255)), null,
                new Point(60, 1330), 230, 230);

            Text(dc, "PCL · 昔涟手账", 60, 52, 28, Pink, true);
            Text(dc, "SEED EXPEDITION JOURNAL", 60, 98, 17, Muted);
            Text(dc, (entry.Starred ? "★  " : "") + "# " + entry.Seed, 60, 150, 54, Ink, true, 960);
            Text(dc, $"Java 版 · {entry.Version}    ·    {DateTime.Now:yyyy.MM.dd}", 62, 228, 23, Muted);

            var mapRect = new Rect(60, 292, 960, 570);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)), null,
                mapRect, 26, 26);
            var imageRect = new Rect(66, 298, 948, 558);
            if (map != null)
            {
                dc.PushClip(new RectangleGeometry(imageRect, 22, 22));
                dc.DrawImage(CropToFill(map, imageRect.Width / imageRect.Height), imageRect);
                dc.Pop();
            }
            else
            {
                dc.DrawRectangle(new LinearGradientBrush(
                    Color.FromRgb(79, 61, 87), Color.FromRgb(41, 68, 65), 25), null, imageRect);
                for (var i = 0; i < 8; i++)
                    dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)), null,
                        new Point(130 + i * 127, 540 + Math.Sin(i) * 100), 95, 95);
                Text(dc, "种子的地形会在这里开花", 0, 535, 30, Ink, true, 1080, true);
                Text(dc, "从种子地图导出时可带入当前地形截图", 0, 590, 20, Muted, false, 1080, true);
            }

            Text(dc, "旅途备注", 60, 902, 24, Pink, true);
            var note = string.IsNullOrWhiteSpace(entry.Note)
                ? "还没有写下备注。下一次冒险，也值得留一句话。"
                : entry.Note.Trim();
            Text(dc, note, 60, 948, 25, Ink, false, 960, false, 120);

            Text(dc, $"地点标签  {entry.Pins.Count}", 60, 1090, 23, Pink, true);
            var pins = entry.Pins.OrderByDescending(p => p.UpdatedAt).Take(3).ToList();
            if (pins.Count == 0)
            {
                Text(dc, "尚未留下地点标签", 60, 1134, 21, Muted);
            }
            else
            {
                for (var i = 0; i < pins.Count; i++)
                {
                    var pin = pins[i];
                    Text(dc, $"{(pin.Done ? "✓" : "◇")} {pin.Name}   ·   {pin.Dim}  X {pin.X}  Z {pin.Z}",
                        60, 1134 + i * 42, 21, Ink, false, 960);
                }
            }

            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)), null,
                new Rect(60, 1282, 960, 1));
            Text(dc, "每一颗种子，都藏着一段还没讲完的故事。", 60, 1320, 23, Muted);
            Text(dc, "CYRENE", 882, 1320, 21, Pink, true);
        }

        var bitmap = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    public static string? SaveWithDialog(SeedJournalEntry entry, BitmapSource? map, Window owner)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "保存昔涟手账分享卡",
            Filter = "PNG 图片 (*.png)|*.png",
            FileName = $"昔涟手账-{SafeName(entry.Seed)}-{DateTime.Now:yyyyMMdd-HHmm}.png",
            AddExtension = true,
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(owner) != true) return null;

        var bitmap = Render(entry, map);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(dialog.FileName)) encoder.Save(stream);
        SeedJournalStore.Save(entry, "导出了一张竖版分享卡");
        return dialog.FileName;
    }

    private static BitmapSource CropToFill(BitmapSource source, double targetRatio)
    {
        var sourceRatio = (double)source.PixelWidth / source.PixelHeight;
        if (Math.Abs(sourceRatio - targetRatio) < 0.001) return source;
        Int32Rect crop;
        if (sourceRatio > targetRatio)
        {
            var width = Math.Max(1, (int)(source.PixelHeight * targetRatio));
            crop = new Int32Rect((source.PixelWidth - width) / 2, 0, width, source.PixelHeight);
        }
        else
        {
            var height = Math.Max(1, (int)(source.PixelWidth / targetRatio));
            crop = new Int32Rect(0, (source.PixelHeight - height) / 2, source.PixelWidth, height);
        }
        return new CroppedBitmap(source, crop);
    }

    private static void Text(DrawingContext dc, string text, double x, double y, double size,
        Brush brush, bool bold = false, double maxWidth = 0, bool centered = false, double maxHeight = 0)
    {
        var formatted = new FormattedText(text, CultureInfo.GetCultureInfo("zh-CN"),
            FlowDirection.LeftToRight, bold ? new Typeface(Font.FontFamily, Font.Style, FontWeights.SemiBold, Font.Stretch) : Font,
            size, brush, 96);
        if (maxWidth > 0) formatted.MaxTextWidth = maxWidth;
        if (maxHeight > 0) formatted.MaxTextHeight = maxHeight;
        formatted.Trimming = TextTrimming.CharacterEllipsis;
        if (centered) x = (maxWidth - formatted.Width) / 2;
        dc.DrawText(formatted, new Point(x, y));
    }

    private static Brush Frozen(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private static string SafeName(string value)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
        return string.IsNullOrWhiteSpace(value) ? "seed" : value;
    }
}
