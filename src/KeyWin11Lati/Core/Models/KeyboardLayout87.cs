namespace KeyWin11Lati.Core.Models;

/// <summary>
/// Exact 87-key physical Tenkeyless (TKL) US ANSI keyboard layout.
/// Row totals: 16 + 17 + 17 + 13 + 13 + 11 = 87 physical keys.
/// Main block width = 15.0u per row; Nav cluster width = 3.0u per row.
/// </summary>
public static class KeyboardLayout87
{
    public const int ExpectedKeyCount = 87;
    public const double MainBlockUnits = 15.0;
    public const double ClusterGapUnits = 0.45;
    public const double NavBlockUnits = 3.0;
    public const double TotalUnits = MainBlockUnits + ClusterGapUnits + NavBlockUnits;

    public static IReadOnlyList<KeyboardRow> Rows { get; } = BuildRows();

    public static IReadOnlyList<KeyDefinition> AllKeys { get; } = Rows
        .SelectMany(r => r.MainBlock.Concat(r.NavBlock))
        .Where(s => s.Key is not null)
        .Select(s => s.Key!)
        .ToArray();

    private static IReadOnlyList<KeyboardRow> BuildRows()
    {
        return
        [
            // Row 0: Function row (13 main + 3 nav = 16 keys)
            new KeyboardRow(
                RowIndex: 0,
                MainBlock:
                [
                    K("Esc", "Esc", 0x1B, 0x01, 1.0, KeyRole.Action, repeatable: false),
                    S(1.0),
                    K("F1", "F1", 0x70, 0x3B, 1.0, KeyRole.Function, repeatable: false),
                    K("F2", "F2", 0x71, 0x3C, 1.0, KeyRole.Function, repeatable: false),
                    K("F3", "F3", 0x72, 0x3D, 1.0, KeyRole.Function, repeatable: false),
                    K("F4", "F4", 0x73, 0x3E, 1.0, KeyRole.Function, repeatable: false),
                    S(0.5),
                    K("F5", "F5", 0x74, 0x3F, 1.0, KeyRole.Function, repeatable: false),
                    K("F6", "F6", 0x75, 0x40, 1.0, KeyRole.Function, repeatable: false),
                    K("F7", "F7", 0x76, 0x41, 1.0, KeyRole.Function, repeatable: false),
                    K("F8", "F8", 0x77, 0x42, 1.0, KeyRole.Function, repeatable: false),
                    S(0.5),
                    K("F9", "F9", 0x78, 0x43, 1.0, KeyRole.Function, repeatable: false),
                    K("F10", "F10", 0x79, 0x44, 1.0, KeyRole.Function, repeatable: false),
                    K("F11", "F11", 0x7A, 0x57, 1.0, KeyRole.Function, repeatable: false),
                    K("F12", "F12", 0x7B, 0x58, 1.0, KeyRole.Function, repeatable: false),
                ],
                NavBlock:
                [
                    K("PrtSc", "PrtSc", 0x2C, 0x37, 1.0, KeyRole.Function, isExtended: true, repeatable: false),
                    K("ScrLk", "ScrLk", 0x91, 0x46, 1.0, KeyRole.Toggle, repeatable: false),
                    K("Pause", "Pause", 0x13, 0x45, 1.0, KeyRole.Function, repeatable: false),
                ]),

            // Row 1: Number row (14 main + 3 nav = 17 keys)
            new KeyboardRow(
                RowIndex: 1,
                MainBlock:
                [
                    K("Oem3", "`", 0xC0, 0x29, 1.0, KeyRole.Character, shiftLabel: "~"),
                    K("D1", "1", 0x31, 0x02, 1.0, KeyRole.Character, shiftLabel: "!"),
                    K("D2", "2", 0x32, 0x03, 1.0, KeyRole.Character, shiftLabel: "@"),
                    K("D3", "3", 0x33, 0x04, 1.0, KeyRole.Character, shiftLabel: "#"),
                    K("D4", "4", 0x34, 0x05, 1.0, KeyRole.Character, shiftLabel: "$"),
                    K("D5", "5", 0x35, 0x06, 1.0, KeyRole.Character, shiftLabel: "%"),
                    K("D6", "6", 0x36, 0x07, 1.0, KeyRole.Character, shiftLabel: "^"),
                    K("D7", "7", 0x37, 0x08, 1.0, KeyRole.Character, shiftLabel: "&"),
                    K("D8", "8", 0x38, 0x09, 1.0, KeyRole.Character, shiftLabel: "*"),
                    K("D9", "9", 0x39, 0x0A, 1.0, KeyRole.Character, shiftLabel: "("),
                    K("D0", "0", 0x30, 0x0B, 1.0, KeyRole.Character, shiftLabel: ")"),
                    K("OemMinus", "-", 0xBD, 0x0C, 1.0, KeyRole.Character, shiftLabel: "_"),
                    K("OemPlus", "=", 0xBB, 0x0D, 1.0, KeyRole.Character, shiftLabel: "+"),
                    K("Backspace", "⌫", 0x08, 0x0E, 2.0, KeyRole.Action, repeatable: true),
                ],
                NavBlock:
                [
                    K("Insert", "Ins", 0x2D, 0x52, 1.0, KeyRole.Navigation, isExtended: true, repeatable: false),
                    K("Home", "Home", 0x24, 0x47, 1.0, KeyRole.Navigation, isExtended: true, repeatable: true),
                    K("PageUp", "PgUp", 0x21, 0x49, 1.0, KeyRole.Navigation, isExtended: true, repeatable: true),
                ]),

            // Row 2: Top alpha row (14 main + 3 nav = 17 keys)
            new KeyboardRow(
                RowIndex: 2,
                MainBlock:
                [
                    K("Tab", "Tab", 0x09, 0x0F, 1.5, KeyRole.Action, repeatable: true),
                    L("Q", 0x51, 0x10),
                    L("W", 0x57, 0x11),
                    L("E", 0x45, 0x12),
                    L("R", 0x52, 0x13),
                    L("T", 0x54, 0x14),
                    L("Y", 0x59, 0x15),
                    L("U", 0x55, 0x16),
                    L("I", 0x49, 0x17),
                    L("O", 0x4F, 0x18),
                    L("P", 0x50, 0x19),
                    K("Oem4", "[", 0xDB, 0x1A, 1.0, KeyRole.Character, shiftLabel: "{"),
                    K("Oem6", "]", 0xDD, 0x1B, 1.0, KeyRole.Character, shiftLabel: "}"),
                    K("Oem5", "\\", 0xDC, 0x2B, 1.5, KeyRole.Character, shiftLabel: "|"),
                ],
                NavBlock:
                [
                    K("Delete", "Del", 0x2E, 0x53, 1.0, KeyRole.Navigation, isExtended: true, repeatable: true),
                    K("End", "End", 0x23, 0x4F, 1.0, KeyRole.Navigation, isExtended: true, repeatable: true),
                    K("PageDown", "PgDn", 0x22, 0x51, 1.0, KeyRole.Navigation, isExtended: true, repeatable: true),
                ]),

            // Row 3: Home row (13 main + 0 nav = 13 keys)
            new KeyboardRow(
                RowIndex: 3,
                MainBlock:
                [
                    K("CapsLock", "Caps", 0x14, 0x3A, 1.75, KeyRole.Toggle, repeatable: false),
                    L("A", 0x41, 0x1E),
                    L("S", 0x53, 0x1F),
                    L("D", 0x44, 0x20),
                    L("F", 0x46, 0x21),
                    L("G", 0x47, 0x22),
                    L("H", 0x48, 0x23),
                    L("J", 0x4A, 0x24),
                    L("K", 0x4B, 0x25),
                    L("L", 0x4C, 0x26),
                    K("Oem1", ";", 0xBA, 0x27, 1.0, KeyRole.Character, shiftLabel: ":"),
                    K("Oem7", "'", 0xDE, 0x28, 1.0, KeyRole.Character, shiftLabel: "\""),
                    K("Enter", "Enter ↵", 0x0D, 0x1C, 2.25, KeyRole.Action, repeatable: true),
                ],
                NavBlock:
                [
                    S(3.0),
                ]),

            // Row 4: Shift row (12 main + 1 nav = 13 keys)
            new KeyboardRow(
                RowIndex: 4,
                MainBlock:
                [
                    K("LShift", "Shift", 0xA0, 0x2A, 2.25, KeyRole.Modifier, modifier: ModifierKind.Shift, repeatable: false),
                    L("Z", 0x5A, 0x2C),
                    L("X", 0x58, 0x2D),
                    L("C", 0x43, 0x2E),
                    L("V", 0x56, 0x2F),
                    L("B", 0x42, 0x30),
                    L("N", 0x4E, 0x31),
                    L("M", 0x4D, 0x32),
                    K("OemComma", ",", 0xBC, 0x33, 1.0, KeyRole.Character, shiftLabel: "<"),
                    K("OemPeriod", ".", 0xBE, 0x34, 1.0, KeyRole.Character, shiftLabel: ">"),
                    K("Oem2", "/", 0xBF, 0x35, 1.0, KeyRole.Character, shiftLabel: "?"),
                    K("RShift", "Shift", 0xA1, 0x36, 2.75, KeyRole.Modifier, modifier: ModifierKind.Shift, repeatable: false),
                ],
                NavBlock:
                [
                    S(1.0),
                    K("Up", "▲", 0x26, 0x48, 1.0, KeyRole.Navigation, isExtended: true, repeatable: true),
                    S(1.0),
                ]),

            // Row 5: Bottom modifier row (8 main + 3 nav = 11 keys)
            new KeyboardRow(
                RowIndex: 5,
                MainBlock:
                [
                    K("LCtrl", "Ctrl", 0xA2, 0x1D, 1.25, KeyRole.Modifier, modifier: ModifierKind.Ctrl, repeatable: false),
                    K("LWin", "⊞", 0x5B, 0x5B, 1.25, KeyRole.Modifier, isExtended: true, modifier: ModifierKind.Win, repeatable: false),
                    K("LAlt", "Alt", 0xA4, 0x38, 1.25, KeyRole.Modifier, modifier: ModifierKind.Alt, repeatable: false),
                    K("Space", "Space", 0x20, 0x39, 6.25, KeyRole.Character, repeatable: true),
                    K("RAlt", "Alt", 0xA5, 0x38, 1.25, KeyRole.Modifier, isExtended: true, modifier: ModifierKind.Alt, repeatable: false),
                    K("RWin", "⊞", 0x5C, 0x5C, 1.25, KeyRole.Modifier, isExtended: true, modifier: ModifierKind.Win, repeatable: false),
                    K("Apps", "☰", 0x5D, 0x5D, 1.25, KeyRole.Action, isExtended: true, repeatable: false),
                    K("RCtrl", "Ctrl", 0xA3, 0x1D, 1.25, KeyRole.Modifier, isExtended: true, modifier: ModifierKind.Ctrl, repeatable: false),
                ],
                NavBlock:
                [
                    K("Left", "◀", 0x25, 0x4B, 1.0, KeyRole.Navigation, isExtended: true, repeatable: true),
                    K("Down", "▼", 0x28, 0x50, 1.0, KeyRole.Navigation, isExtended: true, repeatable: true),
                    K("Right", "▶", 0x27, 0x4D, 1.0, KeyRole.Navigation, isExtended: true, repeatable: true),
                ]),
        ];
    }

    private static LayoutSlot S(double units) => LayoutSlot.Spacer(units);

    private static LayoutSlot L(string letter, ushort vk, ushort scanCode) =>
        LayoutSlot.FromKey(new KeyDefinition(
            Id: letter,
            Label: letter.ToLowerInvariant(),
            VirtualKey: vk,
            ScanCode: scanCode,
            WidthUnits: 1.0,
            Role: KeyRole.Letter,
            ShiftLabel: letter.ToUpperInvariant(),
            Repeatable: true));

    private static LayoutSlot K(
        string id,
        string label,
        ushort vk,
        ushort scanCode,
        double width,
        KeyRole role,
        bool isExtended = false,
        string? shiftLabel = null,
        ModifierKind modifier = ModifierKind.None,
        bool repeatable = true) =>
        LayoutSlot.FromKey(new KeyDefinition(
            Id: id,
            Label: label,
            VirtualKey: vk,
            ScanCode: scanCode,
            WidthUnits: width,
            Role: role,
            IsExtended: isExtended,
            ShiftLabel: shiftLabel,
            Modifier: modifier,
            Repeatable: repeatable));
}
