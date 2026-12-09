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

    private readonly TextBlock _primaryText;
    private readonly TextBlock? _shiftText;
    private readonly Ellipse? _ledIndicator;
    private readonly Border? _modifierBar;
    private readonly DispatcherTimer _repeatTimer;

    private ThemePalette _palette = ThemePalette.Dark;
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
        CornerRadius = new CornerRadius(6);
        Margin = new Thickness(2.2);
        BorderThickness = new Thickness(1, 1, 1, 2);
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        RenderTransform = new TranslateTransform();

        _repeatTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(RepeatInitialDelayMs)
        };
        _repeatTimer.Tick += OnRepeatTick;

        var root = new Grid
        {
            Margin = new Thickness(4, 2, 4, 2),
            IsHitTestVisible = false
        };

        _primaryText = new TextBlock
        {
            Text = key.Label,
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
            FontWeight = key.Role is KeyRole.Letter or KeyRole.Character ? FontWeights.Medium : FontWeights.SemiBold,
            FontSize = ComputeBaseFontSize(key),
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
                FontSize = 10.5,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(2, 0, 0, 0)
            };
            root.Children.Add(_shiftText);
            _primaryText.VerticalAlignment = VerticalAlignment.Bottom;
            _primaryText.Margin = new Thickness(0, 0, 0, 2);
        }

        root.Children.Add(_primaryText);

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
            root.Children.Add(_ledIndicator);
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
            root.Children.Add(_modifierBar);
        }

        Child = root;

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

    public void UpdateDynamicState(
        bool shiftActive,
        bool capsLockOn,
        bool scrollLockOn,
        ModifierLatchState modifierLatchState,
        bool modifierHeld)
    {
        _isShiftVisualActive = shiftActive;
        _isCapsVisualActive = capsLockOn;
        _isToggleOn = KeyDefinition.Id switch
        {
            "CapsLock" => capsLockOn,
            "ScrLk" => scrollLockOn,
            _ => false
        };
        _modifierState = modifierLatchState;
        _isModifierHeld = modifierHeld;

        if (KeyDefinition.Role == KeyRole.Letter)
        {
            bool uppercase = shiftActive ^ capsLockOn;
            _primaryText.Text = uppercase
                ? (KeyDefinition.ShiftLabel ?? KeyDefinition.Label.ToUpperInvariant())
                : KeyDefinition.Label;
        }
        else if (_shiftText is not null)
        {
            _shiftText.FontWeight = shiftActive ? FontWeights.Bold : FontWeights.Normal;
            _shiftText.FontSize = shiftActive ? 12.0 : 10.5;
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

        if (isLockedModifier)
        {
            Background = _palette.AccentBackground;
            BorderBrush = _palette.AccentBorder;
            _primaryText.Foreground = _palette.AccentForeground;
        }
        else if (isLatchedOrHeldModifier)
        {
            Background = _isPressed ? _palette.AccentBackground : _palette.AccentLatchedBackground;
            BorderBrush = _palette.AccentBorder;
            _primaryText.Foreground = _isPressed ? _palette.AccentForeground : _palette.KeyForeground;
        }
        else if (_isPressed)
        {
            Background = _palette.KeyPressedBackground;
            BorderBrush = _palette.AccentBorder;
            _primaryText.Foreground = _palette.KeyForeground;
        }
        else if (_isHovered)
        {
            Background = _palette.KeyHoverBackground;
            BorderBrush = _palette.KeyBorder;
            _primaryText.Foreground = _palette.KeyForeground;
        }
        else
        {
            Background = KeyDefinition.Role is KeyRole.Letter or KeyRole.Character
                ? _palette.KeyBackground
                : _palette.ActionKeyBackground;
            BorderBrush = _palette.KeyBorder;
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
            if (isLockedModifier)
            {
                _modifierBar.Visibility = Visibility.Visible;
                _modifierBar.Background = _palette.AccentForeground;
                _modifierBar.Width = 24;
            }
            else if (isLatchedOrHeldModifier)
            {
                _modifierBar.Visibility = Visibility.Visible;
                _modifierBar.Background = _palette.AccentBackground;
                _modifierBar.Width = 16;
            }
            else
            {
                _modifierBar.Visibility = Visibility.Collapsed;
            }
        }
    }

    private static double ComputeBaseFontSize(KeyDefinition key) => key.Role switch
    {
        KeyRole.Letter => 16.5,
        KeyRole.Character => key.Id == "Space" ? 12.5 : 15.0,
        KeyRole.Function => 11.5,
        KeyRole.Navigation => key.Id is "Up" or "Down" or "Left" or "Right" ? 13.5 : 11.5,
        _ => 12.5
    };
}
