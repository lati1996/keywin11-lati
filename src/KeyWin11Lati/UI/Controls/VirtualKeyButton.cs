using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using KeyWin11Lati.Core.Models;

namespace KeyWin11Lati.UI.Controls;

/// <summary>
/// High-responsiveness non-focusable keycap control designed for touchscreens (multi-touch)
/// and mouse clicks without stealing OS focus.
/// </summary>
public sealed class VirtualKeyButton : Border
{
    private const int RepeatInitialDelayMs = 420;
    private const int RepeatIntervalMs = 45;

    private readonly Grid _contentGrid;
    private readonly TextBlock _primaryText;
    private readonly TextBlock? _shiftText;
    private readonly Ellipse? _ledIndicator;
    private readonly Border? _modifierBar;
    private readonly DispatcherTimer _repeatTimer;
    private readonly double _baseFontSize;

    private ThemePalette _palette = ThemePalette.Dark;
    private double _currentScale = 1.0;
    private bool _showKeyBorders = true;
    private bool _isPressed;
    private bool _isHovered;
    private bool _isShiftVisualActive;
    private bool _isCapsVisualActive;
    private bool _isToggleOn;
    private ModifierLatchState _modifierState = ModifierLatchState.Off;
    private bool _isModifierHeld;
    private int? _activeTouchId;

    public KeyDefinition KeyDefinition { get; }

    public event Action<KeyDefinition>? KeyPressed;
    public event Action<KeyDefinition>? KeyRepeated;
    public event Action<KeyDefinition>? KeyReleased;

    public VirtualKeyButton(KeyDefinition key)
    {
        KeyDefinition = key;
        Focusable = false;
        IsHitTestVisible = true;
        CornerRadius = new CornerRadius(5);
        Margin = new Thickness(1.2);
        BorderThickness = new Thickness(1, 1, 1, 1.5);
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        RenderTransform = new TranslateTransform();

        _repeatTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(RepeatInitialDelayMs)
        };
        _repeatTimer.Tick += OnRepeatTick;

        _contentGrid = new Grid
        {
            Margin = new Thickness(2.0, 1.0, 2.0, 1.0),
            IsHitTestVisible = false
        };

        _baseFontSize = ComputeBaseFontSize(key);
        _primaryText = new TextBlock
        {
            Text = key.Label,
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
            FontWeight = key.Role is KeyRole.Letter or KeyRole.Character ? FontWeights.Medium : FontWeights.SemiBold,
            FontSize = _baseFontSize,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.None
        };

        if (key.Role == KeyRole.Character && !string.IsNullOrEmpty(key.ShiftLabel))
        {
            _shiftText = new TextBlock
            {
                Text = key.ShiftLabel,
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                FontWeight = FontWeights.Normal,
                FontSize = 10.2,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(2, 0, 0, 0)
            };
            _contentGrid.Children.Add(_shiftText);
            _primaryText.VerticalAlignment = VerticalAlignment.Bottom;
            _primaryText.Margin = new Thickness(0, 0, 0, 1.5);
        }

        _contentGrid.Children.Add(_primaryText);

        if (key.Role == KeyRole.Toggle)
        {
            _ledIndicator = new Ellipse
            {
                Width = 6,
                Height = 6,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 3, 3, 0)
            };
            _contentGrid.Children.Add(_ledIndicator);
        }

        if (key.Role == KeyRole.Modifier)
        {
            _modifierBar = new Border
            {
                Height = 2.5,
                Width = 18,
                CornerRadius = new CornerRadius(1.5),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 2),
                Visibility = Visibility.Collapsed
            };
            _contentGrid.Children.Add(_modifierBar);
        }

        Child = _contentGrid;

        PreviewTouchDown += OnPreviewTouchDown;
        PreviewTouchUp += OnPreviewTouchUp;
        LostTouchCapture += OnLostTouchCapture;

        PreviewMouseLeftButtonDown += OnPreviewMouseDown;
        PreviewMouseLeftButtonUp += OnPreviewMouseUp;
        LostMouseCapture += OnLostMouseCapture;

        MouseEnter += (_, _) =>
        {
            _isHovered = true;
            UpdateVisuals();
        };
        MouseLeave += (_, _) =>
        {
            _isHovered = false;
            UpdateVisuals();
        };

        UpdateVisuals();
    }

    public void ApplyTheme(ThemePalette palette)
    {
        _palette = palette;
        UpdateVisuals();
    }

    public void SetShowKeyBorders(bool showBorders)
    {
        if (_showKeyBorders == showBorders)
        {
            return;
        }

        _showKeyBorders = showBorders;
        UpdateVisuals();
    }

    public void SetExternalHighlight(bool highlighted)
    {
        if (_isPressed == highlighted)
        {
            return;
        }

        _isPressed = highlighted;
        if (RenderTransform is TranslateTransform tt)
        {
            tt.Y = highlighted ? 1.0 : 0.0;
        }

        UpdateVisuals();
    }

    public void ApplyScale(double scale)
    {
        _currentScale = Math.Clamp(scale, 0.50, 2.20);

        CornerRadius = new CornerRadius(Math.Clamp(4.8 * _currentScale, 3.0, 7.5));
        Margin = new Thickness(Math.Clamp(1.15 * _currentScale, 0.75, 1.8));

        double padX = Math.Clamp(2.0 * _currentScale, 1.0, 4.0);
        double padY = Math.Clamp(1.0 * _currentScale, 0.5, 2.5);
        _contentGrid.Margin = new Thickness(padX, padY, padX, padY);

        _primaryText.FontSize = Math.Clamp(_baseFontSize * _currentScale, 7.5, 34.0);

        if (_shiftText is not null)
        {
            _shiftText.FontSize = Math.Clamp((_isShiftVisualActive ? 11.8 : 10.2) * _currentScale, 6.5, 22.0);
            _primaryText.Margin = new Thickness(0, 0, 0, Math.Clamp(1.2 * _currentScale, 0.5, 3.5));
        }

        if (_ledIndicator is not null)
        {
            double ledSize = Math.Clamp(6.0 * _currentScale, 4.0, 10.0);
            _ledIndicator.Width = ledSize;
            _ledIndicator.Height = ledSize;
            double ledMargin = Math.Clamp(2.5 * _currentScale, 1.0, 5.0);
            _ledIndicator.Margin = new Thickness(0, ledMargin, ledMargin, 0);
        }

        if (_modifierBar is not null)
        {
            _modifierBar.Height = Math.Clamp(2.5 * _currentScale, 2.0, 4.0);
            UpdateModifierBarVisuals();
        }
    }

    public void UpdateDynamicState(
        bool shiftActive,
        bool capsLockOn,
        bool scrollLockOn,
        ModifierLatchState modifierLatchState,
        bool modifierHeld)
    {
        bool newToggleOn = KeyDefinition.Id switch
        {
            "CapsLock" => capsLockOn,
            "ScrLk" => scrollLockOn,
            _ => false
        };

        // Skip all WPF DependencyProperty writes if nothing relevant to this specific key changed.
        bool relevantChanged = KeyDefinition.Role switch
        {
            KeyRole.Letter => _isShiftVisualActive != shiftActive || _isCapsVisualActive != capsLockOn,
            KeyRole.Character => _shiftText is not null && _isShiftVisualActive != shiftActive,
            KeyRole.Toggle => _isToggleOn != newToggleOn,
            KeyRole.Modifier => _modifierState != modifierLatchState || _isModifierHeld != modifierHeld,
            _ => false
        };

        if (!relevantChanged)
        {
            return;
        }

        _isShiftVisualActive = shiftActive;
        _isCapsVisualActive = capsLockOn;
        _isToggleOn = newToggleOn;
        _modifierState = modifierLatchState;
        _isModifierHeld = modifierHeld;

        if (KeyDefinition.Role == KeyRole.Letter)
        {
            bool uppercase = shiftActive ^ capsLockOn;
            _primaryText.Text = uppercase
                ? (KeyDefinition.ShiftLabel ?? KeyDefinition.Label.ToUpperInvariant())
                : KeyDefinition.Label;
            return;
        }

        if (_shiftText is not null)
        {
            _shiftText.FontWeight = shiftActive ? FontWeights.Bold : FontWeights.Normal;
            _shiftText.FontSize = Math.Clamp((shiftActive ? 11.8 : 10.2) * _currentScale, 6.5, 22.0);
            _primaryText.FontWeight = shiftActive ? FontWeights.Normal : FontWeights.Medium;
        }

        UpdateVisuals();
    }

    private void OnPreviewTouchDown(object? sender, TouchEventArgs e)
    {
        e.Handled = true;
        if (_activeTouchId is not null)
        {
            return;
        }

        _activeTouchId = e.TouchDevice.Id;
        CaptureTouch(e.TouchDevice);
        BeginPress();
    }

    private void OnPreviewTouchUp(object? sender, TouchEventArgs e)
    {
        e.Handled = true;
        if (_activeTouchId != e.TouchDevice.Id)
        {
            return;
        }

        _activeTouchId = null;
        ReleaseTouchCapture(e.TouchDevice);
        EndPress();
    }

    private void OnLostTouchCapture(object? sender, TouchEventArgs e)
    {
        if (_activeTouchId != e.TouchDevice.Id)
        {
            return;
        }

        _activeTouchId = null;
        EndPress();
    }

    private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        // Ignore mouse events promoted from touch/stylus to prevent double typing.
        if (e.StylusDevice is not null)
        {
            e.Handled = true;
            return;
        }

        e.Handled = true;
        if (_isPressed)
        {
            return;
        }

        CaptureMouse();
        BeginPress();
    }

    private void OnPreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.StylusDevice is not null)
        {
            e.Handled = true;
            return;
        }

        e.Handled = true;
        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }

        EndPress();
    }

    private void OnLostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_isPressed && _activeTouchId is null)
        {
            EndPress();
        }
    }

    private void BeginPress()
    {
        if (_isPressed)
        {
            return;
        }

        _isPressed = true;
        if (RenderTransform is TranslateTransform tt)
        {
            tt.Y = 1.0;
        }

        UpdateVisuals();
        KeyPressed?.Invoke(KeyDefinition);

        if (KeyDefinition.Repeatable)
        {
            _repeatTimer.Interval = TimeSpan.FromMilliseconds(RepeatInitialDelayMs);
            _repeatTimer.Start();
        }
    }

    private void EndPress()
    {
        if (!_isPressed)
        {
            return;
        }

        _repeatTimer.Stop();
        _isPressed = false;
        if (RenderTransform is TranslateTransform tt)
        {
            tt.Y = 0.0;
        }

        UpdateVisuals();
        KeyReleased?.Invoke(KeyDefinition);
    }

    private void OnRepeatTick(object? sender, EventArgs e)
    {
        if (!_isPressed)
        {
            _repeatTimer.Stop();
            return;
        }

        _repeatTimer.Interval = TimeSpan.FromMilliseconds(RepeatIntervalMs);
        KeyRepeated?.Invoke(KeyDefinition);
    }

    private void UpdateVisuals()
    {
        bool isLockedModifier = KeyDefinition.Role == KeyRole.Modifier && _modifierState == ModifierLatchState.Locked;
        bool isLatchedOrHeldModifier = KeyDefinition.Role == KeyRole.Modifier &&
                                       (_modifierState == ModifierLatchState.Latched || _isModifierHeld);

        bool isCharacterKey = KeyDefinition.Role is KeyRole.Letter or KeyRole.Character;
        bool hideBorder = !_showKeyBorders && isCharacterKey;

        if (isLockedModifier)
        {
            Background = _palette.AccentBackground;
            BorderThickness = new Thickness(1, 1, 1, 1.5);
            BorderBrush = _palette.AccentBorder;
            _primaryText.Foreground = _palette.AccentForeground;
        }
        else if (isLatchedOrHeldModifier)
        {
            Background = _isPressed ? _palette.AccentBackground : _palette.AccentLatchedBackground;
            BorderThickness = new Thickness(1, 1, 1, 1.5);
            BorderBrush = _palette.AccentBorder;
            _primaryText.Foreground = _isPressed ? _palette.AccentForeground : _palette.KeyForeground;
        }
        else if (_isPressed)
        {
            Background = _palette.KeyPressedBackground;
            BorderThickness = hideBorder ? new Thickness(0) : new Thickness(1, 1, 1, 1.5);
            BorderBrush = hideBorder ? Brushes.Transparent : _palette.AccentBorder;
            _primaryText.Foreground = _palette.KeyForeground;
        }
        else if (_isHovered)
        {
            Background = _palette.KeyHoverBackground;
            BorderThickness = hideBorder ? new Thickness(0) : new Thickness(1, 1, 1, 1.5);
            BorderBrush = hideBorder ? Brushes.Transparent : _palette.KeyBorder;
            _primaryText.Foreground = _palette.KeyForeground;
        }
        else
        {
            Background = isCharacterKey
                ? _palette.KeyBackground
                : _palette.ActionKeyBackground;
            BorderThickness = hideBorder ? new Thickness(0) : new Thickness(1, 1, 1, 1.5);
            BorderBrush = hideBorder ? Brushes.Transparent : _palette.KeyBorder;
            _primaryText.Foreground = _palette.KeyForeground;
        }

        if (_shiftText is not null)
        {
            _shiftText.Foreground = _isShiftVisualActive
                ? _palette.KeyForeground
                : _palette.KeySecondaryForeground;

            if (_isShiftVisualActive)
            {
                _primaryText.Foreground = _palette.KeySecondaryForeground;
            }
        }

        if (_ledIndicator is not null)
        {
            _ledIndicator.Fill = _isToggleOn ? _palette.LedOnBrush : _palette.LedOffBrush;
        }

        if (_modifierBar is not null)
        {
            UpdateModifierBarVisuals();
        }
    }

    private void UpdateModifierBarVisuals()
    {
        if (_modifierBar is null)
        {
            return;
        }

        bool isLockedModifier = KeyDefinition.Role == KeyRole.Modifier && _modifierState == ModifierLatchState.Locked;
        bool isLatchedOrHeldModifier = KeyDefinition.Role == KeyRole.Modifier &&
                                       (_modifierState == ModifierLatchState.Latched || _isModifierHeld);

        if (isLockedModifier)
        {
            _modifierBar.Visibility = Visibility.Visible;
            _modifierBar.Background = _palette.AccentForeground;
            _modifierBar.Width = Math.Clamp(24.0 * _currentScale, 12.0, 44.0);
        }
        else if (isLatchedOrHeldModifier)
        {
            _modifierBar.Visibility = Visibility.Visible;
            _modifierBar.Background = _palette.AccentBackground;
            _modifierBar.Width = Math.Clamp(16.0 * _currentScale, 8.0, 30.0);
        }
        else
        {
            _modifierBar.Visibility = Visibility.Collapsed;
        }
    }

    private static double ComputeBaseFontSize(KeyDefinition key) => key.Role switch
    {
        KeyRole.Letter => 17.5,
        KeyRole.Character => key.Id == "Space" ? 12.5 : 15.5,
        KeyRole.Function => 12.0,
        KeyRole.Navigation => key.Id is "Up" or "Down" or "Left" or "Right" ? 14.5 : 12.0,
        _ => 13.0
    };
}
