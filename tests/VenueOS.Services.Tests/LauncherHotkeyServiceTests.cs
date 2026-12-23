using VenueOS.Core;
using VenueOS.Modules.Operations.MairsEditor;
using VenueOS.UI;
using VenueOS.Venues;

namespace VenueOS.Services.Tests;

public sealed class LauncherHotkeyServiceTests
{
    private const int F9 = 0x78, F10 = 0x79, M = 'M';
    private static readonly HotkeyBinding CtrlF9 = new(F9, HotkeyModifiers.Ctrl);

    private sealed class Store : IGlobalSettingsStore
    {
        public GlobalSettings Saved = new();
        public GlobalSettings Read() => Saved;
        public void Write(GlobalSettings settings) => Saved = settings;
    }

    private sealed class Keybinds : IGameKeybindSource
    {
        public List<GameKeybind>? Table = [new(253, M, HotkeyModifiers.None)];
        public int? GetGameKeyCode(int virtualKey) => virtualKey;
        public IReadOnlyList<GameKeybind>? ReadKeyboardBindings() => Table;
        public string DescribeAction(int actionId) => actionId == 253 ? "Maps" : $"Action {actionId}";
    }

    private sealed class Keyboard : IHotkeyInput
    {
        public HashSet<int> Down = [];
        public bool IsKeyDown(int virtualKey) => Down.Contains(virtualKey);
        public HotkeyModifiers Modifiers { get; set; }
        public bool IsTextEntryActive { get; set; }
    }

    private sealed class Rig
    {
        public readonly Store Store = new();
        public readonly Keybinds Keybinds = new();
        public readonly Keyboard Keyboard = new();
        public readonly GlobalSettingsService Settings;
        public readonly LauncherHotkeyService Service;
        public readonly List<string> Blocked = [];

        public Rig(HotkeyBinding? assigned = null)
        {
            Settings = new GlobalSettingsService(Store);
            Service = new LauncherHotkeyService(Settings, Keybinds, Keyboard);
            Service.Blocked += Blocked.Add;
            if (assigned is not null) Assert.True(Service.TryAssign(assigned).IsAvailable);
            Service.Tick(true);
        }

        public void Press(int key = F9, HotkeyModifiers modifiers = HotkeyModifiers.Ctrl, int heldFrames = 1, bool canShow = true)
        {
            Keyboard.Modifiers = modifiers;
            Keyboard.Down.Add(key);
            for (var i = 0; i < heldFrames; i++) Service.Tick(canShow);
            Keyboard.Down.Remove(key);
            Keyboard.Modifiers = HotkeyModifiers.None;
            Service.Tick(canShow);
        }
    }

    // ---- Assignment -----------------------------------------------------------------------------------------------

    [Fact] public void No_hotkey_is_assigned_by_default()
    {
        var rig = new Rig();
        Assert.Null(rig.Service.Hotkey);
        rig.Press();
        Assert.True(rig.Service.IsLauncherVisible);
    }

    [Fact] public void An_assigned_hotkey_persists_across_a_reload_and_still_works()
    {
        var store = new Rig(CtrlF9).Store;
        var keyboard = new Keyboard();
        var reloaded = new LauncherHotkeyService(new GlobalSettingsService(store), new Keybinds(), keyboard);
        Assert.Equal(CtrlF9, reloaded.Hotkey);

        reloaded.Tick(true);
        keyboard.Down.Add(F9); keyboard.Modifiers = HotkeyModifiers.Ctrl;
        reloaded.Tick(true);
        Assert.False(reloaded.IsLauncherVisible);
    }

    [Fact] public void A_conflicting_shortcut_is_rejected_and_the_current_one_kept()
    {
        var rig = new Rig(CtrlF9);
        var check = rig.Service.TryAssign(new(M, HotkeyModifiers.Ctrl | HotkeyModifiers.Shift));
        Assert.Equal(HotkeyCheckStatus.Conflict, check.Status);
        Assert.Contains("Maps (M)", check.Message);
        Assert.Equal(CtrlF9, rig.Service.Hotkey);
        Assert.Equal(CtrlF9, rig.Store.Saved.Launcher!.ToggleHotkey);
    }

    [Fact] public void Nothing_can_be_assigned_while_keybinds_cannot_be_read()
    {
        var rig = new Rig();
        rig.Keybinds.Table = null;
        Assert.Equal(HotkeyCheckStatus.Unverified, rig.Service.TryAssign(CtrlF9).Status);
        Assert.Null(rig.Service.Hotkey);
    }

    [Fact] public void Changing_the_hotkey_retires_the_old_one()
    {
        var rig = new Rig(CtrlF9);
        rig.Service.TryAssign(new(F10));
        rig.Service.Tick(true);
        rig.Press();
        Assert.True(rig.Service.IsLauncherVisible);
        rig.Press(F10, HotkeyModifiers.None);
        Assert.False(rig.Service.IsLauncherVisible);
    }

    [Fact] public void Clearing_removes_the_hotkey_and_never_leaves_the_launcher_hidden()
    {
        var rig = new Rig(CtrlF9);
        rig.Press();
        Assert.True(rig.Service.IsLauncherHidden);
        rig.Service.Clear();
        Assert.True(rig.Service.IsLauncherVisible);
        Assert.Null(rig.Store.Saved.Launcher!.ToggleHotkey);
        rig.Press();
        Assert.True(rig.Service.IsLauncherVisible);
    }

    [Fact] public void Assigning_only_touches_the_hotkey_setting()
    {
        var rig = new Rig();
        rig.Settings.SetLauncher(rig.Settings.Launcher with { ButtonsPerRow = 3, Locked = false, PositionX = 77 });
        var before = rig.Settings.Launcher;
        rig.Service.TryAssign(CtrlF9);
        Assert.Equal(before with { ToggleHotkey = CtrlF9 }, rig.Settings.Launcher);
    }

    // ---- Toggling -------------------------------------------------------------------------------------------------

    [Fact] public void Each_press_toggles_visible_hidden_visible_without_changing_settings()
    {
        var rig = new Rig(CtrlF9);
        var settings = rig.Store.Saved;
        Assert.True(rig.Service.IsLauncherVisible);
        rig.Press();
        Assert.False(rig.Service.IsLauncherVisible);
        rig.Press();
        Assert.True(rig.Service.IsLauncherVisible);
        Assert.Same(settings, rig.Store.Saved);
    }

    [Fact] public void Holding_the_shortcut_toggles_once()
    {
        var rig = new Rig(CtrlF9);
        rig.Press(heldFrames: 300);
        Assert.False(rig.Service.IsLauncherVisible);
    }

    [Theory]
    [InlineData(HotkeyModifiers.None)]
    [InlineData(HotkeyModifiers.Shift)]
    [InlineData(HotkeyModifiers.Alt)]
    [InlineData(HotkeyModifiers.Ctrl | HotkeyModifiers.Shift)]
    public void Only_the_exact_modifiers_trigger_it(HotkeyModifiers modifiers)
    {
        var rig = new Rig(CtrlF9);
        rig.Press(modifiers: modifiers);
        Assert.True(rig.Service.IsLauncherVisible);
    }

    [Fact] public void Typing_capturing_or_being_logged_out_suppresses_it()
    {
        var rig = new Rig(CtrlF9);
        rig.Keyboard.IsTextEntryActive = true;
        rig.Press();
        rig.Keyboard.IsTextEntryActive = false;
        rig.Press(canShow: false);
        rig.Service.SuppressForCapture();
        rig.Press();
        Assert.True(rig.Service.IsLauncherVisible);

        rig.Press(); // capture suppression lasts one frame, so it can't get stuck
        Assert.False(rig.Service.IsLauncherVisible);
    }

    [Fact] public void Assigning_does_not_toggle_while_the_new_key_is_still_held()
    {
        var rig = new Rig();
        rig.Keyboard.Down.Add(F9); rig.Keyboard.Modifiers = HotkeyModifiers.Ctrl;
        rig.Service.TryAssign(CtrlF9);
        for (var i = 0; i < 10; i++) rig.Service.Tick(true);
        Assert.True(rig.Service.IsLauncherVisible);
    }

    // ---- Enabled vs. hidden ---------------------------------------------------------------------------------------

    [Fact] public void The_hotkey_cannot_enable_a_disabled_launcher()
    {
        var rig = new Rig(CtrlF9);
        rig.Settings.SetLauncher(rig.Settings.Launcher with { Enabled = false });
        rig.Press();
        Assert.False(rig.Service.IsLauncherVisible);
        Assert.False(rig.Settings.Launcher.Enabled);
        Assert.Equal(CtrlF9, rig.Service.Hotkey);
    }

    [Fact] public void Turning_the_launcher_off_and_on_shows_it_even_if_it_was_hidden()
    {
        var rig = new Rig(CtrlF9);
        rig.Press();
        rig.Settings.SetLauncher(rig.Settings.Launcher with { Enabled = false });
        rig.Service.Tick(true);
        rig.Settings.SetLauncher(rig.Settings.Launcher with { Enabled = true });
        Assert.True(rig.Service.IsLauncherVisible);
    }

    [Fact] public void Being_hidden_is_not_persisted()
    {
        var rig = new Rig(CtrlF9);
        rig.Press();
        Assert.True(new LauncherHotkeyService(new GlobalSettingsService(rig.Store), rig.Keybinds, rig.Keyboard).IsLauncherVisible);
    }

    // ---- Keybinds that change after assignment --------------------------------------------------------------------

    [Fact] public void A_keybind_added_later_blocks_the_hotkey_reports_once_and_recovers()
    {
        var rig = new Rig(CtrlF9);
        rig.Keybinds.Table!.Add(new(5, F9, HotkeyModifiers.None));
        rig.Press();
        rig.Press();
        Assert.True(rig.Service.IsLauncherVisible);
        Assert.Contains("Action 5 (F9)", Assert.Single(rig.Blocked));

        rig.Keybinds.Table.RemoveAt(1);
        rig.Press();
        Assert.False(rig.Service.IsLauncherVisible);
    }

    [Fact] public void Keybinds_becoming_unreadable_blocks_the_hotkey_and_the_launcher_can_still_be_shown()
    {
        var rig = new Rig(CtrlF9);
        rig.Press();
        rig.Keybinds.Table = null;
        rig.Press();
        Assert.True(rig.Service.IsLauncherHidden);
        Assert.Single(rig.Blocked);
        rig.Service.ShowLauncher();
        Assert.True(rig.Service.IsLauncherVisible);
    }

    // ---- Shift-click ----------------------------------------------------------------------------------------------

    [Fact] public void Mairs_Editor_has_no_dedicated_settings_until_it_is_given_some()
    {
        Assert.False(((IVenueModule)new MairsEditorModule(() => { })).HasDedicatedSettings);
        Assert.True(((IVenueModule)new MairsEditorModule(() => { }, () => { })).HasDedicatedSettings);
    }

    [Fact] public void Navigating_to_settings_leaves_the_active_venue_alone()
    {
        var venues = new VenueProfileService(new InMemoryVenueStore(), new ModuleHost());
        var shell = new VenueShell(new ModuleHost(), venues);
        var venue = venues.Current;
        shell.SelectSettings();
        Assert.True(shell.IsSettingsSelected);
        Assert.Equal(venue.Id, venues.Current.Id);
    }
}
