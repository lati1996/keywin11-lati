using KeyWin11Lati.Core.Models;

namespace KeyWin11Lati.Core.Input;

public sealed class KeyboardInputEngine
{
    public const ushort VkCapsLock = 0x14;
    public const ushort VkScrollLock = 0x91;

    private readonly IKeyInputSender _sender;

    public ModifierStateManager Modifiers { get; } = new();

    public KeyboardInputEngine(IKeyInputSender sender)
    {
        _sender = sender;
    }

    public bool IsCapsLockOn => _sender.IsKeyToggled(VkCapsLock);
    public bool IsScrollLockOn => _sender.IsKeyToggled(VkScrollLock);

    public void OnKeyPressed(KeyDefinition key)
    {
        if (key.Role == KeyRole.Modifier)
        {
            Modifiers.PressModifier(key);
            return;
        }

        DispatchNormalKey(key);
    }

    public void OnKeyRepeated(KeyDefinition key)
    {
        if (key.Role == KeyRole.Modifier || !key.Repeatable)
        {
            return;
        }

        DispatchNormalKey(key);
    }

    public void OnKeyReleased(KeyDefinition key)
    {
        if (key.Role != KeyRole.Modifier)
        {
            return;
        }

        var sendStandaloneWin = Modifiers.ReleaseModifier(key);
        if (sendStandaloneWin)
        {
            _sender.SendKeyDown(key.VirtualKey, key.ScanCode, key.IsExtended);
            _sender.SendKeyUp(key.VirtualKey, key.ScanCode, key.IsExtended);
        }
    }

    public void ResetState()
    {
        Modifiers.ClearAll();
    }

    private void DispatchNormalKey(KeyDefinition key)
    {
        var activeModifiers = Modifiers.CaptureActiveModifiersForKey();

        foreach (var mod in activeModifiers)
        {
            _sender.SendKeyDown(mod.VirtualKey, mod.ScanCode, mod.IsExtended);
        }

        _sender.SendKeyDown(key.VirtualKey, key.ScanCode, key.IsExtended);
        _sender.SendKeyUp(key.VirtualKey, key.ScanCode, key.IsExtended);

        for (int i = activeModifiers.Count - 1; i >= 0; i--)
        {
            var mod = activeModifiers[i];
            _sender.SendKeyUp(mod.VirtualKey, mod.ScanCode, mod.IsExtended);
        }
    }
}
