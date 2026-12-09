using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using KeyWin11Lati.Core.Input;
using KeyWin11Lati.Core.Integration;
using KeyWin11Lati.Core.Models;
using KeyWin11Lati.UI.Controls;

namespace KeyWin11Lati.UI;

public partial class MainWindow : Window
{
    private static readonly double[] HeightPresets = [270, 330, 395];
    private static readonly string[] SizeLabels = ["S", "M", "L"];

    private readonly KeyboardInputEngine _inputEngine;
    private readonly AppSettings _settings;
    private readonly List<VirtualKeyButton> _keyButtons = new(KeyboardLayout87.ExpectedKeyCount);
    private readonly DispatcherTimer _ledSyncTimer;

    private ThemePalette _palette = ThemePalette.Dark;
    private bool _isDraggingWindow;
    private Point _dragStartScreen;
    private double _dragStartLeft;
    private double _dragStartTop;

    private bool _isResizingWindow;
    private Point _resizeStartScreen;
    private double _resizeStartWidth;
    private double _resizeStartHeight;

    public event Action? UserHidKeyboard;
    public event Action<bool>? AutoShowPreferenceChanged;
    public event Action<bool>? FloatingTriggerPreferenceChanged;
    public event Action<bool>? ReplaceDefaultRequested;
    public event Action<bool>? AutoStartRequested;
    public event Action? ResetPositionRequested;
    public event Action? ExitRequested;
    public event Action? SettingsChanged;

    private bool _replaceDefaultActive;
    private bool _autoStartActive;

    public MainWindow(KeyboardInputEngine inputEngine, AppSettings settings)
    {
        InitializeComponent();

        _inputEngine = inputEngine;
        _settings = settings;

        Build87KeyLayout();
        WireToolbarControls();
        WireDragAndResize();

        _inputEngine.Modifiers.StateChanged += () => Dispatcher.BeginInvoke(RefreshKeyStates);

        _ledSyncTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(220)
        };
        _ledSyncTimer.Tick += (_, _) =>
        {
            if (IsVisible)
            {
                RefreshKeyStates();
            }
        };
        _ledSyncTimer.Start();

        SourceInitialized += (_, _) =>
        {
            NativeWindowHelper.ConfigureNoActivateWindow(this);
            ApplyTheme();
            PositionWindow();
        };

        Opacity = _settings.KeyboardOpacity;
        UpdateToolbarLabels();
    }

    public void ShowKeyboard(IntPtr preferredTargetHwnd = default)
    {
        PositionWindow(preferredTargetHwnd);
        ApplyTheme();
        RefreshKeyStates();
        NativeWindowHelper.ShowTopMostNoActivate(this);
    }

    public void HideKeyboard(bool userInitiated)
    {
        SettingsPanel.Visibility = Visibility.Collapsed;
        _inputEngine.ResetState();
        RefreshKeyStates();
        Hide();

        if (userInitiated)
        {
            UserHidKeyboard?.Invoke();
        }
    }

    public void SyncSystemMenuStates(bool replaceDefault, bool autoStart)
    {
        _replaceDefaultActive = replaceDefault;
        _autoStartActive = autoStart;
        UpdateSettingsMenuLabels();
    }

    public void ResetPositionAndSize()
    {
        _settings.IsDocked = true;
        _settings.KeyboardHeight = 330;
        _settings.FloatingLeft = null;
        _settings.FloatingTop = null;
        _settings.FloatingWidth = null;
        UpdateToolbarLabels();
        PositionWindow();
        SettingsChanged?.Invoke();
    }

    public void SyncAutoShowVisual(bool enabled)
    {
        _settings.AutoShowOnTextFocus = enabled;
        UpdateToolbarLabels();
    }

    public void ApplyTheme()
    {
        bool isDark = _settings.Theme switch
        {
            AppThemePreference.Dark => true,
            AppThemePreference.Light => false,
            _ => NativeWindowHelper.IsSystemDarkMode()
        };

        _palette = isDark ? ThemePalette.Dark : ThemePalette.Light;

        OuterSurface.Background = _palette.SurfaceBackground;
        OuterSurface.BorderBrush = _palette.SurfaceBorder;
        GripIcon.Foreground = _palette.HeaderMutedText;
        BrandLabel.Foreground = _palette.HeaderText;
        LayoutBadge.Foreground = _palette.HeaderMutedText;
        StatusBadge.Foreground = _palette.AccentBackground;
        DragPill.Background = _palette.HeaderMutedText;

        ApplyToolbarButtonStyle(AutoShowBtn, AutoShowBtnText, _settings.AutoShowOnTextFocus);
        ApplyToolbarButtonStyle(DockToggleBtn, DockToggleBtnText, _settings.IsDocked);
        ApplyToolbarButtonStyle(SizeCycleBtn, SizeCycleBtnText, false);
        ApplyToolbarButtonStyle(ThemeCycleBtn, ThemeCycleBtnText, false);
        ApplyToolbarButtonStyle(SettingsBtn, SettingsBtnText, SettingsPanel.Visibility == Visibility.Visible);
        ApplyToolbarButtonStyle(HideBtn, HideBtnText, false);

        SettingsPanel.Background = _palette.SurfaceBackground;
        SettingsPanel.BorderBrush = _palette.SurfaceBorder;
        ApplyMenuItemStyle(MenuReplaceDefaultBtn, MenuReplaceDefaultText, _replaceDefaultActive);
        ApplyMenuItemStyle(MenuAutoStartBtn, MenuAutoStartText, _autoStartActive);
        ApplyMenuItemStyle(MenuFloatingBtn, MenuFloatingText, _settings.ShowFloatingTrigger);
        ApplyMenuItemStyle(MenuResetBtn, MenuResetText, false);
        ApplyMenuItemStyle(MenuExitBtn, MenuExitText, false);

        foreach (var btn in _keyButtons)
        {
            btn.ApplyTheme(_palette);
        }

        NativeWindowHelper.ApplyWindows11Styling(this, isDark);
        RefreshKeyStates();
    }

    private void Build87KeyLayout()
    {
        KeyboardGrid.RowDefinitions.Clear();
        KeyboardGrid.Children.Clear();
        _keyButtons.Clear();

        // Row 0 = Function row (0.82*), small separator gap (0.16*), Rows 1..5 = 1.0* each
        KeyboardGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0.84, GridUnitType.Star) });
        KeyboardGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0.16, GridUnitType.Star) });
        for (int i = 0; i < 5; i++)
        {
            KeyboardGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.0, GridUnitType.Star) });
        }

        foreach (var row in KeyboardLayout87.Rows)
        {
            int gridRow = row.RowIndex == 0 ? 0 : row.RowIndex + 1;

            var rowContainer = new Grid();
            rowContainer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(KeyboardLayout87.MainBlockUnits, GridUnitType.Star) });
            rowContainer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(KeyboardLayout87.ClusterGapUnits, GridUnitType.Star) });
            rowContainer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(KeyboardLayout87.NavBlockUnits, GridUnitType.Star) });

            var mainGrid = BuildSlotRow(row.MainBlock);
            Grid.SetColumn(mainGrid, 0);
            rowContainer.Children.Add(mainGrid);

            var navGrid = BuildSlotRow(row.NavBlock);
            Grid.SetColumn(navGrid, 2);
            rowContainer.Children.Add(navGrid);

            Grid.SetRow(rowContainer, gridRow);
            KeyboardGrid.Children.Add(rowContainer);
        }
    }

    private Grid BuildSlotRow(IReadOnlyList<LayoutSlot> slots)
    {
        var grid = new Grid();
        for (int i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(slot.WidthUnits, GridUnitType.Star)
            });

            if (slot.Key is not null)
            {
                var button = new VirtualKeyButton(slot.Key);
                button.KeyPressed += OnVirtualKeyPressed;
                button.KeyRepeated += OnVirtualKeyRepeated;
                button.KeyReleased += OnVirtualKeyReleased;
                Grid.SetColumn(button, i);
                grid.Children.Add(button);
                _keyButtons.Add(button);
            }
        }

        return grid;
    }

    private void OnVirtualKeyPressed(KeyDefinition key)
    {
        if (SettingsPanel.Visibility == Visibility.Visible)
        {
            SettingsPanel.Visibility = Visibility.Collapsed;
            ApplyToolbarButtonStyle(SettingsBtn, SettingsBtnText, false);
        }

        _inputEngine.OnKeyPressed(key);
        RefreshKeyStates();
    }

    private void OnVirtualKeyRepeated(KeyDefinition key)
    {
        _inputEngine.OnKeyRepeated(key);
    }

    private void OnVirtualKeyReleased(KeyDefinition key)
    {
        _inputEngine.OnKeyReleased(key);
        RefreshKeyStates();
    }

    private void RefreshKeyStates()
    {
        var mods = _inputEngine.Modifiers;
        bool shiftActive = mods.IsShiftActive;
        bool capsOn = _inputEngine.IsCapsLockOn;
        bool scrollOn = _inputEngine.IsScrollLockOn;

        foreach (var btn in _keyButtons)
        {
            var kind = btn.KeyDefinition.Modifier;
            var latchState = kind != ModifierKind.None ? mods.GetLatchState(kind) : ModifierLatchState.Off;
            var held = kind != ModifierKind.None && mods.IsHeld(kind);
            btn.UpdateDynamicState(shiftActive, capsOn, scrollOn, latchState, held);
        }

        var badges = new List<string>(6);
        if (mods.IsActive(ModifierKind.Ctrl)) badges.Add(mods.GetLatchState(ModifierKind.Ctrl) == ModifierLatchState.Locked ? "CTRL🔒" : "CTRL");
        if (mods.IsActive(ModifierKind.Alt)) badges.Add(mods.GetLatchState(ModifierKind.Alt) == ModifierLatchState.Locked ? "ALT🔒" : "ALT");
        if (shiftActive) badges.Add(mods.GetLatchState(ModifierKind.Shift) == ModifierLatchState.Locked ? "SHIFT🔒" : "SHIFT");
        if (mods.IsActive(ModifierKind.Win)) badges.Add("WIN");
        if (capsOn) badges.Add("CAPS");
        if (scrollOn) badges.Add("SCR");

        StatusBadge.Text = badges.Count > 0 ? string.Join(" · ", badges) : string.Empty;
    }

    private void WireToolbarControls()
    {
        BindTap(AutoShowBtn, () =>
        {
            _settings.AutoShowOnTextFocus = !_settings.AutoShowOnTextFocus;
            UpdateToolbarLabels();
            ApplyTheme();
            AutoShowPreferenceChanged?.Invoke(_settings.AutoShowOnTextFocus);
            SettingsChanged?.Invoke();
        });

        BindTap(DockToggleBtn, () =>
        {
            _settings.IsDocked = !_settings.IsDocked;
            if (!_settings.IsDocked)
            {
                _settings.FloatingLeft = Left;
                _settings.FloatingTop = Top;
                _settings.FloatingWidth = Width;
            }

            UpdateToolbarLabels();
            ApplyTheme();
            PositionWindow();
            SettingsChanged?.Invoke();
        });

        BindTap(SizeCycleBtn, () =>
        {
            int idx = GetCurrentSizeIndex();
            int nextIdx = (idx + 1) % HeightPresets.Length;
            _settings.KeyboardHeight = HeightPresets[nextIdx];
            UpdateToolbarLabels();
            PositionWindow();
            SettingsChanged?.Invoke();
        });

        BindTap(ThemeCycleBtn, () =>
        {
            _settings.Theme = _settings.Theme switch
            {
                AppThemePreference.System => AppThemePreference.Dark,
                AppThemePreference.Dark => AppThemePreference.Light,
                _ => AppThemePreference.System
            };
            UpdateToolbarLabels();
            ApplyTheme();
            SettingsChanged?.Invoke();
        });

        BindTap(SettingsBtn, () =>
        {
            SettingsPanel.Visibility = SettingsPanel.Visibility == Visibility.Visible
                ? Visibility.Collapsed
                : Visibility.Visible;
            UpdateSettingsMenuLabels();
            ApplyTheme();
        });

        BindTap(MenuReplaceDefaultBtn, () =>
        {
            ReplaceDefaultRequested?.Invoke(!_replaceDefaultActive);
        });

        BindTap(MenuAutoStartBtn, () =>
        {
            AutoStartRequested?.Invoke(!_autoStartActive);
        });

        BindTap(MenuFloatingBtn, () =>
        {
            _settings.ShowFloatingTrigger = !_settings.ShowFloatingTrigger;
            UpdateSettingsMenuLabels();
            ApplyTheme();
            FloatingTriggerPreferenceChanged?.Invoke(_settings.ShowFloatingTrigger);
            SettingsChanged?.Invoke();
        });

        BindTap(MenuResetBtn, () =>
        {
            SettingsPanel.Visibility = Visibility.Collapsed;
            ResetPositionRequested?.Invoke();
        });

        BindTap(MenuExitBtn, () =>
        {
            SettingsPanel.Visibility = Visibility.Collapsed;
            ExitRequested?.Invoke();
        });

        BindTap(HideBtn, () => HideKeyboard(userInitiated: true));
    }

    private static void BindTap(Border control, Action onTap)
    {
        control.PreviewTouchDown += (_, e) =>
        {
            e.Handled = true;
            onTap();
        };
        control.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (e.StylusDevice is not null)
            {
                e.Handled = true;
                return;
            }

            e.Handled = true;
            onTap();
        };
    }

    private void WireDragAndResize()
    {
        TitleStrip.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (e.StylusDevice is not null)
            {
                return;
            }

            if (IsClickInsideToolbarButton(e.OriginalSource as DependencyObject))
            {
                return;
            }

            StartDrag(PointToScreen(e.GetPosition(this)));
            TitleStrip.CaptureMouse();
            e.Handled = true;
        };

        TitleStrip.PreviewMouseMove += (_, e) =>
        {
            if (!_isDraggingWindow)
            {
                return;
            }

            MoveDrag(PointToScreen(e.GetPosition(this)));
            e.Handled = true;
        };

        TitleStrip.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!_isDraggingWindow)
            {
                return;
            }

            EndDrag();
            if (TitleStrip.IsMouseCaptured)
            {
                TitleStrip.ReleaseMouseCapture();
            }

            e.Handled = true;
        };

        TitleStrip.PreviewTouchDown += (_, e) =>
        {
            if (IsClickInsideToolbarButton(e.OriginalSource as DependencyObject))
            {
                return;
            }

            StartDrag(PointToScreen(e.GetTouchPoint(this).Position));
            TitleStrip.CaptureTouch(e.TouchDevice);
            e.Handled = true;
        };

        TitleStrip.PreviewTouchMove += (_, e) =>
        {
            if (!_isDraggingWindow)
            {
                return;
            }

            MoveDrag(PointToScreen(e.GetTouchPoint(this).Position));
            e.Handled = true;
        };

        TitleStrip.PreviewTouchUp += (_, e) =>
        {
            if (!_isDraggingWindow)
            {
                return;
            }

            EndDrag();
            TitleStrip.ReleaseTouchCapture(e.TouchDevice);
            e.Handled = true;
        };

        // Resize grip for floating mode
        ResizeGrip.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (_settings.IsDocked || e.StylusDevice is not null)
            {
                return;
            }

            _isResizingWindow = true;
            _resizeStartScreen = PointToScreen(e.GetPosition(this));
            _resizeStartWidth = Width;
            _resizeStartHeight = Height;
            ResizeGrip.CaptureMouse();
            e.Handled = true;
        };

        ResizeGrip.PreviewMouseMove += (_, e) =>
        {
            if (!_isResizingWindow)
            {
                return;
            }

            var current = PointToScreen(e.GetPosition(this));
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
            double dx = (current.X - _resizeStartScreen.X) / (dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0);
            double dy = (current.Y - _resizeStartScreen.Y) / (dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0);

            Width = Math.Clamp(_resizeStartWidth + dx, MinWidth, 1600);
            Height = Math.Clamp(_resizeStartHeight + dy, MinHeight, 520);
            e.Handled = true;
        };

        ResizeGrip.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!_isResizingWindow)
            {
                return;
            }

            _isResizingWindow = false;
            if (ResizeGrip.IsMouseCaptured)
            {
                ResizeGrip.ReleaseMouseCapture();
            }

            _settings.FloatingWidth = Width;
            _settings.KeyboardHeight = Height;
            SettingsChanged?.Invoke();
            e.Handled = true;
        };
    }

    private void StartDrag(Point screenPt)
    {
        if (_settings.IsDocked)
        {
            // Dragging the header automatically detaches into Floating mode.
            _settings.IsDocked = false;
            UpdateToolbarLabels();
            ApplyTheme();
        }

        _isDraggingWindow = true;
        _dragStartScreen = screenPt;
        _dragStartLeft = Left;
        _dragStartTop = Top;
    }

    private void MoveDrag(Point currentScreenPt)
    {
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        double dx = (currentScreenPt.X - _dragStartScreen.X) / (dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0);
        double dy = (currentScreenPt.Y - _dragStartScreen.Y) / (dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0);

        Left = _dragStartLeft + dx;
        Top = _dragStartTop + dy;
    }

    private void EndDrag()
    {
        _isDraggingWindow = false;
        _settings.FloatingLeft = Left;
        _settings.FloatingTop = Top;
        _settings.FloatingWidth = Width;
        SettingsChanged?.Invoke();
    }

    private bool IsClickInsideToolbarButton(DependencyObject? source)
    {
        while (source is not null && source != TitleStrip)
        {
            if (source == AutoShowBtn ||
                source == DockToggleBtn ||
                source == SizeCycleBtn ||
                source == ThemeCycleBtn ||
                source == SettingsBtn ||
                source == HideBtn)
            {
                return true;
            }

            source = System.Windows.Media.VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    private void PositionWindow(IntPtr preferredTargetHwnd = default)
    {
        var workArea = NativeWindowHelper.GetActiveMonitorWorkAreaDips(this, preferredTargetHwnd);
        double targetHeight = Math.Clamp(_settings.KeyboardHeight, MinHeight, Math.Min(520, workArea.Height * 0.55));
        Height = targetHeight;

        if (_settings.IsDocked || _settings.FloatingLeft is null || _settings.FloatingTop is null)
        {
            // On tablets/standard monitors, span comfortably; on ultrawide, cap ergonomically.
            double dockedWidth = workArea.Width <= 1366
                ? Math.Max(MinWidth, workArea.Width - 12)
                : Math.Min(1320, workArea.Width - 24);

            Width = Math.Min(dockedWidth, workArea.Width);
            Left = workArea.Left + (workArea.Width - Width) / 2.0;
            Top = workArea.Bottom - Height - 6;
            ResizeGrip.Visibility = Visibility.Collapsed;
        }
        else
        {
            Width = Math.Clamp(_settings.FloatingWidth ?? 1120, MinWidth, workArea.Width);
            Left = Math.Clamp(_settings.FloatingLeft.Value, workArea.Left - Width + 120, workArea.Right - 120);
            Top = Math.Clamp(_settings.FloatingTop.Value, workArea.Top, workArea.Bottom - 60);
            ResizeGrip.Visibility = Visibility.Visible;
        }
    }

    private void UpdateToolbarLabels()
    {
        AutoShowBtnText.Text = _settings.AutoShowOnTextFocus ? "Auto: ON" : "Auto: OFF";
        DockToggleBtnText.Text = _settings.IsDocked ? "Docked" : "Float";
        SizeCycleBtnText.Text = SizeLabels[GetCurrentSizeIndex()];
        ThemeCycleBtnText.Text = _settings.Theme switch
        {
            AppThemePreference.Dark => "☾",
            AppThemePreference.Light => "☀",
            _ => "◐"
        };
        ResizeGrip.Visibility = _settings.IsDocked ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ApplyToolbarButtonStyle(Border button, TextBlock label, bool active)
    {
        button.Background = active ? _palette.AccentLatchedBackground : _palette.ToolbarButtonBackground;
        button.BorderThickness = new Thickness(1);
        button.BorderBrush = active ? _palette.AccentBorder : System.Windows.Media.Brushes.Transparent;
        label.Foreground = _palette.HeaderText;
    }

    private void ApplyMenuItemStyle(Border item, TextBlock label, bool active)
    {
        item.Background = active ? _palette.AccentLatchedBackground : _palette.ToolbarButtonBackground;
        item.BorderThickness = new Thickness(1);
        item.BorderBrush = active ? _palette.AccentBorder : System.Windows.Media.Brushes.Transparent;
        label.Foreground = _palette.HeaderText;
    }

    private void UpdateSettingsMenuLabels()
    {
        MenuReplaceDefaultText.Text = (_replaceDefaultActive ? "☑ " : "☐ ") + "Tắt Touch Keyboard mặc định Win 11";
        MenuAutoStartText.Text = (_autoStartActive ? "☑ " : "☐ ") + "Khởi động cùng Windows";
        MenuFloatingText.Text = (_settings.ShowFloatingTrigger ? "☑ " : "☐ ") + "Hiện nút nổi mở nhanh";
    }

    private int GetCurrentSizeIndex()
    {
        int bestIdx = 1;
        double bestDiff = double.MaxValue;
        for (int i = 0; i < HeightPresets.Length; i++)
        {
            double diff = Math.Abs(_settings.KeyboardHeight - HeightPresets[i]);
            if (diff < bestDiff)
            {
                bestDiff = diff;
                bestIdx = i;
            }
        }

        return bestIdx;
    }

    protected override void OnClosed(EventArgs e)
    {
        _ledSyncTimer.Stop();
        _inputEngine.ResetState();
        base.OnClosed(e);
    }
}
