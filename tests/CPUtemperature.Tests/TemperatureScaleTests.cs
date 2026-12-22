using CPUtemperature.Widget;

namespace CPUtemperature.Tests;

public sealed class TemperatureScaleTests
{
    [Theory]
    [InlineData(40, TemperatureBand.Cool, "good", "#2DA44E", "НОРМА")]
    [InlineData(64.9, TemperatureBand.Cool, "good", "#2DA44E", "НОРМА")]
    [InlineData(65, TemperatureBand.Warm, "warning", "#E0A100", "ТЕПЛО")]
    [InlineData(79.9, TemperatureBand.Warm, "warning", "#E0A100", "ТЕПЛО")]
    [InlineData(80, TemperatureBand.Hot, "warning", "#E67E22", "ГОРЯЧО")]
    [InlineData(89.9, TemperatureBand.Hot, "warning", "#E67E22", "ГОРЯЧО")]
    [InlineData(90, TemperatureBand.Critical, "attention", "#D93025", "КРИТИЧНО")]
    [InlineData(105, TemperatureBand.Critical, "attention", "#D93025", "КРИТИЧНО")]
    public void Describe_UsesConfiguredThresholds(
        double temperature,
        TemperatureBand band,
        string color,
        string hexColor,
        string label)
    {
        var descriptor = TemperatureScale.Describe(temperature);

        Assert.Equal(band, descriptor.Band);
        Assert.Equal(color, descriptor.AdaptiveColor);
        Assert.Equal(hexColor, descriptor.HexColor);
        Assert.Equal(label, descriptor.StatusLabel);
        Assert.False(string.IsNullOrWhiteSpace(descriptor.StatusHint));
    }

    [Fact]
    public void Describe_HotAndCriticalHaveDifferentColors()
    {
        var hot = TemperatureScale.Describe(85);
        var critical = TemperatureScale.Describe(95);

        Assert.NotEqual(hot.HexColor, critical.HexColor);
        Assert.NotEqual(hot.AdaptiveColor, critical.AdaptiveColor);
    }
}
