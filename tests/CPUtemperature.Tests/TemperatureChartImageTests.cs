using System.Drawing;
using System.IO;
using CPUtemperature.Widget;

namespace CPUtemperature.Tests;

public sealed class TemperatureChartImageTests
{
    [Theory]
    [InlineData(50.0, "#2DA44E")]
    [InlineData(64.0, "#2DA44E")]
    [InlineData(66.0, "#E0A100")]
    [InlineData(78.0, "#E0A100")]
    [InlineData(82.0, "#E67E22")]
    [InlineData(88.0, "#E67E22")]
    [InlineData(92.0, "#D93025")]
    [InlineData(100.0, "#D93025")]
    public void ColorForTemperature_UsesThresholdBands(double temperature, string expected)
    {
        Assert.Equal(expected, TemperatureChartImage.ColorForTemperature(temperature));
    }

    [Fact]
    public void ColorForTemperature_TransitionsSmoothlyAroundThresholds()
    {
        var warmBelow = TemperatureChartImage.ColorForTemperature(64.5);
        var warmAt = TemperatureChartImage.ColorForTemperature(65.0);
        Assert.NotEqual("#2DA44E", warmBelow);
        Assert.NotEqual("#E0A100", warmBelow);
        Assert.NotEqual(warmBelow, warmAt);
        Assert.Equal("#E0A100", TemperatureChartImage.ColorForTemperature(66.0));

        var hotAt = TemperatureChartImage.ColorForTemperature(80.0);
        Assert.NotEqual("#E0A100", hotAt);
        Assert.NotEqual("#E67E22", hotAt);
        Assert.Equal("#E67E22", TemperatureChartImage.ColorForTemperature(81.0));

        var criticalAt = TemperatureChartImage.ColorForTemperature(90.0);
        Assert.NotEqual("#E67E22", criticalAt);
        Assert.NotEqual("#D93025", criticalAt);
        Assert.Equal("#D93025", TemperatureChartImage.ColorForTemperature(91.0));
    }

    [Fact]
    public void BuildDataUri_ProducesScaledPngWithScaleLabels()
    {
        var uri = TemperatureChartImage.BuildDataUri(new[] { 60.0, 70.0, 85.0, 95.0 }, 95.0);

        Assert.StartsWith("data:image/png;base64,", uri);
        using var bitmap = DecodePng(uri);
        Assert.Equal(TemperatureChartImage.Width * TemperatureChartImage.RenderScale, bitmap.Width);
        Assert.Equal(TemperatureChartImage.Height * TemperatureChartImage.RenderScale, bitmap.Height);

        var labelPixels = 0;
        var scale = TemperatureChartImage.RenderScale;
        for (var y = 45 * scale; y < TemperatureChartImage.Height * scale; y++)
        {
            for (var x = 200 * scale; x < TemperatureChartImage.Width * scale; x++)
            {
                var pixel = bitmap.GetPixel(x, y);
                if (pixel.A > 120 &&
                    Math.Abs(pixel.R - 0x7A) <= 20 &&
                    Math.Abs(pixel.G - 0x7A) <= 20 &&
                    Math.Abs(pixel.B - 0x7A) <= 20)
                {
                    labelPixels++;
                }
            }
        }

        Assert.True(labelPixels > 50, $"Expected scale label pixels on the right, got {labelPixels}.");
    }

    [Theory]
    [InlineData(58.0, "#2DA44E")]
    [InlineData(70.0, "#E0A100")]
    [InlineData(85.0, "#E67E22")]
    [InlineData(96.0, "#D93025")]
    public void BuildDataUri_ColorsEndDotByTemperatureBand(double temperature, string expectedColor)
    {
        var uri = TemperatureChartImage.BuildDataUri(new[] { temperature - 1.0, temperature }, temperature);

        Assert.True(HasPngColor(uri, expectedColor), $"Chart PNG does not contain {expectedColor}.");
    }

    [Fact]
    public void BuildSmallDataUri_ProducesCompactPngWithTemperatureGradient()
    {
        var uri = TemperatureChartImage.BuildSmallDataUri(new[] { 60.0, 70.0, 85.0 }, 85.0);

        Assert.StartsWith("data:image/png;base64,", uri);
        using var bitmap = DecodePng(uri);
        Assert.Equal(TemperatureChartImage.SmallWidth * TemperatureChartImage.RenderScale, bitmap.Width);
        Assert.Equal(TemperatureChartImage.SmallHeight * TemperatureChartImage.RenderScale, bitmap.Height);
        Assert.True(HasPngColor(uri, "#2DA44E"), "Small chart PNG does not contain cool color.");
        Assert.True(HasPngColor(uri, "#E0A100"), "Small chart PNG does not contain warm color.");
        Assert.True(HasPngColor(uri, "#E67E22"), "Small chart PNG does not contain hot color.");
    }

    [Fact]
    public void BuildLargeDataUri_ProducesFullWidthPngWithScaleLabelsAndGradient()
    {
        var uri = TemperatureChartImage.BuildLargeDataUri(new[] { 60.0, 70.0, 85.0 }, 85.0);

        using var bitmap = DecodePng(uri);
        Assert.Equal(TemperatureChartImage.LargeWidth * TemperatureChartImage.RenderScale, bitmap.Width);
        Assert.Equal(TemperatureChartImage.LargeHeight * TemperatureChartImage.RenderScale, bitmap.Height);
        Assert.True(HasPngColor(uri, "#2DA44E"), "Large chart PNG does not contain cool color.");
        Assert.True(HasPngColor(uri, "#E0A100"), "Large chart PNG does not contain warm color.");
        Assert.True(HasPngColor(uri, "#E67E22"), "Large chart PNG does not contain hot color.");

        var labelPixels = 0;
        var scale = TemperatureChartImage.RenderScale;
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 200 * scale; x < TemperatureChartImage.LargeWidth * scale; x++)
            {
                var pixel = bitmap.GetPixel(x, y);
                if (pixel.A > 120 &&
                    Math.Abs(pixel.R - 0x7A) <= 20 &&
                    Math.Abs(pixel.G - 0x7A) <= 20 &&
                    Math.Abs(pixel.B - 0x7A) <= 20)
                {
                    labelPixels++;
                }
            }
        }

        Assert.True(labelPixels > 50, $"Expected scale label pixels on the large chart, got {labelPixels}.");
    }

    [Fact]
    public void BuildDataUri_WithoutHistory_UsesCurrentTemperature()
    {
        var uri = TemperatureChartImage.BuildDataUri(null, 62.0);

        Assert.StartsWith("data:image/png;base64,", uri);
        Assert.True(HasPngColor(uri, "#2DA44E"));
    }

    [Fact]
    public void BuildDataUri_IgnoresNonFiniteHistoryValues()
    {
        var uri = TemperatureChartImage.BuildDataUri(new[] { double.NaN, 60.0, double.PositiveInfinity, 64.0 }, 64.0);

        Assert.True(HasPngColor(uri, "#2DA44E"));
    }

    private static Bitmap DecodePng(string dataUri)
    {
        const string prefix = "data:image/png;base64,";
        Assert.StartsWith(prefix, dataUri);
        var bytes = Convert.FromBase64String(dataUri.Substring(prefix.Length));
        using var stream = new MemoryStream(bytes);
        using var loaded = new Bitmap(stream);
        return new Bitmap(loaded);
    }

    private static bool HasPngColor(string dataUri, string hexColor)
    {
        using var bitmap = DecodePng(dataUri);
        var target = ColorTranslator.FromHtml(hexColor);
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                var pixel = bitmap.GetPixel(x, y);
                if (pixel.A > 200 &&
                    Math.Abs(pixel.R - target.R) <= 8 &&
                    Math.Abs(pixel.G - target.G) <= 8 &&
                    Math.Abs(pixel.B - target.B) <= 8)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
