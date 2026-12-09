namespace KeyWin11Lati.Core.Models;

public enum KeyboardLayoutMode
{
    Docked = 0,
    Float = 1,
    Mobile = 2
}

public enum KeyRole
{
    Character,
    Letter,
    Action,
    Modifier,
    Toggle,
    Function,
    Navigation
}

public enum ModifierKind
{
    None = 0,
    Shift = 1,
    Ctrl = 2,
    Alt = 3,
    Win = 4
}

public sealed record KeyDefinition(
    string Id,
    string Label,
    ushort VirtualKey,
    ushort ScanCode,
    double WidthUnits = 1.0,
    KeyRole Role = KeyRole.Character,
    bool IsExtended = false,
    string? ShiftLabel = null,
    ModifierKind Modifier = ModifierKind.None,
    bool Repeatable = true,
    string? UnicodeText = null);

public sealed record LayoutSlot(
    double WidthUnits,
    KeyDefinition? Key = null)
{
    public bool IsSpacer => Key is null;

    public static LayoutSlot Spacer(double widthUnits) => new(widthUnits, null);
    public static LayoutSlot FromKey(KeyDefinition key) => new(key.WidthUnits, key);
}

public sealed record KeyboardRow(
    int RowIndex,
    IReadOnlyList<LayoutSlot> MainBlock,
    IReadOnlyList<LayoutSlot> NavBlock);
