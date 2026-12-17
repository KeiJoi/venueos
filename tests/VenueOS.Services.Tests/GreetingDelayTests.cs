using System.Numerics;
using VenueOS.Core;
using VenueOS.Modules.Operations;
using VenueOS.Services;
using VenueOS.Venues;

namespace VenueOS.Services.Tests;

/// <summary>VenueOS 0.3.15: the Greeter Delay (<see cref="GreeterSettings.GreetDelaySeconds"/>) controls real greeting
/// timing. <see cref="GreetingCoordinator"/> waits that long after a guest becomes eligible before sending the guest's
/// first message, once, on every path (normal guest, normal-mode VIP, VIP Only Mode, including with Greeter disabled),
/// and re-checks eligibility when the delay elapses. Every test wires the real Presence → Attendance → coordinator →
/// Greeter → chat pipeline the way <c>Plugin.cs</c> does, on a controllable clock (no real waiting): <see cref="Rig.Run"/>
/// advances time in 0.25 s frames and calls each Tick the plugin's framework update calls.</summary>
public sealed class GreetingDelayTests
{
    private static readonly VipRecord Ada = new("Ada", "Balmung", true, "VIP <name>", "Ada arrived", VipAnnouncementChannel.Yell);
    private static readonly GuestIdentity MairId = new("Mair", "Balmung");
    private static readonly GuestIdentity AdaId = new("Ada", "Balmung");

    // ---- Greeting timing ----------------------------------------------------------------------------------------

    [Fact] public async Task Greeter_sends_the_first_line_once_the_configured_delay_has_elapsed()
    {
        using var rig = new Rig(delaySeconds: 5);
        rig.Start(vipOnly: false);
        var eligibleAt = rig.Arrive(Player("Mair"));
        await rig.Run(seconds: 10);
        var first = Assert.Single(rig.Sent);
        Assert.Equal("/tell Mair@Balmung Welcome Mair!", first.Text);
        Assert.InRange((first.At - eligibleAt).TotalSeconds, 5, 5.5);
        Assert.True(rig.Attendance.IsGreeted(MairId));
    }

    [Fact] public async Task Nothing_is_sent_before_the_delay_elapses()
    {
        using var rig = new Rig(delaySeconds: 5);
        rig.Start(vipOnly: false);
        rig.Arrive(Player("Mair"));
        await rig.Run(seconds: 4.75);
        Assert.Empty(rig.Sent);
        Assert.Equal(GreetingProgress.Queued, rig.Coordinator.GetProgress(MairId));
        Assert.False(rig.Attendance.IsGreeted(MairId));
        await rig.Run(seconds: 1);
        Assert.Single(rig.Sent);
    }

    [Fact] public async Task Zero_delay_greets_immediately_as_before()
    {
        using var rig = new Rig(delaySeconds: 0);
        rig.Start(vipOnly: false);
        var eligibleAt = rig.Arrive(Player("Mair"));
        Assert.Equal(0, rig.Coordinator.DelayedCount); // never held
        await rig.Run(seconds: 1);
        var first = Assert.Single(rig.Sent);
        Assert.InRange((first.At - eligibleAt).TotalSeconds, 0, 0.5); // the next frame, as before 0.3.15
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(20)]
    public async Task Nonzero_delays_are_measured_from_eligibility(int delay)
    {
        using var rig = new Rig(delaySeconds: delay);
        rig.Start(vipOnly: false);
        var eligibleAt = rig.Arrive(Player("Mair"));
        await rig.Run(seconds: delay + 2);
        Assert.InRange((Assert.Single(rig.Sent).At - eligibleAt).TotalSeconds, delay, delay + 0.5);
    }

    [Fact] public async Task A_stored_delay_above_the_maximum_is_used_as_the_maximum()
    {
        using var rig = new Rig(delaySeconds: 45);
        rig.Start(vipOnly: false);
        var eligibleAt = rig.Arrive(Player("Mair"));
        await rig.Run(seconds: 22);
        Assert.InRange((Assert.Single(rig.Sent).At - eligibleAt).TotalSeconds, 20, 20.5);
    }

    [Fact] public async Task Manual_greet_also_waits_the_delay()
    {
        using var rig = new Rig(delaySeconds: 4);
        rig.Start(vipOnly: false);
        rig.Seed(Player("Mair")); // already inside when the opening started: never auto-greeted
        var pressedAt = rig.Clock.UtcNow;
        Assert.True(rig.Coordinator.TryGreet(MairId, GreetingSource.ManualAttendance));
        await rig.Run(seconds: 6);
        Assert.InRange((Assert.Single(rig.Sent).At - pressedAt).TotalSeconds, 4, 4.5);
    }

    [Fact] public async Task Delay_applies_to_every_guest_from_their_own_eligibility_not_stacked_per_guest()
    {
        using var rig = new Rig(delaySeconds: 5);
        rig.Start(vipOnly: false);
        var eligibleAt = rig.Arrive(Player("Mair"), Player("Lyse"));
        await rig.Run(seconds: 15);
        Assert.Equal(["/tell Mair@Balmung Welcome Mair!", "/tell Lyse@Balmung Welcome Lyse!"], rig.Sent.Select(x => x.Text));
        Assert.InRange((rig.Sent[0].At - eligibleAt).TotalSeconds, 5, 5.5);
        // Lyse waits only for Mair's greeting plus Greeter's existing 2 s gap between guests — not a second 5 s delay.
        Assert.InRange((rig.Sent[1].At - rig.Sent[0].At).TotalSeconds, 2, 2.75);
    }

    [Fact] public async Task Changing_the_delay_affects_later_arrivals_not_one_already_waiting()
    {
        using var rig = new Rig(delaySeconds: 10);
        rig.Start(vipOnly: false);
        var mairAt = rig.Arrive(Player("Mair"));
        rig.Greeter.Configure(rig.Greeter.Settings with { GreetDelaySeconds = 2 });
        await rig.Run(seconds: 1);
        var lyseAt = rig.Arrive(Player("Mair"), Player("Lyse"));
        await rig.Run(seconds: 14);
        var mair = rig.Sent.Single(x => x.Text.Contains("Mair@"));
        var lyse = rig.Sent.Single(x => x.Text.Contains("Lyse@"));
        Assert.InRange((lyse.At - lyseAt).TotalSeconds, 2, 2.5);
        Assert.InRange((mair.At - mairAt).TotalSeconds, 10, 10.5);
    }

    // ---- VIP (normal mode) --------------------------------------------------------------------------------------

    [Fact] public async Task Normal_mode_vip_waits_the_delay_once_before_the_vip_tell_then_keeps_the_established_order()
    {
        using var rig = new Rig(delaySeconds: 5); rig.Vip.Configure(new([Ada]));
        rig.Start(vipOnly: false);
        var eligibleAt = rig.Arrive(Player("Ada"));
        await rig.Run(seconds: 4.75);
        Assert.Empty(rig.Sent);
        await rig.Run(seconds: 10);
        Assert.Equal(["/tell Ada@Balmung VIP Ada", "/tell Ada@Balmung Welcome Ada!", "/yell Ada arrived"], rig.Sent.Select(x => x.Text));
        Assert.InRange((rig.Sent[0].At - eligibleAt).TotalSeconds, 5, 5.5);
        // No second delay between the VIP tell and the Greeter line, or before the public announcement.
        Assert.InRange((rig.Sent[1].At - rig.Sent[0].At).TotalSeconds, 0, 0.75);
        Assert.InRange((rig.Sent[2].At - rig.Sent[1].At).TotalSeconds, 0, 0.75);
        Assert.True(rig.Attendance.IsGreeted(AdaId));
    }

    [Fact] public async Task Normal_mode_vip_flow_with_zero_delay_is_unchanged()
    {
        using var rig = new Rig(); rig.Vip.Configure(new([Ada]));
        rig.Start(vipOnly: false);
        var eligibleAt = rig.Arrive(Player("Ada"));
        await rig.Run(seconds: 3);
        Assert.Equal(["/tell Ada@Balmung VIP Ada", "/tell Ada@Balmung Welcome Ada!", "/yell Ada arrived"], rig.Sent.Select(x => x.Text));
        Assert.InRange((rig.Sent[0].At - eligibleAt).TotalSeconds, 0, 0.5);
    }

    [Fact] public async Task A_vip_whose_record_is_disabled_during_the_delay_gets_the_ordinary_greeting_instead()
    {
        using var rig = new Rig(delaySeconds: 3); rig.Vip.Configure(new([Ada]));
        rig.Start(vipOnly: false);
        rig.Arrive(Player("Ada"));
        rig.Vip.Configure(new([Ada with { Enabled = false }]));
        await rig.Run(seconds: 6);
        Assert.Equal(["/tell Ada@Balmung Welcome Ada!"], rig.Sent.Select(x => x.Text));
    }

    // ---- VIP Only Mode --------------------------------------------------------------------------------------------

    [Fact] public async Task Vip_only_greeting_waits_the_delay_even_with_greeter_disabled()
    {
        using var rig = new Rig(delaySeconds: 6, greeterEnabled: false); rig.Vip.Configure(new([Ada]));
        rig.Start(vipOnly: true);
        var eligibleAt = rig.Arrive(Player("Ada"));
        await rig.Run(seconds: 5.75);
        Assert.Empty(rig.Sent);
        Assert.Equal(GreetingProgress.Queued, rig.Coordinator.GetProgress(AdaId));
        await rig.Run(seconds: 4);
        Assert.Equal(["/tell Ada@Balmung VIP Ada", "/yell Ada arrived"], rig.Sent.Select(x => x.Text));
        Assert.InRange((rig.Sent[0].At - eligibleAt).TotalSeconds, 6, 6.5);
        Assert.InRange((rig.Sent[1].At - rig.Sent[0].At).TotalSeconds, 0, 0.75); // no extra delay before the announcement
        Assert.True(rig.Attendance.IsGreeted(AdaId));
    }

    /// <summary>The Greeter module disabled in Settings → Modules means its Tick never runs; the coordinator is
    /// ticked by the plugin directly, so VIP Only greetings still go out after the delay.</summary>
    [Fact] public async Task Vip_only_greeting_waits_the_delay_with_the_greeter_module_not_ticking()
    {
        using var rig = new Rig(delaySeconds: 3); rig.Vip.Configure(new([Ada]));
        rig.Start(vipOnly: true);
        var eligibleAt = rig.Arrive(Player("Ada"));
        await rig.Run(seconds: 5, greeterTicks: false);
        Assert.Equal(["/tell Ada@Balmung VIP Ada", "/yell Ada arrived"], rig.Sent.Select(x => x.Text));
        Assert.InRange((rig.Sent[0].At - eligibleAt).TotalSeconds, 3, 3.5);
    }

    [Fact] public async Task Vip_only_public_only_vip_waits_the_delay()
    {
        using var rig = new Rig(delaySeconds: 2); rig.Vip.Configure(new([Ada with { CustomTell = "" }]));
        rig.Start(vipOnly: true);
        var eligibleAt = rig.Arrive(Player("Ada"));
        await rig.Run(seconds: 4);
        Assert.Equal(["/yell Ada arrived"], rig.Sent.Select(x => x.Text));
        Assert.InRange((rig.Sent[0].At - eligibleAt).TotalSeconds, 2, 2.5);
        Assert.True(rig.Attendance.IsGreeted(AdaId));
    }

    [Fact] public async Task Vip_only_mode_never_schedules_an_ordinary_guest()
    {
        using var rig = new Rig(delaySeconds: 2); rig.Vip.Configure(new([Ada]));
        rig.Start(vipOnly: true);
        rig.Arrive(Player("Mair"));
        Assert.Equal(0, rig.Coordinator.DelayedCount);
        Assert.Equal(GreetingProgress.None, rig.Coordinator.GetProgress(MairId));
        await rig.Run(seconds: 5);
        Assert.Empty(rig.Sent);
    }

    [Fact] public async Task Vip_only_attempt_is_dropped_when_the_vip_record_is_disabled_during_the_delay()
    {
        using var rig = new Rig(delaySeconds: 3); rig.Vip.Configure(new([Ada]));
        rig.Start(vipOnly: true);
        rig.Arrive(Player("Ada"));
        rig.Vip.Configure(new([Ada with { Enabled = false }]));
        await rig.Run(seconds: 6);
        Assert.Empty(rig.Sent);
        Assert.False(rig.Attendance.IsGreeted(AdaId));
    }

    [Fact] public async Task Vip_only_attempt_is_cancelled_when_the_vip_module_is_disabled_during_the_delay()
    {
        using var rig = new Rig(delaySeconds: 3); rig.Vip.Configure(new([Ada]));
        rig.Start(vipOnly: true);
        rig.Arrive(Player("Ada"));
        rig.Coordinator.VipModuleEnabled = false;
        Assert.Equal(0, rig.Coordinator.DelayedCount);
        rig.Coordinator.VipModuleEnabled = true;
        await rig.Run(seconds: 6);
        Assert.Empty(rig.Sent);
    }

    [Fact] public void Disabling_the_vip_module_leaves_normal_mode_delayed_greetings_alone()
    {
        using var rig = new Rig(delaySeconds: 3);
        rig.Start(vipOnly: false);
        rig.Arrive(Player("Mair"));
        rig.Coordinator.VipModuleEnabled = false;
        Assert.Equal(1, rig.Coordinator.DelayedCount);
    }

    // ---- Revalidation and cancellation ---------------------------------------------------------------------------

    [Fact] public async Task A_guest_who_leaves_during_the_delay_is_never_greeted()
    {
        using var rig = new Rig(delaySeconds: 5);
        rig.Start(vipOnly: false);
        rig.Arrive(Player("Mair"));
        await rig.Run(seconds: 2);
        rig.Arrive(); // Mair leaves
        Assert.Equal(0, rig.Coordinator.DelayedCount);
        Assert.Equal(GreetingProgress.None, rig.Coordinator.GetProgress(MairId));
        await rig.Run(seconds: 8);
        Assert.Empty(rig.Sent);
    }

    [Fact] public async Task A_vip_who_leaves_during_the_delay_is_never_greeted_in_vip_only_mode()
    {
        using var rig = new Rig(delaySeconds: 5); rig.Vip.Configure(new([Ada]));
        rig.Start(vipOnly: true);
        rig.Arrive(Player("Ada"));
        await rig.Run(seconds: 1);
        rig.Arrive();
        await rig.Run(seconds: 8);
        Assert.Empty(rig.Sent);
    }

    /// <summary>Presence is re-checked at the moment the delay elapses too, independent of the departure event.</summary>
    [Fact] public async Task Presence_is_rechecked_when_the_delay_elapses()
    {
        var present = true;
        using var rig = new Rig(delaySeconds: 3, isPresentOverride: _ => present);
        rig.Start(vipOnly: false);
        rig.Arrive(Player("Mair"));
        present = false;
        await rig.Run(seconds: 5);
        Assert.Empty(rig.Sent);
        Assert.Equal(0, rig.Coordinator.DelayedCount);
    }

    [Fact] public async Task Disabling_greeter_during_the_delay_prevents_the_greeting()
    {
        using var rig = new Rig(delaySeconds: 3);
        rig.Start(vipOnly: false);
        rig.Arrive(Player("Mair"));
        rig.Greeter.Configure(rig.Greeter.Settings with { Enabled = false });
        await rig.Run(seconds: 6);
        Assert.Empty(rig.Sent);
        Assert.False(rig.Attendance.IsGreeted(MairId));
    }

    [Fact] public async Task Turning_auto_greet_off_during_the_delay_prevents_an_automatic_greeting()
    {
        using var rig = new Rig(delaySeconds: 3);
        rig.Start(vipOnly: false);
        rig.Arrive(Player("Mair"));
        rig.Greeter.Configure(rig.Greeter.Settings with { AutoGreetEnabled = false });
        await rig.Run(seconds: 6);
        Assert.Empty(rig.Sent);
    }

    [Fact] public async Task A_guest_marked_greeted_during_the_delay_is_not_greeted_again()
    {
        using var rig = new Rig(delaySeconds: 3);
        rig.Start(vipOnly: false);
        rig.Arrive(Player("Mair"));
        rig.Attendance.MarkGreeted(MairId, true);
        await rig.Run(seconds: 6);
        Assert.Empty(rig.Sent);
        Assert.True(rig.Attendance.IsGreeted(MairId)); // greeted-state untouched
    }

    [Fact] public async Task Closing_or_pausing_the_opening_cancels_waiting_greetings()
    {
        using var rig = new Rig(delaySeconds: 3); rig.Vip.Configure(new([Ada]));
        rig.Start(vipOnly: false);
        rig.Arrive(Player("Mair"), Player("Ada"));
        Assert.Equal(2, rig.Coordinator.DelayedCount);
        rig.Attendance.PauseSession(rig.Clock.UtcNow);
        Assert.Equal(0, rig.Coordinator.DelayedCount);
        await rig.Run(seconds: 6);
        Assert.Empty(rig.Sent);

        rig.Arrive(); // everyone leaves, so the next opening's seed scan is empty
        rig.Start(vipOnly: true);
        rig.Arrive(Player("Ada"));
        Assert.Equal(1, rig.Coordinator.DelayedCount);
        rig.Attendance.CloseSession(rig.Clock.UtcNow);
        Assert.Equal(0, rig.Coordinator.DelayedCount);
        await rig.Run(seconds: 6);
        Assert.Empty(rig.Sent);
    }

    [Fact] public async Task A_venue_switch_does_not_carry_waiting_greetings_into_the_next_venue()
    {
        using var rig = new Rig(delaySeconds: 3);
        rig.Start(vipOnly: false);
        rig.Arrive(Player("Mair"));
        // What the module host does on a venue switch: Attendance detaches its opening, Greeter and the coordinator reset.
        rig.Attendance.DetachSession(); rig.Greeter.ResetForVenue(); rig.Coordinator.ResetForVenue();
        Assert.Equal(0, rig.Coordinator.DelayedCount);
        await rig.Run(seconds: 6);
        Assert.Empty(rig.Sent);
    }

    [Fact] public async Task Coordinator_reset_alone_cancels_waiting_greetings()
    {
        using var rig = new Rig(delaySeconds: 3);
        rig.Start(vipOnly: false);
        rig.Arrive(Player("Mair"));
        rig.Coordinator.ResetForVenue();
        Assert.Equal(0, rig.Coordinator.DelayedCount);
        await rig.Run(seconds: 6);
        Assert.Empty(rig.Sent);
    }

    // ---- Duplicate prevention --------------------------------------------------------------------------------------

    [Fact] public async Task Only_one_pending_greeting_per_guest()
    {
        using var rig = new Rig(delaySeconds: 3);
        rig.Start(vipOnly: false);
        rig.Arrive(Player("Mair")); // automatic attempt scheduled
        Assert.False(rig.Coordinator.TryGreet(MairId, GreetingSource.ManualAttendance));
        Assert.False(rig.Coordinator.TryGreet(MairId, GreetingSource.AutomaticArrival));
        Assert.Equal(1, rig.Coordinator.DelayedCount);
        await rig.Run(seconds: 2);
        Assert.False(rig.Coordinator.TryGreet(MairId, GreetingSource.ManualAttendance));
        await rig.Run(seconds: 6);
        Assert.Single(rig.Sent);
        Assert.False(rig.Coordinator.TryGreet(MairId, GreetingSource.ManualAttendance)); // greeted now
        await rig.Run(seconds: 6);
        Assert.Single(rig.Sent);
    }

    [Fact] public async Task A_vip_is_sent_exactly_one_set_of_messages_despite_repeated_greet_presses()
    {
        using var rig = new Rig(delaySeconds: 2); rig.Vip.Configure(new([Ada]));
        rig.Start(vipOnly: false);
        rig.Arrive(Player("Ada"));
        for (var i = 0; i < 12; i++) { rig.Coordinator.TryGreet(AdaId, GreetingSource.ManualAttendance); await rig.Run(seconds: 0.5); }
        await rig.Run(seconds: 6);
        Assert.Equal(["/tell Ada@Balmung VIP Ada", "/tell Ada@Balmung Welcome Ada!", "/yell Ada arrived"], rig.Sent.Select(x => x.Text));
    }

    [Fact] public void A_guest_who_cannot_be_greeted_is_refused_up_front_rather_than_shown_as_queued()
    {
        using var rig = new Rig(delaySeconds: 3, withPreset: false);
        rig.Start(vipOnly: false);
        rig.Arrive(Player("Mair"));
        Assert.Equal(0, rig.Coordinator.DelayedCount);
        Assert.Equal(GreetingProgress.None, rig.Coordinator.GetProgress(MairId));
        Assert.False(rig.Coordinator.TryGreet(MairId, GreetingSource.ManualAttendance));
    }

    [Fact] public void Auto_greet_off_still_allows_a_delayed_manual_greet_and_a_vip()
    {
        using var rig = new Rig(delaySeconds: 3, autoGreetEnabled: false); rig.Vip.Configure(new([Ada]));
        rig.Start(vipOnly: false);
        rig.Arrive(Player("Mair"), Player("Ada"));
        Assert.Equal(GreetingProgress.None, rig.Coordinator.GetProgress(MairId)); // automatic: skipped
        Assert.Equal(GreetingProgress.Queued, rig.Coordinator.GetProgress(AdaId)); // VIP: unchanged rule
        Assert.True(rig.Coordinator.TryGreet(MairId, GreetingSource.ManualAttendance));
        Assert.Equal(2, rig.Coordinator.DelayedCount);
    }

    // ---- Production wiring (the ImGui panel and Plugin.cs have no test host; guard the exact lines) -------------------

    /// <summary>The original bug lived in the Settings panel: it called <c>SaveModuleConfig</c> for core.greeter
    /// directly, without applying the value to the running <see cref="GreeterService"/>. Only
    /// <see cref="GreeterSettingsEditor"/> (which applies live, then persists) may write Greeter's settings.</summary>
    [Fact] public void Greeter_settings_are_only_ever_written_through_the_live_applying_editor()
    {
        var src = Path.Combine(FindRepoRoot(), "src");
        var offenders = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .SelectMany(f => File.ReadAllLines(f).Select((line, i) => (File: f, Line: i + 1, Text: line)))
            .Where(x => x.Text.Contains("SaveModuleConfig(") && (x.Text.Contains("\"core.greeter\"") || x.Text.Contains("GreeterSettings.ModuleId")))
            .Where(x => !(Path.GetFileName(x.File) == "Operations.cs" && x.Text.Contains("profiles.SaveModuleConfig(venueId, GreeterSettings.ModuleId, GreeterSettings.SchemaVersion, normalized)")))
            .Select(x => $"{Path.GetFileName(x.File)}:{x.Line}: {x.Text.Trim()}")
            .ToArray();
        Assert.Empty(offenders);

        var panel = File.ReadAllText(Path.Combine(src, "VenueOS.Plugin", "NativeOperationsPanels.cs"));
        Assert.Contains("settingsEditor.SetGreetDelaySeconds(venues.Current.Id, delay)", panel, StringComparison.Ordinal);
        Assert.Contains("settingsEditor.SetAutoGreetEnabled(venues.Current.Id, autoGreet)", panel, StringComparison.Ordinal);
        Assert.Contains("settingsEditor.SetEnabled(venues.Current.Id, enabled)", panel, StringComparison.Ordinal);
    }

    /// <summary>Delayed greetings start only when something calls <see cref="GreetingCoordinator.Tick"/>; the plugin
    /// must do so every framework update, outside module ticking (so VIP Only Mode works with the Greeter module off),
    /// and must give the coordinator the shared clock and the live presence check.</summary>
    [Fact] public void Plugin_ticks_the_coordinator_every_framework_update_with_clock_and_presence()
    {
        var plugin = File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "VenueOS.Plugin", "Plugin.cs"));
        var update = plugin.Split('\n').Single(l => l.Contains("private void Update(IFramework framework)"));
        Assert.Contains("greetingCoordinator.Tick();", update, StringComparison.Ordinal);
        Assert.True(update.IndexOf("greetingCoordinator.Tick();", StringComparison.Ordinal) < update.IndexOf("modules.Tick(", StringComparison.Ordinal));
        Assert.Contains("msg => Log.Debug($\"[Greeting] {msg}\"), clock, guest => presence.IsPresent(guest));", plugin, StringComparison.Ordinal);
    }

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "VenueOS.sln"))) return dir.FullName;
        throw new DirectoryNotFoundException("Could not locate the repository root from the test output directory.");
    }

    // ---- Rig ---------------------------------------------------------------------------------------------------------

    private static PlayerSnapshot Player(string name) => new(name, "Balmung", 1, 1, Vector3.Zero);

    private sealed class Rig : IDisposable
    {
        public Clock Clock { get; } = new();
        public List<(DateTimeOffset At, string Text)> Sent { get; } = [];
        public Provider Provider { get; } = new();
        public PresenceService Presence { get; }
        public ChatCommandService Chat { get; }
        public SqliteVenueDatabase Db { get; } = new("Data Source=:memory:");
        public Guid Venue { get; } = Guid.NewGuid();
        public AttendanceService Attendance { get; }
        public GreeterService Greeter { get; }
        public VipOrchestrationService Vip { get; } = new();
        public GreetingCoordinator Coordinator { get; }

        public Rig(int delaySeconds = 0, bool greeterEnabled = true, bool autoGreetEnabled = true, bool withPreset = true, Func<GuestIdentity, bool>? isPresentOverride = null)
        {
            Presence = new PresenceService(Clock, Provider);
            Chat = new ChatCommandService(Clock, new InlineFrameworkDispatcher(), x => { Sent.Add((Clock.UtcNow, x)); return true; }, TimeSpan.Zero);
            AttendanceService? attendanceRef = null;
            Greeter = new GreeterService(Clock, Chat, Db, g => Presence.IsPresent(g), isGreeted: g => attendanceRef?.IsGreeted(g) ?? false, onGreetingCompleted: g => attendanceRef?.MarkGreeted(g, true, Clock.UtcNow));
            Greeter.AttachVenue(Venue);
            long? presetId = withPreset ? Db.SavePreset(Venue, null, "DJ", "Welcome <name>!", "", "", "") : null;
            Greeter.Configure(new GreeterSettings(AutoGreetEnabled: autoGreetEnabled, GreetDelaySeconds: delaySeconds, Enabled: greeterEnabled, ActivePresetId: presetId));
            Attendance = new AttendanceService(Presence, Db, Clock, greeter: Greeter); attendanceRef = Attendance;
            Attendance.AttachVenue(Venue); Attendance.Attach();
            Coordinator = new GreetingCoordinator(g => Attendance.IsGreeted(g), Greeter, Vip, Chat, clock: Clock, isPresent: isPresentOverride ?? (g => Presence.IsPresent(g)));
            Coordinator.Attach(); Coordinator.AttachSession(Attendance);
            Attendance.AutomaticGreetingEligible += g => Coordinator.TryGreet(g, GreetingSource.AutomaticArrival);
            Attendance.SessionOpened += () => Presence.ResetKnownPresence();
        }

        public void Start(bool vipOnly) { Clock.Advance(1); Attendance.StartSession(false, PresenceAreaMode.FollowOperator, Clock.UtcNow, vipOnly); Presence.Tick(new(null, null, null)); }
        /// <summary>Sets who is present and runs one presence scan; returns the moment the arrivals became eligible.</summary>
        public DateTimeOffset Arrive(params PlayerSnapshot[] players) { Provider.Items = players; Clock.Advance(1); Presence.Tick(new(null, null, null)); return Clock.UtcNow; }
        /// <summary>Puts players in the venue as the opening's seed population (present, never auto-greeted).</summary>
        public void Seed(params PlayerSnapshot[] players) { Provider.Items = players; Presence.ResetKnownPresence(); Clock.Advance(1); Presence.Tick(new(null, null, null)); }
        /// <summary>One framework update per 0.25 s for <paramref name="seconds"/>, in the plugin's order: chat, the
        /// coordinator, then modules (Greeter).</summary>
        public async Task Run(double seconds, bool greeterTicks = true)
        {
            for (var elapsed = 0.0; elapsed < seconds; elapsed += 0.25)
            {
                await Chat.TickAsync(); Coordinator.Tick(); if (greeterTicks) Greeter.Tick();
                Clock.Advance(0.25);
            }
        }
        public void Dispose() => Db.Dispose();
    }

    private sealed class Clock : IClock { public DateTimeOffset UtcNow { get; private set; } = DateTimeOffset.UnixEpoch; public void Advance(double seconds) => UtcNow = UtcNow.AddSeconds(seconds); }
    private sealed class Provider : IObjectSnapshotProvider { public IReadOnlyList<PlayerSnapshot> Items { get; set; } = []; public IReadOnlyList<PlayerSnapshot> Snapshot() => Items; }
}
