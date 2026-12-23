namespace VenueOS.Core;

public enum LauncherClickAction { Open, Restore, Focus, OpenSettings }

/// <summary>Pure decision logic for a Module Launcher button: which single action a click performs, and the tooltip
/// that describes it. Returning exactly one action is what guarantees a Shift-click never also runs the normal
/// click.</summary>
public static class LauncherClicks
{
    /// <summary>Normal click: closed → Open; hidden → Restore to whichever of Expanded/Collapsed it was; already
    /// showing → Focus only, deliberately never expanding a collapsed window. Shift-click: always settings.</summary>
    public static LauncherClickAction Resolve(ModulePresentationState? state, bool shift) => shift
        ? LauncherClickAction.OpenSettings
        : state switch
        {
            null => LauncherClickAction.Open,
            ModulePresentationState.Hidden => LauncherClickAction.Restore,
            _ => LauncherClickAction.Focus,
        };

    public static string Tooltip(string displayName, ModulePresentationState? state, bool hasDedicatedSettings)
    {
        var click = Resolve(state, shift: false) switch
        {
            LauncherClickAction.Open => "Click to open",
            LauncherClickAction.Restore => "Click to restore",
            _ => "Click to bring to front",
        };
        var settings = hasDedicatedSettings ? "Shift-click for settings" : "Shift-click for Settings → Modules (no settings of its own)";
        return $"{displayName}\n{click} • {settings}";
    }
}
