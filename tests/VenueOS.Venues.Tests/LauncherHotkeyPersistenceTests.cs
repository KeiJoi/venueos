using Newtonsoft.Json;
using VenueOS.Core;
using VenueOS.Services;

namespace VenueOS.Venues.Tests;

/// <summary>The toggle hotkey through the serializer Dalamud really uses for plugin configuration (Newtonsoft,
/// TypeNameHandling.Auto), including configurations written before the hotkey existed.</summary>
public sealed class LauncherHotkeyPersistenceTests
{
    private static readonly JsonSerializerSettings DalamudJson = new() { TypeNameHandling = TypeNameHandling.Auto };

    private static GlobalSettings RoundTrip(GlobalSettings settings) =>
        JsonConvert.DeserializeObject<GlobalSettings>(JsonConvert.SerializeObject(settings, DalamudJson), DalamudJson)!;

    [Fact] public void An_assigned_or_cleared_hotkey_survives_a_config_round_trip()
    {
        var hotkey = new HotkeyBinding(0x78, HotkeyModifiers.Ctrl | HotkeyModifiers.Shift);
        Assert.Equal(hotkey, RoundTrip(new(Launcher: new(ToggleHotkey: hotkey, ButtonsPerRow: 4))).Launcher!.ToggleHotkey);
        Assert.Null(RoundTrip(new(Launcher: new(ToggleHotkey: null))).Launcher!.ToggleHotkey);
    }

    [Fact] public void A_configuration_from_before_the_hotkey_loads_unchanged_with_none_assigned()
    {
        const string old = """{"AutoPopOutModules":true,"Launcher":{"Enabled":true,"PositionX":50.0,"PositionY":60.0,"Width":400.0,"Height":80.0,"Scale":1.25,"ButtonsPerRow":3,"Locked":false,"ModuleOrder":["core.vip"],"ShowOnLauncher":{"games.bingo":false}}}""";
        var launcher = JsonConvert.DeserializeObject<GlobalSettings>(old, DalamudJson)!.Launcher!;
        Assert.Null(launcher.ToggleHotkey);
        Assert.Equal((true, 50f, 1.25f, 3, false), (launcher.Enabled, launcher.PositionX, launcher.Scale, launcher.ButtonsPerRow, launcher.Locked));
        Assert.Equal(["core.vip"], launcher.ModuleOrder!);
    }
}
