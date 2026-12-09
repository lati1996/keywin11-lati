using System.Runtime.InteropServices;

namespace KeyWin11Lati.Core.Input;

public interface IKeyInputSender
{
    void SendKeyDown(ushort virtualKey, ushort scanCode, bool isExtended);
    void SendKeyUp(ushort virtualKey, ushort scanCode, bool isExtended);
    bool IsKeyToggled(ushort virtualKey);
    void SendUnicodeText(string text) { }
}

public sealed class NativeKeyInputSender : IKeyInputSender
{
    private const uint INPUT_KEYBOARD = 1;
    private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const uint KEYEVENTF_UNICODE = 0x0004;
    private const uint KEYEVENTF_SCANCODE = 0x0008;

    private static readonly IntPtr ExtraInfoTag = new(0x4B573131); // "KW11"

    public void SendKeyDown(ushort virtualKey, ushort scanCode, bool isExtended)
    {
        Send(virtualKey, scanCode, isExtended, keyUp: false);
    }

    public void SendKeyUp(ushort virtualKey, ushort scanCode, bool isExtended)
    {
        Send(virtualKey, scanCode, isExtended, keyUp: true);
    }

    public bool IsKeyToggled(ushort virtualKey)
    {
        return (GetKeyState(virtualKey) & 0x0001) != 0;
    }

    public void SendUnicodeText(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var inputs = new INPUT[text.Length * 2];
        int idx = 0;
        foreach (char ch in text)
        {
            inputs[idx++] = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0,
                        wScan = ch,
                        dwFlags = KEYEVENTF_UNICODE,
                        time = 0,
                        dwExtraInfo = ExtraInfoTag
                    }
                }
            };

            inputs[idx++] = new INPUT
            {
                type = INPUT_KEYBOARD,
                U = new InputUnion
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0,
                        wScan = ch,
                        dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP,
                        time = 0,
                        dwExtraInfo = ExtraInfoTag
                    }
                }
            };
        }

        _ = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    private static void Send(ushort virtualKey, ushort scanCode, bool isExtended, bool keyUp)
    {
        uint flags = 0;

        // Use hardware ScanCode mode for standard/typing/modifier keys so shortcuts,
        // terminals, games, and Vietnamese IMEs (UniKey/EVKey/Windows Telex) receive
        // authentic physical keystrokes. Use VK mode for Pause and PrintScreen where
        // Windows expects explicit virtual-key semantics.
        var useScanCode = scanCode != 0 && virtualKey != 0x13 && virtualKey != 0x2C;
        if (useScanCode)
        {
            flags |= KEYEVENTF_SCANCODE;
        }

        if (isExtended)
        {
            flags |= KEYEVENTF_EXTENDEDKEY;
        }

        if (keyUp)
        {
            flags |= KEYEVENTF_KEYUP;
        }

        var input = new INPUT
        {
            type = INPUT_KEYBOARD,
            U = new InputUnion
            {
                ki = new KEYBDINPUT
                {
                    wVk = useScanCode ? (ushort)0 : virtualKey,
                    wScan = scanCode,
                    dwFlags = flags,
                    time = 0,
                    dwExtraInfo = ExtraInfoTag
                }
            }
        };

        var inputs = new[] { input };
        _ = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int nVirtKey);

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)]
        public MOUSEINPUT mi;
        [FieldOffset(0)]
        public KEYBDINPUT ki;
        [FieldOffset(0)]
        public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }
}
