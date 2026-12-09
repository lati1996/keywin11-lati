using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using KeyWin11Lati.Core.Integration;

namespace KeyWin11Lati.UI;

/// <summary>
/// Compact floating touch pill displayed when the main 87-key keyboard is hidden,
/// allowing instant one-tap invocation on tablets without leaving the current app.
/// </summary>
public partial class FloatingTriggerWindow : Window
{
    private const double DragThresholdPx = 7.0;

    private bool _isPointerDown;
    private bool _movedBeyondThreshold;
    private Point _downScreen;
    private double _startLeft;
    private double _startTop;
    private bool _positionedOnce;

    public event Action? TriggerTapped;

    public FloatingTriggerWindow()
    {
        InitializeComponent();

        SourceInitialized += (_, _) =>
        {
            NativeWindowHelper.ConfigureNoActivateWindow(this, () => Dispatcher.BeginInvoke(ClampIntoWorkArea));
            ApplyTheme(NativeWindowHelper.IsSystemDarkMode());
            EnsurePositioned();
        };

        WirePointerInteractions();
    }

    public void ApplyTheme(bool darkMode)
    {
        var palette = darkMode ? ThemePalette.Dark : ThemePalette.Light;
        PillBorder.Background = palette.SurfaceBackground;
        PillBorder.BorderBrush = palette.AccentBorder;
        IconGlyph.Foreground = palette.HeaderText;
    }

    public void ShowTrigger()
    {
        EnsurePositioned();
        NativeWindowHelper.ShowTopMostNoActivate(this);
    }

    public void ResetToDefaultCorner()
    {
        _positionedOnce = false;
        EnsurePositioned();
    }

    private void EnsurePositioned()
    {
        if (_positionedOnce)
        {
            ClampIntoWorkArea();
            return;
        }

        var workArea = NativeWindowHelper.GetActiveMonitorWorkAreaDips(this);
        Left = workArea.Right - Width - 16;
        Top = workArea.Bottom - Height - 18;
        _positionedOnce = true;
    }

    private void ClampIntoWorkArea()
    {
        var workArea = NativeWindowHelper.GetWindowMonitorWorkAreaDips(this);
        Left = Math.Clamp(Left, workArea.Left + 6, Math.Max(workArea.Left + 6, workArea.Right - Width - 6));
        Top = Math.Clamp(Top, workArea.Top + 6, Math.Max(workArea.Top + 6, workArea.Bottom - Height - 6));
    }

    private void WirePointerInteractions()
    {
        PillBorder.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (e.StylusDevice is not null)
            {
                e.Handled = true;
                return;
            }

            BeginPointer(PointToScreen(e.GetPosition(this)));
            PillBorder.CaptureMouse();
            e.Handled = true;
        };

        PillBorder.PreviewMouseMove += (_, e) =>
        {
            if (!_isPointerDown || e.StylusDevice is not null)
            {
                return;
            }

            MovePointer(PointToScreen(e.GetPosition(this)));
            e.Handled = true;
        };

        PillBorder.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (e.StylusDevice is not null)
            {
                e.Handled = true;
                return;
            }

            if (PillBorder.IsMouseCaptured)
            {
                PillBorder.ReleaseMouseCapture();
            }

            EndPointer();
            e.Handled = true;
        };

        PillBorder.PreviewTouchDown += (_, e) =>
        {
            BeginPointer(PointToScreen(e.GetTouchPoint(this).Position));
            PillBorder.CaptureTouch(e.TouchDevice);
            e.Handled = true;
        };

        PillBorder.PreviewTouchMove += (_, e) =>
        {
            if (!_isPointerDown)
            {
                return;
            }

            MovePointer(PointToScreen(e.GetTouchPoint(this).Position));
            e.Handled = true;
        };

        PillBorder.PreviewTouchUp += (_, e) =>
        {
            PillBorder.ReleaseTouchCapture(e.TouchDevice);
            EndPointer();
            e.Handled = true;
        };
    }

    private void BeginPointer(Point screenPoint)
    {
        _isPointerDown = true;
        _movedBeyondThreshold = false;
        _downScreen = screenPoint;
        _startLeft = Left;
        _startTop = Top;
    }

    private void MovePointer(Point currentScreenPoint)
    {
        double rawDx = currentScreenPoint.X - _downScreen.X;
        double rawDy = currentScreenPoint.Y - _downScreen.Y;
        if (!_movedBeyondThreshold && Math.Sqrt(rawDx * rawDx + rawDy * rawDy) >= DragThresholdPx)
        {
            _movedBeyondThreshold = true;
        }

        if (!_movedBeyondThreshold)
        {
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(this);
        double dx = rawDx / (dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0);
        double dy = rawDy / (dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0);

        Left = _startLeft + dx;
        Top = _startTop + dy;
    }

    private void EndPointer()
    {
        if (!_isPointerDown)
        {
            return;
        }

        _isPointerDown = false;
        if (!_movedBeyondThreshold)
        {
            TriggerTapped?.Invoke();
        }
    }
}
