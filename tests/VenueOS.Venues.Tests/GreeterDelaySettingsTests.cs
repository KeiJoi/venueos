using VenueOS.Core;
using VenueOS.Modules.Operations;
using VenueOS.Services;
using VenueOS.Venues;

namespace VenueOS.Venues.Tests;

/// <summary>VenueOS 0.3.15 regression tests for the Greeter Delay setting. The bug: Settings → Modules → Greeter
/// persisted a changed value to the venue profile but never applied it to the running <see cref="GreeterService"/>,
/// and the panel re-reads <see cref="GreeterService.Settings"/> on every frame, so the field snapped back to its
/// loaded value (0) after +, − or typing, and the greeting engine never saw the change. These tests drive
/// <see cref="GreeterSettingsEditor"/>, the write path the panel now uses, the way the panel does: read the live
/// value, change it, write it back, and read it again on the "next frame."</summary>
public sealed class GreeterDelaySettingsTests
{
    private static readonly Newtonsoft.Json.JsonSerializerSettings DalamudJson = new() { TypeNameHandling = Newtonsoft.Json.TypeNameHandling.Auto };

    // ---- Numeric control --------------------------------------------------------------------------------------

    [Fact] public void Increment_updates_the_live_greeter_and_the_stored_value_and_survives_later_frames()
    {
        var rig = new Rig();
        for (var press = 1; press <= 3; press++)
        {
            var frameValue = rig.Editor.Settings.GreetDelaySeconds; // what the panel reads this frame
            rig.Editor.SetGreetDelaySeconds(rig.VenueId, frameValue + 1); // the + button
            Assert.Equal(press, rig.Editor.Settings.GreetDelaySeconds); // next frame shows the new value
        }
        Assert.Equal(3, rig.Greeter.Settings.GreetDelaySeconds);
        Assert.Equal(3, rig.Stored().GreetDelaySeconds);
        for (var frame = 0; frame < 10; frame++) Assert.Equal(3, rig.Editor.Settings.GreetDelaySeconds); // no reset on re-render
    }

    [Fact] public void Decrement_updates_the_live_greeter_and_the_stored_value()
    {
        var rig = new Rig();
        rig.Editor.SetGreetDelaySeconds(rig.VenueId, 5);
        rig.Editor.SetGreetDelaySeconds(rig.VenueId, rig.Editor.Settings.GreetDelaySeconds - 1);
        rig.Editor.SetGreetDelaySeconds(rig.VenueId, rig.Editor.Settings.GreetDelaySeconds - 1);
        Assert.Equal(3, rig.Greeter.Settings.GreetDelaySeconds);
        Assert.Equal(3, rig.Stored().GreetDelaySeconds);
    }

    [Fact] public void Manual_entry_persists_and_is_what_the_next_frame_shows()
    {
        var rig = new Rig();
        rig.Editor.SetGreetDelaySeconds(rig.VenueId, 12);
        Assert.Equal(12, rig.Editor.Settings.GreetDelaySeconds);
        Assert.Equal(12, rig.Greeter.Settings.GreetDelaySeconds);
        Assert.Equal(12, rig.Stored().GreetDelaySeconds);
    }

    [Theory]
    [InlineData(25, 20)]
    [InlineData(int.MaxValue, 20)]
    [InlineData(-1, 0)]
    [InlineData(int.MinValue, 0)]
    [InlineData(0, 0)]
    [InlineData(20, 20)]
    public void Out_of_range_values_are_clamped_to_the_supported_range(int entered, int expected)
    {
        var rig = new Rig();
        rig.Editor.SetGreetDelaySeconds(rig.VenueId, entered);
        Assert.Equal(expected, rig.Greeter.Settings.GreetDelaySeconds);
        Assert.Equal(expected, rig.Stored().GreetDelaySeconds);
    }

    [Fact] public void Supported_range_is_zero_to_twenty_seconds()
    {
        Assert.Equal(0, GreeterSettings.MinGreetDelaySeconds);
        Assert.Equal(20, GreeterSettings.MaxGreetDelaySeconds);
        Assert.Equal(0, new GreeterSettings().GreetDelaySeconds); // default: no delay
    }

    [Fact] public void Zero_is_a_valid_delay_and_does_not_disable_greeting()
    {
        var rig = new Rig();
        rig.Editor.SetGreetDelaySeconds(rig.VenueId, 7);
        rig.Editor.SetGreetDelaySeconds(rig.VenueId, 0);
        Assert.Equal(0, rig.Stored().GreetDelaySeconds);
        Assert.True(rig.Greeter.Settings.Enabled);
        Assert.True(rig.Greeter.IsEnabled);
    }

    [Fact] public void Changing_the_delay_keeps_every_other_greeter_setting()
    {
        var rig = new Rig();
        rig.Editor.Save(rig.VenueId, new GreeterSettings(AutoGreetEnabled: false, GreetDelaySeconds: 2, Enabled: false, ActivePresetId: 42));
        rig.Editor.SetGreetDelaySeconds(rig.VenueId, 9);
        Assert.Equal(new GreeterSettings(AutoGreetEnabled: false, GreetDelaySeconds: 9, Enabled: false, ActivePresetId: 42), rig.Greeter.Settings);
        Assert.Equal(rig.Greeter.Settings, rig.Stored());
    }

    /// <summary>Same root cause, same card: the two toggles beside Delay were also persisted but never applied.</summary>
    [Fact] public void Auto_greet_and_greeter_enabled_toggles_apply_live_and_persist()
    {
        var rig = new Rig();
        rig.Editor.SetAutoGreetEnabled(rig.VenueId, false);
        rig.Editor.SetEnabled(rig.VenueId, false);
        Assert.False(rig.Greeter.Settings.AutoGreetEnabled); Assert.False(rig.Greeter.IsEnabled);
        Assert.False(rig.Stored().AutoGreetEnabled); Assert.False(rig.Stored().Enabled);
        rig.Editor.SetEnabled(rig.VenueId, true);
        Assert.True(rig.Greeter.IsEnabled); Assert.True(rig.Stored().Enabled);
    }

    [Fact] public void Selecting_a_hotbar_preset_applies_live_and_persists_without_touching_the_delay()
    {
        var rig = new Rig();
        rig.Editor.SetGreetDelaySeconds(rig.VenueId, 4);
        rig.Editor.SetActivePreset(rig.VenueId, 17);
        Assert.Equal(17, rig.Greeter.ActivePresetId);
        Assert.Equal(new GreeterSettings(GreetDelaySeconds: 4, ActivePresetId: 17), rig.Stored());
    }

    // ---- Persistence --------------------------------------------------------------------------------------------

    [Fact] public async Task Saved_delay_survives_a_simulated_plugin_reload_through_the_dalamud_config_serializer()
    {
        var rig = new Rig();
        await rig.Profiles.InitializeAsync();
        rig.Editor.SetGreetDelaySeconds(rig.VenueId, 8);

        // Dalamud persists the venue store inside the plugin configuration with Newtonsoft (TypeNameHandling.Auto).
        var persisted = Newtonsoft.Json.JsonConvert.SerializeObject(rig.Store.Read(), DalamudJson);
        var reloadedSnapshot = Newtonsoft.Json.JsonConvert.DeserializeObject<VenueStoreSnapshot>(persisted, DalamudJson)!;

        var restarted = new Rig(new InMemoryVenueStore(reloadedSnapshot));
        await restarted.Profiles.InitializeAsync(); // plugin start: modules load the active venue's config
        Assert.Equal(8, restarted.Greeter.Settings.GreetDelaySeconds);
        Assert.Equal(8, restarted.Editor.Settings.GreetDelaySeconds);
        Assert.Empty(restarted.Profiles.RecoveryWarnings);
    }

    [Fact] public async Task Each_venue_profile_keeps_its_own_delay_across_switches()
    {
        var rig = new Rig();
        await rig.Profiles.InitializeAsync();
        var a = rig.VenueId; var b = rig.Profiles.Create("Second Venue").Id;
        rig.Editor.SetGreetDelaySeconds(a, 7);

        Assert.True((await rig.Profiles.SwitchAsync(b)).Success);
        Assert.Equal(0, rig.Greeter.Settings.GreetDelaySeconds); // B was never configured: default
        rig.Editor.SetGreetDelaySeconds(b, 3);

        Assert.True((await rig.Profiles.SwitchAsync(a)).Success);
        Assert.Equal(7, rig.Greeter.Settings.GreetDelaySeconds);
        Assert.True((await rig.Profiles.SwitchAsync(b)).Success);
        Assert.Equal(3, rig.Greeter.Settings.GreetDelaySeconds);
    }

    [Fact] public async Task Re_enabling_the_greeter_module_reloads_the_value_that_was_saved()
    {
        var rig = new Rig();
        await rig.Profiles.InitializeAsync();
        rig.Editor.SetGreetDelaySeconds(rig.VenueId, 6);
        // Settings → Modules re-runs OnVenueChangedAsync when a module is re-enabled.
        await rig.Module.OnVenueChangedAsync(rig.Context(), CancellationToken.None);
        Assert.Equal(6, rig.Greeter.Settings.GreetDelaySeconds);
    }

    /// <summary>Existing configurations: a payload written by 0.3.14 (same schema) loads unchanged; one written
    /// before the field existed loads the default 0; and a stored value outside the range is never rewritten on load
    /// (only clamped where it is used — see <see cref="GreeterSettings.ClampGreetDelay"/>).</summary>
    [Fact] public async Task Existing_saved_configurations_load_unchanged()
    {
        var rig = new Rig();
        await rig.Profiles.InitializeAsync();
        var key = new VenueModuleConfigKey(rig.VenueId, "core.greeter", 1).ToString();

        rig.WriteRaw(key, """{"AutoGreetEnabled":false,"GreetDelaySeconds":4,"Enabled":true,"ActivePresetId":5}""");
        await rig.Module.OnVenueChangedAsync(rig.Context(), CancellationToken.None);
        Assert.Equal(new GreeterSettings(AutoGreetEnabled: false, GreetDelaySeconds: 4, Enabled: true, ActivePresetId: 5), rig.Greeter.Settings);

        rig.WriteRaw(key, """{"AutoGreetEnabled":true,"Enabled":true}""");
        await rig.Module.OnVenueChangedAsync(rig.Context(), CancellationToken.None);
        Assert.Equal(0, rig.Greeter.Settings.GreetDelaySeconds);

        rig.WriteRaw(key, """{"AutoGreetEnabled":true,"GreetDelaySeconds":45,"Enabled":true}""");
        await rig.Module.OnVenueChangedAsync(rig.Context(), CancellationToken.None);
        Assert.Equal(45, rig.Greeter.Settings.GreetDelaySeconds);
        Assert.Contains("\"GreetDelaySeconds\":45", rig.Store.Read().ModulePayloads[key].Json, StringComparison.Ordinal);
        Assert.Equal(20, GreeterSettings.ClampGreetDelay(rig.Greeter.Settings.GreetDelaySeconds));
        Assert.Empty(rig.Profiles.RecoveryWarnings);
    }

    [Fact] public void Saved_payload_contains_only_the_four_settings_fields()
    {
        var rig = new Rig();
        rig.Editor.SetGreetDelaySeconds(rig.VenueId, 2);
        var json = rig.Store.Read().ModulePayloads[new VenueModuleConfigKey(rig.VenueId, "core.greeter", 1).ToString()].Json;
        Assert.Equal("""{"AutoGreetEnabled":true,"GreetDelaySeconds":2,"Enabled":true,"ActivePresetId":null}""", json);
    }

    private sealed class NoPlayers : IObjectSnapshotProvider { public IReadOnlyList<PlayerSnapshot> Snapshot() => []; }

    private sealed class Rig
    {
        public InMemoryVenueStore Store { get; }
        public ModuleHost Host { get; } = new();
        public VenueProfileService Profiles { get; }
        public GreeterService Greeter { get; }
        public GreeterModule Module { get; }
        public GreeterSettingsEditor Editor { get; }
        public Guid VenueId => Profiles.Current.Id;
        private readonly SqliteVenueDatabase db = new("Data Source=:memory:");

        public Rig(InMemoryVenueStore? store = null)
        {
            Store = store ?? new InMemoryVenueStore();
            Profiles = new VenueProfileService(Store, Host);
            var clock = new SystemClock();
            var chat = new ChatCommandService(clock, new InlineFrameworkDispatcher(), _ => true, TimeSpan.Zero);
            Greeter = new GreeterService(clock, chat, db);
            Module = new GreeterModule(Greeter, Profiles);
            // core.greeter depends on core.attendance, exactly as registered in Plugin.cs.
            var presence = new PresenceService(clock, new NoPlayers());
            Host.Register(new AttendanceModule(new AttendanceService(presence, db, clock), presence, Profiles));
            Host.Register(Module);
            Editor = new GreeterSettingsEditor(Greeter, Profiles);
        }

        public VenueContext Context() { var venue = Profiles.Current; return new VenueContext(venue.Id, venue.DisplayName, venue.Theme); }

        public GreeterSettings Stored() => Profiles.GetModuleConfig(VenueId, "core.greeter", 1, () => new GreeterSettings(GreetDelaySeconds: -999));

        public void WriteRaw(string key, string json)
        {
            var snapshot = Store.Read();
            snapshot.ModulePayloads[key] = new ModulePayload(1, json);
            Store.Write(snapshot);
        }
    }
}
