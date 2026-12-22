namespace CPUtemperature.Widget;

public enum TemperatureBand
{
    Cool,
    Warm,
    Hot,
    Critical,
}

public sealed record TemperatureDescriptor(
    TemperatureBand Band,
    string AdaptiveColor,
    string HexColor,
    string StatusLabel,
    string StatusHint);

public static class TemperatureScale
{
    public const double WarmThresholdC = 65d;
    public const double HotThresholdC = 80d;
    public const double CriticalThresholdC = 90d;

    public const string CoolHexColor = "#2DA44E";
    public const string WarmHexColor = "#E0A100";
    public const string HotHexColor = "#E67E22";
    public const string CriticalHexColor = "#D93025";

    public static TemperatureBand GetBand(double temperatureC)
    {
        if (temperatureC >= CriticalThresholdC)
        {
            return TemperatureBand.Critical;
        }

        if (temperatureC >= HotThresholdC)
        {
            return TemperatureBand.Hot;
        }

        if (temperatureC >= WarmThresholdC)
        {
            return TemperatureBand.Warm;
        }

        return TemperatureBand.Cool;
    }

    public static TemperatureDescriptor Describe(double temperatureC) => GetBand(temperatureC) switch
    {
        TemperatureBand.Critical => new TemperatureDescriptor(
            TemperatureBand.Critical, "attention", CriticalHexColor, "КРИТИЧНО", "Критический нагрев процессора"),
        TemperatureBand.Hot => new TemperatureDescriptor(
            TemperatureBand.Hot, "warning", HotHexColor, "ГОРЯЧО", "Высокая температура процессора"),
        TemperatureBand.Warm => new TemperatureDescriptor(
            TemperatureBand.Warm, "warning", WarmHexColor, "ТЕПЛО", "Повышенная температура процессора"),
        _ => new TemperatureDescriptor(
            TemperatureBand.Cool, "good", CoolHexColor, "НОРМА", "Температура в норме"),
    };
}
