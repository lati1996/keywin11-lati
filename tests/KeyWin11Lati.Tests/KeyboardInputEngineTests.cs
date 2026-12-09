using KeyWin11Lati.Core.Input;
using KeyWin11Lati.Core.Models;
using Xunit;

namespace KeyWin11Lati.Tests;

public sealed class KeyboardInputEngineTests
{
    private sealed record KeyEvent(string Direction, ushort Vk, ushort Scan, bool Extended);

    private sealed class FakeKeyInputSender : IKeyInputSender
    {
        public List<KeyEvent> Events { get; } = [];
        public HashSet<ushort> ToggledKeys { get; } = [];

        public void SendKeyDown(ushort virtualKey, ushort scanCode, bool isExtended) =>
            Events.Add(new KeyEvent("Down", virtualKey, scanCode, isExtended));

        public void SendKeyUp(ushort virtualKey, ushort scanCode, bool isExtended) =>
            Events.Add(new KeyEvent("Up", virtualKey, scanCode, isExtended));

        public bool IsKeyToggled(ushort virtualKey) => ToggledKeys.Contains(virtualKey);
    }

    private static KeyDefinition Key(string id) =>
        KeyboardLayout87.AllKeys.Single(k => k.Id == id);

    [Fact]
    public void NormalKey_DispatchesDownThenUp()
    {
        var sender = new FakeKeyInputSender();
        var engine = new KeyboardInputEngine(sender);
        var a = Key("A");

        engine.OnKeyPressed(a);
        engine.OnKeyReleased(a);

        Assert.Equal(
            [
                new KeyEvent("Down", a.VirtualKey, a.ScanCode, a.IsExtended),
                new KeyEvent("Up", a.VirtualKey, a.ScanCode, a.IsExtended),
            ],
            sender.Events);
    }

    [Fact]
    public void SingleTapShift_LatchesForOneKeyThenAutoReleases()
    {
        var sender = new FakeKeyInputSender();
        var engine = new KeyboardInputEngine(sender);
        var shift = Key("LShift");
        var a = Key("A");
        var b = Key("B");

        // Tap Shift once -> Latched
        engine.OnKeyPressed(shift);
        engine.OnKeyReleased(shift);
        Assert.Equal(ModifierLatchState.Latched, engine.Modifiers.GetLatchState(ModifierKind.Shift));

        // Tap A -> wraps with LShift, then clears latch
        engine.OnKeyPressed(a);
        engine.OnKeyReleased(a);
        Assert.Equal(ModifierLatchState.Off, engine.Modifiers.GetLatchState(ModifierKind.Shift));

        // Tap B -> unshifted
        engine.OnKeyPressed(b);
        engine.OnKeyReleased(b);

        Assert.Equal(
            [
                new KeyEvent("Down", shift.VirtualKey, shift.ScanCode, false),
                new KeyEvent("Down", a.VirtualKey, a.ScanCode, false),
                new KeyEvent("Up", a.VirtualKey, a.ScanCode, false),
                new KeyEvent("Up", shift.VirtualKey, shift.ScanCode, false),
                new KeyEvent("Down", b.VirtualKey, b.ScanCode, false),
                new KeyEvent("Up", b.VirtualKey, b.ScanCode, false),
            ],
            sender.Events);
    }

    [Fact]
    public void DoubleTapShift_LocksUntilThirdTap()
    {
        var sender = new FakeKeyInputSender();
        var engine = new KeyboardInputEngine(sender);
        var shift = Key("LShift");
        var a = Key("A");

        engine.OnKeyPressed(shift);
        engine.OnKeyReleased(shift);
        engine.OnKeyPressed(shift);
        engine.OnKeyReleased(shift);
        Assert.Equal(ModifierLatchState.Locked, engine.Modifiers.GetLatchState(ModifierKind.Shift));

        engine.OnKeyPressed(a);
        engine.OnKeyReleased(a);
        Assert.Equal(ModifierLatchState.Locked, engine.Modifiers.GetLatchState(ModifierKind.Shift));

        engine.OnKeyPressed(shift);
        engine.OnKeyReleased(shift);
        Assert.Equal(ModifierLatchState.Off, engine.Modifiers.GetLatchState(ModifierKind.Shift));
    }

    [Fact]
    public void MultiTouchHoldModifier_ChordDoesNotLatchOnRelease()
    {
        var sender = new FakeKeyInputSender();
        var engine = new KeyboardInputEngine(sender);
        var ctrl = Key("LCtrl");
        var c = Key("C");

        // Hold Ctrl, tap C, release Ctrl
        engine.OnKeyPressed(ctrl);
        engine.OnKeyPressed(c);
        engine.OnKeyReleased(c);
        engine.OnKeyReleased(ctrl);

        Assert.Equal(ModifierLatchState.Off, engine.Modifiers.GetLatchState(ModifierKind.Ctrl));
        Assert.False(engine.Modifiers.IsActive(ModifierKind.Ctrl));
        Assert.Equal(
            [
                new KeyEvent("Down", ctrl.VirtualKey, ctrl.ScanCode, false),
                new KeyEvent("Down", c.VirtualKey, c.ScanCode, false),
                new KeyEvent("Up", c.VirtualKey, c.ScanCode, false),
                new KeyEvent("Up", ctrl.VirtualKey, ctrl.ScanCode, false),
            ],
            sender.Events);
    }

    [Fact]
    public void WinKey_LatchesOnFirstTap_AndFiresStartMenuOnSecondTap()
    {
        var sender = new FakeKeyInputSender();
        var engine = new KeyboardInputEngine(sender);
        var win = Key("LWin");

        // First tap latches Win for Win+R / Win+V combos
        engine.OnKeyPressed(win);
        engine.OnKeyReleased(win);
        Assert.Equal(ModifierLatchState.Latched, engine.Modifiers.GetLatchState(ModifierKind.Win));
        Assert.Empty(sender.Events);

        // Second tap dispatches standalone LWin to open Start Menu
        engine.OnKeyPressed(win);
        engine.OnKeyReleased(win);
        Assert.Equal(ModifierLatchState.Off, engine.Modifiers.GetLatchState(ModifierKind.Win));
        Assert.Equal(
            [
                new KeyEvent("Down", win.VirtualKey, win.ScanCode, true),
                new KeyEvent("Up", win.VirtualKey, win.ScanCode, true),
            ],
            sender.Events);
    }

    [Fact]
    public void KeyRepeat_OnlyRepeatsRepeatableKeys()
    {
        var sender = new FakeKeyInputSender();
        var engine = new KeyboardInputEngine(sender);
        var backspace = Key("Backspace");
        var esc = Key("Esc");
        var shift = Key("LShift");

        engine.OnKeyRepeated(backspace);
        engine.OnKeyRepeated(esc);
        engine.OnKeyRepeated(shift);

        Assert.Equal(2, sender.Events.Count);
        Assert.All(sender.Events, e => Assert.Equal(backspace.VirtualKey, e.Vk));
    }

    [Fact]
    public void DoubleSpacePeriodTracker_ConvertsRapidDoubleSpaceToPeriodOnlyWhenEnabled()
    {
        var tracker = new DoubleSpacePeriodTracker();
        var t0 = new DateTime(2026, 12, 9, 15, 0, 0, DateTimeKind.Utc);

        tracker.RecordTextInput('a');
        Assert.False(tracker.OnSpacePressed(featureEnabled: true, t0));
        Assert.True(tracker.OnSpacePressed(featureEnabled: true, t0.AddMilliseconds(220)));
        // 3rd rapid space must NOT insert another period.
        Assert.False(tracker.OnSpacePressed(featureEnabled: true, t0.AddMilliseconds(350)));

        // Slow second space (> 450ms) must NOT convert.
        tracker.RecordTextInput('b');
        Assert.False(tracker.OnSpacePressed(featureEnabled: true, t0));
        Assert.False(tracker.OnSpacePressed(featureEnabled: true, t0.AddMilliseconds(700)));

        // When feature is disabled, rapid double-space must NEVER convert.
        tracker.RecordTextInput('c');
        Assert.False(tracker.OnSpacePressed(featureEnabled: false, t0));
        Assert.False(tracker.OnSpacePressed(featureEnabled: false, t0.AddMilliseconds(150)));
    }
}
