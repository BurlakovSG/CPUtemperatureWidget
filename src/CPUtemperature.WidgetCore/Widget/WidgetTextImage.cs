using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;

namespace CPUtemperature.Widget;

public static class WidgetTextImage
{
    public const int ValueWidth = 100;
    public const int ValueHeight = 34;
    public const int ShortValueWidth = 80;
    public const int SmallLabelWidth = 80;
    public const int SmallLabelHeight = 16;
    public const int LargeLabelWidth = 90;
    public const int LargeLabelHeight = 18;

    private const float TemperatureDigitHeight = 28f;
    private const float TemperatureHorizontalScale = 0.82f;
    private const float TemperatureUnitHorizontalScale = 0.88f;

    private static readonly ConcurrentDictionary<(string Text, string HexColor, int FontSize, bool Bold, int Width, int Height, bool AlignRight), string> Cache = new();
    private static readonly ConcurrentDictionary<(string Text, string HexColor, int Width, int Height), string> TemperatureCache = new();
    private static readonly FontFamily TemperatureFamily = ResolveTemperatureFamily();

    public static string TemperatureValue(string text, string hexColor) =>
        BuildTemperatureDataUri(text, hexColor, ValueWidth, ValueHeight);

    public static string TemperatureShort(string text, string hexColor) =>
        BuildTemperatureDataUri(text, hexColor, ShortValueWidth, ValueHeight);

    public static string SmallStatusLabel(string text, string hexColor) =>
        BuildDataUri(text, hexColor, 12, true, SmallLabelWidth, SmallLabelHeight, alignRight: false);

    public static string LargeStatusLabel(string text, string hexColor) =>
        BuildDataUri(text, hexColor, 14, true, LargeLabelWidth, LargeLabelHeight, alignRight: true);

    public static string ScaleLabel(string text, string hexColor, int width) =>
        BuildDataUri(text, hexColor, 12, true, width, SmallLabelHeight, alignRight: false);

    public static string BuildDataUri(
        string text,
        string hexColor,
        int fontSize,
        bool bold,
        int width,
        int height,
        bool alignRight)
    {
        var key = (text, hexColor, fontSize, bold, width, height, alignRight);
        return Cache.GetOrAdd(key, static k => Render(k.Text, k.HexColor, k.FontSize, k.Bold, k.Width, k.Height, k.AlignRight));
    }

    private static string BuildTemperatureDataUri(string text, string hexColor, int width, int height)
    {
        var key = (text, hexColor, width, height);
        return TemperatureCache.GetOrAdd(key, static k => RenderTemperature(k.Text, k.HexColor, k.Width, k.Height));
    }

    private static string RenderTemperature(string text, string hexColor, int width, int height)
    {
        var degreeIndex = text.IndexOf('°');
        var number = degreeIndex >= 0 ? text[..degreeIndex].Trim() : text.Trim();
        var hasUnit = degreeIndex >= 0 &&
                      text[(degreeIndex + 1)..].Trim().StartsWith("C", StringComparison.OrdinalIgnoreCase);

        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.Transparent);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var textColor = ColorTranslator.FromHtml(hexColor);
        using var brush = new SolidBrush(textColor);
        using var format = new StringFormat(StringFormat.GenericTypographic)
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Near,
            FormatFlags = StringFormatFlags.NoClip | StringFormatFlags.NoWrap,
        };

        if (number.Length == 0)
        {
            return BuildDataUri(text, hexColor, (int)TemperatureDigitHeight, bold: true, width, height, alignRight: false);
        }

        using var numberPath = CreateTextPath(number, 100f, format);
        var numberBounds = numberPath.GetBounds();
        var scaleY = TemperatureDigitHeight / numberBounds.Height;
        var scaleX = scaleY * TemperatureHorizontalScale;
        var digitTop = (height - TemperatureDigitHeight) / 2f;

        numberPath.Transform(new Matrix(
            scaleX,
            0f,
            0f,
            scaleY,
            -numberBounds.Left * scaleX,
            digitTop - numberBounds.Top * scaleY));

        var gap = TemperatureDigitHeight * 0.085f;
        var cursorX = numberBounds.Width * scaleX + gap;

        var ringOuter = TemperatureDigitHeight * 0.235f;
        var ringThickness = TemperatureDigitHeight * 0.062f;
        var ringGap = TemperatureDigitHeight * 0.05f;
        var ringLeft = cursorX + ringGap;
        var ringTop = digitTop + TemperatureDigitHeight * 0.03f;
        var innerSize = ringOuter - ringThickness;

        using var ringPen = new Pen(textColor, ringThickness);
        graphics.DrawEllipse(
            ringPen,
            ringLeft + ringThickness / 2f,
            ringTop + ringThickness / 2f,
            innerSize,
            innerSize);

        graphics.FillPath(brush, numberPath);

        if (hasUnit)
        {
            using var unitPath = CreateTextPath("C", 100f, format);
            var unitBounds = unitPath.GetBounds();
            var unitScaleX = scaleY * TemperatureHorizontalScale * TemperatureUnitHorizontalScale;
            var unitLeft = ringLeft + ringOuter + ringGap;
            var unitTop = digitTop + TemperatureDigitHeight * 0.015f;
            unitPath.Transform(new Matrix(
                unitScaleX,
                0f,
                0f,
                scaleY,
                unitLeft - unitBounds.Left * unitScaleX,
                unitTop - unitBounds.Top * scaleY));
            graphics.FillPath(brush, unitPath);
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return "data:image/png;base64," + Convert.ToBase64String(stream.ToArray());
    }

    private static GraphicsPath CreateTextPath(string text, float emSize, StringFormat format)
    {
        var path = new GraphicsPath();
        path.AddString(text, TemperatureFamily, (int)FontStyle.Regular, emSize, new PointF(0f, 0f), format);
        return path;
    }

    private static FontFamily ResolveTemperatureFamily()
    {
        foreach (var name in new[] { "Segoe UI Black", "Arial Black", "Segoe UI" })
        {
            try
            {
                return new FontFamily(name);
            }
            catch (ArgumentException)
            {
            }
        }

        return FontFamily.GenericSansSerif;
    }

    private static string Render(
        string text,
        string hexColor,
        int fontSize,
        bool bold,
        int width,
        int height,
        bool alignRight)
    {
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.Transparent);
        graphics.SmoothingMode = SmoothingMode.HighQuality;
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        using var font = new Font("Segoe UI", fontSize, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(ColorTranslator.FromHtml(hexColor));
        using var format = new StringFormat(StringFormat.GenericTypographic)
        {
            Alignment = alignRight ? StringAlignment.Far : StringAlignment.Near,
            LineAlignment = StringAlignment.Near,
            FormatFlags = StringFormatFlags.NoClip | StringFormatFlags.NoWrap,
        };

        var measured = graphics.MeasureString(text, font, new SizeF(width, height), format);
        var y = (height - measured.Height) / 2f;
        graphics.DrawString(text, font, brush, new RectangleF(0f, y, width, height), format);

        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return "data:image/png;base64," + Convert.ToBase64String(stream.ToArray());
    }
}
