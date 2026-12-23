namespace VenueOS.Core;

/// <summary>Keyboard modifiers of a VenueOS hotkey. The values deliberately equal the game's own
/// <c>KeyModifierFlag</c> bits, so a game keybind's modifier byte converts without a mapping table.</summary>
[Flags]
public enum HotkeyModifiers { None = 0, Shift = 1, Ctrl = 2, Alt = 4 }

/// <summary>One keyboard shortcut: a Windows virtual-key code plus modifiers. Left and right modifier keys are never
/// distinguished. Persisted as part of <c>LauncherSettings</c>.</summary>
public sealed record HotkeyBinding(int VirtualKey, HotkeyModifiers Modifiers = HotkeyModifiers.None);

/// <summary>Which keys can be used as a VenueOS hotkey, and what they are called. An allowlist: mouse buttons, lone
/// modifiers, the Windows keys, IME keys and lock keys are all unsupported simply by not being listed.</summary>
public static class HotkeyKeys
{
    public const int Tab = 0x09, Enter = 0x0D, Escape = 0x1B;
    private const int Delete = 0x2E, F4 = 0x73, F13 = 0x7C, F24 = 0x87;

    private static readonly IReadOnlyDictionary<int, string> SupportedNames = BuildSupportedNames();

    /// <summary>Keys that are recognized during capture only so the operator is told why they can't be used, instead
    /// of nothing happening. They belong to typing, menu navigation or keyboard state.</summary>
    private static readonly IReadOnlyDictionary<int, string> UnsupportedNames = new Dictionary<int, string>
    {
        [0x08] = "Backspace", [Tab] = "Tab", [Enter] = "Enter", [0x14] = "Caps Lock", [Escape] = "Esc",
        [0x20] = "Space", [0x90] = "Num Lock", [0x91] = "Scroll Lock",
    };

    /// <summary>Every key worth polling while capturing a shortcut (Escape is excluded: it cancels capture).</summary>
    public static IReadOnlyList<int> Capturable { get; } =
        SupportedNames.Keys.Concat(UnsupportedNames.Keys).Where(k => k != Escape).ToArray();

    public static bool IsSupported(int virtualKey) => SupportedNames.ContainsKey(virtualKey);

    /// <summary>F13–F24 have no entry in FFXIV's own virtual-key table, so the game can neither read nor bind them.
    /// They are the only supported keys for which "the game has no code for this key" is a safe answer; for any other
    /// key it means the lookup failed.</summary>
    public static bool IsUnknownToGame(int virtualKey) => virtualKey is >= F13 and <= F24;

    /// <summary>Combinations Windows acts on before (or as well as) any application.</summary>
    public static bool IsReservedByWindows(HotkeyBinding binding) =>
        (binding.VirtualKey == F4 && binding.Modifiers.HasFlag(HotkeyModifiers.Alt)) ||
        (binding.VirtualKey == Delete && binding.Modifiers.HasFlag(HotkeyModifiers.Ctrl | HotkeyModifiers.Alt));

    public static string Describe(HotkeyBinding binding)
    {
        var name = SupportedNames.TryGetValue(binding.VirtualKey, out var supported) ? supported
            : UnsupportedNames.TryGetValue(binding.VirtualKey, out var unsupported) ? unsupported
            : $"Key 0x{binding.VirtualKey:X2}";
        return DescribeModifiers(binding.Modifiers) + name;
    }

    /// <summary>"Ctrl + Shift + " — the prefix shown while only modifiers are held; empty for no modifiers.</summary>
    public static string DescribeModifiers(HotkeyModifiers modifiers) =>
        (modifiers.HasFlag(HotkeyModifiers.Ctrl) ? "Ctrl + " : "") +
        (modifiers.HasFlag(HotkeyModifiers.Alt) ? "Alt + " : "") +
        (modifiers.HasFlag(HotkeyModifiers.Shift) ? "Shift + " : "");

    private static Dictionary<int, string> BuildSupportedNames()
    {
        var names = new Dictionary<int, string>
        {
            [0x13] = "Pause", [0x21] = "Page Up", [0x22] = "Page Down", [0x23] = "End", [0x24] = "Home",
            [0x25] = "Left Arrow", [0x26] = "Up Arrow", [0x27] = "Right Arrow", [0x28] = "Down Arrow",
            [0x2D] = "Insert", [Delete] = "Delete",
            [0x6A] = "Numpad *", [0x6B] = "Numpad +", [0x6D] = "Numpad -", [0x6E] = "Numpad .", [0x6F] = "Numpad /",
            // Punctuation is labelled as on a US keyboard; the key itself is what is stored and compared.
            [0xBA] = ";", [0xBB] = "=", [0xBC] = ",", [0xBD] = "-", [0xBE] = ".", [0xBF] = "/", [0xC0] = "`",
            [0xDB] = "[", [0xDC] = "\\", [0xDD] = "]", [0xDE] = "'",
        };
        for (var i = 0; i <= 9; i++) { names[0x30 + i] = i.ToString(); names[0x60 + i] = $"Numpad {i}"; }
        for (var c = 'A'; c <= 'Z'; c++) names[c] = c.ToString();
        for (var i = 1; i <= 24; i++) names[0x6F + i] = $"F{i}";
        return names;
    }
}

/// <summary>One keyboard assignment in FFXIV's live keybind table. <paramref name="GameKeyCode"/> is the game's own
/// key code (<c>SeVirtualKey</c>), not a Windows virtual-key code.</summary>
public readonly record struct GameKeybind(int ActionId, int GameKeyCode, HotkeyModifiers Modifiers);

/// <summary>Read-only view of FFXIV's keybinds. The production implementation is
/// <c>VenueOS.Plugin.Hotkeys.DalamudGameKeybindSource</c>.</summary>
public interface IGameKeybindSource
{
    /// <summary>The game's code for a Windows virtual key, or null if the game has none.</summary>
    int? GetGameKeyCode(int virtualKey);
    /// <summary>Every keyboard assignment of the current character, or null when the table can't be read.</summary>
    IReadOnlyList<GameKeybind>? ReadKeyboardBindings();
    string DescribeAction(int actionId);
}

public enum HotkeyCheckStatus
{
    /// <summary>Checked against the live keybind table; nothing in FFXIV reacts to it.</summary>
    Available,
    /// <summary>The key or combination can't be a hotkey at all.</summary>
    Unsupported,
    /// <summary>At least one FFXIV action would also react to it.</summary>
    Conflict,
    /// <summary>The keybinds could not be read, so nothing is known. Never treated as available.</summary>
    Unverified,
}

public sealed record HotkeyCheck(HotkeyCheckStatus Status, string Message)
{
    public bool IsAvailable => Status == HotkeyCheckStatus.Available;
}

/// <summary>Decides whether a shortcut may be used, given FFXIV's current keybinds. Fails closed: anything that
/// prevents a real check yields <see cref="HotkeyCheckStatus.Unverified"/>.</summary>
public static class HotkeyConflicts
{
    private const int MaxListedActions = 3;

    public static HotkeyCheck Evaluate(HotkeyBinding binding, IGameKeybindSource source)
    {
        var shortcut = HotkeyKeys.Describe(binding);
        if (!HotkeyKeys.IsSupported(binding.VirtualKey))
            return new(HotkeyCheckStatus.Unsupported, $"{shortcut} can't be used as a hotkey. Use a letter, number, function, navigation, numpad or punctuation key, with or without Ctrl, Alt and Shift.");
        if (HotkeyKeys.IsReservedByWindows(binding))
            return new(HotkeyCheckStatus.Unsupported, $"{shortcut} is reserved by Windows.");

        try
        {
            if (source.GetGameKeyCode(binding.VirtualKey) is not { } gameKey)
                return HotkeyKeys.IsUnknownToGame(binding.VirtualKey) ? new(HotkeyCheckStatus.Available, "") : Unverified(shortcut);

            // An empty table is a table that hasn't loaded, not a character with no keybinds.
            if (source.ReadKeyboardBindings() is not { Count: > 0 } keybinds) return Unverified(shortcut);

            var conflicts = keybinds.Where(k => k.GameKeyCode == gameKey && FiresFor(k.Modifiers, binding.Modifiers))
                .OrderByDescending(k => k.Modifiers == binding.Modifiers).DistinctBy(k => k.ActionId).ToArray();
            return conflicts.Length == 0 ? new(HotkeyCheckStatus.Available, "") : Conflict(binding, shortcut, conflicts, source);
        }
        catch (Exception)
        {
            return Unverified(shortcut);
        }
    }

    /// <summary>FFXIV requires a keybind's own modifiers to be held but does not require the others to be up, and then
    /// fires the most specific matching keybind. So with L bound and nothing on Ctrl+L, pressing Ctrl+L still triggers
    /// L. A shortcut is therefore only free if no keybind on its key has a subset of its modifiers; comparing for
    /// equality would miss real conflicts. Established from the game's own check — see
    /// docs/LAUNCHER_HOTKEY_AND_SHIFT_CLICK.md.</summary>
    private static bool FiresFor(HotkeyModifiers required, HotkeyModifiers held) => (required & held) == required;

    private static HotkeyCheck Conflict(HotkeyBinding binding, string shortcut, IReadOnlyList<GameKeybind> conflicts, IGameKeybindSource source)
    {
        var listed = string.Join(", ", conflicts.Take(MaxListedActions)
            .Select(k => $"{source.DescribeAction(k.ActionId)} ({HotkeyKeys.Describe(binding with { Modifiers = k.Modifiers })})"));
        if (conflicts.Count > MaxListedActions) listed += $" and {conflicts.Count - MaxListedActions} more";
        var message = $"{shortcut} is already used by FFXIV: {listed}.";
        if (conflicts[0].Modifiers != binding.Modifiers)
            message += " FFXIV ignores extra held modifiers, so that action would trigger too. Choose a key that isn't used on its own.";
        return new(HotkeyCheckStatus.Conflict, message);
    }

    private static HotkeyCheck Unverified(string shortcut) =>
        new(HotkeyCheckStatus.Unverified, $"VenueOS can't read FFXIV's keybinds right now, so {shortcut} can't be checked for conflicts.");
}

/// <summary>Turns a polled key state into one press per physical keypress. Starts (and restarts, see
/// <see cref="RequireRelease"/>) as if the key were already held, so a key that happens to be down never counts.</summary>
public sealed class HotkeyPressTracker
{
    private bool wasDown = true;

    public void RequireRelease() => wasDown = true;

    /// <summary>True only on the frame the key goes down with the right modifiers. The key state is recorded even when
    /// <paramref name="suppressed"/>, so ending a suppression while the key is still held doesn't count either.</summary>
    public bool Update(bool isDown, bool modifiersMatch, bool suppressed)
    {
        var pressed = isDown && !wasDown;
        wasDown = isDown;
        return pressed && modifiersMatch && !suppressed;
    }
}

/// <summary>Captures one shortcut from polled key states. The shortcut is reported when its key is <b>released</b>:
/// the capture field keeps the keyboard until then, so the held key can't reach the game or the new hotkey through
/// Windows' key repeat.</summary>
public sealed class HotkeyCapture
{
    private HashSet<int>? ignoredUntilReleased;

    /// <summary>The shortcut being held right now, for live display.</summary>
    public HotkeyBinding? Pending { get; private set; }

    public HotkeyBinding? Update(IReadOnlyCollection<int> keysDown, HotkeyModifiers modifiers)
    {
        // Keys already down when capture starts belong to whatever the operator was doing before.
        ignoredUntilReleased ??= [.. keysDown];
        ignoredUntilReleased.IntersectWith(keysDown);

        if (Pending is { } pending)
        {
            if (keysDown.Contains(pending.VirtualKey)) return null;
            Pending = null;
            return pending;
        }
        foreach (var key in keysDown)
            if (!ignoredUntilReleased.Contains(key)) { Pending = new HotkeyBinding(key, modifiers); break; }
        return null;
    }
}
