using HardwareMonitorService.Core;
using CPUtemperature.Widget;
using Microsoft.Windows.Widgets;
using Microsoft.Windows.Widgets.Providers;

namespace CPUtemperature.WidgetProvider;

public sealed class WidgetHostController : IDisposable
{
    public const string DefinitionId = "CPUtemperature_Widget";

    private static readonly TimeSpan EmptyShutdownDelay = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StartupIdleTimeout = TimeSpan.FromMinutes(2);
    private static readonly Lazy<WidgetHostController> LazyInstance = new(
        () => new WidgetHostController(),
        LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly object _stateGate = new();
    private readonly object _updateGate = new();
    private readonly Dictionary<string, WidgetState> _widgets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _sentTemplates = new(StringComparer.Ordinal);
    private readonly TelemetryPipeClient _telemetryClient;
    private readonly Timer _idleTimer;

    private TelemetrySnapshot? _latestSnapshot = TelemetrySnapshot.Starting();
    private TelemetryStatus? _lastLoggedStatus;
    private bool _telemetryDesired;
    private bool _disposed;

    public static WidgetHostController Instance => LazyInstance.Value;

    private WidgetHostController()
    {
        _telemetryClient = new TelemetryPipeClient(subscription: TelemetrySubscription.CpuWidget);
        _telemetryClient.SnapshotReceived += OnSnapshotReceived;
        _telemetryClient.ConnectionChanged += OnConnectionChanged;
        _idleTimer = new Timer(_ => OnIdleTimer(), null, StartupIdleTimeout, Timeout.InfiniteTimeSpan);

        RecoverWidgets();
    }

    public void CreateWidget(WidgetContext widgetContext)
    {
        var widgetId = widgetContext.Id;
        var definitionId = widgetContext.DefinitionId;
        ProviderLog.Info($"CreateWidget id={widgetId} definition={definitionId} size={widgetContext.Size}");

        if (!string.Equals(definitionId, DefinitionId, StringComparison.Ordinal))
        {
            ProviderLog.Info($"Rejecting unknown widget definition '{definitionId}'");
            TryDeleteWidget(widgetId);
            return;
        }

        lock (_stateGate)
        {
            _widgets[widgetId] = new WidgetState
            {
                Id = widgetId,
                DefinitionId = definitionId,
                IsActive = true,
                Size = widgetContext.Size,
            };
            _sentTemplates.Remove(widgetId);
        }

        CancelIdleShutdown();
        EnsureTelemetryStarted();
        SendUpdate(widgetId);
    }

    public void DeleteWidget(string widgetId, string customState)
    {
        ProviderLog.Info($"DeleteWidget id={widgetId}");
        bool empty;

        lock (_stateGate)
        {
            _widgets.Remove(widgetId);
            _sentTemplates.Remove(widgetId);
            empty = _widgets.Count == 0;
        }

        if (empty)
        {
            StopTelemetry();
            _idleTimer.Change(EmptyShutdownDelay, Timeout.InfiniteTimeSpan);
        }
    }

    public void Activate(WidgetContext widgetContext)
    {
        var widgetId = widgetContext.Id;
        var definitionId = widgetContext.DefinitionId;
        ProviderLog.Info($"Activate id={widgetId} size={widgetContext.Size}");

        if (!string.Equals(definitionId, DefinitionId, StringComparison.Ordinal))
        {
            return;
        }

        lock (_stateGate)
        {
            if (!_widgets.TryGetValue(widgetId, out var state))
            {
                state = new WidgetState
                {
                    Id = widgetId,
                    DefinitionId = definitionId,
                    IsActive = true,
                    Size = widgetContext.Size,
                };
                _widgets[widgetId] = state;
            }
            else
            {
                state.IsActive = true;
                state.Size = widgetContext.Size;
            }

            _sentTemplates.Remove(widgetId);
        }

        CancelIdleShutdown();
        EnsureTelemetryStarted();
        SendUpdate(widgetId);
    }

    public void Deactivate(string widgetId)
    {
        ProviderLog.Info($"Deactivate id={widgetId}");
        bool anyActive;

        lock (_stateGate)
        {
            if (_widgets.TryGetValue(widgetId, out var state))
            {
                state.IsActive = false;
            }

            anyActive = _widgets.Values.Any(widget => widget.IsActive);
        }

        if (!anyActive)
        {
            ProviderLog.Info("No active widgets; keeping telemetry connection warm");
        }
    }

    public void OnWidgetContextChanged(WidgetContextChangedArgs contextChangedArgs)
    {
        var widgetContext = contextChangedArgs.WidgetContext;
        var widgetId = widgetContext.Id;
        ProviderLog.Info($"OnWidgetContextChanged id={widgetId} size={widgetContext.Size}");

        lock (_stateGate)
        {
            if (_widgets.TryGetValue(widgetId, out var state))
            {
                state.Size = widgetContext.Size;
            }
        }

        SendUpdate(widgetId);
    }

    public void OnActionInvoked(WidgetActionInvokedArgs actionInvokedArgs)
    {
        var widgetContext = actionInvokedArgs.WidgetContext;
        var widgetId = widgetContext?.Id;
        ProviderLog.Info($"OnActionInvoked id={widgetId} verb={actionInvokedArgs.Verb}");

        if (widgetId is not null && string.Equals(actionInvokedArgs.Verb, "refresh", StringComparison.OrdinalIgnoreCase))
        {
            EnsureTelemetryStarted();
            SendUpdate(widgetId);
        }
    }

    public void Dispose()
    {
        lock (_stateGate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _telemetryDesired = false;
            _widgets.Clear();
        }

        _idleTimer.Dispose();
        _telemetryClient.SnapshotReceived -= OnSnapshotReceived;
        _telemetryClient.ConnectionChanged -= OnConnectionChanged;
        _telemetryClient.Dispose();
    }

    private void RecoverWidgets()
    {
        try
        {
            var manager = WidgetManager.GetDefault();
            var widgetInfos = manager.GetWidgetInfos();
            var recovered = 0;

            foreach (var widgetInfo in widgetInfos)
            {
                var context = widgetInfo.WidgetContext;
                if (context is null)
                {
                    continue;
                }

                if (!string.Equals(context.DefinitionId, DefinitionId, StringComparison.Ordinal))
                {
                    TryDeleteWidget(context.Id);
                    continue;
                }

                lock (_stateGate)
                {
                    if (!_widgets.ContainsKey(context.Id))
                    {
                        _widgets[context.Id] = new WidgetState
                        {
                            Id = context.Id,
                            DefinitionId = context.DefinitionId,
                            IsActive = false,
                            Size = context.Size,
                        };
                        recovered++;
                    }
                }
            }

            ProviderLog.Info($"Recovered {recovered} pinned widget(s)");
        }
        catch (Exception ex)
        {
            ProviderLog.Error("Widget recovery failed", ex);
        }
    }

    private void EnsureTelemetryStarted()
    {
        lock (_stateGate)
        {
            if (_disposed)
            {
                return;
            }

            _telemetryDesired = true;
        }

        try
        {
            _telemetryClient.Start();
        }
        catch (Exception ex)
        {
            ProviderLog.Error("Failed to start telemetry client", ex);
        }
    }

    private void StopTelemetry()
    {
        lock (_stateGate)
        {
            _telemetryDesired = false;
        }

        _telemetryClient.Stop();
    }

    private void OnConnectionChanged(bool connected)
    {
        bool desired;
        lock (_stateGate)
        {
            desired = _telemetryDesired && !_disposed;
        }

        if (!desired)
        {
            return;
        }

        if (connected)
        {
            ProviderLog.Info("Telemetry pipe connected");
            var current = Volatile.Read(ref _latestSnapshot);
            if (current is null || current.Status != TelemetryStatus.Ok)
            {
                Volatile.Write(ref _latestSnapshot, TelemetrySnapshot.Starting());
            }
        }
        else
        {
            ProviderLog.Info("Telemetry pipe disconnected");
            Volatile.Write(ref _latestSnapshot, TelemetrySnapshot.Unavailable("Служба мониторинга не запущена"));
        }

        UpdateActiveWidgets();
    }

    private void OnSnapshotReceived(TelemetrySnapshot snapshot)
    {
        if (_lastLoggedStatus != snapshot.Status)
        {
            _lastLoggedStatus = snapshot.Status;
            ProviderLog.Info($"Telemetry snapshot v{snapshot.Version}: status={snapshot.Status} temperature={snapshot.TemperatureC} message={snapshot.Message}");
        }

        Volatile.Write(ref _latestSnapshot, snapshot);
        UpdateActiveWidgets();
    }

    private void UpdateActiveWidgets()
    {
        List<string> activeIds;
        lock (_stateGate)
        {
            if (_disposed)
            {
                return;
            }

            activeIds = _widgets.Values
                .Where(widget => widget.IsActive)
                .Select(widget => widget.Id)
                .ToList();
        }

        foreach (var widgetId in activeIds)
        {
            SendUpdate(widgetId);
        }
    }

    private void SendUpdate(string widgetId)
    {
        lock (_stateGate)
        {
            if (_disposed || !_widgets.ContainsKey(widgetId))
            {
                return;
            }
        }

        var snapshot = Volatile.Read(ref _latestSnapshot);
        var payload = AdaptiveCardBuilder.Build(snapshot);
        var options = new WidgetUpdateRequestOptions(widgetId)
        {
            Data = payload.Data,
            IsPlaceholderContent = false,
        };

        lock (_updateGate)
        {
            try
            {
                // Шаблон карточки не меняется между обновлениями данных — шлём его только
                // при первом обновлении/активации или при смене шаблона, чтобы хост не
                // пересобирал карточку целиком на каждом снимке.
                if (!_sentTemplates.TryGetValue(widgetId, out var sentTemplate) ||
                    !string.Equals(sentTemplate, payload.Template, StringComparison.Ordinal))
                {
                    options.Template = payload.Template;
                    _sentTemplates[widgetId] = payload.Template;
                }

                WidgetManager.GetDefault().UpdateWidget(options);
            }
            catch (Exception ex)
            {
                ProviderLog.Error($"UpdateWidget failed for {widgetId}", ex);
            }
        }
    }

    private void CancelIdleShutdown()
    {
        try
        {
            _idleTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private void OnIdleTimer()
    {
        bool shouldShutdown;
        lock (_stateGate)
        {
            shouldShutdown = !_disposed && _widgets.Count == 0;
        }

        if (shouldShutdown)
        {
            ProviderLog.Info("No pinned widgets remain; requesting shutdown");
            ProviderLifetime.RequestShutdown();
        }
    }

    private static void TryDeleteWidget(string widgetId)
    {
        try
        {
            WidgetManager.GetDefault().DeleteWidget(widgetId);
        }
        catch (Exception ex)
        {
            ProviderLog.Error("DeleteWidget cleanup failed", ex);
        }
    }

    private sealed class WidgetState
    {
        public required string Id { get; init; }
        public required string DefinitionId { get; init; }
        public bool IsActive { get; set; }
        public WidgetSize Size { get; set; }
    }
}
