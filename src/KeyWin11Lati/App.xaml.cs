using System.Windows;
using KeyWin11Lati.Core.Input;
using KeyWin11Lati.Core.Integration;
using KeyWin11Lati.Services;
using KeyWin11Lati.UI;

namespace KeyWin11Lati;

public partial class App : Application
{
    static App()
    {
        // Enable native Windows 10/11 WM_POINTER touch pipeline instead of legacy PenImc/Stylus thread.
        AppContext.SetSwitch("Switch.System.Windows.Input.Stylus.EnablePointerSupport", true);
    }

    private const string SingleInstanceMutexName = @"Local\KeyWin11Lati_SingleInstance_Mutex";
    private const string ShowSignalEventName = @"Local\KeyWin11Lati_ShowSignal_Event";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _showSignalEvent;
    private CancellationTokenSource? _signalListenerCts;

    private SystemIntegrationService? _systemIntegration;
    private FocusAutoShowService? _focusAutoShow;
    private IDisposable? _topMostMonitor;
    private TrayIconService? _trayIcon;
    private AppSettings? _settings;
    private MainWindow? _mainWindow;
    private FloatingTriggerWindow? _floatingTrigger;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _instanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            // Signal the already-running instance to show the virtual keyboard immediately.
            try
            {
                using var existingEvent = EventWaitHandle.OpenExisting(ShowSignalEventName);
                existingEvent.Set();
            }
            catch
            {
                // Existing instance may be starting or shutting down.
            }

            Shutdown();
            return;
        }

        StartSecondInstanceListener();

        _systemIntegration = new SystemIntegrationService();
        _settings = _systemIntegration.LoadSettings();

        var inputEngine = new KeyboardInputEngine(new NativeKeyInputSender());
        _mainWindow = new MainWindow(inputEngine, _settings);
        _floatingTrigger = new FloatingTriggerWindow();

        _focusAutoShow = new FocusAutoShowService
        {
            Enabled = _settings.AutoShowOnTextFocus
        };

        _trayIcon = new TrayIconService(
            autoShowEnabled: _settings.AutoShowOnTextFocus,
            floatingTriggerEnabled: _settings.ShowFloatingTrigger,
            replaceDefaultEnabled: _systemIntegration.IsDefaultTouchKeyboardReplaced(),
            autoStartEnabled: _systemIntegration.IsAutoStartEnabled());

        WireEvents();
        SyncTrayStates();
        _focusAutoShow.Start();

        _topMostMonitor = NativeWindowHelper.StartForegroundTopMostMonitor(() =>
        {
            _focusAutoShow?.NotifyForegroundChanged();

            Dispatcher.BeginInvoke(() =>
            {
                if (_mainWindow is { IsVisible: true })
                {
                    NativeWindowHelper.EnsureTopMostNoActivate(_mainWindow, force: true);
                }

                if (_floatingTrigger is { IsVisible: true })
                {
                    NativeWindowHelper.EnsureTopMostNoActivate(_floatingTrigger, force: true);
                }
            });
        });

        bool startMinimized = e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
        if (startMinimized)
        {
            UpdateFloatingTriggerVisibility();
        }
        else
        {
            _focusAutoShow.NotifyManuallyShown();
            ShowKeyboard();
        }
    }

    private void WireEvents()
    {
        if (_mainWindow is null || _floatingTrigger is null || _focusAutoShow is null ||
            _trayIcon is null || _systemIntegration is null || _settings is null)
        {
            return;
        }

        _mainWindow.UserHidKeyboard += () =>
        {
            _focusAutoShow.NotifyManuallyHidden();
            UpdateFloatingTriggerVisibility();
        };

        _mainWindow.UserInteractedWithKeyboard += () =>
        {
            _focusAutoShow.NotifyUserKeyboardActivity();
        };

        _mainWindow.AutoShowPreferenceChanged += enabled =>
        {
            _focusAutoShow.Enabled = enabled;
            SyncTrayStates();
        };

        _mainWindow.FloatingTriggerPreferenceChanged += _ =>
        {
            SyncTrayStates();
            UpdateFloatingTriggerVisibility();
        };

        _mainWindow.ReplaceDefaultRequested += replace =>
        {
            _systemIntegration.SetReplaceDefaultTouchKeyboard(replace);
            SyncTrayStates();
        };

        _mainWindow.AutoStartRequested += enable =>
        {
            _systemIntegration.SetAutoStartEnabled(enable);
            SyncTrayStates();
        };

        _mainWindow.ResetPositionRequested += () =>
        {
            _mainWindow.ResetPositionAndSize();
            _floatingTrigger.ResetToDefaultCorner();
            ShowKeyboard();
        };

        _mainWindow.ExitRequested += () => Shutdown();

        _mainWindow.SettingsChanged += () =>
        {
            _systemIntegration.SaveSettings(_settings);
            ApplyFloatingTriggerTheme();
        };

        _floatingTrigger.TriggerTapped += () =>
        {
            _focusAutoShow.NotifyManuallyShown();
            ShowKeyboard();
        };

        _focusAutoShow.EditableFocusChanged += (isEditable, targetHwnd) =>
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (_settings is null || !_settings.AutoShowOnTextFocus)
                {
                    return;
                }

                if (isEditable)
                {
                    ShowKeyboard(targetHwnd);
                }
                else if (_mainWindow is { IsVisible: true })
                {
                    HideKeyboard(userInitiated: false);
                }
            });
        };

        _trayIcon.ToggleKeyboardRequested += () => Dispatcher.BeginInvoke(ToggleKeyboard);

        _trayIcon.AutoShowToggled += enabled => Dispatcher.BeginInvoke(() =>
        {
            _settings.AutoShowOnTextFocus = enabled;
            _focusAutoShow.Enabled = enabled;
            _mainWindow.SyncAutoShowVisual(enabled);
            _mainWindow.ApplyTheme();
            _systemIntegration.SaveSettings(_settings);
        });

        _trayIcon.FloatingTriggerToggled += enabled => Dispatcher.BeginInvoke(() =>
        {
            _settings.ShowFloatingTrigger = enabled;
            _systemIntegration.SaveSettings(_settings);
            UpdateFloatingTriggerVisibility();
        });

        _trayIcon.ReplaceDefaultToggled += replace => Dispatcher.BeginInvoke(() =>
        {
            _systemIntegration.SetReplaceDefaultTouchKeyboard(replace);
            SyncTrayStates();
        });

        _trayIcon.AutoStartToggled += enable => Dispatcher.BeginInvoke(() =>
        {
            _systemIntegration.SetAutoStartEnabled(enable);
            SyncTrayStates();
        });

        _trayIcon.ResetPositionRequested += () => Dispatcher.BeginInvoke(() =>
        {
            _mainWindow.ResetPositionAndSize();
            _floatingTrigger.ResetToDefaultCorner();
            ShowKeyboard();
        });

        _trayIcon.ExitRequested += () => Dispatcher.BeginInvoke(() => Shutdown());
    }

    private void StartSecondInstanceListener()
    {
        _showSignalEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSignalEventName);
        _signalListenerCts = new CancellationTokenSource();
        var token = _signalListenerCts.Token;

        Task.Run(() =>
        {
            var handles = new WaitHandle[] { _showSignalEvent, token.WaitHandle };
            while (!token.IsCancellationRequested)
            {
                int index = WaitHandle.WaitAny(handles);
                if (index == 0)
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        _focusAutoShow?.NotifyManuallyShown();
                        ShowKeyboard();
                    });
                }
                else
                {
                    break;
                }
            }
        }, token);
    }

    private void ToggleKeyboard()
    {
        if (_mainWindow is null)
        {
            return;
        }

        if (_mainWindow.IsVisible)
        {
            HideKeyboard(userInitiated: true);
        }
        else
        {
            _focusAutoShow?.NotifyManuallyShown();
            ShowKeyboard();
        }
    }

    private void ShowKeyboard(IntPtr targetHwnd = default)
    {
        _floatingTrigger?.Hide();
        _mainWindow?.ShowKeyboard(targetHwnd);
    }

    private void HideKeyboard(bool userInitiated)
    {
        _mainWindow?.HideKeyboard(userInitiated);
        UpdateFloatingTriggerVisibility();
    }

    private void UpdateFloatingTriggerVisibility()
    {
        if (_floatingTrigger is null || _settings is null)
        {
            return;
        }

        bool keyboardVisible = _mainWindow is { IsVisible: true };
        if (_settings.ShowFloatingTrigger && !keyboardVisible)
        {
            ApplyFloatingTriggerTheme();
            _floatingTrigger.ShowTrigger();
        }
        else
        {
            _floatingTrigger.Hide();
        }
    }

    private void ApplyFloatingTriggerTheme()
    {
        if (_floatingTrigger is null || _settings is null)
        {
            return;
        }

        bool isDark = _settings.Theme switch
        {
            AppThemePreference.Dark => true,
            AppThemePreference.Light => false,
            _ => NativeWindowHelper.IsSystemDarkMode()
        };
        _floatingTrigger.ApplyTheme(isDark);
    }

    private void SyncTrayStates()
    {
        if (_trayIcon is null || _settings is null || _systemIntegration is null)
        {
            return;
        }

        bool replaceDefault = _systemIntegration.IsDefaultTouchKeyboardReplaced();
        bool autoStart = _systemIntegration.IsAutoStartEnabled();

        _trayIcon.SyncStates(
            autoShow: _settings.AutoShowOnTextFocus,
            floatingTrigger: _settings.ShowFloatingTrigger,
            replaceDefault: replaceDefault,
            autoStart: autoStart);

        _mainWindow?.SyncSystemMenuStates(replaceDefault, autoStart);
        _mainWindow?.ApplyTheme();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _signalListenerCts?.Cancel();
        _signalListenerCts?.Dispose();
        _showSignalEvent?.Dispose();

        if (_settings is not null)
        {
            _systemIntegration?.SaveSettings(_settings);
        }

        _topMostMonitor?.Dispose();
        _focusAutoShow?.Dispose();
        _trayIcon?.Dispose();
        _floatingTrigger?.Close();
        _mainWindow?.Close();

        if (_instanceMutex is not null)
        {
            try
            {
                _instanceMutex.ReleaseMutex();
            }
            catch
            {
                // Ignore if mutex was not owned.
            }

            _instanceMutex.Dispose();
        }

        base.OnExit(e);
    }
}
