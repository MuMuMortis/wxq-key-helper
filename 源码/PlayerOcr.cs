using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

internal sealed record RecognizedName(string Text, Rectangle Bounds);
internal sealed record PlayerMatch(Rectangle? Bounds, string Feedback);

internal static class PlayerOcr
{
    private static OcrEngine? chinese;
    private static OcrEngine? english;
    private static bool initialized;
    private enum Treatment { Original, Highlights, Invert }

    public static string Normalize(string name)
    {
        return string.Concat(name.Normalize(NormalizationForm.FormKC).Where(c => !char.IsWhiteSpace(c)));
    }

    private static OcrEngine DefaultEngine()
    {
        if (!initialized)
        {
            chinese = OcrEngine.TryCreateFromLanguage(new Language("zh-Hans-CN"))
                ?? OcrEngine.TryCreateFromLanguage(new Language("zh-Hant-HK"));
            english = OcrEngine.TryCreateFromLanguage(new Language("en-US"));
            initialized = true;
        }

        return chinese ?? english ?? throw new InvalidOperationException(
            "Windows 没有可用的 OCR 语言。请在系统语言设置中安装中文简体的光学字符识别功能。");
    }

    public static async Task<IReadOnlyList<RecognizedName>> ReadPreviewAsync(Bitmap area)
    {
        var engine = DefaultEngine();
        var original = await ReadAsync(area, engine, Treatment.Original);
        var preview = original.ToList();
        foreach (var line in await ReadAsync(area, engine, Treatment.Highlights))
        {
            int center = line.Bounds.Y + line.Bounds.Height / 2;
            int index = preview.FindIndex(existing => center >= existing.Bounds.Top && center < existing.Bounds.Bottom);
            if (index < 0)
                preview.Add(line);
            else if (Normalize(line.Text).Length > Normalize(preview[index].Text).Length)
                preview[index] = line;
        }
        return preview.OrderBy(line => line.Bounds.Y).ToArray();
    }

    public static async Task<PlayerMatch> FindAsync(Bitmap area, string name)
    {
        var engine = DefaultEngine();
        var result = Match(await ReadAsync(area, engine, Treatment.Original), name);
        if (result is not null)
            return result;

        if (english is not null && engine != english && name.All(char.IsAscii))
        {
            result = Match(await ReadAsync(area, english, Treatment.Original), name);
            if (result is not null)
                return result;
        }

        result = Match(await ReadAsync(area, engine, Treatment.Highlights), name);
        if (result is not null)
            return result;

        return Match(await ReadAsync(area, engine, Treatment.Invert), name)
            ?? new PlayerMatch(null, $"找不到「{name}」。请检查名字和标定范围。");
    }

    internal static PlayerMatch? Match(IReadOnlyList<RecognizedName> names, string name)
    {
        string expected = Normalize(name);
        if (expected.Length == 0)
            return null;
        var matches = names.Where(line => Normalize(line.Text) == expected).ToArray();
        return matches.Length switch
        {
            0 => null,
            1 => new PlayerMatch(matches[0].Bounds, ""),
            _ => new PlayerMatch(null, $"识别到多个「{name}」，本次没有点击。")
        };
    }

    private static async Task<IReadOnlyList<RecognizedName>> ReadAsync(Bitmap area, OcrEngine engine, Treatment treatment)
    {
        double fit = OcrEngine.MaxImageDimension / (double)Math.Max(area.Width, area.Height);
        double scale = Math.Min(2.5, fit);
        int width = Math.Max(1, (int)(area.Width * scale));
        int height = Math.Max(1, (int)(area.Height * scale));
        using var resized = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(resized))
        using (var attributes = new ImageAttributes())
        {
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            if (treatment == Treatment.Invert)
            {
                attributes.SetColorMatrix(new ColorMatrix([
                    [-0.40f, -0.40f, -0.40f, 0, 0],
                    [-0.78f, -0.78f, -0.78f, 0, 0],
                    [-0.15f, -0.15f, -0.15f, 0, 0],
                    [0, 0, 0, 1, 0],
                    [1.13f, 1.13f, 1.13f, 0, 1]
                ]));
            }

            graphics.DrawImage(area, new Rectangle(0, 0, width, height), 0, 0,
                area.Width, area.Height, GraphicsUnit.Pixel, attributes, null);
        }

        byte[] pixels = new byte[checked(width * height * 4)];
        var data = resized.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < height; y++)
                Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * width * 4, width * 4);
        }
        finally
        {
            resized.UnlockBits(data);
        }

        if (treatment == Treatment.Highlights)
        {
            // Pale red and bright teal text stand out from the warm scenery behind the list.
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int blue = pixels[i];
                int green = pixels[i + 1];
                int red = pixels[i + 2];
                bool brightTeal = green >= 148 && green - red >= 30 && blue >= 95;
                bool paleRed = red >= 175 && green >= 110 && blue >= 110 && Math.Abs(green - blue) <= 28;
                pixels[i] = pixels[i + 1] = pixels[i + 2] = brightTeal || paleRed ? (byte)0 : (byte)255;
            }
        }

        using var writer = new DataWriter();
        writer.WriteBytes(pixels);
        using var source = SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(), BitmapPixelFormat.Bgra8,
            width, height, BitmapAlphaMode.Ignore);
        var result = await engine.RecognizeAsync(source);
        var names = new List<RecognizedName>();
        double scaleX = resized.Width / (double)area.Width;
        double scaleY = resized.Height / (double)area.Height;
        foreach (var line in result.Lines)
        {
            if (line.Words.Count == 0)
                continue;
            var bounds = Rectangle.FromLTRB(
                (int)Math.Floor(line.Words.Min(word => word.BoundingRect.Left) / scaleX),
                (int)Math.Floor(line.Words.Min(word => word.BoundingRect.Top) / scaleY),
                (int)Math.Ceiling(line.Words.Max(word => word.BoundingRect.Right) / scaleX),
                (int)Math.Ceiling(line.Words.Max(word => word.BoundingRect.Bottom) / scaleY));
            names.Add(new RecognizedName(line.Text, bounds));
        }
        return names;
    }
}
