using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface.Utility;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using VenueOS.Core;
using VenueOS.Services;

namespace VenueOS.Plugin.Hotkeys;

/// <summary>Polls the keyboard through Dalamud's <see cref="IKeyState"/>. Never writes a key state, so FFXIV always
/// receives every keypress exactly as if VenueOS weren't there.</summary>
internal sealed class DalamudHotkeyInput(IKeyState keyState, IPluginLog log) : IHotkeyInput
{
    private bool textEntryFailureLogged;

    public bool IsKeyDown(int virtualKey) =>
        (keyState.IsVirtualKeyValid(virtualKey) || keyState.IsExtendedVirtualKeyValid(virtualKey)) && keyState[virtualKey];

    public HotkeyModifiers Modifiers =>
        (IsKeyDown((int)VirtualKey.SHIFT) ? HotkeyModifiers.Shift : 0) |
        (IsKeyDown((int)VirtualKey.CONTROL) ? HotkeyModifiers.Ctrl : 0) |
        (IsKeyDown((int)VirtualKey.MENU) ? HotkeyModifiers.Alt : 0);

    /// <summary>If the game can't be asked, the answer is "yes": a hotkey that doesn't respond is better than one that
    /// fires while the operator is typing in chat.</summary>
    public unsafe bool IsTextEntryActive
    {
        get
        {
            if (ImGui.GetIO().WantTextInput) return true;
            try
            {
                var atk = RaptureAtkModule.Instance();
                return atk is null || atk->IsTextInputActive();
            }
            catch (Exception ex)
            {
                if (!textEntryFailureLogged) log.Warning(ex, "Could not tell whether FFXIV text input is active; the launcher hotkey is suspended.");
                textEntryFailureLogged = true;
                return true;
            }
        }
    }

    // ---- Capture ------------------------------------------------------------------------------------------------
    // While the capture field has focus, Dalamud delivers keys to ImGui and withholds them from the game (as for any
    // plugin text field), so IKeyState doesn't see them. Keys ImGui has no code for (F13–F24) still go to IKeyState.

    public IReadOnlyCollection<int> CapturableKeysDown() => HotkeyKeys.Capturable.Where(key =>
        (ImGuiHelpers.VirtualKeyToImGuiKey((VirtualKey)key) is var imGuiKey and not ImGuiKey.None && ImGui.IsKeyDown(imGuiKey)) || IsKeyDown(key)).ToArray();

    public static HotkeyModifiers CaptureModifiers
    {
        get
        {
            var io = ImGui.GetIO();
            return (io.KeyShift ? HotkeyModifiers.Shift : 0) | (io.KeyCtrl ? HotkeyModifiers.Ctrl : 0) | (io.KeyAlt ? HotkeyModifiers.Alt : 0);
        }
    }
}
