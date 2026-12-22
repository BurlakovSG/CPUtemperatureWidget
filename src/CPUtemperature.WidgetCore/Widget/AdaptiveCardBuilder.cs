using System.Globalization;
using System.Reflection;
using System.Text.Json;
using HardwareMonitorService.Core;

namespace CPUtemperature.Widget;

public sealed record WidgetCardPayload(string Template, string Data);

public static class AdaptiveCardBuilder
{
    private static readonly Lazy<string> MainTemplate = new(() => LoadTemplate("HardwareMonitorService.Core.WidgetTemplate.json"));
    private static readonly Lazy<string> StatusTemplate = new(() => LoadTemplate("HardwareMonitorService.Core.StatusTemplate.json"));

    public static WidgetCardPayload Build(TelemetrySnapshot? snapshot)
    {
        if (snapshot is null)
        {
            return BuildStatus(
                "Нет связи со службой",
                "Служба мониторинга не запущена или недоступна. Установите или запустите службу HardwareMonitorService.");
        }

        if (snapshot.Status != TelemetryStatus.Ok ||
            snapshot.TemperatureC is not double temperature ||
            !double.IsFinite(temperature))
        {
            return BuildStatusForSnapshot(snapshot);
        }

        return BuildDataCard(snapshot, temperature);
    }

    private static WidgetCardPayload BuildStatusForSnapshot(TelemetrySnapshot snapshot)
    {
        switch (snapshot.Status)
        {
            case TelemetryStatus.Starting:
                return BuildStatus("Подключение к службе…", "Ожидание данных от службы мониторинга процессора.");

            case TelemetryStatus.AccessDenied:
                return BuildStatus("Нужны права администратора", snapshot.Message ?? "Службе мониторинга не хватает прав для чтения датчика.");

            default:
                var message = snapshot.Message ?? "Датчик температуры недоступен";
                if (message == "Нужен драйвер PawnIO")
                {
                    return BuildStatus(
                        "Нужен драйвер PawnIO",
                        "Установите PawnIO с pawnio.eu и перезапустите службу HardwareMonitorService.");
                }

                if (message == "Процессор не найден")
                {
                    return BuildStatus("Процессор не найден", "Служба мониторинга не обнаружила процессор.");
                }

                if (message.Contains("Служба мониторинга", StringComparison.OrdinalIgnoreCase))
                {
                    return BuildStatus(message, "Убедитесь, что служба HardwareMonitorService установлена и запущена.");
                }

                return BuildStatus(
                    message,
                    "Служба мониторинга не смогла прочитать датчик температуры. Подробности — в журнале службы.");
        }
    }

    private static WidgetCardPayload BuildStatus(string title, string message)
    {
        var data = new Dictionary<string, string>
        {
            ["title"] = title,
            ["message"] = message,
        };

        return new WidgetCardPayload(StatusTemplate.Value, JsonSerializer.Serialize(data, TelemetryProtocol.JsonOptions));
    }

    private static WidgetCardPayload BuildDataCard(TelemetrySnapshot snapshot, double temperature)
    {
        var roundedTemperature = Math.Round(temperature, MidpointRounding.AwayFromZero);
        var temperatureText = roundedTemperature.ToString("0", CultureInfo.InvariantCulture);
        var descriptor = TemperatureScale.Describe(roundedTemperature);

        var loadValue = snapshot.LoadPercent is double load && double.IsFinite(load)
            ? Math.Round(Math.Clamp(load, 0d, 100d), MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + " %"
            : "—";
        var loadText = loadValue == "—" ? "Нагрузка —" : "Нагрузка " + loadValue;

        var maxValue = snapshot.MaxTemperatureC is double max && double.IsFinite(max)
            ? Math.Round(max, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + " °C"
            : "—";
        var maxText = "Макс " + maxValue;

        var updatedTime = snapshot.Timestamp.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        var sensorName = string.IsNullOrWhiteSpace(snapshot.SensorName) ? "—" : snapshot.SensorName!;
        var loadLine = loadValue == "—" ? "Нагрузка: —" : "Нагрузка: " + loadValue.Replace(" ", string.Empty, StringComparison.Ordinal);
        var cpuFan = CpuFanSelector.SelectCpuFan(snapshot.Sensors);
        var fanText = cpuFan?.Value is double fanRpm && double.IsFinite(fanRpm)
            ? Math.Round(Math.Max(0d, fanRpm), MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + " об/мин"
            : "—";
        var data = new Dictionary<string, string>
        {
            ["temperatureValue"] = temperatureText + " °C",
            ["temperatureShort"] = temperatureText + "°",
            ["temperatureColor"] = descriptor.AdaptiveColor,
            ["temperatureColorHex"] = descriptor.HexColor,
            ["temperatureValueImageUrl"] = WidgetTextImage.TemperatureValue(temperatureText + " °C", descriptor.HexColor),
            ["temperatureShortImageUrl"] = WidgetTextImage.TemperatureShort(temperatureText + "°", descriptor.HexColor),
            ["statusLabel"] = descriptor.StatusLabel,
            ["statusLabelSmallImageUrl"] = WidgetTextImage.SmallStatusLabel(descriptor.StatusLabel, descriptor.HexColor),
            ["statusLabelLargeImageUrl"] = WidgetTextImage.LargeStatusLabel(descriptor.StatusLabel, descriptor.HexColor),
            ["statusHint"] = descriptor.StatusHint,
            ["coolLabelImageUrl"] = WidgetTextImage.ScaleLabel("НОРМА", TemperatureScale.CoolHexColor, 60),
            ["warmLabelImageUrl"] = WidgetTextImage.ScaleLabel("ТЕПЛО", TemperatureScale.WarmHexColor, 60),
            ["hotLabelImageUrl"] = WidgetTextImage.ScaleLabel("ГОРЯЧО", TemperatureScale.HotHexColor, 70),
            ["criticalLabelImageUrl"] = WidgetTextImage.ScaleLabel("КРИТИЧНО", TemperatureScale.CriticalHexColor, 85),
            ["loadText"] = loadText,
            ["maxText"] = maxText,
            ["loadValue"] = loadValue,
            ["maxValue"] = maxValue,
            ["cpuName"] = string.IsNullOrWhiteSpace(snapshot.CpuName) ? "Процессор" : snapshot.CpuName!,
            ["sensorName"] = sensorName,
            ["sensorLine"] = "Датчик: " + sensorName,
            ["updatedText"] = "Обновлено в " + updatedTime,
            ["updatedTime"] = updatedTime,
            ["updatedIconTime"] = "⟳ " + updatedTime,
            ["loadLine"] = loadLine,
            ["fanText"] = fanText,
            ["fanIconUrl"] = WidgetIcons.FanDataUri,
            ["spacerImageUrl"] = WidgetIcons.TransparentPixelDataUri,
            ["chartImageUrl"] = TemperatureChartImage.BuildDataUri(
                snapshot.TemperatureHistory,
                roundedTemperature),
            ["smallChartImageUrl"] = TemperatureChartImage.BuildSmallDataUri(
                snapshot.TemperatureHistory,
                roundedTemperature),
            ["largeChartImageUrl"] = TemperatureChartImage.BuildLargeDataUri(
                snapshot.TemperatureHistory,
                roundedTemperature),
            ["scaleLegendImageUrl"] = TemperatureScaleLegendImage.BuildDataUri(descriptor.Band),
            ["coolRangeValue"] = $"до {FormatThreshold(TemperatureScale.WarmThresholdC)} °C",
            ["warmRangeValue"] = $"{FormatThreshold(TemperatureScale.WarmThresholdC)}–{FormatThreshold(TemperatureScale.HotThresholdC - 1)} °C",
            ["hotRangeValue"] = $"{FormatThreshold(TemperatureScale.HotThresholdC)}–{FormatThreshold(TemperatureScale.CriticalThresholdC - 1)} °C",
            ["criticalRangeValue"] = $"от {FormatThreshold(TemperatureScale.CriticalThresholdC)} °C",
        };

        return new WidgetCardPayload(MainTemplate.Value, JsonSerializer.Serialize(data, TelemetryProtocol.JsonOptions));
    }

    private static string FormatThreshold(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);

    private static string LoadTemplate(string resourceName)
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Не найден встроенный ресурс шаблона: {resourceName}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
