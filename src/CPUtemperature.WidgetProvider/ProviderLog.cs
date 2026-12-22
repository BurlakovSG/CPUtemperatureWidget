using System.IO;

namespace CPUtemperature.WidgetProvider;

public static class ProviderLog
{
    private const long MaxLogBytes = 512 * 1024;
    private static readonly object Gate = new();
    private static string? _filePath;

    public static string DefaultLogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CPUtemperatureWidget",
        "provider.log");

    public static void Initialize(string? filePath = null)
    {
        _filePath = filePath ?? DefaultLogPath;
    }

    public static void Info(string message) => Write("INFO", message, null);

    public static void Error(string message, Exception? exception = null) => Write("ERROR", message, exception);

    private static void Write(string level, string message, Exception? exception)
    {
        var line = $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}] [{level}] {message}" +
                   (exception is null ? string.Empty : Environment.NewLine + exception);

        lock (Gate)
        {
            if (string.IsNullOrWhiteSpace(_filePath))
            {
                return;
            }

            try
            {
                var directory = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var info = new FileInfo(_filePath);
                if (info.Exists && info.Length > MaxLogBytes)
                {
                    File.Move(_filePath, _filePath + ".old", overwrite: true);
                }

                File.AppendAllText(_filePath, line + Environment.NewLine);
            }
            catch (Exception)
            {
            }
        }
    }
}
