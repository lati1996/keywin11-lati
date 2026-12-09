using System.Windows;
using KeyWin11Lati.Core.Models;
using Xunit;

namespace KeyWin11Lati.Tests;

public sealed class KeyboardLayoutMetricsTests
{
    [Theory]
    [InlineData(768, 1000)]
    [InlineData(1280, 752)]
    [InlineData(1536, 816)]
    [InlineData(1920, 1032)]
    [InlineData(2560, 1360)]
    public void ComputeDockedBounds_AlwaysSpansFullDeviceWorkAreaWidth(double screenWidth, double screenHeight)
    {
        var workArea = new Rect(0, 0, screenWidth, screenHeight);

        var docked = KeyboardLayoutMetrics.ComputeDockedBounds(workArea, sizePresetIndex: 1);

        Assert.Equal(workArea.Left, docked.Left, precision: 3);
        Assert.Equal(workArea.Width, docked.Width, precision: 3);
        Assert.Equal(workArea.Bottom, docked.Bottom, precision: 3);
        Assert.InRange(docked.Height, KeyboardLayoutMetrics.MinFloatingHeight, workArea.Height * 0.55);
    }

    [Fact]
    public void ComputeDockedBounds_SizePresetsScaleHeightMonotonically()
    {
        var workArea = new Rect(0, 0, 1920, 1032);

        var small = KeyboardLayoutMetrics.ComputeDockedBounds(workArea, sizePresetIndex: 0);
        var medium = KeyboardLayoutMetrics.ComputeDockedBounds(workArea, sizePresetIndex: 1);
        var large = KeyboardLayoutMetrics.ComputeDockedBounds(workArea, sizePresetIndex: 2);

        Assert.Equal(1920, small.Width, precision: 3);
        Assert.Equal(1920, medium.Width, precision: 3);
        Assert.Equal(1920, large.Width, precision: 3);
        Assert.True(small.Height < medium.Height);
        Assert.True(medium.Height < large.Height);
    }

    [Fact]
    public void ComputeDockedBounds_PreservesSecondaryMonitorOffset()
    {
        var secondaryWorkArea = new Rect(1920, 40, 1440, 860);

        var docked = KeyboardLayoutMetrics.ComputeDockedBounds(secondaryWorkArea, sizePresetIndex: 1);

        Assert.Equal(1920, docked.Left, precision: 3);
        Assert.Equal(1440, docked.Width, precision: 3);
        Assert.Equal(900, docked.Bottom, precision: 3);
    }

    [Fact]
    public void ComputeResizedBounds_LeftEdgeKeepsRightEdgeAnchored()
    {
        var workArea = new Rect(0, 0, 1920, 1032);
        var start = new Rect(400, 500, 1000, 320);

        // Drag left edge 150px to the left -> wider by 150px, right edge stays at 1400.
        var expanded = KeyboardLayoutMetrics.ComputeResizedBounds(start, ResizeEdges.Left, deltaX: -150, deltaY: 0, workArea);
        Assert.Equal(250, expanded.Left, precision: 3);
        Assert.Equal(1150, expanded.Width, precision: 3);
        Assert.Equal(start.Right, expanded.Right, precision: 3);

        // Drag left edge too far right -> clamped at MinFloatingWidth, right edge STILL stays at 1400.
        var clamped = KeyboardLayoutMetrics.ComputeResizedBounds(start, ResizeEdges.Left, deltaX: 900, deltaY: 0, workArea);
        Assert.Equal(KeyboardLayoutMetrics.MinFloatingWidth, clamped.Width, precision: 3);
        Assert.Equal(start.Right, clamped.Right, precision: 3);
    }

    [Fact]
    public void ComputeResizedBounds_TopEdgeKeepsBottomEdgeAnchoredAndRespectsWorkAreaTop()
    {
        var workArea = new Rect(0, 0, 1920, 1032);
        var start = new Rect(400, 500, 1000, 320);

        var taller = KeyboardLayoutMetrics.ComputeResizedBounds(start, ResizeEdges.Top, deltaX: 0, deltaY: -80, workArea);
        Assert.Equal(420, taller.Top, precision: 3);
        Assert.Equal(400, taller.Height, precision: 3);
        Assert.Equal(start.Bottom, taller.Bottom, precision: 3);

        // Dragging top edge far above screen top clamps at workArea.Top.
        var aboveTop = KeyboardLayoutMetrics.ComputeResizedBounds(start, ResizeEdges.Top, deltaX: 0, deltaY: -900, workArea);
        Assert.True(aboveTop.Top >= workArea.Top);
    }

    [Fact]
    public void ComputeResizedBounds_BottomRightCornerResizesBothAxesWithinLimits()
    {
        var workArea = new Rect(0, 0, 1920, 1032);
        var start = new Rect(300, 400, 900, 300);

        var resized = KeyboardLayoutMetrics.ComputeResizedBounds(start, ResizeEdges.BottomRight, deltaX: 220, deltaY: 95, workArea);
        Assert.Equal(300, resized.Left, precision: 3);
        Assert.Equal(400, resized.Top, precision: 3);
        Assert.Equal(1120, resized.Width, precision: 3);
        Assert.Equal(395, resized.Height, precision: 3);
    }

    [Fact]
    public void ComputeKeyVisualScale_ScalesUpOnWideMonitorsAndDownWhenCompact()
    {
        double compact = KeyboardLayoutMetrics.ComputeKeyVisualScale(540, 140);
        double standard = KeyboardLayoutMetrics.ComputeKeyVisualScale(1080, 270);
        double wide = KeyboardLayoutMetrics.ComputeKeyVisualScale(1900, 390);

        Assert.True(compact < standard);
        Assert.True(standard < wide);
        Assert.InRange(compact, 0.52, 0.75);
        Assert.InRange(wide, 1.25, 2.0);
    }

    [Fact]
    public void KeyHeightScale_IncreasesHeightInBothDockedAndCompactFloatModes()
    {
        var workArea = new Rect(0, 0, 1920, 1032);

        var dockedShort = KeyboardLayoutMetrics.ComputeDockedBounds(workArea, 1, keyHeightScale: 0.90, showSuggestionBar: true);
        var dockedDefault = KeyboardLayoutMetrics.ComputeDockedBounds(workArea, 1, keyHeightScale: 1.15, showSuggestionBar: true);
        var dockedTall = KeyboardLayoutMetrics.ComputeDockedBounds(workArea, 1, keyHeightScale: 1.40, showSuggestionBar: true);

        Assert.True(dockedShort.Height < dockedDefault.Height);
        Assert.True(dockedDefault.Height < dockedTall.Height);

        var floatShort = KeyboardLayoutMetrics.ComputeDefaultFloatingBounds(workArea, 1, keyHeightScale: 0.90, showSuggestionBar: true);
        var floatTall = KeyboardLayoutMetrics.ComputeDefaultFloatingBounds(workArea, 1, keyHeightScale: 1.35, showSuggestionBar: true);

        Assert.True(floatShort.Height < floatTall.Height);
        Assert.True(floatShort.Width < workArea.Width * 0.75);
    }

    [Fact]
    public void ComputeCenteredBottomFloatingBounds_CentersHorizontallyAndSitsFlushAboveTaskbar()
    {
        var workArea = new Rect(0, 0, 1920, 1032);

        var defaultFloat = KeyboardLayoutMetrics.ComputeCenteredBottomFloatingBounds(
            workArea,
            preferredWidth: null,
            preferredHeight: null,
            sizePresetIndex: 1,
            keyHeightScale: 1.15,
            showSuggestionBar: true);

        Assert.Equal(workArea.Left + (workArea.Width - defaultFloat.Width) / 2.0, defaultFloat.Left, precision: 3);
        Assert.Equal(workArea.Bottom, defaultFloat.Bottom, precision: 3);

        var customSizedFloat = KeyboardLayoutMetrics.ComputeCenteredBottomFloatingBounds(
            workArea,
            preferredWidth: 860,
            preferredHeight: 340,
            sizePresetIndex: 1,
            keyHeightScale: 1.15,
            showSuggestionBar: true);

        Assert.Equal(860, customSizedFloat.Width, precision: 3);
        Assert.Equal(340, customSizedFloat.Height, precision: 3);
        Assert.Equal((1920 - 860) / 2.0, customSizedFloat.Left, precision: 3);
        Assert.Equal(workArea.Bottom, customSizedFloat.Bottom, precision: 3);
    }

    [Fact]
    public void ClampFloatingBounds_RotationPortraitToLandscape_NeverDropsKeyboardBelowScreen()
    {
        var portraitWorkArea = new Rect(0, 0, 1080, 1840);
        var landscapeWorkArea = new Rect(0, 0, 1920, 1032);

        // Keyboard was sitting near the bottom in Portrait mode (Top = 1480, Height = 360).
        var portraitBounds = KeyboardLayoutMetrics.ComputeCenteredBottomFloatingBounds(
            portraitWorkArea,
            preferredWidth: 900,
            preferredHeight: 360);
        Assert.Equal(1840, portraitBounds.Bottom, precision: 3);

        // After rotating to Landscape (height = 1032), clamped bounds must stay 100% above taskbar.
        var clampedLandscape = KeyboardLayoutMetrics.ClampFloatingBounds(portraitBounds, landscapeWorkArea);
        Assert.True(clampedLandscape.Top >= landscapeWorkArea.Top);
        Assert.True(clampedLandscape.Bottom <= landscapeWorkArea.Bottom);
        Assert.True(clampedLandscape.Left >= landscapeWorkArea.Left);
        Assert.True(clampedLandscape.Right <= landscapeWorkArea.Right);
    }
}
