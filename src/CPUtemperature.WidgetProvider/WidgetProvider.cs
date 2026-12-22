using System.Runtime.InteropServices;
using Microsoft.Windows.Widgets.Providers;

namespace CPUtemperature.WidgetProvider;

[ComVisible(true)]
[ComDefaultInterface(typeof(IWidgetProvider))]
[Guid(ClassId)]
public sealed class WidgetProvider : IWidgetProvider
{
    public const string ClassId = "9F1D7B6E-4C2A-4E8B-A3D5-6C7E8F9A0B12";

    public void CreateWidget(WidgetContext widgetContext) =>
        Safe(() => WidgetHostController.Instance.CreateWidget(widgetContext));

    public void DeleteWidget(string widgetId, string customState) =>
        Safe(() => WidgetHostController.Instance.DeleteWidget(widgetId, customState));

    public void OnActionInvoked(WidgetActionInvokedArgs actionInvokedArgs) =>
        Safe(() => WidgetHostController.Instance.OnActionInvoked(actionInvokedArgs));

    public void OnWidgetContextChanged(WidgetContextChangedArgs contextChangedArgs) =>
        Safe(() => WidgetHostController.Instance.OnWidgetContextChanged(contextChangedArgs));

    public void Activate(WidgetContext widgetContext) =>
        Safe(() => WidgetHostController.Instance.Activate(widgetContext));

    public void Deactivate(string widgetId) =>
        Safe(() => WidgetHostController.Instance.Deactivate(widgetId));

    private static void Safe(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            ProviderLog.Error("Widget provider callback failed", ex);
        }
    }
}
