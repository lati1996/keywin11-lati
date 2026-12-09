using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KeyWin11Lati.Core.Input;
using KeyWin11Lati.Core.Integration;
using KeyWin11Lati.Core.Models;
using KeyWin11Lati.Core.Prediction;
using KeyWin11Lati.UI.Controls;
using Microsoft.Win32;

namespace KeyWin11Lati.UI;

public partial class MainWindow : Window
{
    private static readonly string[] SizeLabels = ["S", "M", "L"];
    private const int MaxSuggestionChips = 6;
    private const double SwipeActivationDistanceDip = 22.0;

    private readonly KeyboardInputEngine _inputEngine;
    private readonly AppSettings _settings;
    private readonly WordSuggestionEngine _suggestionEngine = new();
    private readonly DoubleSpacePeriodTracker _doubleSpaceTracker = new();
    private readonly List<VirtualKeyButton> _keyButtons = new(KeyboardLayout87.ExpectedKeyCount + 120);
    private readonly Dictionary<char, VirtualKeyButton> _letterButtons = new(26);
    private readonly Dictionary<char, VirtualKeyButton> _mobileLetterButtons = new(26);
    private readonly List<(ColumnDefinition GapCol, ColumnDefinition NavCol, Grid NavGrid)> _navClusterRows = new(6);
    private readonly List<(Border Chip, TextBlock Label)> _suggestionChips = new(MaxSuggestionChips);
    private Grid? _row4DockedTail;
    private Grid? _row4FloatTail;
    private Grid? _row5DockedTail;
    private Grid? _row5FloatTail;
    private bool _isMobileSymbolPage;
    private readonly List<string> _currentSuggestions = new(MaxSuggestionChips);
    private readonly DispatcherTimer _ledSyncTimer;
    private readonly DispatcherTimer _swipeHoldTimer;
    private readonly DispatcherTimer _displaySettleTimer;
    private readonly bool _isUIAccessActive;
    private Rect _lastKnownWorkArea = Rect.Empty;

    private ThemePalette _palette = ThemePalette.Dark;
    private double _lastAppliedKeyScale = -1.0;
    private long _lastKeyStateSignature = long.MinValue;
    private bool _suggestionRefreshPending;
    private readonly List<(Rect Bounds, VirtualKeyButton Button)> _cachedLetterRects = new(26);

    // Window drag state
    private bool _isDraggingWindow;
    private int? _dragTouchId;
    private Point _dragStartScreen;
    private double _dragStartLeft;
    private double _dragStartTop;

    // Window 8-way resize state
    private bool _isResizingWindow;
    private int? _resizeTouchId;
    private ResizeEdges _activeResizeEdges;
    private Point _resizeStartScreen;
    private Rect _resizeStartBounds;
    private Rect _resizeWorkArea;

    // Swipe / glide typing state
    private bool _swipeTracking;
    private int? _swipeTouchId;
    private bool _swipeHasGlided;
    private bool _swipeHoldRepeated;
    private bool _swipeInitialCharSent;
    private bool _swipeShiftAtStart;
    private bool _swipeAllCapsAtStart;
    private Point _swipeStartPos;
    private VirtualKeyButton? _swipeStartButton;
    private VirtualKeyButton? _swipeHoverButton;
    private readonly List<Point> _swipeRawPoints = new(128);
    private readonly List<char> _swipeVisitedKeys = new(32);
    private DateTime _lastLiveDecodeUtc = DateTime.MinValue;
    private Rect _letterBlockBounds = Rect.Empty;
    private bool _letterCentersDirty = true;

    // Bilingual composing / prediction session state
    private readonly StringBuilder _composingWord = new(32);
    private bool _composingCapitalizeFirst;
    private string? _previousCommittedWord;
    private int _lastAutoCommittedReplaceLength;

    public event Action? UserHidKeyboard;
    public event Action? UserInteractedWithKeyboard;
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
        _isUIAccessActive = NativeWindowHelper.IsRunningWithUIAccess();

        Build87KeyLayout();
        BuildMobileLayouts();
        BuildSuggestionBar();
        WireToolbarControls();
        WireDragAndResize();
        WireSwipeTyping();

        _inputEngine.Modifiers.StateChanged += () => Dispatcher.BeginInvoke(RefreshKeyStates);
        KeyboardStage.SizeChanged += (_, _) =>
        {
            _letterCentersDirty = true;
            _cachedLetterRects.Clear();
            UpdateResponsiveLayout();
        };
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        _swipeHoldTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(420)
        };
        _swipeHoldTimer.Tick += OnSwipeHoldTimerTick;

        _displaySettleTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(380)
        };
        _displaySettleTimer.Tick += (_, _) =>
        {
            _displaySettleTimer.Stop();
            RepositionForDisplayChange();
        };

        _ledSyncTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(220)
        };
        _ledSyncTimer.Tick += (_, _) =>
        {
            if (IsVisible)
            {
                RefreshKeyStates();
                NativeWindowHelper.EnsureTopMostNoActivate(this, force: false);
            }
        };
        _ledSyncTimer.Start();

        SourceInitialized += (_, _) =>
        {
            NativeWindowHelper.ConfigureNoActivateWindow(this, ScheduleDisplayReposition);
            ApplyTheme();
            PositionWindow();
        };

        Opacity = _settings.KeyboardOpacity;
        ApplyLayoutVisualChrome(_settings.GetEffectiveLayoutMode());
        ApplySuggestionBarVisibility();
        UpdateToolbarLabels();
        UpdateSettingsMenuLabels();
        RefreshSuggestions();
    }

    public void ShowKeyboard(IntPtr preferredTargetHwnd = default)
    {
        PositionWindow(preferredTargetHwnd);
        ApplyTheme();
        RefreshKeyStates();
        NativeWindowHelper.ShowTopMostNoActivate(this);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            _letterCentersDirty = true;
            UpdateResponsiveLayout();
        });
    }

    public void HideKeyboard(bool userInitiated)
    {
        CancelActiveSwipe();
        ResetPredictionSession();
        _doubleSpaceTracker.Reset();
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
        _settings.SetLayoutMode(KeyboardLayoutMode.Docked);
        _isMobileSymbolPage = false;
        _settings.DockedSizeIndex = 1;
        _settings.KeyHeightScale = KeyboardLayoutMetrics.DefaultKeyHeightScale;
        _settings.KeyboardHeight = 360;
        _settings.FloatingLeft = null;
        _settings.FloatingTop = null;
        _settings.FloatingWidth = null;
        _settings.FloatingHeight = null;
        _settings.MobileLeft = null;
        _settings.MobileTop = null;
        _settings.MobileWidth = null;
        _settings.MobileHeight = null;
        UpdateToolbarLabels();
        UpdateSettingsMenuLabels();
        ApplyLayoutVisualChrome(KeyboardLayoutMode.Docked);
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
        ResizeGripGlyph.Foreground = _palette.HeaderMutedText;
        SwipeTrailPolyline.Stroke = _palette.AccentBackground;

        ApplyToolbarButtonStyle(AutoShowBtn, AutoShowBtnText, _settings.AutoShowOnTextFocus);
        ApplyToolbarButtonStyle(DockToggleBtn, DockToggleBtnText, _settings.GetEffectiveLayoutMode() != KeyboardLayoutMode.Docked);
        ApplyToolbarButtonStyle(SizeCycleBtn, SizeCycleBtnText, false);
        ApplyToolbarButtonStyle(ThemeCycleBtn, ThemeCycleBtnText, false);
        ApplyToolbarButtonStyle(SettingsBtn, SettingsBtnText, SettingsPanel.Visibility == Visibility.Visible);
        ApplyToolbarButtonStyle(HideBtn, HideBtnText, false);
        ApplyToolbarButtonStyle(LangModeBtn, LangModeBtnText, _settings.SuggestionLanguage != SuggestionLanguageMode.Bilingual);

        SettingsPanel.Background = _palette.SurfaceBackground;
        SettingsPanel.BorderBrush = _palette.SurfaceBorder;

        MenuKeyHeightContainer.Background = _palette.ToolbarButtonBackground;
        MenuKeyHeightLabel.Foreground = _palette.HeaderText;
        KeyHeightValueText.Foreground = _palette.AccentBackground;
        ApplyToolbarButtonStyle(KeyHeightDownBtn, KeyHeightDownText, false);
        ApplyToolbarButtonStyle(KeyHeightUpBtn, KeyHeightUpText, false);

        ApplyMenuItemStyle(MenuSwipeToggleBtn, MenuSwipeToggleText, _settings.EnableSwipeAndSuggestions);
        ApplyMenuItemStyle(MenuDoubleSpaceBtn, MenuDoubleSpaceText, _settings.DoubleSpacePeriod);
        ApplyMenuItemStyle(MenuKeyBordersBtn, MenuKeyBordersText, _settings.ShowKeyBorders);
        ApplyMenuItemStyle(MenuLangCycleBtn, MenuLangCycleText, false);
        ApplyMenuItemStyle(MenuReplaceDefaultBtn, MenuReplaceDefaultText, _replaceDefaultActive);
        ApplyMenuItemStyle(MenuAutoStartBtn, MenuAutoStartText, _autoStartActive);
        ApplyMenuItemStyle(MenuFloatingBtn, MenuFloatingText, _settings.ShowFloatingTrigger);
        ApplyMenuItemStyle(MenuUIAccessBtn, MenuUIAccessText, _isUIAccessActive);
        ApplyMenuItemStyle(MenuResetBtn, MenuResetText, false);
        ApplyMenuItemStyle(MenuExitBtn, MenuExitText, false);

        StyleSuggestionChips();

        foreach (var btn in _keyButtons)
        {
            btn.SetShowKeyBorders(_settings.ShowKeyBorders);
            btn.ApplyTheme(_palette);
        }

        NativeWindowHelper.ApplyWindows11Styling(this, isDark);
        RefreshKeyStates(force: true);
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        ScheduleDisplayReposition();
    }

    private void ScheduleDisplayReposition()
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (!IsVisible)
            {
                return;
            }

            RepositionForDisplayChange();
            // Windows 11 taskbar can take ~150-350ms to settle into its new edge after rotation;
            // run one coalesced follow-up pass so the keyboard always sits flush above the taskbar.
            _displaySettleTimer.Stop();
            _displaySettleTimer.Start();
        });
    }

    private void RepositionForDisplayChange()
    {
        if (!IsVisible)
        {
            return;
        }

        var workArea = NativeWindowHelper.GetWindowMonitorWorkAreaDips(this);
        bool orientationFlipped = !_lastKnownWorkArea.IsEmpty &&
                                  (_lastKnownWorkArea.Width > _lastKnownWorkArea.Height) != (workArea.Width > workArea.Height);
        _lastKnownWorkArea = workArea;

        var mode = _settings.GetEffectiveLayoutMode();
        double minWidthLimit = mode == KeyboardLayoutMode.Mobile
            ? KeyboardLayoutMetrics.MinMobileWidth
            : KeyboardLayoutMetrics.MinFloatingWidth;

        MinWidth = Math.Min(minWidthLimit, Math.Max(280.0, workArea.Width));
        MinHeight = Math.Min(KeyboardLayoutMetrics.MinFloatingHeight, Math.Max(160.0, workArea.Height * 0.45));

        if (mode == KeyboardLayoutMode.Docked)
        {
            var docked = KeyboardLayoutMetrics.ComputeDockedBounds(
                workArea,
                _settings.DockedSizeIndex,
                _settings.KeyHeightScale,
                _settings.EnableSwipeAndSuggestions);
            ApplyWindowBounds(docked);
        }
        else if (orientationFlipped)
        {
            var centeredBottom = mode == KeyboardLayoutMode.Mobile
                ? KeyboardLayoutMetrics.ComputeCenteredBottomMobileBounds(
                    workArea,
                    _settings.MobileWidth,
                    _settings.MobileHeight,
                    _settings.DockedSizeIndex,
                    _settings.KeyHeightScale,
                    _settings.EnableSwipeAndSuggestions)
                : KeyboardLayoutMetrics.ComputeCenteredBottomFloatingBounds(
                    workArea,
                    _settings.FloatingWidth,
                    _settings.FloatingHeight,
                    _settings.DockedSizeIndex,
                    _settings.KeyHeightScale,
                    _settings.EnableSwipeAndSuggestions);
            ApplyWindowBounds(centeredBottom);
            SaveCurrentModeBounds();
        }
        else
        {
            var clamped = KeyboardLayoutMetrics.ClampFloatingBounds(new Rect(Left, Top, Width, Height), workArea, minWidthLimit);
            ApplyWindowBounds(clamped);
            SaveCurrentModeBounds();
        }

        _letterCentersDirty = true;
        UpdateResponsiveLayout();
        NativeWindowHelper.EnsureTopMostNoActivate(this, force: true);
    }

    private void Build87KeyLayout()
    {
        KeyboardGrid.RowDefinitions.Clear();
        KeyboardGrid.Children.Clear();
        _keyButtons.Clear();
        _letterButtons.Clear();
        _navClusterRows.Clear();

        // Row 0 = Function row (0.86*), compact separator gap (0.06*), Rows 1..5 = 1.0* each
        KeyboardGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0.86, GridUnitType.Star) });
        KeyboardGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0.06, GridUnitType.Star) });
        for (int i = 0; i < 5; i++)
        {
            KeyboardGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.0, GridUnitType.Star) });
        }

        foreach (var row in KeyboardLayout87.Rows)
        {
            int gridRow = row.RowIndex == 0 ? 0 : row.RowIndex + 1;

            var rowContainer = new Grid();
            var mainCol = new ColumnDefinition { Width = new GridLength(KeyboardLayout87.MainBlockUnits, GridUnitType.Star) };
            var gapCol = new ColumnDefinition { Width = new GridLength(KeyboardLayout87.ClusterGapUnits, GridUnitType.Star) };
            var navCol = new ColumnDefinition { Width = new GridLength(KeyboardLayout87.NavBlockUnits, GridUnitType.Star) };
            rowContainer.ColumnDefinitions.Add(mainCol);
            rowContainer.ColumnDefinitions.Add(gapCol);
            rowContainer.ColumnDefinitions.Add(navCol);

            var mainGrid = row.RowIndex switch
            {
                4 => BuildSwappableMainRow(
                    row.MainBlock.Take(row.MainBlock.Count - 1).ToArray(),
                    KeyboardLayout87.FloatRow4SharedPrefixUnits,
                    row.MainBlock.Skip(row.MainBlock.Count - 1).ToArray(),
                    KeyboardLayout87.FloatRow4ArrowTail,
                    KeyboardLayout87.FloatRow4TailUnits,
                    out _row4DockedTail,
                    out _row4FloatTail),
                5 => BuildSwappableMainRow(
                    row.MainBlock.Take(3).ToArray(),
                    KeyboardLayout87.FloatRow5SharedPrefixUnits,
                    row.MainBlock.Skip(3).ToArray(),
                    KeyboardLayout87.FloatRow5ArrowTail,
                    KeyboardLayout87.FloatRow5TailUnits,
                    out _row5DockedTail,
                    out _row5FloatTail),
                _ => BuildSlotRow(row.MainBlock)
            };
            Grid.SetColumn(mainGrid, 0);
            rowContainer.Children.Add(mainGrid);

            var navGrid = BuildSlotRow(row.NavBlock);
            Grid.SetColumn(navGrid, 2);
            rowContainer.Children.Add(navGrid);

            _navClusterRows.Add((gapCol, navCol, navGrid));

            Grid.SetRow(rowContainer, gridRow);
            KeyboardGrid.Children.Add(rowContainer);
        }
    }

    private Grid BuildSwappableMainRow(
        IReadOnlyList<LayoutSlot> sharedPrefix,
        double sharedPrefixUnits,
        IReadOnlyList<LayoutSlot> dockedTail,
        IReadOnlyList<LayoutSlot> floatTail,
        double tailUnits,
        out Grid dockedTailGrid,
        out Grid floatTailGrid)
    {
        var container = new Grid();
        container.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(sharedPrefixUnits, GridUnitType.Star) });
        container.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(tailUnits, GridUnitType.Star) });

        var prefixGrid = BuildSlotRow(sharedPrefix);
        Grid.SetColumn(prefixGrid, 0);
        container.Children.Add(prefixGrid);

        var tailHost = new Grid();
        Grid.SetColumn(tailHost, 1);

        dockedTailGrid = BuildSlotRow(dockedTail);
        floatTailGrid = BuildSlotRow(floatTail);
        floatTailGrid.Visibility = Visibility.Collapsed;

        tailHost.Children.Add(dockedTailGrid);
        tailHost.Children.Add(floatTailGrid);
        container.Children.Add(tailHost);

        return container;
    }

    private void BuildMobileLayouts()
    {
        _mobileLetterButtons.Clear();
        BuildMobileGridPage(MobileLetterGrid, KeyboardLayout87.MobileLetterRows, registerLetters: true);
        BuildMobileGridPage(MobileSymbolGrid, KeyboardLayout87.MobileSymbolRows, registerLetters: false);
    }

    private void BuildMobileGridPage(Grid targetGrid, IReadOnlyList<IReadOnlyList<LayoutSlot>> rows, bool registerLetters)
    {
        targetGrid.RowDefinitions.Clear();
        targetGrid.Children.Clear();

        for (int r = 0; r < rows.Count; r++)
        {
            targetGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.0, GridUnitType.Star) });
            var rowGrid = BuildSlotRow(rows[r], registerLetters ? _mobileLetterButtons : null);
            Grid.SetRow(rowGrid, r);
            targetGrid.Children.Add(rowGrid);
        }
    }

    private Grid BuildSlotRow(IReadOnlyList<LayoutSlot> slots, Dictionary<char, VirtualKeyButton>? letterRegistry = null)
    {
        var grid = new Grid();
        var targetRegistry = letterRegistry ?? _letterButtons;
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

                if (slot.Key.Role == KeyRole.Letter && slot.Key.Id.Length == 1)
                {
                    targetRegistry[char.ToLowerInvariant(slot.Key.Id[0])] = button;
                }
            }
        }

        return grid;
    }

    private void BuildSuggestionBar()
    {
        SuggestionChipsHost.Children.Clear();
        _suggestionChips.Clear();

        for (int i = 0; i < MaxSuggestionChips; i++)
        {
            int chipIndex = i;
            var label = new TextBlock
            {
                Text = string.Empty,
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontSize = 12.5,
                FontWeight = i == 0 ? FontWeights.SemiBold : FontWeights.Normal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            var chip = new Border
            {
                CornerRadius = new CornerRadius(5),
                Margin = new Thickness(1.5, 1, 1.5, 1),
                Padding = new Thickness(6, 2, 6, 2),
                Cursor = Cursors.Hand,
                Child = label
            };

            BindTap(chip, () => OnSuggestionChipTapped(chipIndex));
            SuggestionChipsHost.Children.Add(chip);
            _suggestionChips.Add((chip, label));
        }
    }

    private void ApplyActiveLayoutVisibility(KeyboardLayoutMode mode)
    {
        bool isMobile = mode == KeyboardLayoutMode.Mobile;
        bool showNavCluster = mode == KeyboardLayoutMode.Docked;

        KeyboardGrid.Visibility = isMobile ? Visibility.Collapsed : Visibility.Visible;
        MobileLetterGrid.Visibility = isMobile && !_isMobileSymbolPage ? Visibility.Visible : Visibility.Collapsed;
        MobileSymbolGrid.Visibility = isMobile && _isMobileSymbolPage ? Visibility.Visible : Visibility.Collapsed;

        foreach (var (gapCol, navCol, navGrid) in _navClusterRows)
        {
            if (showNavCluster)
            {
                gapCol.Width = new GridLength(KeyboardLayout87.ClusterGapUnits, GridUnitType.Star);
                navCol.Width = new GridLength(KeyboardLayout87.NavBlockUnits, GridUnitType.Star);
                navGrid.Visibility = Visibility.Visible;
            }
            else
            {
                gapCol.Width = new GridLength(0, GridUnitType.Pixel);
                navCol.Width = new GridLength(0, GridUnitType.Pixel);
                navGrid.Visibility = Visibility.Collapsed;
            }
        }

        if (_row4DockedTail is not null && _row4FloatTail is not null)
        {
            _row4DockedTail.Visibility = showNavCluster ? Visibility.Visible : Visibility.Collapsed;
            _row4FloatTail.Visibility = showNavCluster ? Visibility.Collapsed : Visibility.Visible;
        }

        if (_row5DockedTail is not null && _row5FloatTail is not null)
        {
            _row5DockedTail.Visibility = showNavCluster ? Visibility.Visible : Visibility.Collapsed;
            _row5FloatTail.Visibility = showNavCluster ? Visibility.Collapsed : Visibility.Visible;
        }

        LayoutBadge.Text = mode switch
        {
            KeyboardLayoutMode.Docked => "87-Key TKL",
            KeyboardLayoutMode.Float => "Compact Float",
            _ => _isMobileSymbolPage ? "Mobile !@#" : "Mobile ABC"
        };

        _letterCentersDirty = true;
        _cachedLetterRects.Clear();
        _lastAppliedKeyScale = -1.0;
        _lastKeyStateSignature = long.MinValue;
    }

    private void ApplySuggestionBarVisibility()
    {
        bool visible = _settings.EnableSwipeAndSuggestions;
        SuggestionStrip.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        SuggestionRowDef.Height = visible
            ? new GridLength(KeyboardLayoutMetrics.SuggestionBarHeight)
            : new GridLength(0);
    }

    private void UpdateResponsiveLayout()
    {
        double gridWidth = KeyboardStage.ActualWidth;
        double gridHeight = KeyboardStage.ActualHeight;
        if (gridWidth <= 0 || gridHeight <= 0)
        {
            return;
        }

        var mode = _settings.GetEffectiveLayoutMode();
        double activeUnits = mode switch
        {
            KeyboardLayoutMode.Docked => KeyboardLayout87.TotalUnits,
            KeyboardLayoutMode.Float => KeyboardLayout87.MainBlockUnits,
            _ => KeyboardLayout87.MobileTotalUnits
        };
        double rowCount = mode == KeyboardLayoutMode.Mobile ? 5.0 : 6.0;

        double scale = KeyboardLayoutMetrics.ComputeKeyVisualScale(gridWidth, gridHeight, activeUnits, rowCount);
        if (Math.Abs(scale - _lastAppliedKeyScale) >= 0.015)
        {
            _lastAppliedKeyScale = scale;
            foreach (var btn in _keyButtons)
            {
                btn.ApplyScale(scale);
            }

            double chipFont = Math.Clamp(12.5 * Math.Min(scale, 1.35), 10.5, 16.0);
            foreach (var (_, label) in _suggestionChips)
            {
                label.FontSize = chipFont;
            }
        }

        // Adapt header density so controls never collide when floating/mobile window is compact.
        double totalWidth = ActualWidth > 0 ? ActualWidth : Width;
        LayoutBadge.Visibility = totalWidth >= 740 ? Visibility.Visible : Visibility.Collapsed;
        BrandLabel.Visibility = totalWidth >= 560 ? Visibility.Visible : Visibility.Collapsed;
        DragPill.Visibility = totalWidth >= 460 ? Visibility.Visible : Visibility.Collapsed;
        TitleRowDef.Height = new GridLength(Math.Clamp(24.0 + (scale - 0.7) * 4.0, 24.0, 30.0));
    }

    private void OnVirtualKeyPressed(KeyDefinition key)
    {
        UserInteractedWithKeyboard?.Invoke();
        if (SettingsPanel.Visibility == Visibility.Visible)
        {
            SettingsPanel.Visibility = Visibility.Collapsed;
            ApplyToolbarButtonStyle(SettingsBtn, SettingsBtnText, false);
        }

        // In Mobile layout, pressing Shift toggles between the Letters page and Symbols page.
        if (key.Id == KeyboardLayout87.MobileSymbolToggleKeyId)
        {
            CancelActiveSwipe();
            _isMobileSymbolPage = !_isMobileSymbolPage;
            ApplyActiveLayoutVisibility(_settings.GetEffectiveLayoutMode());
            UpdateResponsiveLayout();
            return;
        }

        bool hasShortcutMod = _inputEngine.Modifiers.IsActive(ModifierKind.Ctrl) ||
                              _inputEngine.Modifiers.IsActive(ModifierKind.Alt) ||
                              _inputEngine.Modifiers.IsActive(ModifierKind.Win);
        bool shiftBeforeKey = _inputEngine.Modifiers.IsShiftActive;

        // Optional Gboard-style double-Space -> ". " conversion.
        if (key.Id == "Space" && !hasShortcutMod &&
            _doubleSpaceTracker.OnSpacePressed(_settings.DoubleSpacePeriod, DateTime.UtcNow))
        {
            _inputEngine.ReplaceTrailingSpaceWithPeriod();
            _composingWord.Clear();
            _composingCapitalizeFirst = false;
            _lastAutoCommittedReplaceLength = 0;
            RefreshSuggestions();
            RefreshKeyStates();
            return;
        }

        _inputEngine.OnKeyPressed(key);
        UpdateDoubleSpaceTrackerAfterKey(key, hasShortcutMod);
        UpdatePredictionSessionAfterKey(key, shiftBeforeKey, hasShortcutMod);
        RefreshKeyStates();
    }

    private void UpdateDoubleSpaceTrackerAfterKey(KeyDefinition key, bool hasShortcutMod)
    {
        if (key.Role == KeyRole.Modifier || key.Id == "Space")
        {
            return;
        }

        if (hasShortcutMod)
        {
            _doubleSpaceTracker.Reset();
            return;
        }

        if (key.Role == KeyRole.Letter)
        {
            _doubleSpaceTracker.RecordTextInput(key.Label.Length > 0 ? key.Label[0] : 'a');
        }
        else if (key.Role == KeyRole.Character)
        {
            char? ch = !string.IsNullOrEmpty(key.UnicodeText)
                ? key.UnicodeText[0]
                : (key.Label.Length == 1 ? key.Label[0] : null);
            _doubleSpaceTracker.RecordTextInput(ch);
        }
        else
        {
            _doubleSpaceTracker.Reset();
        }
    }

    private void OnVirtualKeyRepeated(KeyDefinition key)
    {
        _inputEngine.OnKeyRepeated(key);
        if (key.Id == "Backspace" && _composingWord.Length > 0)
        {
            _composingWord.Length--;
            _lastAutoCommittedReplaceLength = 0;
            RefreshSuggestions();
        }
    }

    private void OnVirtualKeyReleased(KeyDefinition key)
    {
        _inputEngine.OnKeyReleased(key);
        RefreshKeyStates();
    }

    private void UpdatePredictionSessionAfterKey(KeyDefinition key, bool shiftBeforeKey, bool hasShortcutMod)
    {
        if (!_settings.EnableSwipeAndSuggestions)
        {
            return;
        }

        if (key.Role == KeyRole.Modifier)
        {
            return;
        }

        if (hasShortcutMod)
        {
            ResetPredictionSession();
            return;
        }

        if (key.Role == KeyRole.Letter && key.Id.Length == 1)
        {
            _lastAutoCommittedReplaceLength = 0;
            if (_composingWord.Length == 0)
            {
                _composingCapitalizeFirst = shiftBeforeKey;
            }

            _composingWord.Append(char.ToLowerInvariant(key.Id[0]));
            ScheduleRefreshSuggestions();
            return;
        }

        if (key.Id == "Backspace")
        {
            _lastAutoCommittedReplaceLength = 0;
            if (_composingWord.Length > 0)
            {
                _composingWord.Length--;
            }
            else
            {
                _previousCommittedWord = null;
            }

            ScheduleRefreshSuggestions();
            return;
        }

        if (key.Id == "Space")
        {
            if (_composingWord.Length > 0)
            {
                _previousCommittedWord = _composingWord.ToString();
                _composingWord.Clear();
            }

            _composingCapitalizeFirst = false;
            _lastAutoCommittedReplaceLength = 0;
            ScheduleRefreshSuggestions();
            return;
        }

        // Enter, Tab, Navigation, Punctuation, Function keys reset current word buffer.
        ResetPredictionSession();
    }

    private void ScheduleRefreshSuggestions()
    {
        if (!_settings.EnableSwipeAndSuggestions || _suggestionRefreshPending)
        {
            return;
        }

        _suggestionRefreshPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _suggestionRefreshPending = false;
            if (!_swipeHasGlided)
            {
                RefreshSuggestions();
            }
        });
    }

    private void ResetPredictionSession()
    {
        _composingWord.Clear();
        _composingCapitalizeFirst = false;
        _previousCommittedWord = null;
        _lastAutoCommittedReplaceLength = 0;
        RefreshSuggestions();
    }

    private void RefreshSuggestions(IReadOnlyList<string>? explicitCandidates = null)
    {
        if (!_settings.EnableSwipeAndSuggestions)
        {
            return;
        }

        IReadOnlyList<string> raw = explicitCandidates ??
            (_composingWord.Length > 0
                ? _suggestionEngine.GetPrefixSuggestions(
                    _composingWord.ToString(),
                    _previousCommittedWord,
                    _settings.SuggestionLanguage,
                    MaxSuggestionChips)
                : _suggestionEngine.GetNextWordPredictions(
                    _previousCommittedWord,
                    _settings.SuggestionLanguage,
                    MaxSuggestionChips));

        bool allCaps = _inputEngine.IsCapsLockOn;
        bool capFirst = _composingWord.Length > 0
            ? _composingCapitalizeFirst
            : _inputEngine.Modifiers.IsShiftActive;

        _currentSuggestions.Clear();
        foreach (var word in raw)
        {
            _currentSuggestions.Add(WordSuggestionEngine.ApplyCasing(word, capFirst, allCaps));
        }

        for (int i = 0; i < _suggestionChips.Count; i++)
        {
            var (chip, label) = _suggestionChips[i];
            if (i < _currentSuggestions.Count)
            {
                label.Text = _currentSuggestions[i];
                chip.Visibility = Visibility.Visible;
            }
            else
            {
                label.Text = string.Empty;
                chip.Visibility = Visibility.Hidden;
            }
        }

        StyleSuggestionChips();
    }

    private void StyleSuggestionChips()
    {
        for (int i = 0; i < _suggestionChips.Count; i++)
        {
            var (chip, label) = _suggestionChips[i];
            bool isPrimary = i == 0 && i < _currentSuggestions.Count &&
                             (_composingWord.Length > 0 || _lastAutoCommittedReplaceLength > 0 || _swipeHasGlided);

            chip.Background = isPrimary ? _palette.AccentLatchedBackground : _palette.ToolbarButtonBackground;
            chip.BorderThickness = new Thickness(1);
            chip.BorderBrush = isPrimary ? _palette.AccentBorder : Brushes.Transparent;
            label.Foreground = _palette.HeaderText;
            label.FontWeight = isPrimary ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    private void OnSuggestionChipTapped(int index)
    {
        UserInteractedWithKeyboard?.Invoke();
        if (index < 0 || index >= _currentSuggestions.Count)
        {
            return;
        }

        string chosen = _currentSuggestions[index];
        int replaceLen = _composingWord.Length > 0
            ? _composingWord.Length
            : _lastAutoCommittedReplaceLength;

        _inputEngine.CommitWord(chosen, backspacesToReplace: replaceLen, appendTrailingSpace: true);

        _composingWord.Clear();
        _composingCapitalizeFirst = false;
        _lastAutoCommittedReplaceLength = 0;
        _previousCommittedWord = chosen;
        _doubleSpaceTracker.RecordCommittedWord(chosen);

        RefreshSuggestions();
        RefreshKeyStates();
    }

    // --- Swipe / Glide Typing Engine Wiring ---

    private void WireSwipeTyping()
    {
        KeyboardStage.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (e.StylusDevice is not null || !CanStartSwipe())
            {
                return;
            }

            var pos = e.GetPosition(KeyboardStage);
            var letterBtn = FindLetterButtonAt(pos);
            if (letterBtn is null)
            {
                return;
            }

            if (_swipeTracking)
            {
                ClearSwipeVisualsOnly();
            }

            BeginSwipeTrack(letterBtn, pos, touchId: null);
            KeyboardStage.CaptureMouse();
            e.Handled = true;
        };

        KeyboardStage.PreviewMouseMove += (_, e) =>
        {
            if (!_swipeTracking || _swipeTouchId is not null)
            {
                return;
            }

            UpdateSwipeTrack(e.GetPosition(KeyboardStage));
            e.Handled = true;
        };

        KeyboardStage.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!_swipeTracking || _swipeTouchId is not null)
            {
                return;
            }

            CompleteSwipeTrack();
            if (KeyboardStage.IsMouseCaptured)
            {
                KeyboardStage.ReleaseMouseCapture();
            }

            e.Handled = true;
        };

        KeyboardStage.LostMouseCapture += (_, _) =>
        {
            if (_swipeTracking && _swipeTouchId is null)
            {
                CompleteSwipeTrack();
            }
        };

        KeyboardStage.PreviewTouchDown += (_, e) =>
        {
            if (!CanStartSwipe())
            {
                return;
            }

            var pos = e.GetTouchPoint(KeyboardStage).Position;
            var letterBtn = FindLetterButtonAt(pos);
            if (letterBtn is null)
            {
                return;
            }

            // Support fast two-thumb touch typing: if another finger is only holding an un-glided tap,
            // finish that idle tap tracking and immediately process this new finger's tap.
            if (_swipeTracking)
            {
                if (_swipeHasGlided)
                {
                    return;
                }

                ClearSwipeVisualsOnly();
            }

            BeginSwipeTrack(letterBtn, pos, e.TouchDevice.Id);
            KeyboardStage.CaptureTouch(e.TouchDevice);
            e.Handled = true;
        };

        KeyboardStage.PreviewTouchMove += (_, e) =>
        {
            if (!_swipeTracking || _swipeTouchId != e.TouchDevice.Id)
            {
                return;
            }

            UpdateSwipeTrack(e.GetTouchPoint(KeyboardStage).Position);
            e.Handled = true;
        };

        KeyboardStage.PreviewTouchUp += (_, e) =>
        {
            if (!_swipeTracking || _swipeTouchId != e.TouchDevice.Id)
            {
                return;
            }

            CompleteSwipeTrack();
            KeyboardStage.ReleaseTouchCapture(e.TouchDevice);
            e.Handled = true;
        };

        KeyboardStage.LostTouchCapture += (_, e) =>
        {
            if (_swipeTracking && _swipeTouchId == e.TouchDevice.Id)
            {
                // On Windows 11 WS_EX_NOACTIVATE windows, LostTouchCapture can fire at touch release;
                // commit if the user glided, or cleanly finish if it was an instant tap.
                CompleteSwipeTrack();
            }
        };
    }

    private bool CanStartSwipe()
    {
        if (!_settings.EnableSwipeAndSuggestions)
        {
            return false;
        }

        if (_settings.GetEffectiveLayoutMode() == KeyboardLayoutMode.Mobile && _isMobileSymbolPage)
        {
            return false;
        }

        // Shortcuts (Ctrl+C, Alt+F4, Win+R) must always fire immediately on key-down.
        return !_inputEngine.Modifiers.IsActive(ModifierKind.Ctrl) &&
               !_inputEngine.Modifiers.IsActive(ModifierKind.Alt) &&
               !_inputEngine.Modifiers.IsActive(ModifierKind.Win);
    }

    private void BeginSwipeTrack(VirtualKeyButton startButton, Point pos, int? touchId)
    {
        if (SettingsPanel.Visibility == Visibility.Visible)
        {
            SettingsPanel.Visibility = Visibility.Collapsed;
            ApplyToolbarButtonStyle(SettingsBtn, SettingsBtnText, false);
        }

        _swipeTracking = true;
        _swipeTouchId = touchId;
        _swipeHasGlided = false;
        _swipeHoldRepeated = false;
        _swipeShiftAtStart = _inputEngine.Modifiers.IsShiftActive;
        _swipeAllCapsAtStart = _inputEngine.IsCapsLockOn;
        _swipeStartPos = pos;
        _swipeStartButton = startButton;
        _swipeHoverButton = startButton;

        _swipeRawPoints.Clear();
        _swipeRawPoints.Add(pos);
        _swipeVisitedKeys.Clear();
        _swipeVisitedKeys.Add(char.ToLowerInvariant(startButton.KeyDefinition.Id[0]));

        SwipeTrailPolyline.Points.Clear();
        startButton.SetExternalHighlight(true);

        // Gboard-style instant typing: dispatch the tapped letter immediately on Down so
        // normal tapping works 100% reliably on both mouse and Windows touchscreens while
        // building live word suggestions. If the user glides onto other keys, the single
        // initial character is cleanly replaced with the decoded swiped word on release.
        OnVirtualKeyPressed(startButton.KeyDefinition);
        OnVirtualKeyReleased(startButton.KeyDefinition);
        _swipeInitialCharSent = true;

        _swipeHoldTimer.Interval = TimeSpan.FromMilliseconds(420);
        _swipeHoldTimer.Start();
    }

    private void UpdateSwipeTrack(Point pos)
    {
        if (_swipeRawPoints.Count == 0 || _swipeHoldRepeated)
        {
            return;
        }

        var last = _swipeRawPoints[^1];
        double stepDx = pos.X - last.X;
        double stepDy = pos.Y - last.Y;
        if (stepDx * stepDx + stepDy * stepDy < 9.0)
        {
            return;
        }

        _swipeRawPoints.Add(pos);
        var hitBtn = FindLetterButtonAt(pos);

        double startDx = pos.X - _swipeStartPos.X;
        double startDy = pos.Y - _swipeStartPos.Y;
        double distFromStart = Math.Sqrt(startDx * startDx + startDy * startDy);

        if (!_swipeHasGlided &&
            hitBtn is not null &&
            hitBtn != _swipeStartButton &&
            distFromStart >= SwipeActivationDistanceDip)
        {
            _swipeHasGlided = true;
            _swipeHoldTimer.Stop();
            _swipeStartButton?.SetExternalHighlight(false);

            foreach (var p in _swipeRawPoints)
            {
                SwipeTrailPolyline.Points.Add(p);
            }
        }
        else if (_swipeHasGlided)
        {
            SwipeTrailPolyline.Points.Add(pos);
            if (SwipeTrailPolyline.Points.Count > 52)
            {
                SwipeTrailPolyline.Points.RemoveAt(0);
            }
        }

        if (_swipeHasGlided && hitBtn is not null)
        {
            if (_swipeHoverButton != hitBtn)
            {
                _swipeHoverButton?.SetExternalHighlight(false);
                _swipeHoverButton = hitBtn;
                _swipeHoverButton.SetExternalHighlight(true);
            }

            char ch = char.ToLowerInvariant(hitBtn.KeyDefinition.Id[0]);
            if (_swipeVisitedKeys.Count == 0 || _swipeVisitedKeys[^1] != ch)
            {
                _swipeVisitedKeys.Add(ch);
            }

            if ((DateTime.UtcNow - _lastLiveDecodeUtc).TotalMilliseconds >= 65)
            {
                _lastLiveDecodeUtc = DateTime.UtcNow;
                var live = DecodeCurrentSwipePath();
                if (live.Count > 0)
                {
                    RefreshSuggestions(live);
                }
            }
        }
    }

    private void CompleteSwipeTrack()
    {
        _swipeHoldTimer.Stop();
        bool glided = _swipeHasGlided;
        bool initialCharSent = _swipeInitialCharSent;
        bool shiftAtStart = _swipeShiftAtStart;
        bool allCapsAtStart = _swipeAllCapsAtStart;
        int visitedCount = _swipeVisitedKeys.Count;

        ClearSwipeVisualsOnly();

        if (!glided || visitedCount < 2)
        {
            // Normal tap was already dispatched immediately on Down; nothing else to send.
            return;
        }

        var candidates = DecodeCurrentSwipePath();
        if (candidates.Count == 0)
        {
            RefreshSuggestions();
            return;
        }

        string topWord = WordSuggestionEngine.ApplyCasing(candidates[0], shiftAtStart, allCapsAtStart);

        // Replace ONLY the 1 initial letter dispatched on swipe-down (preserving any earlier typed text).
        int replaceLen = initialCharSent ? 1 : 0;
        if (initialCharSent && _composingWord.Length > 0)
        {
            _composingWord.Length--;
        }

        bool needsLeadingSpace = _composingWord.Length > 0;
        string commitText = needsLeadingSpace ? " " + topWord : topWord;
        _inputEngine.CommitWord(commitText, backspacesToReplace: replaceLen, appendTrailingSpace: true);

        _composingWord.Clear();
        _composingCapitalizeFirst = false;
        _previousCommittedWord = topWord;
        _lastAutoCommittedReplaceLength = topWord.Length + 1;
        _doubleSpaceTracker.RecordCommittedWord(topWord);

        RefreshSuggestions(candidates);
        RefreshKeyStates();
    }

    private void CancelActiveSwipe()
    {
        _swipeHoldTimer.Stop();
        ClearSwipeVisualsOnly();
    }

    private void ClearSwipeVisualsOnly()
    {
        _swipeTracking = false;
        _swipeTouchId = null;
        _swipeHasGlided = false;
        _swipeHoldRepeated = false;
        _swipeInitialCharSent = false;
        _swipeStartButton?.SetExternalHighlight(false);
        _swipeHoverButton?.SetExternalHighlight(false);
        _swipeStartButton = null;
        _swipeHoverButton = null;
        SwipeTrailPolyline.Points.Clear();
    }

    private void OnSwipeHoldTimerTick(object? sender, EventArgs e)
    {
        if (!_swipeTracking || _swipeHasGlided || _swipeStartButton is null)
        {
            _swipeHoldTimer.Stop();
            return;
        }

        _swipeHoldRepeated = true;
        _swipeHoldTimer.Interval = TimeSpan.FromMilliseconds(45);
        OnVirtualKeyRepeated(_swipeStartButton.KeyDefinition);
        if (_swipeStartButton.KeyDefinition.Role == KeyRole.Letter && _swipeStartButton.KeyDefinition.Id.Length == 1)
        {
            _composingWord.Append(char.ToLowerInvariant(_swipeStartButton.KeyDefinition.Id[0]));
            RefreshSuggestions();
        }
    }

    private IReadOnlyList<string> DecodeCurrentSwipePath()
    {
        EnsureLetterKeyCentersUpdated();
        if (_letterBlockBounds.IsEmpty || _letterBlockBounds.Width <= 1 || _letterBlockBounds.Height <= 1)
        {
            return [];
        }

        var normalized = new List<Point>(_swipeRawPoints.Count);
        foreach (var pt in _swipeRawPoints)
        {
            double nx = (pt.X - _letterBlockBounds.Left) / _letterBlockBounds.Width;
            double ny = (pt.Y - _letterBlockBounds.Top) / _letterBlockBounds.Height;
            normalized.Add(new Point(nx, ny));
        }

        return _suggestionEngine.DecodeSwipe(
            normalized,
            _swipeVisitedKeys,
            _previousCommittedWord,
            _settings.SuggestionLanguage,
            MaxSuggestionChips);
    }

    private void EnsureLetterKeyCentersUpdated()
    {
        var activeMap = _settings.GetEffectiveLayoutMode() == KeyboardLayoutMode.Mobile
            ? _mobileLetterButtons
            : _letterButtons;

        if (!_letterCentersDirty || activeMap.Count == 0 || KeyboardStage.ActualWidth <= 0)
        {
            return;
        }

        double minX = double.MaxValue, minY = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue;
        var rawCenters = new Dictionary<char, Point>(activeMap.Count);
        _cachedLetterRects.Clear();

        foreach (var (ch, btn) in activeMap)
        {
            if (btn.ActualWidth <= 0 || btn.ActualHeight <= 0 || !btn.IsVisible)
            {
                _cachedLetterRects.Clear();
                return;
            }

            var topLeft = btn.TransformToAncestor(KeyboardStage).Transform(new Point(0, 0));
            var rect = new Rect(topLeft.X, topLeft.Y, btn.ActualWidth, btn.ActualHeight);
            _cachedLetterRects.Add((rect, btn));
            var center = new Point(topLeft.X + btn.ActualWidth / 2.0, topLeft.Y + btn.ActualHeight / 2.0);
            rawCenters[ch] = center;

            minX = Math.Min(minX, topLeft.X);
            minY = Math.Min(minY, topLeft.Y);
            maxX = Math.Max(maxX, topLeft.X + btn.ActualWidth);
            maxY = Math.Max(maxY, topLeft.Y + btn.ActualHeight);
        }

        double w = maxX - minX;
        double h = maxY - minY;
        if (w <= 1 || h <= 1)
        {
            return;
        }

        _letterBlockBounds = new Rect(minX, minY, w, h);
        var normalizedCenters = new Dictionary<char, Point>(rawCenters.Count);
        foreach (var (ch, pt) in rawCenters)
        {
            normalizedCenters[ch] = new Point((pt.X - minX) / w, (pt.Y - minY) / h);
        }

        _suggestionEngine.SwipeDecoder.UpdateKeyCenters(normalizedCenters);
        _letterCentersDirty = false;
    }

    private VirtualKeyButton? FindLetterButtonAt(Point posInStage)
    {
        // Fast O(26) cached rect check (< 1 microsecond) instead of full WPF VisualTreeHelper.HitTest.
        EnsureLetterKeyCentersUpdated();
        if (_cachedLetterRects.Count > 0)
        {
            for (int i = 0; i < _cachedLetterRects.Count; i++)
            {
                if (_cachedLetterRects[i].Bounds.Contains(posInStage))
                {
                    return _cachedLetterRects[i].Button;
                }
            }

            return null;
        }

        var hit = VisualTreeHelper.HitTest(KeyboardStage, posInStage);
        var current = hit?.VisualHit;
        while (current is not null && current != KeyboardStage)
        {
            if (current is VirtualKeyButton btn)
            {
                return btn.KeyDefinition.Role == KeyRole.Letter ? btn : null;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    private void RefreshKeyStates() => RefreshKeyStates(force: false);

    private void RefreshKeyStates(bool force)
    {
        var mods = _inputEngine.Modifiers;
        bool shiftActive = mods.IsShiftActive;
        bool capsOn = _inputEngine.IsCapsLockOn;
        bool scrollOn = _inputEngine.IsScrollLockOn;

        var shiftLatch = mods.GetLatchState(ModifierKind.Shift);
        var ctrlLatch = mods.GetLatchState(ModifierKind.Ctrl);
        var altLatch = mods.GetLatchState(ModifierKind.Alt);
        var winLatch = mods.GetLatchState(ModifierKind.Win);

        bool shiftHeld = mods.IsHeld(ModifierKind.Shift);
        bool ctrlHeld = mods.IsHeld(ModifierKind.Ctrl);
        bool altHeld = mods.IsHeld(ModifierKind.Alt);
        bool winHeld = mods.IsHeld(ModifierKind.Win);

        long signature =
            (shiftActive ? 1L : 0L) |
            ((capsOn ? 1L : 0L) << 1) |
            ((scrollOn ? 1L : 0L) << 2) |
            ((long)shiftLatch << 3) |
            ((long)ctrlLatch << 5) |
            ((long)altLatch << 7) |
            ((long)winLatch << 9) |
            ((shiftHeld ? 1L : 0L) << 11) |
            ((ctrlHeld ? 1L : 0L) << 12) |
            ((altHeld ? 1L : 0L) << 13) |
            ((winHeld ? 1L : 0L) << 14);

        if (!force && signature == _lastKeyStateSignature)
        {
            return;
        }

        _lastKeyStateSignature = signature;

        foreach (var btn in _keyButtons)
        {
            if (!btn.IsVisible)
            {
                continue;
            }

            var kind = btn.KeyDefinition.Modifier;
            var latchState = kind switch
            {
                ModifierKind.Shift => shiftLatch,
                ModifierKind.Ctrl => ctrlLatch,
                ModifierKind.Alt => altLatch,
                ModifierKind.Win => winLatch,
                _ => ModifierLatchState.Off
            };
            bool held = kind switch
            {
                ModifierKind.Shift => shiftHeld,
                ModifierKind.Ctrl => ctrlHeld,
                ModifierKind.Alt => altHeld,
                ModifierKind.Win => winHeld,
                _ => false
            };

            btn.UpdateDynamicState(shiftActive, capsOn, scrollOn, latchState, held);
        }

        var badges = new List<string>(6);
        if (mods.IsActive(ModifierKind.Ctrl)) badges.Add(ctrlLatch == ModifierLatchState.Locked ? "CTRL🔒" : "CTRL");
        if (mods.IsActive(ModifierKind.Alt)) badges.Add(altLatch == ModifierLatchState.Locked ? "ALT🔒" : "ALT");
        if (shiftActive) badges.Add(shiftLatch == ModifierLatchState.Locked ? "SHIFT🔒" : "SHIFT");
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
            var currentMode = _settings.GetEffectiveLayoutMode();
            if (currentMode != KeyboardLayoutMode.Docked)
            {
                SaveCurrentModeBounds();
            }

            var nextMode = currentMode switch
            {
                KeyboardLayoutMode.Docked => KeyboardLayoutMode.Float,
                KeyboardLayoutMode.Float => KeyboardLayoutMode.Mobile,
                _ => KeyboardLayoutMode.Docked
            };

            _isMobileSymbolPage = false;
            _settings.SetLayoutMode(nextMode);
            ApplyLayoutVisualChrome(nextMode);
            ApplySuggestionBarVisibility();

            var workArea = NativeWindowHelper.GetWindowMonitorWorkAreaDips(this);
            if (nextMode == KeyboardLayoutMode.Docked)
            {
                PositionWindow();
            }
            else if (nextMode == KeyboardLayoutMode.Float)
            {
                MinWidth = Math.Min(KeyboardLayoutMetrics.MinFloatingWidth, Math.Max(280.0, workArea.Width));
                var centeredBottom = KeyboardLayoutMetrics.ComputeCenteredBottomFloatingBounds(
                    workArea,
                    _settings.FloatingWidth,
                    _settings.FloatingHeight,
                    _settings.DockedSizeIndex,
                    _settings.KeyHeightScale,
                    _settings.EnableSwipeAndSuggestions);
                ApplyWindowBounds(centeredBottom);
                SaveCurrentModeBounds();
            }
            else
            {
                MinWidth = Math.Min(KeyboardLayoutMetrics.MinMobileWidth, Math.Max(260.0, workArea.Width));
                var centeredBottom = KeyboardLayoutMetrics.ComputeCenteredBottomMobileBounds(
                    workArea,
                    _settings.MobileWidth,
                    _settings.MobileHeight,
                    _settings.DockedSizeIndex,
                    _settings.KeyHeightScale,
                    _settings.EnableSwipeAndSuggestions);
                ApplyWindowBounds(centeredBottom);
                SaveCurrentModeBounds();
            }

            UpdateToolbarLabels();
            ApplyTheme();
            NativeWindowHelper.EnsureTopMostNoActivate(this, force: true);
            SettingsChanged?.Invoke();
        });

        BindTap(SizeCycleBtn, () =>
        {
            _settings.DockedSizeIndex = (_settings.DockedSizeIndex + 1) % SizeLabels.Length;
            var mode = _settings.GetEffectiveLayoutMode();

            if (mode != KeyboardLayoutMode.Docked)
            {
                var workArea = NativeWindowHelper.GetWindowMonitorWorkAreaDips(this);
                var preset = mode == KeyboardLayoutMode.Mobile
                    ? KeyboardLayoutMetrics.ComputeDefaultMobileBounds(
                        workArea,
                        _settings.DockedSizeIndex,
                        _settings.KeyHeightScale,
                        _settings.EnableSwipeAndSuggestions)
                    : KeyboardLayoutMetrics.ComputeDefaultFloatingBounds(
                        workArea,
                        _settings.DockedSizeIndex,
                        _settings.KeyHeightScale,
                        _settings.EnableSwipeAndSuggestions);
                double centerX = Left + Width / 2.0;
                double centerY = Top + Height / 2.0;
                var centered = new Rect(centerX - preset.Width / 2.0, centerY - preset.Height / 2.0, preset.Width, preset.Height);
                double minW = mode == KeyboardLayoutMode.Mobile ? KeyboardLayoutMetrics.MinMobileWidth : KeyboardLayoutMetrics.MinFloatingWidth;
                var clamped = KeyboardLayoutMetrics.ClampFloatingBounds(centered, workArea, minW);
                ApplyWindowBounds(clamped);
                SaveCurrentModeBounds();
            }
            else
            {
                PositionWindow();
            }

            UpdateToolbarLabels();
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

        BindTap(LangModeBtn, CycleSuggestionLanguage);

        BindTap(SettingsBtn, () =>
        {
            SettingsPanel.Visibility = SettingsPanel.Visibility == Visibility.Visible
                ? Visibility.Collapsed
                : Visibility.Visible;
            UpdateSettingsMenuLabels();
            ApplyTheme();
        });

        BindTap(KeyHeightDownBtn, () => AdjustKeyHeightScale(-0.05));
        BindTap(KeyHeightUpBtn, () => AdjustKeyHeightScale(+0.05));

        BindTap(MenuSwipeToggleBtn, () =>
        {
            _settings.EnableSwipeAndSuggestions = !_settings.EnableSwipeAndSuggestions;
            if (!_settings.EnableSwipeAndSuggestions)
            {
                CancelActiveSwipe();
                ResetPredictionSession();
            }

            ApplySuggestionBarVisibility();
            PositionWindow();
            UpdateSettingsMenuLabels();
            ApplyTheme();
            RefreshSuggestions();
            SettingsChanged?.Invoke();
        });

        BindTap(MenuDoubleSpaceBtn, () =>
        {
            _settings.DoubleSpacePeriod = !_settings.DoubleSpacePeriod;
            _doubleSpaceTracker.Reset();
            UpdateSettingsMenuLabels();
            ApplyTheme();
            SettingsChanged?.Invoke();
        });

        BindTap(MenuKeyBordersBtn, () =>
        {
            _settings.ShowKeyBorders = !_settings.ShowKeyBorders;
            UpdateSettingsMenuLabels();
            ApplyTheme();
            SettingsChanged?.Invoke();
        });

        BindTap(MenuLangCycleBtn, CycleSuggestionLanguage);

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

        BindTap(MenuUIAccessBtn, () =>
        {
            if (_isUIAccessActive)
            {
                return;
            }

            SettingsPanel.Visibility = Visibility.Collapsed;
            ApplyTheme();
            LaunchUIAccessInstaller();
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

    private void AdjustKeyHeightScale(double delta)
    {
        double prev = _settings.KeyHeightScale;
        double next = Math.Round(KeyboardLayoutMetrics.ClampKeyHeightScale(prev + delta), 2);
        if (Math.Abs(next - prev) < 0.001)
        {
            return;
        }

        _settings.KeyHeightScale = next;

        if (_settings.GetEffectiveLayoutMode() == KeyboardLayoutMode.Docked)
        {
            PositionWindow();
        }
        else
        {
            // Scale current floating/mobile height proportionally around the bottom edge so user sees instant live feedback.
            var workArea = NativeWindowHelper.GetWindowMonitorWorkAreaDips(this);
            double ratio = next / Math.Max(0.5, prev);
            double newHeight = Math.Clamp(Height * ratio, KeyboardLayoutMetrics.MinFloatingHeight, workArea.Height * 0.85);
            double newTop = Math.Max(workArea.Top, Top + (Height - newHeight));
            double minW = _settings.GetEffectiveLayoutMode() == KeyboardLayoutMode.Mobile
                ? KeyboardLayoutMetrics.MinMobileWidth
                : KeyboardLayoutMetrics.MinFloatingWidth;
            var updated = KeyboardLayoutMetrics.ClampFloatingBounds(new Rect(Left, newTop, Width, newHeight), workArea, minW);
            ApplyWindowBounds(updated);
            SaveCurrentModeBounds();
        }

        UpdateSettingsMenuLabels();
        SettingsChanged?.Invoke();
    }

    private void CycleSuggestionLanguage()
    {
        _settings.SuggestionLanguage = _settings.SuggestionLanguage switch
        {
            SuggestionLanguageMode.Bilingual => SuggestionLanguageMode.Vietnamese,
            SuggestionLanguageMode.Vietnamese => SuggestionLanguageMode.English,
            _ => SuggestionLanguageMode.Bilingual
        };

        UpdateToolbarLabels();
        UpdateSettingsMenuLabels();
        ApplyTheme();
        RefreshSuggestions();
        SettingsChanged?.Invoke();
    }

    private void LaunchUIAccessInstaller()
    {
        try
        {
            string? scriptPath = FindInstallUIAccessScript();
            if (scriptPath is null)
            {
                return;
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{scriptPath}\"",
                UseShellExecute = true,
                Verb = "runas"
            });
        }
        catch
        {
            // User may cancel UAC prompt; ignore cleanly.
        }
    }

    private static string? FindInstallUIAccessScript()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 6 && dir is not null; i++)
        {
            string candidate = Path.Combine(dir.FullName, "Install-UIAccess.ps1");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        return null;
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
            if (e.StylusDevice is not null || IsClickInsideToolbarButton(e.OriginalSource as DependencyObject))
            {
                return;
            }

            StartDrag(NativeWindowHelper.GetCursorScreenPosition(), e.GetPosition(this).X, touchId: null);
            TitleStrip.CaptureMouse();
            e.Handled = true;
        };

        TitleStrip.PreviewMouseMove += (_, e) =>
        {
            if (!_isDraggingWindow || _dragTouchId is not null)
            {
                return;
            }

            MoveDrag(NativeWindowHelper.GetCursorScreenPosition());
            e.Handled = true;
        };

        TitleStrip.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!_isDraggingWindow || _dragTouchId is not null)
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

        TitleStrip.LostMouseCapture += (_, _) =>
        {
            if (_isDraggingWindow && _dragTouchId is null)
            {
                EndDrag();
            }
        };

        TitleStrip.PreviewTouchDown += (_, e) =>
        {
            if (IsClickInsideToolbarButton(e.OriginalSource as DependencyObject))
            {
                return;
            }

            var touchPos = e.GetTouchPoint(this).Position;
            StartDrag(PointToScreen(touchPos), touchPos.X, e.TouchDevice.Id);
            TitleStrip.CaptureTouch(e.TouchDevice);
            e.Handled = true;
        };

        TitleStrip.PreviewTouchMove += (_, e) =>
        {
            if (!_isDraggingWindow || _dragTouchId != e.TouchDevice.Id)
            {
                return;
            }

            MoveDrag(PointToScreen(e.GetTouchPoint(this).Position));
            e.Handled = true;
        };

        TitleStrip.PreviewTouchUp += (_, e) =>
        {
            if (!_isDraggingWindow || _dragTouchId != e.TouchDevice.Id)
            {
                return;
            }

            EndDrag();
            TitleStrip.ReleaseTouchCapture(e.TouchDevice);
            e.Handled = true;
        };

        TitleStrip.LostTouchCapture += (_, e) =>
        {
            if (_isDraggingWindow && _dragTouchId == e.TouchDevice.Id)
            {
                EndDrag();
            }
        };

        // Wire all 8 Floating mode resize handles (4 edges + 4 corners) for both Mouse & Touch.
        BindResizeHandle(ResizeLeft, ResizeEdges.Left);
        BindResizeHandle(ResizeRight, ResizeEdges.Right);
        BindResizeHandle(ResizeTop, ResizeEdges.Top);
        BindResizeHandle(ResizeBottom, ResizeEdges.Bottom);
        BindResizeHandle(ResizeTopLeft, ResizeEdges.TopLeft);
        BindResizeHandle(ResizeTopRight, ResizeEdges.TopRight);
        BindResizeHandle(ResizeBottomLeft, ResizeEdges.BottomLeft);
        BindResizeHandle(ResizeBottomRight, ResizeEdges.BottomRight);
    }

    private void BindResizeHandle(FrameworkElement handle, ResizeEdges edges)
    {
        handle.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (_settings.IsDocked || e.StylusDevice is not null)
            {
                return;
            }

            StartResize(edges, NativeWindowHelper.GetCursorScreenPosition(), touchId: null);
            handle.CaptureMouse();
            e.Handled = true;
        };

        handle.PreviewMouseMove += (_, e) =>
        {
            if (!_isResizingWindow || _resizeTouchId is not null)
            {
                return;
            }

            MoveResize(NativeWindowHelper.GetCursorScreenPosition());
            e.Handled = true;
        };

        handle.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!_isResizingWindow || _resizeTouchId is not null)
            {
                return;
            }

            EndResize();
            if (handle.IsMouseCaptured)
            {
                handle.ReleaseMouseCapture();
            }

            e.Handled = true;
        };

        handle.LostMouseCapture += (_, _) =>
        {
            if (_isResizingWindow && _resizeTouchId is null)
            {
                EndResize();
            }
        };

        handle.PreviewTouchDown += (_, e) =>
        {
            if (_settings.IsDocked)
            {
                return;
            }

            StartResize(edges, PointToScreen(e.GetTouchPoint(this).Position), e.TouchDevice.Id);
            handle.CaptureTouch(e.TouchDevice);
            e.Handled = true;
        };

        handle.PreviewTouchMove += (_, e) =>
        {
            if (!_isResizingWindow || _resizeTouchId != e.TouchDevice.Id)
            {
                return;
            }

            MoveResize(PointToScreen(e.GetTouchPoint(this).Position));
            e.Handled = true;
        };

        handle.PreviewTouchUp += (_, e) =>
        {
            if (!_isResizingWindow || _resizeTouchId != e.TouchDevice.Id)
            {
                return;
            }

            EndResize();
            handle.ReleaseTouchCapture(e.TouchDevice);
            e.Handled = true;
        };

        handle.LostTouchCapture += (_, e) =>
        {
            if (_isResizingWindow && _resizeTouchId == e.TouchDevice.Id)
            {
                EndResize();
            }
        };
    }

    private void StartDrag(Point screenPt, double localPointerX, int? touchId)
    {
        UserInteractedWithKeyboard?.Invoke();
        if (_settings.IsDocked)
        {
            // Dragging the header smoothly detaches into compact Floating mode (without right nav keys).
            var workArea = NativeWindowHelper.GetWindowMonitorWorkAreaDips(this);
            double grabRatio = Width > 0 ? Math.Clamp(localPointerX / Width, 0.1, 0.9) : 0.5;
            double pointerAbsX = Left + localPointerX;

            var targetSize = (_settings.FloatingWidth is double fw && _settings.FloatingHeight is double fh)
                ? new Rect(0, 0, fw, fh)
                : KeyboardLayoutMetrics.ComputeDefaultFloatingBounds(
                    workArea,
                    _settings.DockedSizeIndex,
                    _settings.KeyHeightScale,
                    _settings.EnableSwipeAndSuggestions);

            double newLeft = pointerAbsX - targetSize.Width * grabRatio;
            var detached = KeyboardLayoutMetrics.ClampFloatingBounds(
                new Rect(newLeft, Top, targetSize.Width, targetSize.Height),
                workArea);

            _settings.SetLayoutMode(KeyboardLayoutMode.Float);
            ApplyLayoutVisualChrome(KeyboardLayoutMode.Float);
            ApplyWindowBounds(detached);
            UpdateToolbarLabels();
            ApplyTheme();
        }

        _isDraggingWindow = true;
        _dragTouchId = touchId;
        _dragStartScreen = screenPt;
        _dragStartLeft = Left;
        _dragStartTop = Top;
    }

    private void MoveDrag(Point currentScreenPt)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        double dx = (currentScreenPt.X - _dragStartScreen.X) / (dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0);
        double dy = (currentScreenPt.Y - _dragStartScreen.Y) / (dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0);

        Left = _dragStartLeft + dx;
        Top = _dragStartTop + dy;
    }

    private void EndDrag()
    {
        _isDraggingWindow = false;
        _dragTouchId = null;
        SaveCurrentModeBounds();
        NativeWindowHelper.EnsureTopMostNoActivate(this, force: true);
        SettingsChanged?.Invoke();
    }

    private void StartResize(ResizeEdges edges, Point screenPt, int? touchId)
    {
        UserInteractedWithKeyboard?.Invoke();
        _isResizingWindow = true;
        _resizeTouchId = touchId;
        _activeResizeEdges = edges;
        _resizeStartScreen = screenPt;
        _resizeStartBounds = new Rect(Left, Top, Width, Height);
        _resizeWorkArea = NativeWindowHelper.GetWindowMonitorWorkAreaDips(this);
    }

    private void MoveResize(Point currentScreenPt)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        double scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        double scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

        double dx = (currentScreenPt.X - _resizeStartScreen.X) / scaleX;
        double dy = (currentScreenPt.Y - _resizeStartScreen.Y) / scaleY;

        double minW = _settings.GetEffectiveLayoutMode() == KeyboardLayoutMode.Mobile
            ? KeyboardLayoutMetrics.MinMobileWidth
            : KeyboardLayoutMetrics.MinFloatingWidth;

        var resized = KeyboardLayoutMetrics.ComputeResizedBounds(
            _resizeStartBounds,
            _activeResizeEdges,
            dx,
            dy,
            _resizeWorkArea,
            minW);

        ApplyWindowBounds(resized);
    }

    private void EndResize()
    {
        _isResizingWindow = false;
        _resizeTouchId = null;
        _activeResizeEdges = ResizeEdges.None;
        SaveCurrentModeBounds();
        NativeWindowHelper.EnsureTopMostNoActivate(this, force: true);
        SettingsChanged?.Invoke();
    }

    private void SaveCurrentModeBounds()
    {
        var mode = _settings.GetEffectiveLayoutMode();
        if (mode == KeyboardLayoutMode.Mobile)
        {
            _settings.MobileLeft = Left;
            _settings.MobileTop = Top;
            _settings.MobileWidth = Width;
            _settings.MobileHeight = Height;
        }
        else if (mode == KeyboardLayoutMode.Float)
        {
            _settings.FloatingLeft = Left;
            _settings.FloatingTop = Top;
            _settings.FloatingWidth = Width;
            _settings.FloatingHeight = Height;
        }

        _settings.KeyboardHeight = Height;
    }

    private void ApplyWindowBounds(Rect bounds)
    {
        Left = bounds.Left;
        Top = bounds.Top;
        Width = bounds.Width;
        Height = bounds.Height;
    }

    private void ApplyLayoutVisualChrome(KeyboardLayoutMode mode)
    {
        ApplyActiveLayoutVisibility(mode);

        if (mode == KeyboardLayoutMode.Docked)
        {
            OuterSurface.Margin = new Thickness(0);
            OuterSurface.CornerRadius = new CornerRadius(10, 10, 0, 0);
            OuterSurface.BorderThickness = new Thickness(0, 1, 0, 0);
            OuterSurface.Padding = new Thickness(4, 2, 4, 3);
            FloatingShadowLayer.Visibility = Visibility.Collapsed;
            ResizeHandlesLayer.Visibility = Visibility.Collapsed;
        }
        else
        {
            OuterSurface.Margin = new Thickness(6, 6, 6, 2);
            OuterSurface.CornerRadius = new CornerRadius(10);
            OuterSurface.BorderThickness = new Thickness(1);
            OuterSurface.Padding = new Thickness(5, 3, 5, 5);
            FloatingShadowLayer.Visibility = Visibility.Visible;
            ResizeHandlesLayer.Visibility = Visibility.Visible;
        }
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

            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    private void PositionWindow(IntPtr preferredTargetHwnd = default)
    {
        var workArea = NativeWindowHelper.GetActiveMonitorWorkAreaDips(this, preferredTargetHwnd);
        _lastKnownWorkArea = workArea;
        var mode = _settings.GetEffectiveLayoutMode();

        double minW = mode == KeyboardLayoutMode.Mobile
            ? KeyboardLayoutMetrics.MinMobileWidth
            : KeyboardLayoutMetrics.MinFloatingWidth;
        MinWidth = Math.Min(minW, Math.Max(260.0, workArea.Width));
        MinHeight = Math.Min(KeyboardLayoutMetrics.MinFloatingHeight, Math.Max(160.0, workArea.Height * 0.45));

        ApplyLayoutVisualChrome(mode);
        ApplySuggestionBarVisibility();

        if (mode == KeyboardLayoutMode.Docked)
        {
            var docked = KeyboardLayoutMetrics.ComputeDockedBounds(
                workArea,
                _settings.DockedSizeIndex,
                _settings.KeyHeightScale,
                _settings.EnableSwipeAndSuggestions);
            ApplyWindowBounds(docked);
        }
        else if (mode == KeyboardLayoutMode.Mobile)
        {
            Rect mobile;
            if (_settings.MobileLeft is double ml &&
                _settings.MobileTop is double mt &&
                _settings.MobileWidth is double mw &&
                mw >= 260)
            {
                double mh = _settings.MobileHeight ?? _settings.KeyboardHeight;
                mobile = KeyboardLayoutMetrics.ClampFloatingBounds(new Rect(ml, mt, mw, mh), workArea, KeyboardLayoutMetrics.MinMobileWidth);
            }
            else
            {
                mobile = KeyboardLayoutMetrics.ComputeDefaultMobileBounds(
                    workArea,
                    _settings.DockedSizeIndex,
                    _settings.KeyHeightScale,
                    _settings.EnableSwipeAndSuggestions);
            }

            ApplyWindowBounds(mobile);
        }
        else
        {
            Rect floating;
            if (_settings.FloatingLeft is double fl &&
                _settings.FloatingTop is double ft &&
                _settings.FloatingWidth is double fw &&
                fw >= 300)
            {
                double fh = _settings.FloatingHeight ?? _settings.KeyboardHeight;
                floating = KeyboardLayoutMetrics.ClampFloatingBounds(new Rect(fl, ft, fw, fh), workArea);
            }
            else
            {
                floating = KeyboardLayoutMetrics.ComputeDefaultFloatingBounds(
                    workArea,
                    _settings.DockedSizeIndex,
                    _settings.KeyHeightScale,
                    _settings.EnableSwipeAndSuggestions);
            }

            ApplyWindowBounds(floating);
        }
    }

    private void UpdateToolbarLabels()
    {
        var mode = _settings.GetEffectiveLayoutMode();
        AutoShowBtnText.Text = _settings.AutoShowOnTextFocus ? "Auto: ON" : "Auto: OFF";
        DockToggleBtnText.Text = mode switch
        {
            KeyboardLayoutMode.Docked => "Docked",
            KeyboardLayoutMode.Float => "Float",
            _ => "Mobile"
        };
        SizeCycleBtnText.Text = SizeLabels[Math.Clamp(_settings.DockedSizeIndex, 0, SizeLabels.Length - 1)];
        ThemeCycleBtnText.Text = _settings.Theme switch
        {
            AppThemePreference.Dark => "☾",
            AppThemePreference.Light => "☀",
            _ => "◐"
        };
        LangModeBtnText.Text = _settings.SuggestionLanguage switch
        {
            SuggestionLanguageMode.Vietnamese => "VI",
            SuggestionLanguageMode.English => "EN",
            _ => "EN|VI"
        };
        ResizeHandlesLayer.Visibility = mode == KeyboardLayoutMode.Docked ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ApplyToolbarButtonStyle(Border button, TextBlock label, bool active)
    {
        button.Background = active ? _palette.AccentLatchedBackground : _palette.ToolbarButtonBackground;
        button.BorderThickness = new Thickness(1);
        button.BorderBrush = active ? _palette.AccentBorder : Brushes.Transparent;
        label.Foreground = _palette.HeaderText;
    }

    private void ApplyMenuItemStyle(Border item, TextBlock label, bool active)
    {
        item.Background = active ? _palette.AccentLatchedBackground : _palette.ToolbarButtonBackground;
        item.BorderThickness = new Thickness(1);
        item.BorderBrush = active ? _palette.AccentBorder : Brushes.Transparent;
        label.Foreground = _palette.HeaderText;
    }

    private void UpdateSettingsMenuLabels()
    {
        int pct = (int)Math.Round(_settings.KeyHeightScale * 100.0);
        KeyHeightValueText.Text = $"{pct}%";
        MenuSwipeToggleText.Text = (_settings.EnableSwipeAndSuggestions ? "☑ " : "☐ ") + "Trượt nhập & Gợi ý (EN/VI)";
        MenuDoubleSpaceText.Text = (_settings.DoubleSpacePeriod ? "☑ " : "☐ ") + "Nhấn Space 2 lần ra dấu chấm (.)";
        MenuKeyBordersText.Text = (_settings.ShowKeyBorders ? "☑ " : "☐ ") + "Hiện viền quanh phím ký tự";
        MenuLangCycleText.Text = "🌐 Ngôn ngữ gợi ý: " + _settings.SuggestionLanguage switch
        {
            SuggestionLanguageMode.Vietnamese => "Tiếng Việt",
            SuggestionLanguageMode.English => "English",
            _ => "EN + VI"
        };
        MenuReplaceDefaultText.Text = (_replaceDefaultActive ? "☑ " : "☐ ") + "Tắt Touch Keyboard mặc định Win 11";
        MenuAutoStartText.Text = (_autoStartActive ? "☑ " : "☐ ") + "Khởi động cùng Windows";
        MenuFloatingText.Text = (_settings.ShowFloatingTrigger ? "☑ " : "☐ ") + "Hiện nút nổi mở nhanh";
        bool showUIAccessItem = _isUIAccessActive || FindInstallUIAccessScript() is not null;
        MenuUIAccessBtn.Visibility = showUIAccessItem ? Visibility.Visible : Visibility.Collapsed;
        MenuUIAccessText.Text = _isUIAccessActive
            ? "🛡 UIAccess (Start/Search): ĐÃ BẬT ✓"
            : "🛡 Bật nổi trên Start/Search (Cài UIAccess)";
    }

    protected override void OnClosed(EventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _displaySettleTimer.Stop();
        _swipeHoldTimer.Stop();
        _ledSyncTimer.Stop();
        _inputEngine.ResetState();
        base.OnClosed(e);
    }
}
