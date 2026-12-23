using Dalamud.Bindings.ImGui;
using VenueOS.Core;
using VenueOS.Plugin.Hotkeys;
using VenueOS.Services;
using VenueOS.Venues;

namespace VenueOS.Plugin.Shell;

/// <summary>The "Toggle hotkey" control on Settings → Launcher: current assignment, Assign/Change, Clear, and key
/// capture. Rules and state live in <see cref="LauncherHotkeyService"/>; this only draws them.
///
/// Capture uses a focused read-only text field because that is what makes Dalamud withhold keys from the game: trying
/// "M" here must not also open the map.</summary>
internal sealed class LauncherHotkeyEditor(LauncherHotkeyService hotkey, GlobalSettingsService globalSettings, DalamudHotkeyInput input)
{
    // The field takes focus a frame or two after it is requested; past this it isn't coming.
    private const int MaxFramesToFocus = 30;

    private HotkeyCapture? capture;
    private int framesWaitingForFocus;
    private bool fieldFocused;
    private HotkeyCheck? rejected;
    private bool justAssigned;

    public void Draw(VenueTheme theme)
    {
        Forms.FieldLabel(theme, "Toggle hotkey");
        if (capture is not null) DrawCapture(theme); else DrawAssignment(theme);
        DrawHelp(theme, "Shows or hides the launcher without turning it off. VenueOS checks the shortcut against this character's FFXIV keybinds; it can't see shortcuts used by Windows or other plugins.");
    }

    private void DrawAssignment(VenueTheme theme)
    {
        var current = hotkey.Hotkey;
        ImGui.AlignTextToFramePadding();
        ImGui.PushStyleColor(ImGuiCol.Text, UiKit.Color(current is null ? theme.Tokens.TextSecondary : theme.Tokens.TextPrimary));
        ImGui.TextUnformatted(current is null ? "Not assigned" : HotkeyKeys.Describe(current));
        ImGui.PopStyleColor();
        ImGui.SameLine();
        if (UiKit.PrimaryButton(theme, current is null ? "Assign Hotkey" : "Change")) BeginCapture();
        if (current is null) return;
        ImGui.SameLine();
        if (UiKit.GhostButton(theme, "Clear")) { hotkey.Clear(); justAssigned = false; return; }

        var check = hotkey.Check(current);
        if (!check.IsAvailable) UiKit.WarningState(theme, $"This hotkey is paused. {check.Message}");
        else if (!globalSettings.Launcher.Enabled) UiKit.WarningState(theme, "The hotkey works only while the launcher is enabled.");
        else if (justAssigned) DrawHelp(theme, "Hotkey saved. No FFXIV keybind uses it.", theme.Tokens.Success);

        if (hotkey.IsLauncherHidden)
        {
            UiKit.WarningState(theme, "The launcher is currently hidden by the hotkey.");
            if (UiKit.GhostButton(theme, "Show Launcher")) hotkey.ShowLauncher();
        }
    }

    private void BeginCapture()
    {
        capture = new HotkeyCapture();
        framesWaitingForFocus = 0;
        fieldFocused = false;
        rejected = null;
        justAssigned = false;
    }

    /// <summary>Enter and Tab make a text field give up focus by themselves. That isn't the operator cancelling, so
    /// they get the same explanation as any other unusable key and capture carries on.</summary>
    private static int? FocusStealingKeyDown() =>
        ImGui.IsKeyDown(ImGuiKey.Enter) || ImGui.IsKeyDown(ImGuiKey.KeypadEnter) ? HotkeyKeys.Enter
        : ImGui.IsKeyDown(ImGuiKey.Tab) ? HotkeyKeys.Tab : null;

    private void DrawCapture(VenueTheme theme)
    {
        hotkey.SuppressForCapture();

        var held = capture!.Pending is { } pending ? HotkeyKeys.Describe(pending) : HotkeyKeys.DescribeModifiers(DalamudHotkeyInput.CaptureModifiers);
        var empty = "";
        if (framesWaitingForFocus == 0) ImGui.SetKeyboardFocusHere();
        Forms.PushFieldStyle(theme);
        ImGui.SetNextItemWidth(260);
        ImGui.InputTextWithHint("##launcher-hotkey-capture", held.Length > 0 ? held : "Press a shortcut...", ref empty, 1, ImGuiInputTextFlags.ReadOnly);
        Forms.PopFieldStyle();
        var focused = ImGui.IsItemActive();
        ImGui.SameLine();
        var cancelled = UiKit.GhostButton(theme, "Cancel");

        DrawHelp(theme, "Hold the keys you want, then let go to save. Esc or clicking elsewhere cancels.");
        if (rejected is not null) UiKit.ErrorState(theme, rejected.Message);

        if (fieldFocused && !focused && FocusStealingKeyDown() is { } key)
        {
            BeginCapture();
            rejected = hotkey.Check(new HotkeyBinding(key));
            return;
        }
        // Otherwise losing focus means Esc, a click elsewhere, or this page having been away for a while.
        fieldFocused |= focused;
        if (cancelled || (fieldFocused && !focused) || ++framesWaitingForFocus > MaxFramesToFocus && !fieldFocused) { capture = null; return; }
        if (!focused || capture.Update(input.CapturableKeysDown(), DalamudHotkeyInput.CaptureModifiers) is not { } captured) return;

        var check = hotkey.TryAssign(captured);
        justAssigned = check.IsAvailable;
        rejected = check.IsAvailable ? null : check;
        if (check.IsAvailable) capture = null; // otherwise keep capturing, so another shortcut can be tried right away
    }

    private static void DrawHelp(VenueTheme theme, string text, string? color = null)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, UiKit.Color(color ?? theme.Tokens.TextSecondary));
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
    }
}
