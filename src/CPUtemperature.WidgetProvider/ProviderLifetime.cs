namespace CPUtemperature.WidgetProvider;

public static class ProviderLifetime
{
    private static readonly ManualResetEventSlim ShutdownEvent = new(false);
    private static int _requested;

    public static void RequestShutdown()
    {
        if (Interlocked.Exchange(ref _requested, 1) == 0)
        {
            ProviderLog.Info("Provider shutdown requested");
            ShutdownEvent.Set();
        }
    }

    public static void WaitForShutdown() => ShutdownEvent.Wait();
}
