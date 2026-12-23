using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using FFXIVClientStructs.FFXIV.Client.UI;
using Lumina.Excel.Sheets;
using VenueOS.Core;

namespace VenueOS.Plugin.Hotkeys;

/// <summary>Reads FFXIV's live keybind table (<c>UIInputData.Keybinds</c>, the table the game itself consults for every
/// keypress). Strictly read-only: no hook, no signature of our own, no write. Dalamud has no service for this, so the
/// layout comes from FFXIVClientStructs, which Dalamud ships and versions together with itself. Must be called from the
/// main thread (it is: from <c>Plugin.Draw</c>).</summary>
internal sealed unsafe class DalamudGameKeybindSource(IKeyState keyState, IDataManager data, IPluginLog log) : IGameKeybindSource
{
    // InputId names entries up to 678 in Patch 7.58. A count far beyond that means the layout no longer matches.
    private const int MaxPlausibleKeybinds = 4096;

    private Dictionary<string, string>? actionNames;

    public int? GetGameKeyCode(int virtualKey) => keyState.TryGetSeVirtualKey(virtualKey, out var code) ? code : null;

    public IReadOnlyList<GameKeybind>? ReadKeyboardBindings()
    {
        var input = UIInputData.Instance();
        if (input is null || input->Keybinds is null || input->NumKeybinds is <= 0 or > MaxPlausibleKeybinds) return null;

        var result = new List<GameKeybind>(input->NumKeybinds);
        for (var i = 0; i < input->NumKeybinds; i++)
            foreach (var setting in input->Keybinds[i].KeySettings)
                if (setting.Key != SeVirtualKey.NO_KEY)
                    result.Add(new GameKeybind(i, (int)setting.Key, (HotkeyModifiers)(setting.KeyModifier & (KeyModifierFlag.Shift | KeyModifierFlag.Ctrl | KeyModifierFlag.Alt))));
        return result;
    }

    /// <summary>The action's name as the game's own Keybind window shows it, in the client's language. Some entries are
    /// internal and have no name there; those fall back to the game's identifier.</summary>
    public string DescribeAction(int actionId)
    {
        var id = Enum.GetName((InputId)actionId);
        if (id is null) return $"unnamed action #{actionId}";
        return (actionNames ??= LoadActionNames()).TryGetValue(id, out var name) ? name : $"internal action {id}";
    }

    private Dictionary<string, string> LoadActionNames()
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            foreach (var row in data.GetExcelSheet<ConfigKey>())
            {
                var (label, text) = (row.Label.ExtractText(), row.Text.ExtractText());
                if (label.Length > 0 && text.Length > 0) names[label] = text;
            }
        }
        catch (Exception ex) { log.Warning(ex, "Could not load FFXIV keybind names; identifiers will be shown instead."); }
        return names;
    }
}
