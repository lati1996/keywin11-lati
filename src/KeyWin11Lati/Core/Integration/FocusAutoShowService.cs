using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace KeyWin11Lati.Core.Integration;

/// <summary>
/// Pure snapshot of a UIA element's properties for deterministic, unit-testable
/// editable-field classification.
/// </summary>
public sealed record FocusElementSnapshot(
    string ControlTypeProgrammaticName,
    string ClassName,
    string AutomationId,
    string AriaRole,
    string ProcessName,
    bool IsEnabled,
    bool IsKeyboardFocusable,
    bool HasKeyboardFocus,
    bool HasValuePattern,
    bool IsValueReadOnly,
    bool HasTextPattern,
    bool HasActiveWin32Caret);

public static class FocusEditableClassifier
{
    private static readonly string[] AlwaysEditableClassFragments =
    [
        "TermControl",
        "ConsoleWindowClass",
        "PseudoConsoleWindow",
        "RichEdit",
        "Scintilla",
        "SearchEditBox",
        "AutoSuggestBox",
        "TextBox"
    ];

    private static readonly string[] SearchHostProcesses =
    [
        "SearchHost",
        "SearchApp",
        "StartMenuExperienceHost"
    ];

    private static readonly string[] SearchAutomationIdFragments =
    [
        "SearchTextBox",
        "QueryTextBox",
        "SearchBox",
        "AutoSuggest",
        "TextBox",
        "InputBox"
    ];

    private static readonly string[] TransientSameProcessBlurControlTypes =
    [
        ".Window",
        ".Pane",
        ".Group",
        ".Custom",
        ".List",
        ".ListItem",
        ".Menu",
        ".MenuItem",
        ".ToolBar",
        ".Tab",
        ".TabItem",
        ".StatusBar",
        ".ScrollBar",
        ".ToolTip",
        ".TitleBar",
        ".Tree",
        ".TreeItem",
        ".DataItem",
        ".Document"
    ];

    /// <summary>
    /// Determines whether a non-editable UIA focus event should be ignored rather than
    /// triggering auto-hide (e.g., autocomplete popups, browser/Electron panes, or focus
    /// handoffs inside the same app right after an editable field was focused).
    /// </summary>
    public static bool ShouldIgnoreNonEditableBlur(
        FocusElementSnapshot snapshot,
        int eventPid,
        int lastEditablePid,
        double msSinceLastAutoShow,
        double postShowGraceMs)
    {
        if (lastEditablePid != 0 && eventPid == lastEditablePid)
        {
            if (msSinceLastAutoShow < postShowGraceMs)
            {
                return true;
            }

            string ctrl = snapshot.ControlTypeProgrammaticName ?? string.Empty;
            foreach (var suffix in TransientSameProcessBlurControlTypes)
            {
                if (ctrl.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static bool IsEditable(FocusElementSnapshot s)
    {
        if (!s.IsEnabled)
        {
            return false;
        }

        // Some XAML Islands / Start Search controls report HasKeyboardFocus=true
        // even when IsKeyboardFocusable transiently reports false.
        if (!s.IsKeyboardFocusable && !s.HasKeyboardFocus && !s.HasActiveWin32Caret)
        {
            return false;
        }

        string ctrl = s.ControlTypeProgrammaticName ?? string.Empty;
        string cls = s.ClassName ?? string.Empty;
        string autoId = s.AutomationId ?? string.Empty;
        string aria = s.AriaRole ?? string.Empty;
        string proc = s.ProcessName ?? string.Empty;

        // 1. ARIA roles exposed by Chromium, Edge, VS Code, WebView2, and Windows Search WebView.
        if (aria.Equals("textbox", StringComparison.OrdinalIgnoreCase) ||
            aria.Equals("searchbox", StringComparison.OrdinalIgnoreCase) ||
            aria.Equals("combobox", StringComparison.OrdinalIgnoreCase))
        {
            return !s.HasValuePattern || !s.IsValueReadOnly;
        }

        // 2. Known native/terminal/editor/search control classes.
        foreach (var fragment in AlwaysEditableClassFragments)
        {
            if (cls.Contains(fragment, StringComparison.OrdinalIgnoreCase))
            {
                return !s.HasValuePattern || !s.IsValueReadOnly;
            }
        }

        // 3. Windows 11 Start Menu & SearchHost input boxes.
        bool isStartOrSearch = SearchHostProcesses.Any(p => proc.Equals(p, StringComparison.OrdinalIgnoreCase));
        if (isStartOrSearch)
        {
            if (ctrl.EndsWith(".Edit", StringComparison.OrdinalIgnoreCase) ||
                ctrl.EndsWith(".ComboBox", StringComparison.OrdinalIgnoreCase))
            {
                return !s.HasValuePattern || !s.IsValueReadOnly;
            }

            foreach (var fragment in SearchAutomationIdFragments)
            {
                if (autoId.Contains(fragment, StringComparison.OrdinalIgnoreCase))
                {
                    return !s.HasValuePattern || !s.IsValueReadOnly;
                }
            }
        }

        // 4. Standard Edit controls.
        if (ctrl.EndsWith(".Edit", StringComparison.OrdinalIgnoreCase))
        {
            return !s.HasValuePattern || !s.IsValueReadOnly;
        }

        // 5. Editable ComboBox controls.
        if (ctrl.EndsWith(".ComboBox", StringComparison.OrdinalIgnoreCase))
        {
            return (s.HasValuePattern && !s.IsValueReadOnly) || s.HasTextPattern;
        }

        // 6. Document / Custom / Pane editors (Notepad, Word, VS Code, browser contenteditable).
        if (ctrl.EndsWith(".Document", StringComparison.OrdinalIgnoreCase) ||
            ctrl.EndsWith(".Custom", StringComparison.OrdinalIgnoreCase))
        {
            if (s.HasValuePattern)
            {
                return !s.IsValueReadOnly;
            }

            if (s.HasActiveWin32Caret)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// Watches Windows UI Automation focus changes and foreground transitions on a background worker
/// so the virtual keyboard reliably opens on editable inputs (including Start/Search, terminals,
/// browsers, and editors) without flickering closed from stale out-of-order UIA events.
/// </summary>
public sealed class FocusAutoShowService : IDisposable
{
    private const int ShowDebounceMs = 60;
    private const int HideDebounceMs = 700;
    private const int PostShowGraceMs = 2000;
    private const int UserActivityGuardMs = 3000;

    private readonly int _ownProcessId = Environment.ProcessId;
    private readonly object _sync = new();

    private AutomationFocusChangedEventHandler? _handler;
    private CancellationTokenSource? _debounceCts;
    private long _eventSequence;
    private bool _isRunning;
    private bool _disposed;
    private bool _openedManually;
    private int _lastEditablePid;
    private DateTime _lastAutoShowUtc = DateTime.MinValue;
    private DateTime _lastUserKeyboardActivityUtc = DateTime.MinValue;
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

    /// <summary>
    /// Marks that the user explicitly opened the keyboard manually (e.g. tray icon, floating pill,
    /// or initial launch), preventing auto-hide from dismissing it until the user focuses and leaves
    /// an editable field or hides it manually.
    /// </summary>
    public void NotifyManuallyShown()
    {
        lock (_sync)
        {
            _openedManually = true;
            _manuallyDismissedElementKey = null;
            _debounceCts?.Cancel();
        }
    }

    /// <summary>
    /// Called whenever the user taps/swipes/interacts with the virtual keyboard so a pending
    /// background UIA blur can never hide the keyboard while the user is actively typing.
    /// </summary>
    public void NotifyUserKeyboardActivity()
    {
        lock (_sync)
        {
            _lastUserKeyboardActivityUtc = DateTime.UtcNow;
            _debounceCts?.Cancel();
        }
    }

    public void NotifyManuallyHidden()
    {
        lock (_sync)
        {
            _openedManually = false;
            _lastEditablePid = 0;
            _manuallyDismissedElementKey = _lastElementKey;
            _debounceCts?.Cancel();
        }
    }

    public void ClearManualDismissal()
    {
        lock (_sync)
        {
            _manuallyDismissedElementKey = null;
        }
    }

    /// <summary>
    /// Probes the current OS focused element after a foreground window transition.
    /// Catches shells like Windows 11 Start Menu and SearchHost that open with their
    /// search box already focused without always emitting a fresh desktop UIA focus event.
    /// </summary>
    public void NotifyForegroundChanged()
    {
        if (!Enabled || _disposed)
        {
            return;
        }

        long seq = Interlocked.Increment(ref _eventSequence);
        Task.Run(async () =>
        {
            await Task.Delay(110).ConfigureAwait(false);
            if (_disposed || !Enabled || seq < Volatile.Read(ref _eventSequence))
            {
                return;
            }

            try
            {
                var focused = AutomationElement.FocusedElement;
                if (focused is not null)
                {
                    InspectElementAndDebounce(focused, seq, fromForegroundProbe: true);
                }
            }
            catch
            {
                // Ignore cross-privilege UIA query failures.
            }
        });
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

        long seq = Interlocked.Increment(ref _eventSequence);

        // Inspect UIA off the callback stack to avoid stalling UIA event dispatch.
        Task.Run(() => InspectElementAndDebounce(element, seq, fromForegroundProbe: false));
    }

    private void InspectElementAndDebounce(AutomationElement element, long seq, bool fromForegroundProbe)
    {
        try
        {
            // Discard stale events if a newer focus event already arrived.
            if (seq < Volatile.Read(ref _eventSequence))
            {
                return;
            }

            int pid = SafeGet(() => element.Current.ProcessId, 0);
            if (pid == 0 || pid == _ownProcessId)
            {
                return;
            }

            var elementKey = BuildElementKey(element, pid);
            var snapshot = CaptureSnapshot(element, pid);
            bool isEditable = FocusEditableClassifier.IsEditable(snapshot);
            var targetHwnd = new IntPtr(SafeGet(() => element.Current.NativeWindowHandle, 0));

            CancellationToken token;
            int delayMs;
            lock (_sync)
            {
                // Re-check sequence inside lock so slow non-editable UIA queries can NEVER
                // overwrite a newer editable focus event (prevents the 1-second disappear bug).
                if (_disposed || seq < Volatile.Read(ref _eventSequence))
                {
                    return;
                }

                _lastElementKey = elementKey;

                if (isEditable)
                {
                    if (elementKey is not null && elementKey == _manuallyDismissedElementKey)
                    {
                        return;
                    }

                    // User entered a real text field, so transition back to normal auto-show/hide lifecycle.
                    _openedManually = false;
                    _lastEditablePid = pid;
                    _manuallyDismissedElementKey = null;
                    delayMs = ShowDebounceMs;
                }
                else
                {
                    // If user manually opened the keyboard or is actively typing on it, never auto-hide.
                    if (_openedManually)
                    {
                        return;
                    }

                    var now = DateTime.UtcNow;
                    if ((now - _lastUserKeyboardActivityUtc).TotalMilliseconds < UserActivityGuardMs)
                    {
                        return;
                    }

                    double elapsedSinceShow = (now - _lastAutoShowUtc).TotalMilliseconds;

                    // Ignore transient focus blips (autocomplete popups, panes, containers, or same-app
                    // focus handoffs) completely instead of arming a delayed 1-second hide timer.
                    if (FocusEditableClassifier.ShouldIgnoreNonEditableBlur(
                            snapshot,
                            pid,
                            _lastEditablePid,
                            elapsedSinceShow,
                            PostShowGraceMs))
                    {
                        return;
                    }

                    // Foreground probe only hides when switching to a genuinely different app.
                    if (fromForegroundProbe && _lastEditablePid != 0 && pid == _lastEditablePid)
                    {
                        return;
                    }

                    if (elementKey != _manuallyDismissedElementKey)
                    {
                        _manuallyDismissedElementKey = null;
                    }

                    delayMs = HideDebounceMs;
                }

                _debounceCts?.Cancel();
                _debounceCts?.Dispose();
                _debounceCts = new CancellationTokenSource();
                token = _debounceCts.Token;
            }

            Task.Delay(delayMs, token).ContinueWith(t =>
            {
                if (t.IsCanceled || !Enabled || _disposed)
                {
                    return;
                }

                if (seq < Volatile.Read(ref _eventSequence))
                {
                    return;
                }

                if (!isEditable)
                {
                    lock (_sync)
                    {
                        if (_openedManually ||
                            (DateTime.UtcNow - _lastUserKeyboardActivityUtc).TotalMilliseconds < UserActivityGuardMs)
                        {
                            return;
                        }
                    }

                    // Double-check live OS state right before auto-hiding so transient focus blips
                    // (dropdowns, toolbars, IME, Chromium panes) never hide the keyboard while typing.
                    if (IsLiveFocusStillEditableOrOwnProcess())
                    {
                        return;
                    }
                }
                else
                {
                    lock (_sync)
                    {
                        _lastAutoShowUtc = DateTime.UtcNow;
                        _lastEditablePid = pid;
                    }
                }

                EditableFocusChanged?.Invoke(isEditable, targetHwnd);
            }, TaskScheduler.Default);
        }
        catch
        {
            // Target UI element may close or refuse cross-privilege UIA queries; safely ignore.
        }
    }

    private bool IsLiveFocusStillEditableOrOwnProcess()
    {
        if (HasActiveWin32Caret())
        {
            return true;
        }

        try
        {
            var live = AutomationElement.FocusedElement;
            if (live is null)
            {
                return false;
            }

            int livePid = SafeGet(() => live.Current.ProcessId, 0);
            if (livePid == _ownProcessId)
            {
                return true;
            }

            if (livePid == 0)
            {
                return false;
            }

            var liveSnapshot = CaptureSnapshot(live, livePid);
            return FocusEditableClassifier.IsEditable(liveSnapshot);
        }
        catch
        {
            return false;
        }
    }

    private static FocusElementSnapshot CaptureSnapshot(AutomationElement element, int pid)
    {
        string controlType = SafeGet(() => element.Current.ControlType?.ProgrammaticName ?? string.Empty, string.Empty);
        string className = SafeGet(() => element.Current.ClassName ?? string.Empty, string.Empty);
        string automationId = SafeGet(() => element.Current.AutomationId ?? string.Empty, string.Empty);
        string ariaRole = AriaRoleProperty is not null
            ? SafeGet(() => element.GetCurrentPropertyValue(AriaRoleProperty, ignoreDefaultValue: true) as string ?? string.Empty, string.Empty)
            : string.Empty;
        bool isEnabled = SafeGet(() => element.Current.IsEnabled, true);
        bool isFocusable = SafeGet(() => element.Current.IsKeyboardFocusable, false);
        bool hasFocus = SafeGet(() => element.Current.HasKeyboardFocus, false);

        bool hasValuePattern = false;
        bool isValueReadOnly = false;
        try
        {
            if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var vpObj) && vpObj is ValuePattern vp)
            {
                hasValuePattern = true;
                isValueReadOnly = SafeGet(() => vp.Current.IsReadOnly, false);
            }
        }
        catch
        {
            // Ignore pattern query errors on hardened controls.
        }

        bool hasTextPattern = false;
        try
        {
            hasTextPattern = element.TryGetCurrentPattern(TextPattern.Pattern, out _);
        }
        catch
        {
            // Ignore pattern query errors.
        }

        string processName = GetProcessNameSafe(pid);
        bool hasCaret = HasActiveWin32Caret();

        return new FocusElementSnapshot(
            ControlTypeProgrammaticName: controlType,
            ClassName: className,
            AutomationId: automationId,
            AriaRole: ariaRole,
            ProcessName: processName,
            IsEnabled: isEnabled,
            IsKeyboardFocusable: isFocusable,
            HasKeyboardFocus: hasFocus,
            HasValuePattern: hasValuePattern,
            IsValueReadOnly: isValueReadOnly,
            HasTextPattern: hasTextPattern,
            HasActiveWin32Caret: hasCaret);
    }

    private static readonly AutomationProperty? AriaRoleProperty = AutomationProperty.LookupById(30101);

    private static string GetProcessNameSafe(int pid)
    {
        try
        {
            using var proc = Process.GetProcessById(pid);
            return proc.ProcessName;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static string? BuildElementKey(AutomationElement element, int pid)
    {
        try
        {
            var runtimeId = element.GetRuntimeId();
            if (runtimeId is { Length: > 0 })
            {
                return string.Join(".", runtimeId);
            }

            int hwnd = SafeGet(() => element.Current.NativeWindowHandle, 0);
            string autoId = SafeGet(() => element.Current.AutomationId ?? string.Empty, string.Empty);
            return $"{pid}:{hwnd}:{autoId}";
        }
        catch
        {
            return null;
        }
    }

    private static T SafeGet<T>(Func<T> getter, T fallback)
    {
        try
        {
            return getter();
        }
        catch
        {
            return fallback;
        }
    }

    private static bool HasActiveWin32Caret()
    {
        var info = new GUITHREADINFO
        {
            cbSize = Marshal.SizeOf<GUITHREADINFO>()
        };

        if (!GetGUIThreadInfo(0, ref info))
        {
            return false;
        }

        return info.hwndCaret != IntPtr.Zero &&
               (info.rcCaret.Right > info.rcCaret.Left || info.rcCaret.Bottom > info.rcCaret.Top);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GUITHREADINFO
    {
        public int cbSize;
        public uint flags;
        public IntPtr hwndActive;
        public IntPtr hwndFocus;
        public IntPtr hwndCapture;
        public IntPtr hwndMenuOwner;
        public IntPtr hwndMoveSize;
        public IntPtr hwndCaret;
        public RECT rcCaret;
    }

    [DllImport("user32.dll")]
    private static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO lpgui);

    public void Dispose()
    {
        _disposed = true;
        Stop();
        _debounceCts?.Dispose();
    }
}
