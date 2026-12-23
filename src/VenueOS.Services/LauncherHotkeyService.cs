using VenueOS.Core;

namespace VenueOS.Services;

/// <summary>The polled keyboard state <see cref="LauncherHotkeyService"/> needs each frame. Read-only: nothing here
/// can consume or suppress a key.</summary>
public interface IHotkeyInput
{
    bool IsKeyDown(int virtualKey);
    HotkeyModifiers Modifiers { get; }
    /// <summary>True while the operator is typing — FFXIV chat or any other game text box, or any plugin's.</summary>
    bool IsTextEntryActive { get; }
}

/// <summary>Owns the launcher's toggle hotkey and the one piece of state it changes: whether the launcher is
/// currently hidden.
///
/// <b>Enabled vs. hidden.</b> <see cref="LauncherSettings.Enabled"/> is the persisted feature switch (Settings →
/// Launcher, <c>/venueos launcher</c>); this class never writes it. "Hidden" is temporary, in memory only, and means
/// something only while the launcher is enabled — so the hotkey can always bring the launcher back, a reload always
/// starts with an enabled launcher showing, and turning the launcher off and on again shows it.
///
/// <b>Conflicts.</b> A shortcut is stored only after <see cref="HotkeyConflicts.Evaluate"/> found it free, and is
/// checked again on every press: keybinds can change in game afterwards and differ per character, and a press that
/// now belongs to FFXIV must not also toggle the launcher.</summary>
public sealed class LauncherHotkeyService(GlobalSettingsService settings, IGameKeybindSource keybinds, IHotkeyInput input)
{
    private readonly HotkeyPressTracker tracker = new();
    private bool hidden;
    private bool capturing;
    private HotkeyBinding? reportedBlocked;

    /// <summary>Raised when a press was ignored because the shortcut is no longer known to be free; once per
    /// shortcut, so pressing a key FFXIV has since taken over doesn't produce a message every time.</summary>
    public event Action<string>? Blocked;

    public HotkeyBinding? Hotkey => settings.Launcher.ToggleHotkey;
    public bool IsLauncherVisible => settings.Launcher.Enabled && !hidden;
    public bool IsLauncherHidden => settings.Launcher.Enabled && hidden;

    public void ShowLauncher() => hidden = false;

    public HotkeyCheck Check(HotkeyBinding binding) => HotkeyConflicts.Evaluate(binding, keybinds);

    /// <summary>Stores the shortcut only if it is verified free; otherwise the current one is left untouched and the
    /// result says why.</summary>
    public HotkeyCheck TryAssign(HotkeyBinding binding)
    {
        var check = Check(binding);
        if (check.IsAvailable) Store(binding);
        return check;
    }

    /// <summary>Also shows the launcher: with no hotkey left, nothing the operator would think of could unhide it.</summary>
    public void Clear() { Store(null); hidden = false; }

    /// <summary>Called by the settings page on every frame it is capturing a new shortcut; suppresses the hotkey for
    /// the next <see cref="Tick"/> only, so leaving the page mid-capture can't disable it.</summary>
    public void SuppressForCapture() => capturing = true;

    /// <summary>Once per drawn frame. <paramref name="canShowLauncher"/> is the session presentation gate — a hotkey
    /// must not change the visibility of something that can't be on screen.</summary>
    public void Tick(bool canShowLauncher)
    {
        var suppressed = capturing || !canShowLauncher;
        capturing = false;
        var launcher = settings.Launcher;
        if (!launcher.Enabled) hidden = false;
        if (launcher.ToggleHotkey is not { } hotkey) return;

        var pressed = tracker.Update(input.IsKeyDown(hotkey.VirtualKey), input.Modifiers == hotkey.Modifiers, suppressed || input.IsTextEntryActive);
        if (!pressed || !launcher.Enabled) return;

        var check = Check(hotkey);
        if (check.IsAvailable) { hidden = !hidden; reportedBlocked = null; return; }
        if (hotkey == reportedBlocked) return;
        reportedBlocked = hotkey;
        Blocked?.Invoke(check.Message);
    }

    private void Store(HotkeyBinding? binding)
    {
        settings.SetLauncher(settings.Launcher with { ToggleHotkey = binding });
        tracker.RequireRelease();
        reportedBlocked = null;
    }
}
