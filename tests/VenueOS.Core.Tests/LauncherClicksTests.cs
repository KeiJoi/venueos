using VenueOS.Core;

namespace VenueOS.Core.Tests;

public sealed class LauncherClicksTests
{
    /// <summary>The launcher's click behavior from before Shift-click existed, unchanged.</summary>
    [Theory]
    [InlineData(null, LauncherClickAction.Open)]
    [InlineData(ModulePresentationState.Hidden, LauncherClickAction.Restore)]
    [InlineData(ModulePresentationState.Collapsed, LauncherClickAction.Focus)]
    [InlineData(ModulePresentationState.Expanded, LauncherClickAction.Focus)]
    public void A_normal_click_keeps_its_original_action(ModulePresentationState? state, LauncherClickAction expected) =>
        Assert.Equal(expected, LauncherClicks.Resolve(state, shift: false));

    [Theory]
    [InlineData(null)]
    [InlineData(ModulePresentationState.Hidden)]
    [InlineData(ModulePresentationState.Collapsed)]
    [InlineData(ModulePresentationState.Expanded)]
    public void A_shift_click_opens_settings_and_nothing_else_in_every_state(ModulePresentationState? state) =>
        Assert.Equal(LauncherClickAction.OpenSettings, LauncherClicks.Resolve(state, shift: true));

    [Theory]
    [InlineData(null, true, "Greeter\nClick to open • Shift-click for settings")]
    [InlineData(ModulePresentationState.Hidden, true, "Greeter\nClick to restore • Shift-click for settings")]
    [InlineData(ModulePresentationState.Expanded, true, "Greeter\nClick to bring to front • Shift-click for settings")]
    [InlineData(null, false, "Greeter\nClick to open • Shift-click for Settings → Modules (no settings of its own)")]
    public void The_tooltip_describes_what_each_click_does_right_now(ModulePresentationState? state, bool hasSettings, string expected) =>
        Assert.Equal(expected, LauncherClicks.Tooltip("Greeter", state, hasSettings));

    [Fact] public void A_module_has_dedicated_settings_unless_it_says_otherwise() =>
        Assert.True(((IVenueModule)new ModuleHostTests.TestModule("core.example", [])).HasDedicatedSettings);
}
