using System.Windows.Automation;

namespace KeyWin11Lati.Core.Integration;

/// <summary>
/// Watches Windows UI Automation focus changes on a background worker so the
/// virtual keyboard automatically appears when an editable input field is focused
/// and hides when focus leaves editable controls.
/// </summary>
public sealed class FocusAutoShowService : IDisposable
{
    private readonly int _ownProcessId = Environment.ProcessId;
    private readonly object _sync = new();

    private AutomationFocusChangedEventHandler? _handler;
    private CancellationTokenSource? _debounceCts;
    private bool _isRunning;
    private bool _disposed;
    private string? _lastElementKey;
    private string? _manuallyDismissedElementKey;

    public bool Enabled { get; set; } = true;

    public event Action<bool, IntPtr>? EditableFocusChanged;

    public void Start()
    {
        lock (_sync)
        {
            if (_isRunning || _disposed)
            {
                return;
            }

            _isRunning = true;
            _handler = OnAutomationFocusChanged;
        }

        // Register UIA focus hook off the WPF UI thread to prevent cross-apartment deadlocks.
        Task.Run(() =>
        {
            AutomationFocusChangedEventHandler? handler;
            lock (_sync)
            {
                if (!_isRunning || _disposed)
                {
                    return;
                }

                handler = _handler;
            }

            if (handler is null)
            {
                return;
            }

            try
            {
                Automation.AddAutomationFocusChangedEventHandler(handler);
            }
            catch
            {
                lock (_sync)
                {
                    _handler = null;
                    _isRunning = false;
                }
            }
        });
    }

    public void Stop()
    {
        lock (_sync)
        {
            if (!_isRunning)
            {
                return;
            }

            try
            {
                if (_handler is not null)
                {
                    Automation.RemoveAutomationFocusChangedEventHandler(_handler);
                }
            }
            catch
            {
                // Ignore UIA teardown errors during shutdown.
            }
            finally
            {
                _handler = null;
                _isRunning = false;
                _debounceCts?.Cancel();
            }
        }
    }

    public void NotifyManuallyHidden()
    {
        lock (_sync)
        {
            _manuallyDismissedElementKey = _lastElementKey;
        }
    }

    public void ClearManualDismissal()
    {
        lock (_sync)
        {
            _manuallyDismissedElementKey = null;
        }
    }

    private void OnAutomationFocusChanged(object sender, AutomationFocusChangedEventArgs e)
    {
        if (!Enabled || _disposed)
        {
            return;
        }

        if (sender is not AutomationElement element)
        {
            return;
        }

        // Inspect UIA off the callback stack to avoid stalling UIA event dispatch.
        Task.Run(() => InspectElementAndDebounce(element));
    }

    private void InspectElementAndDebounce(AutomationElement element)
    {
        try
        {
            int pid = element.Current.ProcessId;
            if (pid == _ownProcessId)
            {
                return;
            }

            var elementKey = BuildElementKey(element);
            var isEditable = IsEditableElement(element);
            var targetHwnd = new IntPtr(element.Current.NativeWindowHandle);

            CancellationToken token;
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                _lastElementKey = elementKey;

                if (isEditable && elementKey is not null && elementKey == _manuallyDismissedElementKey)
                {
                    return;
                }

                if (!isEditable || elementKey != _manuallyDismissedElementKey)
                {
                    _manuallyDismissedElementKey = null;
                }

                _debounceCts?.Cancel();
                _debounceCts?.Dispose();
                _debounceCts = new CancellationTokenSource();
                token = _debounceCts.Token;
            }

            var delayMs = isEditable ? 70 : 320;
            Task.Delay(delayMs, token).ContinueWith(t =>
            {
                if (!t.IsCanceled && Enabled && !_disposed)
                {
                    EditableFocusChanged?.Invoke(isEditable, targetHwnd);
                }
            }, TaskScheduler.Default);
        }
        catch
        {
            // Target UI element may close or refuse cross-privilege UIA queries; safely ignore.
        }
    }

    private static string? BuildElementKey(AutomationElement element)
    {
        try
        {
            var runtimeId = element.GetRuntimeId();
            if (runtimeId is { Length: > 0 })
            {
                return string.Join(".", runtimeId);
            }

            return $"{element.Current.ProcessId}:{element.Current.NativeWindowHandle}:{element.Current.AutomationId}";
        }
        catch
        {
            return null;
        }
    }

    private static bool IsEditableElement(AutomationElement element)
    {
        var current = element.Current;
        if (!current.IsEnabled || !current.IsKeyboardFocusable)
        {
            return false;
        }

        var controlType = current.ControlType;
        var className = current.ClassName ?? string.Empty;

        // Terminal & Console windows accept direct typing without exposing ValuePattern.
        if (className.Contains("TermControl", StringComparison.OrdinalIgnoreCase) ||
            className.Contains("ConsoleWindowClass", StringComparison.OrdinalIgnoreCase) ||
            className.Contains("PseudoConsoleWindow", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (controlType == ControlType.Edit)
        {
            if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var vpObj) && vpObj is ValuePattern vp)
            {
                return !vp.Current.IsReadOnly;
            }

            return true;
        }

        if (controlType == ControlType.ComboBox)
        {
            return element.TryGetCurrentPattern(ValuePattern.Pattern, out var vpObj) &&
                   vpObj is ValuePattern vp &&
                   !vp.Current.IsReadOnly;
        }

        if (controlType == ControlType.Document)
        {
            // Avoid triggering on read-only browser pages; require writable ValuePattern
            // or known native rich-edit editors (e.g. Windows 11 Notepad RichEditD2DPT).
            if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var vpObj) && vpObj is ValuePattern vp)
            {
                return !vp.Current.IsReadOnly;
            }

            if (className.Contains("RichEdit", StringComparison.OrdinalIgnoreCase) ||
                className.Contains("Scintilla", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return false;
        }

        return false;
    }

    public void Dispose()
    {
        _disposed = true;
        Stop();
        _debounceCts?.Dispose();
    }
}
