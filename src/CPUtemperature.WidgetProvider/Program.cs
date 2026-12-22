using System.Runtime.InteropServices;

namespace CPUtemperature.WidgetProvider;

public static class Program
{
    private const string ComServerArgument = "-RegisterProcessAsComServer";
    private const uint ClsctxLocalServer = 0x4;
    private const uint RegclsMultipleUse = 0x1;

    [MTAThread]
    public static void Main(string[] args)
    {
        ProviderLog.Initialize();
        ProviderLog.Info("Provider process starting. Args: " + string.Join(" ", args));

        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
            ProviderLog.Error("Unhandled exception", eventArgs.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, eventArgs) =>
        {
            ProviderLog.Error("Unobserved task exception", eventArgs.Exception);
            eventArgs.SetObserved();
        };

        if (args.Length > 0 && string.Equals(args[0], "--self-test", StringComparison.OrdinalIgnoreCase))
        {
            SelfTest.Run(args);
            return;
        }

        if (args.Length == 0 || !string.Equals(args[0], ComServerArgument, StringComparison.OrdinalIgnoreCase))
        {
            ProviderLog.Info("Not launched as a COM server; exiting.");
            return;
        }

        try
        {
            WinRT.ComWrappersSupport.InitializeComWrappers();

            var clsid = Guid.Parse(WidgetProvider.ClassId);
            var factory = new WidgetProviderFactory<WidgetProvider>();
            var hr = NativeMethods.CoRegisterClassObject(
                clsid,
                factory,
                ClsctxLocalServer,
                RegclsMultipleUse,
                out var cookie);

            if (hr < 0)
            {
                Marshal.ThrowExceptionForHR(hr);
            }

            ProviderLog.Info("COM class object registered; waiting for widget host");
            _ = WidgetHostController.Instance;
            ProviderLifetime.WaitForShutdown();

            WidgetHostController.Instance.Dispose();
            NativeMethods.CoRevokeClassObject(cookie);
            GC.KeepAlive(factory);
            ProviderLog.Info("Provider process exiting cleanly");
        }
        catch (Exception ex)
        {
            ProviderLog.Error("Provider process failed", ex);
            throw;
        }
    }
}
