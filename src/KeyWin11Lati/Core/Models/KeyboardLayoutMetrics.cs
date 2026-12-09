using System.Windows;

namespace KeyWin11Lati.Core.Models;

[Flags]
public enum ResizeEdges
{
    None = 0,
    Left = 1,
    Right = 2,
    Top = 4,
    Bottom = 8,
    TopLeft = Top | Left,
    TopRight = Top | Right,
    BottomLeft = Bottom | Left,
    BottomRight = Bottom | Right
}

/// <summary>
/// Pure layout and sizing calculations for Docked (87-key full device-width responsive scaling)
/// and Floating (74-key compact layout without the right nav cluster + 8-direction drag-resize).
/// </summary>
public static class KeyboardLayoutMetrics
{
    public const double MinFloatingWidth = 440.0;
    public const double MinMobileWidth = 340.0;
    public const double MinFloatingHeight = 195.0;
    public const double DockedChromeHeight = 32.0;
    public const double FloatingChromeHeight = 42.0;
    public const double SuggestionBarHeight = 30.0;

    public const double MinKeyHeightScale = 0.85;
    public const double DefaultKeyHeightScale = 1.15;
    public const double MaxKeyHeightScale = 1.45;

    private static readonly double[] DockedHeightScales = [0.85, 1.00, 1.16];
    private static readonly double[] DockedMaxHeightFractions = [0.36, 0.44, 0.50];
    private static readonly double[] DockedMaxHeights = [390.0, 465.0, 560.0];

    public static double ClampKeyHeightScale(double value) =>
        Math.Clamp(value, MinKeyHeightScale, MaxKeyHeightScale);

    /// <summary>
    /// Computes edge-to-edge docked bounds that automatically scale to the full width
    /// of the active monitor work area, with taller ergonomic key height configurable by the user.
    /// </summary>
    public static Rect ComputeDockedBounds(
        Rect workArea,
        int sizePresetIndex,
        double keyHeightScale = DefaultKeyHeightScale,
        bool showSuggestionBar = false)
    {
        int idx = Math.Clamp(sizePresetIndex, 0, DockedHeightScales.Length - 1);
        double heightScale = ClampKeyHeightScale(keyHeightScale);
        double chromeH = DockedChromeHeight + (showSuggestionBar ? SuggestionBarHeight : 0.0);

        double width = Math.Max(320.0, workArea.Width);
        double gridWidth = Math.Max(300.0, width - 12.0);

        // Taller default proportions (3.25 divisor * 1.15 default scale) for comfortable touch keycaps.
        double idealGridHeight = (gridWidth / 3.25) * DockedHeightScales[idx] * heightScale;
        double minHeight = Math.Min(MinFloatingHeight, Math.Max(160.0, workArea.Height * 0.45));

        double ceilingScale = Math.Max(0.85, 1.0 + (heightScale - 1.0) * 0.55);
        double maxFraction = Math.Min(0.60, DockedMaxHeightFractions[idx] * ceilingScale);
        double maxHeight = Math.Min(workArea.Height * maxFraction, DockedMaxHeights[idx] * ceilingScale);
        maxHeight = Math.Max(minHeight, maxHeight);

        double height = Math.Clamp(chromeH + idealGridHeight, minHeight, maxHeight);
        double left = workArea.Left;
        double top = workArea.Bottom - height;

        return new Rect(left, top, width, height);
    }

    /// <summary>
    /// Computes an ergonomic initial floating window rectangle for the compact 74-key layout
    /// (without the right navigation cluster), centered near the bottom for instant 8-way drag-resizing.
    /// </summary>
    public static Rect ComputeDefaultFloatingBounds(
        Rect workArea,
        int sizePresetIndex = 1,
        double keyHeightScale = DefaultKeyHeightScale,
        bool showSuggestionBar = false)
    {
        int idx = Math.Clamp(sizePresetIndex, 0, DockedHeightScales.Length - 1);
        double heightScale = ClampKeyHeightScale(keyHeightScale);
        double chromeH = FloatingChromeHeight + (showSuggestionBar ? SuggestionBarHeight : 0.0);

        double widthFactor = idx switch
        {
            0 => 0.52,
            2 => 0.72,
            _ => 0.62
        };

        double minW = Math.Min(MinFloatingWidth, workArea.Width);
        double maxW = Math.Max(minW, workArea.Width - 16.0);
        double preferredMaxW = idx switch
        {
            0 => 820.0,
            2 => 1160.0,
            _ => 980.0
        };

        double width = Math.Clamp(workArea.Width * widthFactor, minW, Math.Min(maxW, preferredMaxW));
        // Compact Float has 15.0u width instead of 18.2u, so height scales cleanly to 15.0u.
        double idealGridHeight = ((width - 24.0) / 2.65) * DockedHeightScales[idx] * heightScale;
        double minH = Math.Min(MinFloatingHeight, workArea.Height);
        double maxH = Math.Max(minH, Math.Min(workArea.Height * 0.60, 560.0));
        double height = Math.Clamp(chromeH + idealGridHeight, minH, maxH);

        double left = workArea.Left + (workArea.Width - width) / 2.0;
        double top = Math.Max(workArea.Top, workArea.Bottom - height);

        return new Rect(left, top, width, height);
    }

    /// <summary>
    /// Computes bottom-centered floating bounds (centered horizontally across the monitor width,
    /// flush right above the taskbar) while preserving an optional user-resized width and height.
    /// </summary>
    public static Rect ComputeCenteredBottomFloatingBounds(
        Rect workArea,
        double? preferredWidth,
        double? preferredHeight,
        int sizePresetIndex = 1,
        double keyHeightScale = DefaultKeyHeightScale,
        bool showSuggestionBar = false)
    {
        var fallback = ComputeDefaultFloatingBounds(workArea, sizePresetIndex, keyHeightScale, showSuggestionBar);

        double minW = Math.Min(MinFloatingWidth, workArea.Width);
        double maxW = Math.Max(minW, workArea.Width);
        double minH = Math.Min(MinFloatingHeight, workArea.Height);
        double maxH = Math.Max(minH, workArea.Height * 0.85);

        double width = preferredWidth is double pw && pw >= 300
            ? Math.Clamp(pw, minW, maxW)
            : fallback.Width;
        double height = preferredHeight is double ph && ph >= 150
            ? Math.Clamp(ph, minH, maxH)
            : fallback.Height;

        double left = workArea.Left + (workArea.Width - width) / 2.0;
        double top = Math.Max(workArea.Top, workArea.Bottom - height);

        return new Rect(left, top, width, height);
    }

    /// <summary>
    /// Clamps persisted floating bounds so the keyboard remains visible and grabbable
    /// even if monitor layout or resolution changed.
    /// </summary>
    public static Rect ComputeDefaultMobileBounds(
        Rect workArea,
        int sizePresetIndex = 1,
        double keyHeightScale = DefaultKeyHeightScale,
        bool showSuggestionBar = false)
    {
        int idx = Math.Clamp(sizePresetIndex, 0, DockedHeightScales.Length - 1);
        double heightScale = ClampKeyHeightScale(keyHeightScale);
        double chromeH = FloatingChromeHeight + (showSuggestionBar ? SuggestionBarHeight : 0.0);

        double widthFactor = idx switch
        {
            0 => 0.42,
            2 => 0.60,
            _ => 0.50
        };

        double minW = Math.Min(MinMobileWidth, workArea.Width);
        double maxW = Math.Max(minW, workArea.Width - 12.0);
        double preferredMaxW = idx switch
        {
            0 => 580.0,
            2 => 820.0,
            _ => 680.0
        };

        double width = Math.Clamp(workArea.Width * widthFactor, minW, Math.Min(maxW, preferredMaxW));
        // 5-row Mobile layout (11.0u wide) keeps tall, phone-like keycaps.
        double idealGridHeight = ((width - 20.0) / 2.15) * DockedHeightScales[idx] * heightScale;
        double minH = Math.Min(MinFloatingHeight, workArea.Height);
        double maxH = Math.Max(minH, Math.Min(workArea.Height * 0.58, 520.0));
        double height = Math.Clamp(chromeH + idealGridHeight, minH, maxH);

        double left = workArea.Left + (workArea.Width - width) / 2.0;
        double top = Math.Max(workArea.Top, workArea.Bottom - height);

        return new Rect(left, top, width, height);
    }

    public static Rect ComputeCenteredBottomMobileBounds(
        Rect workArea,
        double? preferredWidth,
        double? preferredHeight,
        int sizePresetIndex = 1,
        double keyHeightScale = DefaultKeyHeightScale,
        bool showSuggestionBar = false)
    {
        var fallback = ComputeDefaultMobileBounds(workArea, sizePresetIndex, keyHeightScale, showSuggestionBar);

        double minW = Math.Min(MinMobileWidth, workArea.Width);
        double maxW = Math.Max(minW, workArea.Width);
        double minH = Math.Min(MinFloatingHeight, workArea.Height);
        double maxH = Math.Max(minH, workArea.Height * 0.85);

        double width = preferredWidth is double pw && pw >= 260
            ? Math.Clamp(pw, minW, maxW)
            : fallback.Width;
        double height = preferredHeight is double ph && ph >= 150
            ? Math.Clamp(ph, minH, maxH)
            : fallback.Height;

        double left = workArea.Left + (workArea.Width - width) / 2.0;
        double top = Math.Max(workArea.Top, workArea.Bottom - height);

        return new Rect(left, top, width, height);
    }

    public static Rect ClampFloatingBounds(Rect desired, Rect workArea, double minWidthLimit = MinFloatingWidth)
    {
        double minW = Math.Min(minWidthLimit, workArea.Width);
        double maxW = Math.Max(minW, workArea.Width);
        double minH = Math.Min(MinFloatingHeight, workArea.Height);
        double maxH = Math.Max(minH, workArea.Height * 0.85);

        double width = Math.Clamp(desired.Width, minW, maxW);
        double height = Math.Clamp(desired.Height, minH, maxH);

        // Keep the entire floating keyboard strictly inside the visible work area so
        // rotating a tablet (Portrait <-> Landscape) never drops the keyboard off-screen.
        double minLeft = workArea.Left;
        double maxLeft = Math.Max(minLeft, workArea.Right - width);
        double left = Math.Clamp(desired.Left, minLeft, maxLeft);

        double minTop = workArea.Top;
        double maxTop = Math.Max(minTop, workArea.Bottom - height);
        double top = Math.Clamp(desired.Top, minTop, maxTop);

        return new Rect(left, top, width, height);
    }

    /// <summary>
    /// Computes new floating window bounds for an 8-direction drag-resize operation,
    /// keeping the opposite edge strictly anchored when hitting min/max constraints.
    /// </summary>
    public static Rect ComputeResizedBounds(
        Rect startBounds,
        ResizeEdges edges,
        double deltaX,
        double deltaY,
        Rect workArea,
        double minWidthLimit = MinFloatingWidth)
    {
        double minW = Math.Min(minWidthLimit, workArea.Width);
        double maxW = Math.Max(minW, workArea.Width);
        double minH = Math.Min(MinFloatingHeight, workArea.Height);
        double maxH = Math.Max(minH, workArea.Height * 0.85);

        double left = startBounds.Left;
        double top = startBounds.Top;
        double width = startBounds.Width;
        double height = startBounds.Height;

        if ((edges & ResizeEdges.Right) != 0)
        {
            width = Math.Clamp(startBounds.Width + deltaX, minW, maxW);
        }
        else if ((edges & ResizeEdges.Left) != 0)
        {
            double rightEdge = startBounds.Right;
            width = Math.Clamp(startBounds.Width - deltaX, minW, maxW);
            left = rightEdge - width;
        }

        if ((edges & ResizeEdges.Bottom) != 0)
        {
            height = Math.Clamp(startBounds.Height + deltaY, minH, maxH);
        }
        else if ((edges & ResizeEdges.Top) != 0)
        {
            double bottomEdge = startBounds.Bottom;
            height = Math.Clamp(startBounds.Height - deltaY, minH, maxH);
            top = bottomEdge - height;

            // Never let top resize push the title bar above the visible work area.
            if (top < workArea.Top)
            {
                top = workArea.Top;
                height = Math.Clamp(bottomEdge - top, minH, maxH);
            }
        }

        return new Rect(left, top, width, height);
    }

    /// <summary>
    /// Computes a responsive typography & spacing scale factor for keycaps
    /// based on the actual rendered size of the visible keyboard grid.
    /// </summary>
    public static double ComputeKeyVisualScale(
        double gridWidth,
        double gridHeight,
        double totalUnits = KeyboardLayout87.TotalUnits,
        double rowCount = 6.0)
    {
        if (gridWidth <= 0 || gridHeight <= 0 || totalUnits <= 0 || rowCount <= 0)
        {
            return 1.0;
        }

        double unitWidth = gridWidth / totalUnits;
        double unitHeight = gridHeight / rowCount;
        double scale = Math.Min(unitWidth / 54.0, unitHeight / 46.0);
        return Math.Clamp(scale, 0.54, 2.1);
    }
}
