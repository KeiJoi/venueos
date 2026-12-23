using VenueOS.Core;

namespace VenueOS.Core.Tests;

/// <summary>The rules behind the launcher's toggle hotkey: which shortcuts are allowed given FFXIV's keybinds, when a
/// physical keypress counts, and how a new shortcut is captured.</summary>
public sealed class HotkeyTests
{
    private const int L = 'L', M = 'M', F9 = 0x78, F13 = 0x7C, Semicolon = 0xBA, Enter = 0x0D;
    private const HotkeyModifiers None = HotkeyModifiers.None, Ctrl = HotkeyModifiers.Ctrl, Shift = HotkeyModifiers.Shift, Alt = HotkeyModifiers.Alt;

    /// <summary>Mirrors the real table's two key-code spaces: letters keep their value, ';' becomes 135 and F13 has no
    /// code (read from the Patch 7.58 client).</summary>
    private sealed class FakeKeybinds(params GameKeybind[] keybinds) : IGameKeybindSource
    {
        public Func<IReadOnlyList<GameKeybind>?> Read = () => keybinds;
        public int? GetGameKeyCode(int virtualKey) => virtualKey switch { Semicolon => 135, >= 0x7C and <= 0x87 => null, 0xDB => null, _ => virtualKey };
        public IReadOnlyList<GameKeybind>? ReadKeyboardBindings() => Read();
        public string DescribeAction(int actionId) => $"Action {actionId}";
    }

    private static HotkeyCheck Check(HotkeyBinding binding, params GameKeybind[] keybinds) => HotkeyConflicts.Evaluate(binding, new FakeKeybinds(keybinds));

    // ---- Conflicts ------------------------------------------------------------------------------------------------

    [Fact] public void A_key_no_keybind_uses_is_available() =>
        Assert.Equal(HotkeyCheckStatus.Available, Check(new(F9, Ctrl), new GameKeybind(1, M, None)).Status);

    [Fact] public void An_identical_keybind_is_a_conflict_that_names_the_action()
    {
        var check = Check(new(L, Ctrl), new GameKeybind(249, L, Ctrl));
        Assert.Equal(HotkeyCheckStatus.Conflict, check.Status);
        Assert.Equal("Ctrl + L is already used by FFXIV: Action 249 (Ctrl + L).", check.Message);
    }

    /// <summary>FFXIV only requires a keybind's own modifiers to be held, so pressing Ctrl+Shift+L also triggers a bare
    /// L. An equality comparison would approve all of these.</summary>
    [Theory]
    [InlineData(None, Ctrl | Shift)]
    [InlineData(Ctrl, Ctrl | Shift)]
    [InlineData(Shift, Ctrl | Shift)]
    [InlineData(None, Alt)]
    [InlineData(Ctrl | Alt, Ctrl | Alt | Shift)]
    public void A_keybind_with_fewer_modifiers_on_the_same_key_is_a_conflict(HotkeyModifiers keybind, HotkeyModifiers hotkey)
    {
        var check = Check(new(L, hotkey), new GameKeybind(1, L, keybind));
        Assert.Equal(HotkeyCheckStatus.Conflict, check.Status);
        Assert.Contains("ignores extra held modifiers", check.Message);
    }

    /// <summary>The other direction is safe: FFXIV won't fire Ctrl+L for a bare L, and the hotkey itself needs an exact
    /// modifier match, so pressing Ctrl+L doesn't toggle the launcher either.</summary>
    [Theory]
    [InlineData(Ctrl, None)]
    [InlineData(Ctrl, Shift)]
    [InlineData(Ctrl | Shift, Ctrl)]
    public void A_keybind_needing_a_modifier_the_hotkey_lacks_is_not_a_conflict(HotkeyModifiers keybind, HotkeyModifiers hotkey) =>
        Assert.True(Check(new(L, hotkey), new GameKeybind(1, L, keybind)).IsAvailable);

    [Fact] public void Keys_are_compared_in_the_games_own_key_codes()
    {
        Assert.Equal(HotkeyCheckStatus.Conflict, Check(new(Semicolon), new GameKeybind(1, 135, None)).Status);
        Assert.True(Check(new(Semicolon), new GameKeybind(1, Semicolon, None)).IsAvailable); // 0xBA means something else to the game
    }

    [Fact] public void Several_conflicts_list_exact_matches_first_and_are_capped()
    {
        var check = Check(new(L, Ctrl), new(1, L, None), new(2, L, Ctrl), new(2, L, Ctrl), new(3, L, Ctrl), new(4, L, Ctrl), new(5, L, Ctrl));
        Assert.Equal("Ctrl + L is already used by FFXIV: Action 2 (Ctrl + L), Action 3 (Ctrl + L), Action 4 (Ctrl + L) and 2 more.", check.Message);
    }

    // ---- Inspection unavailable -----------------------------------------------------------------------------------

    [Fact] public void An_unreadable_empty_or_failing_keybind_table_is_never_reported_as_available()
    {
        Func<IReadOnlyList<GameKeybind>?>[] failures = [() => null, () => [], () => throw new InvalidOperationException("struct moved")];
        foreach (var read in failures)
        {
            var check = HotkeyConflicts.Evaluate(new(F9), new FakeKeybinds { Read = read });
            Assert.Equal(HotkeyCheckStatus.Unverified, check.Status);
            Assert.Contains("can't be checked", check.Message);
        }
    }

    [Fact] public void A_missing_game_key_code_is_only_trusted_for_keys_the_game_cannot_read()
    {
        Assert.True(Check(new(F13), new GameKeybind(1, M, None)).IsAvailable);
        Assert.Equal(HotkeyCheckStatus.Unverified, Check(new(0xDB), new GameKeybind(1, M, None)).Status); // '[' should have one
    }

    // ---- Unsupported ----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0)] [InlineData(-5)] [InlineData(9999)] // corrupted config
    [InlineData(0x01)] [InlineData(0x04)] // mouse buttons
    [InlineData(0x10)] [InlineData(0x11)] [InlineData(0x12)] [InlineData(0xA0)] // modifiers alone
    [InlineData(0x5B)] [InlineData(0x1B)] [InlineData(Enter)] [InlineData(0x09)] [InlineData(0x20)] [InlineData(0x14)] [InlineData(0x2C)]
    public void Keys_that_cannot_be_hotkeys_are_rejected(int virtualKey) =>
        Assert.Equal(HotkeyCheckStatus.Unsupported, Check(new(virtualKey, Ctrl), new GameKeybind(1, M, None)).Status);

    [Fact] public void Windows_combinations_are_rejected()
    {
        Assert.Equal(HotkeyCheckStatus.Unsupported, Check(new(0x73, Alt), new GameKeybind(1, M, None)).Status); // Alt+F4
        Assert.Equal(HotkeyCheckStatus.Unsupported, Check(new(0x73, Alt | Shift), new GameKeybind(1, M, None)).Status);
        Assert.Equal(HotkeyCheckStatus.Unsupported, Check(new(0x2E, Ctrl | Alt), new GameKeybind(1, M, None)).Status); // Ctrl+Alt+Del
        Assert.True(Check(new(0x73, Ctrl), new GameKeybind(1, M, None)).IsAvailable);
        Assert.True(Check(new(0x2E, Ctrl), new GameKeybind(1, M, None)).IsAvailable);
    }

    [Theory]
    [InlineData(L, Ctrl | Shift, "Ctrl + Shift + L")]
    [InlineData(F9, None, "F9")]
    [InlineData(0x87, Alt, "Alt + F24")]
    [InlineData(0x65, Ctrl | Alt | Shift, "Ctrl + Alt + Shift + Numpad 5")]
    [InlineData(0xBF, None, "/")]
    [InlineData(0x07, None, "Key 0x07")]
    public void Shortcuts_have_readable_names(int key, HotkeyModifiers modifiers, string expected) =>
        Assert.Equal(expected, HotkeyKeys.Describe(new(key, modifiers)));

    // ---- One press per keypress -----------------------------------------------------------------------------------

    [Fact] public void A_held_key_counts_once_and_again_only_after_release()
    {
        var tracker = new HotkeyPressTracker();
        bool[] down = [false, true, true, true, false, true];
        Assert.Equal([false, true, false, false, false, true], down.Select(d => tracker.Update(d, true, false)));
    }

    [Fact] public void A_key_already_held_at_start_or_after_reassignment_does_not_count()
    {
        var tracker = new HotkeyPressTracker();
        Assert.False(tracker.Update(true, true, false));
        tracker.Update(false, true, false);
        tracker.RequireRelease();
        Assert.False(tracker.Update(true, true, false));
    }

    [Fact] public void Adding_the_modifiers_after_the_key_does_not_count()
    {
        var tracker = new HotkeyPressTracker();
        tracker.Update(false, false, false);
        Assert.False(tracker.Update(true, false, false));
        Assert.False(tracker.Update(true, true, false));
    }

    [Fact] public void A_key_still_held_when_suppression_ends_does_not_count()
    {
        var tracker = new HotkeyPressTracker();
        tracker.Update(false, true, true);
        Assert.False(tracker.Update(true, true, true));
        Assert.False(tracker.Update(true, true, false));
    }

    // ---- Capture --------------------------------------------------------------------------------------------------

    [Fact] public void Capture_reports_the_shortcut_on_release_with_the_modifiers_held_at_the_press()
    {
        var capture = new HotkeyCapture();
        Assert.Null(capture.Update([], Ctrl | Shift));
        Assert.Null(capture.Pending); // modifiers alone are not a shortcut
        Assert.Null(capture.Update([L], Ctrl | Shift));
        Assert.Equal(new HotkeyBinding(L, Ctrl | Shift), capture.Pending);
        Assert.Null(capture.Update([L], None)); // letting go of the modifiers first changes nothing
        Assert.Equal(new HotkeyBinding(L, Ctrl | Shift), capture.Update([], None));
    }

    [Fact] public void Capture_ignores_a_key_already_held_until_it_is_pressed_again()
    {
        var capture = new HotkeyCapture();
        Assert.Null(capture.Update([Enter], None));
        Assert.Null(capture.Update([Enter], None));
        Assert.Null(capture.Pending);
        capture.Update([], None);
        capture.Update([Enter], None);
        Assert.Equal(new HotkeyBinding(Enter), capture.Pending);
    }

    [Fact] public void Capture_keeps_the_first_key_and_can_be_used_again_after_a_rejection()
    {
        var capture = new HotkeyCapture();
        capture.Update([], None);
        capture.Update([L], None);
        Assert.Null(capture.Update([L, M], None));
        Assert.Equal(new HotkeyBinding(L), capture.Update([], None));
        capture.Update([F9], Ctrl);
        Assert.Equal(new HotkeyBinding(F9, Ctrl), capture.Update([], Ctrl));
    }

    [Fact] public void Escape_is_never_capturable_because_it_cancels() => Assert.DoesNotContain(HotkeyKeys.Escape, HotkeyKeys.Capturable);
}
