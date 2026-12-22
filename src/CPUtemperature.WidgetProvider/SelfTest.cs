using System.Text.Encodings.Web;
using System.Text.Json;
using HardwareMonitorService.Core;
using CPUtemperature.Widget;

namespace CPUtemperature.WidgetProvider;

public static class SelfTest
{
    public static void Run(string[] args)
    {
        var outputPath = GetOption(args, "--output")
            ?? Path.Combine(Path.GetTempPath(), "cputemperature-selftest.json");
        var waitSeconds = int.TryParse(GetOption(args, "--wait"), out var parsedWait) && parsedWait > 0
            ? parsedWait
            : 4;

        ProviderLog.Info($"Self-test starting; output='{outputPath}', wait={waitSeconds}s");

        TelemetrySnapshot? snapshot = null;
        var connected = false;
        var wasConnected = false;

        using var client = new TelemetryPipeClient();
        using var done = new ManualResetEventSlim(false);

        client.ConnectionChanged += isConnected =>
        {
            connected = isConnected;
            wasConnected |= isConnected;
            ProviderLog.Info($"Self-test connection changed: {isConnected}");
        };
        client.SnapshotReceived += received =>
        {
            snapshot = received;
            if (received.Status == TelemetryStatus.Ok)
            {
                done.Set();
            }
        };

        client.Start();
        done.Wait(TimeSpan.FromSeconds(waitSeconds));
        client.Stop();

        var payload = AdaptiveCardBuilder.Build(snapshot);
        var result = new
        {
            connected = connected || wasConnected || snapshot is not null,
            snapshot,
            template = payload.Template,
            data = payload.Data,
        };

        var directory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(
            outputPath,
            JsonSerializer.Serialize(result, new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            }));

        ProviderLog.Info($"Self-test finished; snapshot={(snapshot?.Status.ToString() ?? "null")}; connected={connected}");
    }

    private static string? GetOption(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }
}
