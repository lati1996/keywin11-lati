using System.Windows.Media;

namespace KeyWin11Lati.UI;

public sealed class ThemePalette
{
    public required SolidColorBrush SurfaceBackground { get; init; }
    public required SolidColorBrush SurfaceBorder { get; init; }
    public required SolidColorBrush HeaderText { get; init; }
    public required SolidColorBrush HeaderMutedText { get; init; }
    public required SolidColorBrush ToolbarButtonBackground { get; init; }
    public required SolidColorBrush ToolbarButtonHover { get; init; }

    public required SolidColorBrush KeyBackground { get; init; }
    public required SolidColorBrush ActionKeyBackground { get; init; }
    public required SolidColorBrush KeyHoverBackground { get; init; }
    public required SolidColorBrush KeyPressedBackground { get; init; }
    public required SolidColorBrush KeyBorder { get; init; }
    public required SolidColorBrush KeyBottomShadow { get; init; }
    public required SolidColorBrush KeyForeground { get; init; }
    public required SolidColorBrush KeySecondaryForeground { get; init; }

    public required SolidColorBrush AccentBackground { get; init; }
    public required SolidColorBrush AccentLatchedBackground { get; init; }
    public required SolidColorBrush AccentForeground { get; init; }
    public required SolidColorBrush AccentBorder { get; init; }
    public required SolidColorBrush LedOffBrush { get; init; }
    public required SolidColorBrush LedOnBrush { get; init; }

    public static ThemePalette Dark { get; } = CreateDark();
    public static ThemePalette Light { get; } = CreateLight();

    private static ThemePalette CreateDark() => new()
    {
        SurfaceBackground = Brush(0xEE, 0x1E, 0x1F, 0x24),
        SurfaceBorder = Brush(0x55, 0xFF, 0xFF, 0xFF),
        HeaderText = Brush(0xFF, 0xF3, 0xF3, 0xF3),
        HeaderMutedText = Brush(0xAA, 0xD0, 0xD4, 0xDC),
        ToolbarButtonBackground = Brush(0x22, 0xFF, 0xFF, 0xFF),
        ToolbarButtonHover = Brush(0x3B, 0xFF, 0xFF, 0xFF),

        KeyBackground = Brush(0xFF, 0x33, 0x35, 0x3C),
        ActionKeyBackground = Brush(0xFF, 0x28, 0x2A, 0x30),
        KeyHoverBackground = Brush(0xFF, 0x3E, 0x41, 0x4A),
        KeyPressedBackground = Brush(0xFF, 0x1D, 0x1E, 0x23),
        KeyBorder = Brush(0x32, 0xFF, 0xFF, 0xFF),
        KeyBottomShadow = Brush(0x88, 0x00, 0x00, 0x00),
        KeyForeground = Brush(0xFF, 0xFA, 0xFA, 0xFA),
        KeySecondaryForeground = Brush(0xAA, 0xB8, 0xBE, 0xC8),

        AccentBackground = Brush(0xFF, 0x4C, 0xC2, 0xFF),
        AccentLatchedBackground = Brush(0x44, 0x4C, 0xC2, 0xFF),
        AccentForeground = Brush(0xFF, 0x0A, 0x12, 0x1A),
        AccentBorder = Brush(0xCC, 0x4C, 0xC2, 0xFF),
        LedOffBrush = Brush(0x40, 0xFF, 0xFF, 0xFF),
        LedOnBrush = Brush(0xFF, 0x4C, 0xC2, 0xFF),
    };

    private static ThemePalette CreateLight() => new()
    {
        SurfaceBackground = Brush(0xF0, 0xEA, 0xEE, 0xF4),
        SurfaceBorder = Brush(0x33, 0x00, 0x00, 0x00),
        HeaderText = Brush(0xFF, 0x1A, 0x1C, 0x20),
        HeaderMutedText = Brush(0xAA, 0x4B, 0x52, 0x5E),
        ToolbarButtonBackground = Brush(0x16, 0x00, 0x00, 0x00),
        ToolbarButtonHover = Brush(0x28, 0x00, 0x00, 0x00),

        KeyBackground = Brush(0xFF, 0xFF, 0xFF, 0xFF),
        ActionKeyBackground = Brush(0xFF, 0xDF, 0xE4, 0xEC),
        KeyHoverBackground = Brush(0xFF, 0xF5, 0xF7, 0xFA),
        KeyPressedBackground = Brush(0xFF, 0xCC, 0xD4, 0xE0),
        KeyBorder = Brush(0x24, 0x00, 0x00, 0x00),
        KeyBottomShadow = Brush(0x38, 0x00, 0x00, 0x00),
        KeyForeground = Brush(0xFF, 0x16, 0x18, 0x1C),
        KeySecondaryForeground = Brush(0xAA, 0x5A, 0x62, 0x70),

        AccentBackground = Brush(0xFF, 0x00, 0x67, 0xC0),
        AccentLatchedBackground = Brush(0x30, 0x00, 0x67, 0xC0),
        AccentForeground = Brush(0xFF, 0xFF, 0xFF, 0xFF),
        AccentBorder = Brush(0xCC, 0x00, 0x67, 0xC0),
        LedOffBrush = Brush(0x33, 0x00, 0x00, 0x00),
        LedOnBrush = Brush(0xFF, 0x00, 0x67, 0xC0),
    };

    private static SolidColorBrush Brush(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
}
