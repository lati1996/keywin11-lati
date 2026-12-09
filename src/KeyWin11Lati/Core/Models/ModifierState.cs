namespace KeyWin11Lati.Core.Models;

public enum ModifierLatchState
{
    Off = 0,
    Latched = 1,
    Locked = 2
}

/// <summary>
/// Pure state machine for virtual modifiers supporting both:
/// 1) Multi-touch physical hold (hold Shift + tap A -> releases cleanly without latching)
/// 2) Single-finger / mouse tap (Off -> Latched -> Locked -> Off; Win 2nd tap fires standalone Win)
/// </summary>
public sealed class ModifierStateManager
{
    private readonly Dictionary<ModifierKind, ModifierLatchState> _latchStates = new()
    {
        [ModifierKind.Shift] = ModifierLatchState.Off,
        [ModifierKind.Ctrl] = ModifierLatchState.Off,
        [ModifierKind.Alt] = ModifierLatchState.Off,
        [ModifierKind.Win] = ModifierLatchState.Off,
    };

    private readonly Dictionary<ModifierKind, KeyDefinition> _activeKeyByKind = new();
    private readonly HashSet<ModifierKind> _heldKinds = [];
    private readonly HashSet<ModifierKind> _usedWhileHeld = [];

    public event Action? StateChanged;

    public ModifierLatchState GetLatchState(ModifierKind kind) =>
        _latchStates.TryGetValue(kind, out var state) ? state : ModifierLatchState.Off;

    public bool IsHeld(ModifierKind kind) => _heldKinds.Contains(kind);

    public bool IsActive(ModifierKind kind) =>
        _heldKinds.Contains(kind) || GetLatchState(kind) != ModifierLatchState.Off;

    public bool IsShiftActive => IsActive(ModifierKind.Shift);

    public void PressModifier(KeyDefinition key)
    {
        if (key.Modifier == ModifierKind.None)
        {
            return;
        }

        _heldKinds.Add(key.Modifier);
        _activeKeyByKind[key.Modifier] = key;
        _usedWhileHeld.Remove(key.Modifier);
        StateChanged?.Invoke();
    }

    /// <summary>
    /// Releases a modifier touch/click.
    /// Returns true if a standalone Win tap should be dispatched (user tapped Win twice to open Start Menu).
    /// </summary>
    public bool ReleaseModifier(KeyDefinition key)
    {
        var kind = key.Modifier;
        if (kind == ModifierKind.None)
        {
            return false;
        }

        _heldKinds.Remove(kind);

        // If another key was pressed while this modifier was physically held,
        // treat as a completed multi-touch chord and reset cleanly.
        if (_usedWhileHeld.Remove(kind))
        {
            _latchStates[kind] = ModifierLatchState.Off;
            StateChanged?.Invoke();
            return false;
        }

        var current = _latchStates[kind];

        if (kind == ModifierKind.Win)
        {
            if (current == ModifierLatchState.Off)
            {
                _latchStates[kind] = ModifierLatchState.Latched;
                _activeKeyByKind[kind] = key;
                StateChanged?.Invoke();
                return false;
            }

            // Second tap on Win: clear latch and trigger standalone Win press (Start Menu)
            _latchStates[kind] = ModifierLatchState.Off;
            StateChanged?.Invoke();
            return true;
        }

        _latchStates[kind] = current switch
        {
            ModifierLatchState.Off => ModifierLatchState.Latched,
            ModifierLatchState.Latched => ModifierLatchState.Locked,
            _ => ModifierLatchState.Off,
        };

        if (_latchStates[kind] != ModifierLatchState.Off)
        {
            _activeKeyByKind[kind] = key;
        }

        StateChanged?.Invoke();
        return false;
    }

    /// <summary>
    /// Returns all modifiers that must wrap a non-modifier key stroke,
    /// marks currently held modifiers as used in a chord, and clears one-shot Latched modifiers.
    /// </summary>
    public IReadOnlyList<KeyDefinition> CaptureActiveModifiersForKey()
    {
        var active = new List<KeyDefinition>(4);
        var changed = false;

        foreach (var kind in new[] { ModifierKind.Ctrl, ModifierKind.Alt, ModifierKind.Shift, ModifierKind.Win })
        {
            var held = _heldKinds.Contains(kind);
            var latch = _latchStates[kind];

            if (!held && latch == ModifierLatchState.Off)
            {
                continue;
            }

            if (_activeKeyByKind.TryGetValue(kind, out var modKey))
            {
                active.Add(modKey);
            }

            if (held)
            {
                _usedWhileHeld.Add(kind);
            }
            else if (latch == ModifierLatchState.Latched)
            {
                _latchStates[kind] = ModifierLatchState.Off;
                changed = true;
            }
        }

        if (changed)
        {
            StateChanged?.Invoke();
        }

        return active;
    }

    public void ClearAll()
    {
        var hadAny = _heldKinds.Count > 0 || _latchStates.Values.Any(v => v != ModifierLatchState.Off);
        _heldKinds.Clear();
        _usedWhileHeld.Clear();
        foreach (var key in _latchStates.Keys.ToArray())
        {
            _latchStates[key] = ModifierLatchState.Off;
        }

        if (hadAny)
        {
            StateChanged?.Invoke();
        }
    }
}
