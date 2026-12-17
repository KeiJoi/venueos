# VenueOS 0.3.15 — Greeter & VIP Delay Fix

Status: implemented, automated validation complete. **Live FFXIV QA: pending.** Nothing in this report was observed in game.

## 1. Reported bug

Settings → Modules → Greeter → Behavior had a numeric **Delay** field ("Delay before first line (seconds)") that always showed `0`. Pressing **+** or **−**, or typing a number, left it at `0`.

## 2. Root cause

`GreeterOperatorPanel.DrawSettings` (`src/VenueOS.Plugin/NativeOperationsPanels.cs`) did this every frame:

```csharp
var delay = settings.GreetDelaySeconds;                // settings = greeter.Settings (the running service)
if (Forms.NumericField(..., ref delay, 1, 0, 20))
    Save(greeter.Settings with { GreetDelaySeconds = delay });

private void Save(GreeterSettings s) => venues.SaveModuleConfig(venues.Current.Id, "core.greeter", 1, s);
```

`Save` wrote the new value to the venue profile but **never called `greeter.Configure(...)`**. `GreeterService.Settings` is loaded only in `GreeterModule.OnVenueChangedAsync` (plugin start, venue switch, or re-enabling the module). So:

- On the next frame the panel read the unchanged running value (`0`) again, and the field snapped back.
- **+** always saved `0 + 1 = 1`; **−** saved `0` (clamped). A typed value was saved (ImGui applies `InputInt` edits as you type) but the display reverted as soon as the box lost focus.
- The greeting engine kept using the value loaded at venue load. The value on disk and the value in use could differ until the next reload.

The ImGui control (`Forms.NumericField` → `ImGui.InputInt` with `ref int`, then clamp) was correct and is unchanged. Serialization was correct too: the saved JSON round-tripped through Dalamud's Newtonsoft config unchanged. The two toggles in the same card (**Auto Greet First Visit Tonight**, **Greeter enabled**) used the same `Save` and had the same defect.

A second, related problem: the delay was applied by `GreeterService` when it **started** a guest's preset sequence. So:

- a normal-mode VIP's private tell (sent by `GreetingCoordinator` before Greeter is involved) went out immediately, and the delay sat *between* the VIP tell and the Greeter line;
- VIP Only Mode (which bypasses Greeter) never waited at all;
- with several guests queued, each waited the full delay after the previous guest finished, so the delays added up.

## 3. Fix

### Settings write path

`GreeterSettingsEditor` (`src/VenueOS.Modules.Operations/Operations.cs`) is now the only code that writes Greeter's settings. `Save(venueId, settings)` clamps the delay to 0–20, **applies the settings to the running `GreeterService`**, then saves exactly that value under `core.greeter` schema 1. The panel's Delay field, both toggles and the DJ hotbar's active-preset selection all use it. A source-scan test fails if anything else calls `SaveModuleConfig` for `core.greeter`.

### Delay semantics

`GreeterSettings.GreetDelaySeconds` is the single shared greeting delay, in seconds, range `MinGreetDelaySeconds = 0` to `MaxGreetDelaySeconds = 20` (the range the UI already enforced). It is the time from **eligibility** (an automatic genuine arrival, or **Greet** in Attendance → Visitors) to the guest's **first outgoing greeting message**. It is applied once, by `GreetingCoordinator`:

| Path | Sequence |
|---|---|
| Ordinary guest | delay → preset line 1 → (2 s) → line 2 … → command |
| VIP, normal mode | delay → VIP private tell → preset lines → VIP `/shout` or `/yell` |
| VIP, normal mode, no private tell | delay → preset lines → VIP `/shout` or `/yell` |
| VIP Only Mode | delay → VIP private tell → VIP `/shout` or `/yell` (Greeter not used; works with Greeter disabled) |

`GreeterService` no longer applies a start delay of its own, so no message gets a second delay. Greeter's existing 2 s between steps and 2 s between guests are unchanged. A delay of `0` takes the original code path: `TryGreet` starts the greeting immediately, exactly as in 0.3.14.

### Scheduling

- `GreetingCoordinator.TryGreet` with a nonzero delay first runs the same eligibility checks it would run to send (nothing is sent), then records one `DelayedGreeting` (guest, source, due time, greeting mode, sequence) per guest. A guest who could not be greeted anyway is refused straight away instead of showing as Queued for the whole delay. While waiting, `GetProgress` reports `Queued`.
- `GreetingCoordinator.Tick()` is called by `Plugin.Update` on every framework update (framework thread), before `modules.Tick`. It does not depend on which modules are enabled, so VIP Only Mode works with the Greeter module off. It never blocks or sleeps. Due attempts start oldest first.
- When an attempt is due: the guest must still be present (`PresenceService.IsPresent`), and the opening's greeting mode must match the mode it was scheduled under. Then the original start path runs, which checks again that the guest isn't greeted, Greeter is enabled, Auto Greet allows it (automatic only), there's an active preset, the VIP record is enabled, and (VIP Only) the VIP module is enabled.
- Cancelled early when: the guest departs (`AttendanceService.GuestDeparted`); the opening ends (Pause, Close, venue switch through `DetachSession`: `SessionEnded`); a new opening starts (`SessionOpened`); the coordinator resets for a venue (`ResetForVenue`); VIP Only attempts only, the VIP module is disabled.
- One attempt per guest: a guest who is waiting, queued or in progress cannot be scheduled again by automatic or manual triggers.
- The due time is fixed when the attempt is scheduled. Editing the delay affects only later arrivals. This matches the pre-0.3.15 rule that a started greeting kept its timing.
- Plugin unload: `Framework.Update` is unsubscribed in `Dispose`, so nothing waiting can fire afterwards. Pending attempts are memory-only and never persisted.
- Zone change or the game becoming unavailable: presence empties, guests depart, and waiting attempts are cancelled; the presence check at fire time is a second guard.

### Unchanged

Attendance remains the only greeted-state authority (`MarkGreeted` through Greeter's completion callback or VIP Only's tell or announcement confirmation). The arrival trigger (`AutomaticGreetingEligible`, once per opening, seeding excluded), VIP-before-Greeter-before-announcement ordering, transport confirmation gates, and VIP Only Mode's rules are unchanged. ShoutRunner is unchanged.

## 4. Configuration

- Saved shape unchanged: `{"AutoGreetEnabled":…,"GreetDelaySeconds":…,"Enabled":…,"ActivePresetId":…}` under `core.greeter` schema 1. No migration.
- A 0.3.14 payload loads unchanged. A payload without `GreetDelaySeconds` loads the default `0`. A stored value outside 0–20 is **not rewritten** on load; it is clamped only where it is used (`GreeterSettings.ClampGreetDelay`).
- Each venue profile keeps its own value; switching venues loads that venue's value.

## 5. Tests

New: `tests/VenueOS.Venues.Tests/GreeterDelaySettingsTests.cs` (19) and `tests/VenueOS.Services.Tests/GreetingDelayTests.cs` (35). `VipOnlyModeTests` has one new test (36 new tests in Services.Tests). Timing tests run on a controllable clock in 0.25 s frames, calling the same ticks in the same order as `Plugin.Update`; there are no real-time waits.

- **Numeric control and persistence:** increment and decrement update the live and stored value and stay across later "frames"; manual entry persists; out-of-range values clamp (−1, int.Min → 0; 25, int.Max → 20); 0 is valid and doesn't disable Greeter; other fields are preserved; both toggles and the hotbar selection apply live; the value survives a simulated plugin reload through the Dalamud Newtonsoft (`TypeNameHandling.Auto`) round trip; venue profiles keep separate values across switches; re-enabling the module reloads the saved value; 0.3.14, older and out-of-range payloads load unchanged; the saved payload has exactly the four fields.
- **Timing:** Greeter's first line goes out at the configured delay and not before (4.75 s → nothing, 5–5.5 s → sent); 0 is immediate; 1, 3 and 20 s measured from eligibility; a stored 45 acts as 20; manual Greet waits too; two simultaneous arrivals: the second follows the first by Greeter's 2 s gap, not another full delay; a delay change affects only later arrivals.
- **VIP:** normal-mode VIP waits once, before the private tell; the Greeter line and announcement follow without extra delay and in the established order; 0 is unchanged; a VIP record disabled during the wait gets the ordinary greeting. VIP Only Mode waits the delay with Greeter disabled, and with the Greeter module not ticking; a public-only VIP waits; ordinary guests are never scheduled; a VIP record disabled or the VIP module disabled during the wait sends nothing; disabling the VIP module leaves normal-mode attempts alone.
- **Revalidation and cancellation:** guest leaves (normal and VIP Only); presence re-checked at fire time; Greeter disabled, Auto Greet switched off, or guest marked greeted during the wait; Pause and Close; venue switch; coordinator reset.
- **Duplicates:** repeated automatic and manual triggers during the wait, during sending and after greeting give exactly one greeting; repeated **Greet** presses on a VIP give exactly one tell, line and announcement; a guest who can't be greeted is refused up front.
- **Production wiring (source scan):** only `GreeterSettingsEditor` saves `core.greeter`; the panel's three controls use it; `Plugin.Update` calls `greetingCoordinator.Tick()` before `modules.Tick` and constructs the coordinator with the shared clock and live presence check.

Updated: `OperationsTests.GreetingCoordinator_getprogress_reflects_queued_then_in_progress_then_clears_after_completion` and `VipOnlyModeTests.Starting_a_vip_only_opening_drops_ordinary_greetings_left_over_from_the_previous_opening` assumed Greeter applied the delay at job start. They now check the same states with the delay in the coordinator. The VIP Only Rig is wired like `Plugin.cs` (clock, presence, coordinator tick).

Deliberate regressions tried against the new tests (each on a scratch copy, then restored):

| Regression | Result |
|---|---|
| 0.3.14 panel restored (save without applying) | caught (source scan) |
| Editor saves without `greeter.Configure` | caught (9 tests) |
| Coordinator ignores the delay | caught (25 tests) |
| Greeter also applies its old start delay (double delay) | caught (11 tests) |
| No presence check when the delay elapses | caught |
| Departure doesn't cancel | caught |
| Session end doesn't cancel | caught |
| Explicit "already waiting" guard removed | not caught: equivalent behavior, because the eligibility pre-check also refuses any guest whose progress is not None |

Totals: Core 69, Venues 42, Services 1577 = **1688 / 1688** in Debug and in Release (0.3.14: 1633).

## 6. Live QA checklist (pending)

1. Settings → Modules → Greeter: **+**, **−** and typing change the Delay and it stays; it survives switching modules, switching venue and back, `/xlplugins` reload and a game restart.
2. Delay 5, normal opening, ordinary guest arrives: first `/tell` about 5 s later; leave within 5 s and nothing is sent.
3. Delay 5, VIP arrives (normal opening): VIP tell about 5 s after arrival, then Greeter line, then shout or yell, with no extra 5 s gap.
4. Delay 5, Greeter **disabled**, VIP Only opening: VIP tell about 5 s after arrival, then announcement.
5. Delay 0: behavior identical to 0.3.14.
