using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;

namespace CPUtemperature.Widget;

public static class TemperatureChartImage
{
    public const int Width = 268;
    public const int Height = 210;
    public const int SmallWidth = 268;
    public const int SmallHeight = 88;
    public const int LargeWidth = 268;
    public const int LargeHeight = 168;
    public const int RenderScale = 2;

    private const double TransitionHalfWidthC = 1d;

    private static readonly ChartLayout MediumLayout = new(
        Width,
        Height,
        PlotLeft: 12f,
        PlotRight: Width - 12f,
        PlotTop: 64f,
        PlotBottom: Height - 12f,
        GridSegments: 3,
        ShowScaleLabels: true,
        LineWidth: 2.2f,
        DotRadius: 2.6f);

    private static readonly ChartLayout SmallLayout = new(
        SmallWidth,
        SmallHeight,
        PlotLeft: 0f,
        PlotRight: SmallWidth,
        PlotTop: 3f,
        PlotBottom: 85f,
        GridSegments: 0,
        ShowScaleLabels: false,
        LineWidth: 2.2f,
        DotRadius: 2.4f);

    public static string BuildDataUri(IReadOnlyList<double>? history, double currentTemperature)
    {
        var bytes = Render(history, currentTemperature, MediumLayout);
        return "data:image/png;base64," + Convert.ToBase64String(bytes);
    }

    private static readonly ChartLayout LargeLayout = new(
        LargeWidth,
        LargeHeight,
        PlotLeft: 0f,
        PlotRight: LargeWidth,
        PlotTop: 16f,
        PlotBottom: LargeHeight - 12f,
        GridSegments: 3,
        ShowScaleLabels: true,
        LineWidth: 2.2f,
        DotRadius: 2.6f);

    public static string BuildSmallDataUri(IReadOnlyList<double>? history, double currentTemperature)
    {
        var bytes = Render(history, currentTemperature, SmallLayout);
        return "data:image/png;base64," + Convert.ToBase64String(bytes);
    }

    public static string BuildLargeDataUri(IReadOnlyList<double>? history, double currentTemperature)
    {
        var bytes = Render(history, currentTemperature, LargeLayout);
        return "data:image/png;base64," + Convert.ToBase64String(bytes);
    }

    public static string ColorForTemperature(double temperature)
    {
        if (!double.IsFinite(temperature))
        {
            return TemperatureScale.CoolHexColor;
        }

        var warm = TemperatureScale.WarmThresholdC;
        var hot = TemperatureScale.HotThresholdC;
        var critical = TemperatureScale.CriticalThresholdC;

        if (temperature <= warm - TransitionHalfWidthC)
        {
            return TemperatureScale.CoolHexColor;
        }

        if (temperature < warm + TransitionHalfWidthC)
        {
            return Blend(TemperatureScale.CoolHexColor, TemperatureScale.WarmHexColor, (temperature - (warm - TransitionHalfWidthC)) / (2d * TransitionHalfWidthC));
        }

        if (temperature <= hot - TransitionHalfWidthC)
        {
            return TemperatureScale.WarmHexColor;
        }

        if (temperature < hot + TransitionHalfWidthC)
        {
            return Blend(TemperatureScale.WarmHexColor, TemperatureScale.HotHexColor, (temperature - (hot - TransitionHalfWidthC)) / (2d * TransitionHalfWidthC));
        }

        if (temperature <= critical - TransitionHalfWidthC)
        {
            return TemperatureScale.HotHexColor;
        }

        if (temperature < critical + TransitionHalfWidthC)
        {
            return Blend(TemperatureScale.HotHexColor, TemperatureScale.CriticalHexColor, (temperature - (critical - TransitionHalfWidthC)) / (2d * TransitionHalfWidthC));
        }

        return TemperatureScale.CriticalHexColor;
    }

    private static byte[] Render(IReadOnlyList<double>? history, double currentTemperature, ChartLayout layout)
    {
        var values = new List<double>();
        if (history is not null)
        {
            foreach (var value in history)
            {
                if (double.IsFinite(value))
                {
                    values.Add(value);
                }
            }
        }

        if (values.Count == 0)
        {
            values.Add(double.IsFinite(currentTemperature) ? currentTemperature : 0d);
        }

        if (values.Count == 1)
        {
            values.Add(values[0]);
        }

        var min = values.Min();
        var max = values.Max();
        var span = max - min;
        if (span < 4d)
        {
            var middle = (min + max) / 2d;
            min = middle - 2d;
            max = middle + 2d;
            span = max - min;
        }

        var padding = span * 0.1d;
        min -= padding;
        max += padding;

        var step = ChooseNiceStep((max - min) / 3d);
        var center = (min + max) / 2d;
        min = center - 1.5d * step;
        max = center + 1.5d * step;

        var points = new List<PointF>(values.Count);
        for (var i = 0; i < values.Count; i++)
        {
            var x = layout.PlotLeft + (layout.PlotRight - layout.PlotLeft) * i / (values.Count - 1);
            var y = layout.PlotBottom - (float)((values[i] - min) / (max - min) * (layout.PlotBottom - layout.PlotTop));
            points.Add(new PointF((float)x, y));
        }

        using var bitmap = new Bitmap(layout.Width * RenderScale, layout.Height * RenderScale, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.Transparent);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        graphics.ScaleTransform(RenderScale, RenderScale);

        if (layout.GridSegments > 0)
        {
            using var gridPen = new Pen(Color.FromArgb(72, 128, 128, 128), 1f);
            for (var i = 0; i <= layout.GridSegments; i++)
            {
                var y = layout.PlotTop + (layout.PlotBottom - layout.PlotTop) * i / layout.GridSegments;
                graphics.DrawLine(gridPen, layout.PlotLeft, y, layout.PlotRight, y);
            }
        }

        var anchors = CollectAnchors(min, max);
        var fillPoints = new List<PointF>(points.Count + 2)
        {
            new(points[0].X, layout.PlotBottom),
        };
        fillPoints.AddRange(points);
        fillPoints.Add(new PointF(points[^1].X, layout.PlotBottom));

        using (var fillBrush = CreateGradientBrush(anchors, min, max, alpha: 46, layout))
        {
            graphics.FillPolygon(fillBrush, fillPoints.ToArray());
        }

        using (var lineBrush = CreateGradientBrush(anchors, min, max, alpha: 255, layout))
        using (var linePen = new Pen(lineBrush, layout.LineWidth)
        {
            LineJoin = LineJoin.Round,
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
        })
        {
            graphics.DrawLines(linePen, points.ToArray());
        }

        var endColor = ColorTranslator.FromHtml(ColorForTemperature(values[^1]));
        using (var dotBrush = new SolidBrush(endColor))
        {
            graphics.FillEllipse(
                dotBrush,
                points[^1].X - layout.DotRadius,
                points[^1].Y - layout.DotRadius,
                layout.DotRadius * 2f,
                layout.DotRadius * 2f);
        }

        if (layout.ShowScaleLabels)
        {
            DrawScaleLabels(graphics, min, max, layout);
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    private static void DrawScaleLabels(Graphics graphics, double min, double max, ChartLayout layout)
    {
        using var font = new Font("Segoe UI", 10f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(Color.FromArgb(255, 0x7A, 0x7A, 0x7A));
        using var format = new StringFormat(StringFormat.GenericTypographic)
        {
            Alignment = StringAlignment.Far,
            LineAlignment = StringAlignment.Far,
            FormatFlags = StringFormatFlags.NoClip | StringFormatFlags.NoWrap,
        };

        for (var i = 0; i <= layout.GridSegments; i++)
        {
            var y = layout.PlotTop + (layout.PlotBottom - layout.PlotTop) * i / layout.GridSegments;
            var value = max - (max - min) * i / layout.GridSegments;
            var label = Math.Round(value, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + "°";
            var rectangle = new RectangleF(layout.PlotLeft, y - 15f, layout.PlotRight - layout.PlotLeft - 3f, 13f);
            graphics.DrawString(label, font, brush, rectangle, format);
        }
    }

    private static List<double> CollectAnchors(double min, double max)
    {
        var anchors = new List<double> { min, max };
        foreach (var threshold in new[]
                 {
                     TemperatureScale.WarmThresholdC - TransitionHalfWidthC,
                     TemperatureScale.WarmThresholdC + TransitionHalfWidthC,
                     TemperatureScale.HotThresholdC - TransitionHalfWidthC,
                     TemperatureScale.HotThresholdC + TransitionHalfWidthC,
                     TemperatureScale.CriticalThresholdC - TransitionHalfWidthC,
                     TemperatureScale.CriticalThresholdC + TransitionHalfWidthC,
                 })
        {
            if (threshold > min && threshold < max)
            {
                anchors.Add(threshold);
            }
        }

        anchors.Sort();
        return anchors;
    }

    private static double ChooseNiceStep(double desiredStep)
    {
        double[] candidates = { 1d, 2d, 3d, 4d, 5d, 10d, 15d, 20d, 25d, 50d, 100d };
        foreach (var candidate in candidates)
        {
            if (candidate >= desiredStep)
            {
                return candidate;
            }
        }

        return Math.Ceiling(desiredStep / 100d) * 100d;
    }

    private static LinearGradientBrush CreateGradientBrush(List<double> anchors, double min, double max, int alpha, ChartLayout layout)
    {
        var brush = new LinearGradientBrush(
            new PointF(layout.PlotLeft, layout.PlotBottom),
            new PointF(layout.PlotLeft, layout.PlotTop),
            ColorTranslator.FromHtml(ColorForTemperature(min)),
            ColorTranslator.FromHtml(ColorForTemperature(max)))
        {
            WrapMode = WrapMode.TileFlipXY,
        };

        var colors = new Color[anchors.Count];
        var positions = new float[anchors.Count];
        for (var i = 0; i < anchors.Count; i++)
        {
            var color = ColorTranslator.FromHtml(ColorForTemperature(anchors[i]));
            colors[i] = System.Drawing.Color.FromArgb(alpha, color.R, color.G, color.B);
            positions[i] = (float)((anchors[i] - min) / (max - min));
        }

        brush.InterpolationColors = new ColorBlend
        {
            Colors = colors,
            Positions = positions,
        };

        return brush;
    }

    private static string Blend(string from, string to, double amount)
    {
        var clamped = Math.Clamp(amount, 0d, 1d);
        return "#" + BlendChannel(from, to, clamped, 1) +
               BlendChannel(from, to, clamped, 3) +
               BlendChannel(from, to, clamped, 5);
    }

    private static string BlendChannel(string from, string to, double amount, int hexOffset)
    {
        var a = Convert.ToInt32(from.Substring(hexOffset, 2), 16);
        var b = Convert.ToInt32(to.Substring(hexOffset, 2), 16);
        var value = (int)Math.Round(a + (b - a) * amount, MidpointRounding.AwayFromZero);
        return value.ToString("X2", CultureInfo.InvariantCulture);
    }

    private readonly record struct ChartLayout(
        int Width,
        int Height,
        float PlotLeft,
        float PlotRight,
        float PlotTop,
        float PlotBottom,
        int GridSegments,
        bool ShowScaleLabels,
        float LineWidth,
        float DotRadius);
}
