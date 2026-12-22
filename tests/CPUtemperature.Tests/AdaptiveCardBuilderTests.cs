using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text.Json;
using HardwareMonitorService.Core;
using CPUtemperature.Widget;

namespace CPUtemperature.Tests;

public sealed class AdaptiveCardBuilderTests
{
    private static TelemetrySnapshot OkSnapshot(double temperature, double? load = 14.0, double? max = 72.0)
    {
        return TelemetrySnapshot.FromReading(
            TelemetryReading.Ok(temperature, load, "AMD Ryzen 7 5700G", "Core (Tctl/Tdie)"),
            max,
            isDemo: false) with
        {
            Timestamp = new DateTimeOffset(2026, 12, 21, 20, 15, 30, TimeSpan.Zero),
        };
    }

    [Fact]
    public void Build_OkSnapshot_ProducesValidTemplateAndData()
    {
        var snapshot = OkSnapshot(58.4);
        var payload = AdaptiveCardBuilder.Build(snapshot);

        using var template = JsonDocument.Parse(payload.Template);
        using var data = JsonDocument.Parse(payload.Data);

        Assert.Equal("AdaptiveCard", template.RootElement.GetProperty("type").GetString());
        Assert.Contains("$host.widgetSize", payload.Template);
        Assert.Equal("58 °C", data.RootElement.GetProperty("temperatureValue").GetString());
        Assert.Equal("58°", data.RootElement.GetProperty("temperatureShort").GetString());
        Assert.Equal("good", data.RootElement.GetProperty("temperatureColor").GetString());
        Assert.Equal("#2DA44E", data.RootElement.GetProperty("temperatureColorHex").GetString());
        AssertPngImage(data.RootElement.GetProperty("temperatureValueImageUrl").GetString()!, "#2DA44E", 100, 34);
        AssertPngImage(data.RootElement.GetProperty("temperatureShortImageUrl").GetString()!, "#2DA44E", 80, 34);
        Assert.Equal("НОРМА", data.RootElement.GetProperty("statusLabel").GetString());
        Assert.Equal("Нагрузка 14 %", data.RootElement.GetProperty("loadText").GetString());
        Assert.Equal("Макс 72 °C", data.RootElement.GetProperty("maxText").GetString());
        Assert.Equal("AMD Ryzen 7 5700G", data.RootElement.GetProperty("cpuName").GetString());
        Assert.Equal(
            snapshot.Timestamp.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture),
            data.RootElement.GetProperty("updatedTime").GetString());
        Assert.Equal("до 65 °C", data.RootElement.GetProperty("coolRangeValue").GetString());
        Assert.Equal("65–79 °C", data.RootElement.GetProperty("warmRangeValue").GetString());
        Assert.Equal("80–89 °C", data.RootElement.GetProperty("hotRangeValue").GetString());
        Assert.Equal("от 90 °C", data.RootElement.GetProperty("criticalRangeValue").GetString());
    }

    [Theory]
    [InlineData(70, "warning", "#E0A100", "ТЕПЛО")]
    [InlineData(85, "warning", "#E67E22", "ГОРЯЧО")]
    [InlineData(95, "attention", "#D93025", "КРИТИЧНО")]
    public void Build_WarmAndHotTemperatures_UseExpectedColorAndLabel(
        double temperature,
        string color,
        string hexColor,
        string label)
    {
        var payload = AdaptiveCardBuilder.Build(OkSnapshot(temperature));
        using var data = JsonDocument.Parse(payload.Data);

        Assert.Equal(color, data.RootElement.GetProperty("temperatureColor").GetString());
        Assert.Equal(hexColor, data.RootElement.GetProperty("temperatureColorHex").GetString());
        Assert.Equal(label, data.RootElement.GetProperty("statusLabel").GetString());
        AssertPngContainsColor(data.RootElement.GetProperty("temperatureValueImageUrl").GetString()!, hexColor);
        AssertPngContainsColor(data.RootElement.GetProperty("statusLabelSmallImageUrl").GetString()!, hexColor);
        AssertPngContainsColor(data.RootElement.GetProperty("statusLabelLargeImageUrl").GetString()!, hexColor);
    }

    [Fact]
    public void Build_HotAndCritical_UseDifferentLabelImages()
    {
        var hot = JsonDocument.Parse(AdaptiveCardBuilder.Build(OkSnapshot(85)).Data).RootElement;
        var critical = JsonDocument.Parse(AdaptiveCardBuilder.Build(OkSnapshot(95)).Data).RootElement;

        var hotImage = hot.GetProperty("statusLabelSmallImageUrl").GetString()!;
        var criticalImage = critical.GetProperty("statusLabelSmallImageUrl").GetString()!;

        Assert.Equal("ГОРЯЧО", hot.GetProperty("statusLabel").GetString());
        Assert.Equal("КРИТИЧНО", critical.GetProperty("statusLabel").GetString());
        Assert.NotEqual(hotImage, criticalImage);
        AssertPngContainsColor(hotImage, "#E67E22");
        AssertPngContainsColor(criticalImage, "#D93025");
        AssertPngContainsColor(hot.GetProperty("temperatureValueImageUrl").GetString()!, "#E67E22");
        AssertPngContainsColor(critical.GetProperty("temperatureValueImageUrl").GetString()!, "#D93025");
    }

    [Fact]
    public void Build_OkSnapshot_IncludesMediumLayoutData()
    {
        var snapshot = OkSnapshot(58.4) with
        {
            TemperatureHistory = new[] { 55.0, 57.5, 58.4 },
            Sensors = new[]
            {
                new SensorReading
                {
                    HardwareType = "SuperIO",
                    HardwareName = "ITE IT8689E",
                    SensorType = "Fan",
                    Name = "CPU Fan",
                    Index = 0,
                    Value = 765.3,
                },
                new SensorReading
                {
                    HardwareType = "SuperIO",
                    HardwareName = "ITE IT8689E",
                    SensorType = "Fan",
                    Name = "System Fan #1",
                    Index = 1,
                    Value = 1200.0,
                },
            },
        };

        var payload = AdaptiveCardBuilder.Build(snapshot);
        using var data = JsonDocument.Parse(payload.Data);

        Assert.Equal("⟳ " + snapshot.Timestamp.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture), data.RootElement.GetProperty("updatedIconTime").GetString());
        Assert.Equal("Нагрузка: 14%", data.RootElement.GetProperty("loadLine").GetString());
        Assert.Equal("765 об/мин", data.RootElement.GetProperty("fanText").GetString());
        Assert.StartsWith("data:image/svg+xml;base64,", data.RootElement.GetProperty("fanIconUrl").GetString());
        var chartImageUrl = data.RootElement.GetProperty("chartImageUrl").GetString()!;
        AssertPngImage(chartImageUrl, "#2DA44E", TemperatureChartImage.Width * TemperatureChartImage.RenderScale, TemperatureChartImage.Height * TemperatureChartImage.RenderScale);
        var smallChartImageUrl = data.RootElement.GetProperty("smallChartImageUrl").GetString()!;
        AssertPngImage(smallChartImageUrl, "#2DA44E", TemperatureChartImage.SmallWidth * TemperatureChartImage.RenderScale, TemperatureChartImage.SmallHeight * TemperatureChartImage.RenderScale);
    }

    [Fact]
    public void Build_OkSnapshot_IncludesLargeLayoutData()
    {
        var snapshot = OkSnapshot(58.4) with
        {
            TemperatureHistory = new[] { 55.0, 57.5, 58.4 },
        };

        var payload = AdaptiveCardBuilder.Build(snapshot);
        using var data = JsonDocument.Parse(payload.Data);

        Assert.Equal("Датчик: Core (Tctl/Tdie)", data.RootElement.GetProperty("sensorLine").GetString());
        var largeChartImageUrl = data.RootElement.GetProperty("largeChartImageUrl").GetString()!;
        AssertPngImage(
            largeChartImageUrl,
            "#2DA44E",
            TemperatureChartImage.LargeWidth * TemperatureChartImage.RenderScale,
            TemperatureChartImage.LargeHeight * TemperatureChartImage.RenderScale);

        var legendImageUrl = data.RootElement.GetProperty("scaleLegendImageUrl").GetString()!;
        AssertPngImage(legendImageUrl, "#2DA44E", TemperatureScaleLegendImage.Width, TemperatureScaleLegendImage.Height);
        AssertPngContainsColor(legendImageUrl, "#E0A100");
        AssertPngContainsColor(legendImageUrl, "#E67E22");
        AssertPngContainsColor(legendImageUrl, "#D93025");
    }

    [Fact]
    public void Build_LargeLayout_HighlightsCurrentTemperatureBandInLegend()
    {
        var cool = JsonDocument.Parse(AdaptiveCardBuilder.Build(OkSnapshot(58.4)).Data).RootElement.GetProperty("scaleLegendImageUrl").GetString();
        var critical = JsonDocument.Parse(AdaptiveCardBuilder.Build(OkSnapshot(95.0)).Data).RootElement.GetProperty("scaleLegendImageUrl").GetString();

        Assert.NotEqual(cool, critical);
    }

    [Fact]
    public void Build_MissingFanAndLoad_UsesDashes()
    {
        var payload = AdaptiveCardBuilder.Build(OkSnapshot(45.0, load: null));
        using var data = JsonDocument.Parse(payload.Data);

        Assert.Equal("Нагрузка: —", data.RootElement.GetProperty("loadLine").GetString());
        Assert.Equal("—", data.RootElement.GetProperty("fanText").GetString());
    }

    [Fact]
    public void Build_WarmSnapshot_ColorsChartWithGreenAndYellowGradient()
    {
        var payload = AdaptiveCardBuilder.Build(OkSnapshot(70.0) with
        {
            TemperatureHistory = new[] { 64.0, 70.0 },
        });
        using var data = JsonDocument.Parse(payload.Data);

        var chartImageUrl = data.RootElement.GetProperty("chartImageUrl").GetString()!;
        AssertPngContainsColor(chartImageUrl, "#2DA44E");
        AssertPngContainsColor(chartImageUrl, "#E0A100");
    }

    [Fact]
    public void Build_HotSnapshot_ColorsChartWithOrangeAndScaleLabelsWithCustomColors()
    {
        var payload = AdaptiveCardBuilder.Build(OkSnapshot(85.0) with
        {
            TemperatureHistory = new[] { 78.0, 85.0 },
        });
        using var data = JsonDocument.Parse(payload.Data);

        var chartImageUrl = data.RootElement.GetProperty("chartImageUrl").GetString()!;
        AssertPngContainsColor(chartImageUrl, "#E67E22");
        Assert.False(HasPngColor(chartImageUrl, "#D93025"));

        AssertPngContainsColor(data.RootElement.GetProperty("coolLabelImageUrl").GetString()!, "#2DA44E");
        AssertPngContainsColor(data.RootElement.GetProperty("warmLabelImageUrl").GetString()!, "#E0A100");
        AssertPngContainsColor(data.RootElement.GetProperty("hotLabelImageUrl").GetString()!, "#E67E22");
        AssertPngContainsColor(data.RootElement.GetProperty("criticalLabelImageUrl").GetString()!, "#D93025");
    }

    [Fact]
    public void Build_OkSnapshotWithMissingLoad_UsesDash()
    {
        var payload = AdaptiveCardBuilder.Build(OkSnapshot(45.0, load: null, max: null));
        using var data = JsonDocument.Parse(payload.Data);

        Assert.Equal("Нагрузка —", data.RootElement.GetProperty("loadText").GetString());
        Assert.Equal("Макс —", data.RootElement.GetProperty("maxText").GetString());
    }

    [Fact]
    public void Build_NullSnapshot_ShowsServiceUnavailableStatusCard()
    {
        var payload = AdaptiveCardBuilder.Build(null);
        using var data = JsonDocument.Parse(payload.Data);

        Assert.Equal("Нет связи со службой", data.RootElement.GetProperty("title").GetString());
        Assert.Contains("служба", data.RootElement.GetProperty("message").GetString()!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("$host.widgetSize", payload.Template);
    }

    [Fact]
    public void Build_StartingSnapshot_ShowsConnectingStatus()
    {
        var payload = AdaptiveCardBuilder.Build(TelemetrySnapshot.Starting());
        using var data = JsonDocument.Parse(payload.Data);

        Assert.Equal("Подключение к службе…", data.RootElement.GetProperty("title").GetString());
    }

    [Fact]
    public void Build_PawnIoMissing_ShowsActionableMessage()
    {
        var payload = AdaptiveCardBuilder.Build(TelemetrySnapshot.Unavailable("Нужен драйвер PawnIO"));
        using var data = JsonDocument.Parse(payload.Data);

        Assert.Equal("Нужен драйвер PawnIO", data.RootElement.GetProperty("title").GetString());
        Assert.Contains("pawnio.eu", data.RootElement.GetProperty("message").GetString()!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Build_ServiceNotRunning_ShowsInstallHint()
    {
        var payload = AdaptiveCardBuilder.Build(TelemetrySnapshot.Unavailable("Служба мониторинга не запущена"));
        using var data = JsonDocument.Parse(payload.Data);

        Assert.Equal("Служба мониторинга не запущена", data.RootElement.GetProperty("title").GetString());
        Assert.Contains("HardwareMonitorService", data.RootElement.GetProperty("message").GetString()!);
    }

    private static void AssertPngImage(string dataUri, string hexColor, int width, int height)
    {
        using var bitmap = DecodePng(dataUri);
        Assert.Equal(width, bitmap.Width);
        Assert.Equal(height, bitmap.Height);
        AssertPngContainsColor(bitmap, hexColor, dataUri);
    }

    private static void AssertPngContainsColor(string dataUri, string hexColor)
    {
        using var bitmap = DecodePng(dataUri);
        AssertPngContainsColor(bitmap, hexColor, dataUri);
    }

    private static bool HasPngColor(string dataUri, string hexColor)
    {
        using var bitmap = DecodePng(dataUri);
        return ContainsColor(bitmap, hexColor);
    }

    private static bool ContainsColor(Bitmap bitmap, string hexColor)
    {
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

    private static Bitmap DecodePng(string dataUri)
    {
        const string prefix = "data:image/png;base64,";
        Assert.StartsWith(prefix, dataUri);
        var bytes = Convert.FromBase64String(dataUri.Substring(prefix.Length));
        using var stream = new MemoryStream(bytes);
        using var loaded = new Bitmap(stream);
        return new Bitmap(loaded);
    }

    private static void AssertPngContainsColor(Bitmap bitmap, string hexColor, string dataUri)
    {
        var target = ColorTranslator.FromHtml(hexColor);
        var opaquePixels = 0;
        var found = false;

        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                var pixel = bitmap.GetPixel(x, y);
                if (pixel.A <= 200)
                {
                    continue;
                }

                opaquePixels++;
                if (Math.Abs(pixel.R - target.R) <= 8 &&
                    Math.Abs(pixel.G - target.G) <= 8 &&
                    Math.Abs(pixel.B - target.B) <= 8)
                {
                    found = true;
                }
            }
        }

        Assert.True(opaquePixels > 5, $"Image has too few opaque pixels (length {dataUri.Length}).");
        Assert.True(found, $"Image does not contain color {hexColor}.");
    }
}
