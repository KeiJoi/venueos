# VenueOS 0.3.16 release

VenueOS uses semantic versioning. `0.1.0` was the first pre-1.0 operational release; breaking persistence or protocol changes require a documented migration and a minor-version increase until 1.0.

## 0.3.16 — Launcher Hotkey & Shift-Click Settings

A launcher feature release. Automated validation is complete (full suite 1770 / 1770 in Debug and in Release, Debug and Release builds with 0 warnings / 0 errors; 10 / 10 deliberate regressions caught by the new tests). **Live QA: accepted by the owner** (2026-12-23), who tested the QA build in FFXIV and confirmed the launcher hotkey and the modifier-key behavior below. The released code is the code in that QA build; only documentation changed afterwards.

### Added

- **Launcher toggle hotkey** (Settings → Launcher; unassigned by default). Shows or hides the launcher without disabling it. Hidden is temporary: a reload, turning the launcher off and on, or clearing the hotkey shows it again.
- **Conflict check against FFXIV's live keybinds.** A shortcut is refused if any keybind on the same key uses the same modifiers or fewer, because FFXIV ignores extra held modifiers. If the keybinds can't be read, nothing is accepted. The check runs again on every press, so a keybind added later pauses the hotkey. Shortcuts of other plugins, other programs and Windows can't be checked.
- **Shift-click a launcher icon** to open that module's settings (Mair's Editor, which has none, opens Settings → Modules). Tooltips describe both clicks.

### Changed

- "Show launcher" is labelled **Enable launcher**.
- `/venueos launcher` shows a launcher that is enabled but hidden by the hotkey, instead of disabling it.

### Known limitation: FFXIV modifier keys (owner-accepted)

FFXIV doesn't necessarily treat extra held modifiers as a different shortcut. With **Ctrl+F1** assigned to an action, pressing **Ctrl+Shift+F1** still runs that action. The owner reproduced this in the live game. VenueOS therefore refuses any launcher shortcut that would overlap an existing keybind this way. This is intended and is not to be loosened.

### Compatibility

- One new optional global setting; existing settings load unchanged. Normal launcher clicks, module lifecycle and venue settings are unchanged.
- New Dalamud service used: `IKeyState`, read only. No hooks.

Report: `docs/LAUNCHER_HOTKEY_AND_SHIFT_CLICK.md`.

## 0.3.15 — Greeter & VIP Delay Fix

A focused bug-fix release. Automated validation is complete (full suite 1688 / 1688 in Debug and in Release, Debug and Release builds with 0 warnings / 0 errors; 8 deliberate regressions tried against the new tests, 7 caught and the 8th behavior-equivalent; see `docs/GREETER_DELAY_FIX.md`). **Live QA: pending.** The developer did not run anything inside FFXIV; the fix has not yet been tested in game.

### Fixed

- **Greeter Delay setting.** Settings → Modules → Greeter → **Greeting delay (seconds)** stayed at 0 whatever you did: **+**, **−** and typed values all snapped back. Cause: the Settings panel saved the new value to the venue profile but never applied it to the running Greeter, and it re-reads the running Greeter's value every frame. The panel now writes through one path (`GreeterSettingsEditor`) that applies the value to the running Greeter first and then saves exactly that value. The **Auto Greet First Visit Tonight** and **Greeter enabled** toggles in the same card had the same cause and are fixed the same way.
- **The Delay now controls when greetings are sent.** It is how long VenueOS waits after a guest becomes eligible (a genuine arrival, or **Greet** in Attendance → Visitors) before the guest's first greeting message. It is applied once, by `GreetingCoordinator`, before the first message on every path:
  - ordinary guest: delay → Greeter preset lines (2 s apart, as before);
  - VIP, normal mode: delay → VIP private tell → Greeter lines → VIP `/shout` or `/yell` (order unchanged, no second delay between messages);
  - **VIP Only Mode:** delay → VIP private tell → public announcement, **even when Greeter is disabled** (the coordinator is ticked every framework update, whatever modules are enabled).
  Before 0.3.15 the value was applied by Greeter when it started a guest, so a VIP's private tell went out immediately and VIP Only Mode never waited.
- **Waiting greetings are checked again and cancelled safely.** Nothing blocks the game: a waiting greeting is a timestamp checked on each framework update. When it is due, VenueOS checks again that the guest is present, not greeted and that the greeting mode is unchanged, and then all the usual rules run again (Greeter enabled, Auto Greet, active preset, VIP record enabled, VIP module enabled). It is cancelled when the guest leaves, when the opening is paused, closed or replaced, on a venue switch, and (VIP Only) when the VIP module is disabled. Only one greeting can be waiting or in progress per guest. Changing the delay affects later arrivals only.

### Delay value

Seconds, range **0–20** (the existing range). 0 = no extra wait, not "greeting off." Values outside the range are clamped when entered; a stored value outside it is not rewritten on load, only clamped where it is used.

### Compatibility

- Existing venue settings are preserved; the saved format is unchanged (`core.greeter` schema 1).
- Attendance remains the single greeted-state authority; arrival rules (seeding, once per opening) are unchanged.
- Delay 0 (the default and, in practice, every installation's effective value until now) behaves exactly as 0.3.14.
- ShoutRunner, including native World Visit and Data Center travel, is unchanged.

Report: `docs/GREETER_DELAY_FIX.md`.

## 0.3.14 — ShoutRunner Native World Visit & Data Center Travel

ShoutRunner now travels with VenueOS's own World Visit, including between the North American Data Centers through the Patch 7.58 World Visit window, and **no longer needs Lifestream installed or enabled**. Lifestream itself was not changed, and other VenueOS modules' requirements are unchanged. Automated validation is complete (full suite 1633 / 1633 in Debug and in Release, Debug and Release builds with 0 warnings / 0 errors; 15 / 15 safety mutants killed during QA; see `docs/SHOUTRUNNER_NATIVE_TRAVEL_ARCHITECTURE.md` §6). **Live QA: owner-tested.** The owner ran the new travel in FFXIV repeatedly before release (same-Data-Center World Visit, Data Center changes with the window arrows in both directions, the Limsa Lominsa teleport and walk, cancel while walking, and full ShoutRunner runs across Data Centers) and accepted it for release on 2026-11-22. How a congested World looks in the 7.58 window has not been observed live yet (checklist G1/G1b). The developer did not run anything inside FFXIV.

### ShoutRunner

- **Native travel, no Lifestream.** ShoutRunner no longer calls Lifestream in any way (no `/li`, IPC, busy polling or abort) and no longer checks whether it is installed. A new reusable `NativeTravelService` drives the aetheryte → "Visit Another World Server" → World Visit window → verified confirmation → stable arrival flow. Every game access runs on the framework thread, one operation per client, with bounded timeouts.
- **Safety.** OK is pressed only when the dialog's first line is exactly the game's "Travel to <World>?" template for the target and the game's own destination field agrees. World rows are chosen by the World their label names, never by position. Rows left over from the previous Data Center page are never used. Nothing is clicked unless the list's click event is registered to its expected owner.
- **Patch 7.58 Data Centers.** Logical Data Center comes from `World.Unknown0`; 7.58 game data merges `World.DataCenter` to Aether for every NA World. The Data Center selector step (window arrows) was verified live on 2026-11-13 and is on by default; Native Travel QA can switch it off for the session.
- **Aetheryte approach.** World Visit starts from the city the character is already in (normally the World's last stop). Outside the three World Visit cities, or more than 30 y from the aetheryte, it teleports to the first World Visit city on the destination list that is not the current one. An aetheryte in sight but out of reach (Limsa Lominsa's landing) is walked to with `/lockon` + `/automove`, which stops within reach, after 10 s or when blocked, and is always switched off again (on success, failure, cancel and plugin unload).
- **Arrival.** Arrival needs the 0.3.12 stable observation on the target World and its logical Data Center, and the pre-shout guard still withholds any shout on the wrong World. Wrong-World messages no longer mention Lifestream.
- **Route.** An unavailable World is skipped and its Data Center continues. A disabled Data Center or an unsupported combination (another region) skips the Data Center. Wrong arrivals keep the 0.3.13 skip-then-fault rule.
- **Times.** The next RUN's start time (terminal and status) is shown in local time.
- **Native Travel QA** diagnostic tool (Settings → Modules → ShoutRunner): single trips without announcements, read-only Inspect, Copy Diagnostics.

Reports: `docs/SHOUTRUNNER_NATIVE_TRAVEL_ARCHITECTURE.md`, `docs/SHOUTRUNNER_NATIVE_TRAVEL_LIVE_QA.md`.

## 0.3.13 — ShoutRunner Patch 7.58 Travel Migration

A ShoutRunner compatibility release for **Patch 7.58** (10 November 2026), which moved travel between logical Data Centers inside North America and inside Europe from Data Center Travel (character select) to the in-game **Visit Another World Server** window, with a new Data Center dropdown. Automated validation is complete (full suite 1518 / 1518, Debug and Release builds with 0 warnings / 0 errors). **Live QA: Pending — owner unavailable; release authorized based on automated verification.** Real-world Patch 7.58 cross-data-center travel verification remains pending.

### Compatibility decision: partial (B)

- **Same Data Center:** World Visit through Lifestream `/li`, unchanged, with 0.3.12's verified arrival plus Data Center verification.
- **Another Data Center in the same region:** **not available.** Lifestream's newest release (2.6.0.9, 16 October 2026, before 7.58) still sends this travel through its logout → character select → Data Center Travel path, which 7.58 no longer allows. Lifestream has no in-game Data Center selection, and the game structs (FFXIVClientStructs' 7.58 update) document no interface for the new dropdown. VenueOS refuses this travel instead of logging the character out, and skips that Data Center with an explicit reason.
- **Another region (e.g. Oceania → NA):** Data Center Travel through Lifestream, still the official method (unchanged, unverified live).

### ShoutRunner

- **No logout for Data Center changes.** Travel capability is now decided from game data (each World's logical Data Center and region). A guard immediately before every `/li` refuses any target in another logical Data Center of the current region. There are no Home World detours.
- **Data Centers stay distinct.** The route catalog, selection and fixed order are unchanged. A Data Center is skipped as a whole only when its travel capability is unsupported. One congested, unavailable or wrong World no longer ends the run or skips its Data Center: that World is skipped and the route continues. Two wrong arrivals in a row stop the run (resumable).
- **World and Data Center verified** at arrival and again before every shout.
- **Diagnostics** add requested and observed Data Center (with ids), transfer method, capability result and the installed Lifestream version. The Data Centers card in Settings explains the 7.58 limitation.
- **Unchanged:** route order, teleports, congestion two-strike skip, Stop/Resume/recovery, Line 1/Line 2 timing.

Report: `docs/SHOUTRUNNER_PATCH_758_TRAVEL_MIGRATION.md`.

## 0.3.12 — ShoutRunner Travel Reliability

A maintenance release from a field report: a run stopped with *"Arrived at Jenova instead of Cactuar"* during a same-Data-Center World Visit. Automated validation is complete (full suite 1492 / 1492, Debug and Release builds with 0 warnings / 0 errors). **Live QA: Pending — owner unavailable; release explicitly authorized based on automated validation.** Real-world ShoutRunner travel verification remains pending.

### What was found

- **The safety check fired on a real wrong-World observation, but decided too quickly.** One momentary "Lifestream idle" reading was enough to stop the run, and that reading was taken from a background thread (Lifestream's state is not thread-safe). Lifestream retries failed World Visits on its own by default, so a single reading is not a reliable final answer.
- **VenueOS requested the right World and read the World correctly.** Lifestream's IPC (`IsBusy`, `Abort`, `CanVisitSameDC`, `CanVisitCrossDC`) is unchanged in current Lifestream source. Why the character ended up on Jenova is **not determined**. Lifestream picks the World Visit row by list index and does not check the World name when confirming. That is the most plausible external cause, but it is unverified.

### ShoutRunner

- **Stable arrival verification.** A World is reached only when the character's own current World matches it, stays settled for 1 s, and Lifestream reports idle. A wrong World must stay settled for 3 s before the run stops. A genuine wrong-World arrival still stops the run, and nothing is ever shouted there.
- **Lifestream queried on the main thread only.** `IsBusy` is read in the same frame as the World.
- **World check before every shout.** If the character is not on the destination's World, for example after manual travel, the shout is withheld and the run stops, resumably.
- **Resume never repeats a sent announcement.** Resume skips completed destinations by name. Before, it used their count, so an earlier failed destination made Resume re-shout one that had already been sent.
- **Rejected travel requests fail fast** (about 10 s same-DC, 15 s cross-DC) with *"Lifestream did not start travel …"*, instead of a 3–5 minute timeout.
- **Unreachable Worlds are skipped and reported**, instead of being sent down the same-DC path.
- **Diagnostics.** Each transfer has an operation id. Every travel failure writes requested and observed World (names and World ids), Data Center, Worlds seen, Lifestream state and checkpoint position to **Settings → Diagnostics** and `/xllog` (`ShoutRunner transfer #n`).
- **Unchanged:** routing order, congestion two-strike skip, native teleport, Stop/disable/venue-switch behavior, and the ≥ 2 s Line 2 delay.

Report: `docs/SHOUTRUNNER_LIFESTREAM_COMPATIBILITY_AUDIT.md`.

## 0.3.11 — VIP Only Attendance Mode

A small feature release. Automated validation is complete (full suite 1451 / 1451, Debug and Release builds with 0 warnings / 0 errors). **Live FFXIV QA is pending operator acceptance.**

### Attendance — VIP Only Mode

- **New checkbox:** **VIP Only Mode**, on Attendance → Live under *Greeting Mode*, right above **Start New Opening** / **Resume Latest**. Unchecked by default; existing installations are unaffected until an operator checks it.
- **For a dedicated VIP host.** One staff member runs Attendance normally; another runs it with VIP Only Mode on a second client to welcome VIPs.
- **Tracks everyone, greets only VIPs.** Guest detection, arrival/departure records, visit counts, statistics, samples, history and export are unchanged. Only greeting eligibility changes: an enabled VIP of the current venue (name + home world) gets their own private tell and then their public announcement; the Greeter preset sequence is bypassed; ordinary guests are never queued.
- **Session-local and never saved.** The mode applies only to the opening started (or resumed) with it on that client. Pause, Close and venue switch end it; every new or resumed opening, including after a reload, starts in normal mode. It is locked for the running opening and shown as a **VIP Only Mode** badge.
- **No configuration changes.** Greeter presets/settings, the VIP list and other clients are untouched. Separate clients share no greeting state, so a VIP can still get a VIP tell from a client running normal mode.
- **Normal mode unchanged.** With the checkbox off, Attendance, Greeter and VIP behave exactly as in 0.3.10.

Report: `docs/VIP_ONLY_MODE_IMPLEMENTATION.md`.

## 0.3.10 — Party Finder Refresh Persistence & Changelog

A small maintenance release. Automated validation is complete (see the release report). The Party Finder fix has **passed live operator QA**.

### Party Finder

- **End no longer changes your Auto Refresh setting.** Before this release, **End Party Finder** also turned off **Auto Refresh on native 5 minute warning**. Now End only withdraws the listing, and your setting (on or off) carries over to the next recruitment.
- **Auto Refresh stays idle without a listing.** The 5-minute warning is ignored unless VenueOS has an active listing, so leaving the setting on never causes a refresh while you are not recruiting.
- **End control updated.** **End Party Finder** is enabled only while a listing is active. Its tooltip and status text ("Party Finder ended.") no longer mention disabling Auto Refresh.
- **Live QA passed:** with the old standalone Party Finder plugin disabled, the operator enabled Auto Refresh, started and ended recruitment, and Auto Refresh stayed enabled.

### Changelog

- **New canonical `CHANGELOG.md`** at the repository root, with a concise entry for every release. Entries back to 0.1.0 were reconstructed from the repository's tags, GitHub Releases, this file and release commits.
- **Settings → Changelog** shows the bundled changelog offline, using the same reader as the User Manual. If the file is missing, the page shows a message instead of failing.
- **Packaged:** every release ZIP now includes `CHANGELOG.md` next to `USER_MANUAL.md`, and packaging fails if either is missing or the changelog has no entry for the version being released.

Reports: `docs/PARTY_FINDER_HARDENING.md` ("Post-0.3.9 hotfix"), `docs/POST_0.3.7_TRAINING_AUDIT.md` item 11.

## 0.3.9 — Mair's Editor File Picker & ShoutRunner Line 2 Timing

A small follow-up release with two changes from 0.3.8 live testing. Automated validation complete (full suite
1393 / 1393, Debug and Release builds with 0 warnings / 0 errors); **live FFXIV verification pending** on the
operator's secondary VenueOS installation, which receives this release through Dalamud.

- **Mair's Editor: `.fftrivia` file browser.** A **Browse…** button beside the import path opens a VenueOS-styled
  file picker (default filter *Mair's Trivia Question Sets (\*.fftrivia)*, *All Files* optional). The chosen file's
  path fills the existing path box; the existing **Import** action, collision prompts and validation are unchanged,
  and nothing is imported until Import is pressed.
- **ShoutRunner: second-line timing corrected.** Live testing of 0.3.8 showed the optional second `/shout` could be
  sent too quickly and FFXIV dropped it. Line 2 now waits at least 2 seconds after Line 1's confirmed dispatch. One-line
  shouts are unaffected; Stop, venue switch and disable during the wait still prevent Line 2.

Reports: `docs/MAIRS_EDITOR_FILE_PICKER_HOTFIX.md`, `docs/SHOUTRUNNER_0.3.8_MAINTENANCE.md` §19.

## 0.3.8 — Maintenance & Reliability Hardening

A maintenance/hardening release that ships the fixes from the post-0.3.7 real-world training audit. It adds no new
modules. Every fix below passed automated validation (full suite 1343 / 1343, Debug and Release builds with 0
warnings / 0 errors) and is **implemented — awaiting live FFXIV QA**: the consolidated in-game acceptance pass is
performed by the owner after this release, so nothing here is claimed as live-tested. The two backend-dependent
fixes (Bingo, Brackets) rely on backend updates the owner has already deployed. See
`docs/POST_0.3.7_TRAINING_AUDIT.md` for the per-item ledger and links to each investigation report.

- **Party Finder first-refresh reliability.** The first refresh after starting recruitment could reach the
  Recruitment Criteria screen but fail to activate **Apply Changes**. Apply must now be genuinely usable before it is
  clicked, success is judged by the editor actually closing, an Update (never a Start) gets one bounded retry if the
  editor stays open, a refresh chain that dies silently no longer leaves the operation stuck as "busy", and raw party
  passwords are no longer written to logs.
- **Bingo called-ball daub (web page).** Clicking a called ball now marks every exactly matching number on all
  cards and never un-daubs anything on a repeat click; the server also serializes per-room updates so simultaneous
  daubs are not lost.
- **Brackets first Organizer authentication.** A session returned by **Create Organizer** is reused instead of
  immediately logging in again; an HTTP 429 now shows a clear "temporarily rate limited, try again in N s" message
  with a countdown and is never retried automatically; session-expired vs. wrong-key messages are distinguished.
- **ShoutRunner: searchable Aetheryte picker.** **Add Aetheryte** now uses a searchable list built from the game's own
  Aetheryte data, with validation and on-screen feedback (blank, duplicate, unknown, too long).
- **ShoutRunner: optional second shout line.** The operational screen has **Shout Line 1** (required) and an
  optional **Shout Line 2**. Line 2 is sent only after Line 1 is accepted, a partial failure is reported truthfully, and
  each line is checked against the chat byte limit.
- **Attendance Nearby Guests.** Each guest now shows on one line as `Name — Home World` (with `· Greeted` appended).
- **Raffle active-run rules locked.** A running raffle's rules can no longer be changed from its live screen; it shows
  a read-only **This Raffle's Rules (Locked)** card, and **Settings** controls the defaults for *future* raffles.
- **Block Letters caret and selection.** Palette blocks are inserted at the real caret (or replace the real
  selection) even after you have typed, and the caret is restored after each insertion.
- **No more VenueOS-triggered FFXIV System Menu.** ShoutRunner's shutdown path no longer sends a synthetic Escape
  keypress on plugin reload, venue switch, module disable or dispose, and Escape is never synthesized while your
  character is in the world.

Known limitations carried into 0.3.8 (documented, not fixed here): typed or pasted Block Letters text can exceed the
chat byte limit (the over-limit warning and disabled Copy apply; palette insertion remains byte-limited), and a
genuinely stuck in-world ShoutRunner transfer dialog is no longer dismissed with a synthetic Escape.

Reports: `docs/PARTY_FINDER_FIRST_REFRESH_INVESTIGATION.md`, `docs/BINGO_CALLED_BALL_WEB_INVESTIGATION.md`,
`docs/BRACKETS_FIRST_AUTH_INVESTIGATION.md`, `docs/SHOUTRUNNER_0.3.8_MAINTENANCE.md`,
`docs/ATTENDANCE_RAFFLE_0.3.8_MAINTENANCE.md`, `docs/BLOCK_LETTERS_CARET_0.3.8_MAINTENANCE.md`,
`docs/SYSTEM_MENU_0.3.8_INVESTIGATION.md`.

## 0.3.7 — Maintenance, Module Launcher & Window Management

A maintenance release covering three areas: Party Finder refresh/lifecycle hardening, Mair's Trivia gameplay
behavior documentation, and a new Module Launcher with shared window Collapse/Minimize management. No module's
core operational behavior beyond Party Finder's refresh handling changed in this release.

### Party Finder

Hardening pass over Party Finder's refresh/lifecycle handling, prompted by an intermittent refresh-failure report:

- **Overlapping refresh handling hardened.** The Create/Refresh/Edit buttons are now disabled while a refresh
  is already in progress, and a redundant trigger (a second click, or the automatic 5-minute warning landing
  mid-manual-edit) is ignored instead of aborting and restarting the in-flight attempt.
- **Manual/automatic refresh collisions prevented**, in both directions — a manual action in progress blocks an
  automatic refresh, and an automatic refresh in progress blocks a manual action.
- **Improved busy-state behavior** — clear on-screen feedback (disabled buttons) while a refresh is running,
  rather than silently allowing another to queue behind it.
- **Graceful handling of invalid game context** during zoning, logout, or between-areas transitions — an attempt
  that starts or continues during an invalid context now stops quietly instead of burning a timeout and reporting
  a confusing diagnostic error.
- **Corrected chat-event lifecycle cleanup** — a leaked chat-message subscription on plugin reload/unload (which
  could leave a stale handler registered against a disposed service) is fixed.

This is refresh/lifecycle **hardening**, not a claim that the historical intermittent refresh symptom has been
conclusively eliminated — that symptom was intermittent by nature and benefits from continued real-world
observation. See `docs/PARTY_FINDER_HARDENING.md` for the full technical record.

### Mair's Trivia

Three gameplay-scoring/UX behaviors, fixed on the backend and now live-QA confirmed end to end through VenueOS's
operator console:

- **Unanswered questions now receive the configured incorrect-answer scoring** — a player can no longer avoid
  being scored by simply not answering.
- **Answer changes are supported while a question remains open** — a player's first answer submits immediately;
  changing it afterward asks for confirmation (or **Keep Current** to leave it as-is), and can be repeated as many
  times as time allows.
- **Changing an answer resets timing credit to the new answer's authoritative submission time** — the final
  answer at question close is what's scored, including its own timing for the first-correct bonus.
- **Series Answer Reveal now shows current-game standings**, not cumulative Series standings, during a multi-Game
  Series.

These behaviors are backed by the separately updated Mair's Trivia backend service; VenueOS itself required no
source changes, since it already displayed the corrected, authoritative data without modification — see
`docs/MAIRS_TRIVIA_GAMEPLAY_HARDENING.md` for the full architectural trace and live-QA record.

### Module Launcher / Window Management

- **New compact, icon-only Module Launcher** — a small, always-available hotbar, independent of the main tablet,
  for opening, focusing, and restoring any eligible module's window.
- **Hover tooltips** identify each launcher icon's full module name.
- **Custom launcher order and per-module visibility**, configured from **Settings → Launcher**.
- **Configurable Buttons Per Row**, wrapping into horizontal, grid, or vertical layouts as needed.
- **Launcher move/resize/lock**, with position/size/lock state persisted globally across reloads.
- **`/venueos launcher`** toggles the launcher directly from chat.
- **Collapse/Minimize/Restore for detached module windows** — Collapse shrinks a window to a compact header
  strip; Minimize hides it entirely (restore it from the Launcher); both are purely presentational and never
  affect the module's actual operation (an active Party Finder refresh, a running Macro, a live Trivia game, and
  so on all keep running normally while collapsed or hidden).
- **Main VenueOS tablet Collapse/Expand** — the main tablet can now also collapse to a compact header and expand
  back to its previous size, independent of the Module Launcher and any detached windows.

Live-QA verified in Dalamud — see `docs/MODULE_LAUNCHER_WINDOW_MANAGEMENT.md` for the full implementation record.

## 0.3.6 — Shouts Live Layout Hotfix

A targeted, presentation-only hotfix to 0.3.5's Shouts module — no other module's registration, behavior, or persistence changed, and Shouts' own execution/persistence/migration are untouched.

- **Shouts Live now wraps configured hotbar slots at a maximum of five per row.** Previously every visible slot rendered on a single, ever-widening row; a venue with more than five configured slots produced an unusably wide Live screen. Rows now wrap at 5, 10, and 15 visible slots as needed.
- **Unassigned slots remain hidden**, exactly as in 0.3.5 — a gap in the logical slot numbers never reserves a blank position in the grid.
- **Slot ordering, identity, and execution are unchanged.** Ascending logical slot order is preserved across row boundaries; a slot's persisted number, its assignment, and `SelectedSlot` are unaffected by which row it visually lands in; selecting and running a Shout behaves identically regardless of row.
- **Responsive/width-driven row sizing remains deferred** to a future UI-tightening pass — this hotfix uses a simple fixed maximum of 5 slots per row, not a computed column count.
- **Live-QA verified** and promoted alongside this release — see `docs/SHOUTS_IMPLEMENTATION.md` §12 for the full hotfix record.
- All 14 production modules remain enabled by default; no other module's registration or behavior changed in this release.

See `docs/SHOUTS_IMPLEMENTATION.md` for the full hotfix record.

## 0.3.5 — Shouts (generalized from DJ Shouts)

A targeted generalization pass over 0.3.4's DJ Shouts module — its name, slot capacity, and live-screen presentation changed; its accepted execution engine did not. No other module's registration, behavior, or persistence changed.

- **Renamed: DJ Shouts → Shouts.** The module is no longer framed as DJ-specific — it's a general-purpose, operator-triggered venue announcement tool. DJ introductions remain a perfectly good use, just not the only one; venue hype, event notices, reminders, requests, and closing messages are equally at home here. The internal module ID is unchanged (`communication.djshouts`) — see `docs/SHOUTS_IMPLEMENTATION.md` §2 for why a display-name rename doesn't require an ID/persistence-key change, the same pattern ShoutRunner already established.
- **Slot capacity expanded from 5 to 15.** Settings → Modules → Shouts → Shout Slot Assignments now exposes all 15 rows (Shout 1–Shout 15) at once, each independently assignable to a saved preset.
- **Live screen shows only configured slots.** Where DJ Shouts always rendered all five slot buttons, Shouts' live screen now renders only the slots that actually have a preset assigned, in their own numeric order (never renumbered) — assigning slots 1, 4, 7, and 12 shows exactly "Shout 1," "Shout 4," "Shout 7," "Shout 12," with no blank placeholders for the other eleven. Visibility updates immediately when Settings changes an assignment, with no restart required. If every slot is unassigned, the live screen shows a plain empty-state message instead of any slot controls, and the Shout button stays disabled.
- **Safe selection fallback.** Only a currently-configured slot can become selected; if the selected slot's assignment is cleared or its preset deleted, selection safely falls back to another configured slot, or clears if none remain — it can never get stuck on a slot the live screen no longer shows.
- **Existing 0.3.4 DJ Shouts data migrates automatically, with no user action required.** Saved presets, the original slots 1–5 assignments, and the Last Shout completion timestamp all carry over the first time each venue loads after upgrading; the new slots 6–15 simply start unassigned. Migration is a one-time, idempotent schema upgrade (v1 → v2) — see `docs/SHOUTS_IMPLEMENTATION.md` §4 for the exact mechanism and its test coverage.
- **Execution engine, pacing, and persistence unchanged.** The Yell/Shout dispatch model, the 2-second pacing between confirmed lines, dispatch-confirmation gating, the transactional preset editor, chat byte-limit validation, and the Last Shout timer's completion-only-on-final-line semantics are all identical to the accepted 0.3.4 baseline. Everything remains per-venue.
- **Live-QA verified** and promoted alongside this release — see `docs/SHOUTS_IMPLEMENTATION.md` for the full implementation and migration record.
- All 14 production modules remain enabled by default; no other module's registration or behavior changed in this release.

See `docs/SHOUTS_IMPLEMENTATION.md` for the full implementation record and `docs/DJ_SHOUTS_IMPLEMENTATION.md` for the original 0.3.4 DJ Shouts build/QA record this release generalizes.

## 0.3.4 — DJ Shouts

A new, greenfield production module — no other module's registration, behavior, or persistence changed.

- **DJ Shouts (new).** A simple, operator-triggered announcement utility for venue DJs: prepare reusable DJ Shout presets ahead of time in Settings, then fire the currently selected one manually during an event. Not automated, not ShoutRunner, and not a Greeter behavior replacement — the **DJ Shout** button is the only execution trigger.
- **Five assignable DJ preset slots (DJ 1–DJ 5).** Mirrors Greeter's five-slot hotbar concept, with its own independent per-venue configuration — selecting a slot never sends anything by itself.
- **Ordered, reusable presets with a per-line Yell/Shout channel.** Unlike Greeter (one destination for the whole preset) or Giveaways (one channel per block), every DJ Shout line has its own independent Yell/Shout selector, defaulting to Yell. Lines can be reordered, added, and removed in a dedicated transactional preset editor.
- **Manual execution with safe pacing.** Pressing DJ Shout sends every non-empty line in order, about two seconds apart — the same established pacing Greeter uses between its own lines — gated on each line actually being confirmed sent before the next one goes out.
- **Last DJ Shout elapsed timer.** Shown beside the DJ Shout button (`Never` / `00:42 ago` / `1h 12m ago`), it updates only once a run's final line is confirmed dispatched — never on button press, and never for a failed or cancelled run — and persists per Venue Profile across a panel close/reopen or a plugin reload.
- **Per-venue persistence throughout.** Saved presets, slot assignments, the selected slot, and the Last DJ Shout timestamp are all isolated per Venue Profile.
- **Live-QA verified** and promoted to production alongside this release — see `docs/DJ_SHOUTS_IMPLEMENTATION.md` for the full implementation record.
- All 14 production modules remain enabled by default; no other module's registration or behavior changed in this release.

## 0.3.3 — Giveaways: Announce Winner

A targeted feature addition to Giveaways, followed by a same-release QA correction — no other module's registration, behavior, or persistence changed.

- **Announce Winner panel.** The live Giveaways screen gained a new card, between Controls and the Roll Tracker: a Yell/Shout channel selector, an always-visible **Announce Winner** button, and a one-line announcement template.
- **`<name>` winner substitution, with grammatical multi-winner/tie handling.** The template's `<name>` placeholder is replaced with the current winner(s) — never their Home World — using normal English list grammar for ties: `Kei Joi` for one winner, `Kei Joi and Rabid Squirrel` for two, and an Oxford-comma list (`Kei Joi, Rabid Squirrel, and Mairwen Kor`) for three or more. A tie is never something the operator has to resolve by hand — every tied participant is announced automatically, in the order they rolled.
- **Persistent, per-preset configuration.** The Winner Announcement channel and template are saved as part of the Giveaway preset (default: Yell, `Congratulations <name>! You won the giveaway!`), authored in the same dedicated Preset Editor used for every other preset field.
- **Always-editable channel/template, with an active-run override.** The channel selector and template field can be edited at any time — including with no giveaway running. With no active giveaway, an edit saves directly to the selected preset (surviving preset switches, venue switches, and a plugin reload). While a giveaway is running or has just completed, an edit is a one-off touch-up for that specific announcement only and never overwrites the saved preset; **Clear Results** returns the field to the selected preset's saved values. Only the **Announce Winner button** itself is gated by giveaway state (Complete + at least one winner) — the field and selector are not.
- **Repeatable, chat-length-safe dispatch.** Announce Winner can be pressed more than once per giveaway. The fully-resolved message (after `<name>` is filled in) is validated against FFXIV's normal chat length limit before sending — VenueOS never truncates names, drops winners, or splits a long announcement into multiple lines; an over-length message is rejected with an on-screen message instead.
- **QA correction included in this release:** an initial live-test pass found the channel selector and template field were incorrectly locked whenever no giveaway was active, preventing the operator from preparing an announcement ahead of time. Fixed before this release shipped — see `docs/GIVEAWAYS_IMPLEMENTATION.md` §31 for the full before/after.
- All 13 production modules remain enabled by default; no other module's registration or behavior changed in this release.

See `docs/GIVEAWAYS_IMPLEMENTATION.md` for the full implementation record.

## 0.3.2 — Bingo automated payout live-verified

A three-phase targeted hotfix series took Bingo's automated payout from its first live-test failure through a
complete, successful live end-to-end payout, with no changes to module registration, backend accounting
architecture, or any other module's behavior:

- **Main-thread dispatch fix** — pinned-target verification (and every other Dalamud/FFXIVClientStructs touch in
  the payout engine) was being reached after an awaited HTTP call had already hopped off the framework thread,
  throwing `Not on main thread!`. Fixed by routing every such call through the existing `IFrameworkDispatcher`
  abstraction. See `docs/BINGO_PAYOUT_MAIN_THREAD_HOTFIX.md`.
- **Gil-entry fix** — the engine's original gil-entry mechanism (a rendered-text button search plus a raw
  component-field write) never actually staged anything in the real Trade window. Replaced with the donor Bingo
  plugin's own proven-in-production mechanism (`ECommons.Automation.Callback.Fire`, the game's native
  addon-callback protocol), plus a new mandatory positive read-back of the staged amount before ever proceeding.
  See `docs/BINGO_PAYOUT_GIL_ENTRY_HOTFIX.md`.
- **Ready/Confirm fix** — the same class of defect one stage later: the Trade window's Ready/Confirm control was
  also not discoverable by rendered text. Fixed using the donor's own proven fixed-node-index discovery, and the
  immediately-following SelectYesno confirmation step was hardened to verify the dialog's own prompt content
  (matching the game's localized Trade-confirmation string) before ever confirming it, so an unrelated Yes/No
  dialog can never be clicked. See `docs/BINGO_PAYOUT_READY_CONFIRM_HOTFIX.md`.
- **Result:** a full live test subsequently paid out a real 6,500,000-gil obligation end to end — six confirmed
  1,000,000-gil chunks plus one correctly-derived 500,000-gil remainder, reconciled through the server-authoritative
  ledger to `paid: 6,500,000`, `outstanding: 0` — with an earlier `failed · 1,000,000` attempt correctly retained
  in transaction history without ever counting toward paid. See `BINGO_PAYOUT_AUTOMATION_DEFERRED.md` for the
  consolidated current status.
- Throughout all three phases: ambiguous outcomes are still never treated as unpaid, never auto-retried, and still
  require manual reconciliation (`Mark Paid`/`Mark Not Paid`); the backend/server ledger remains the sole
  authoritative source for paid/outstanding — VenueOS never adopted the donor's own historical in-memory accounting
  approach. Existing historical `ambiguous` transaction records were left untouched.
- All 13 production modules remain enabled by default; no module's registration or behavior changed in this
  release beyond the Bingo payout engine fixes above.

## 0.3.1 maintenance release

A post-0.3.0 quality/maintenance pass — three targeted functional fixes, a central login/session presentation
gate, and a dialog/editor chrome-consistency pass across the whole plugin. No new modules, no persistence/protocol
changes, no module removed from production.

- **Mair's Trivia — fixed an intermittent "expired token" defect.** Root cause was a refresh-token race: the
  auto-reconnect-on-load path called the backend directly instead of going through the existing single-flight
  recovery guard, so an overlapping load-time refresh and a reactive 401 recovery could each send the backend's
  rotating refresh token and silently clobber each other's result. Also fixed a secondary defect where disabling
  Trivia, switching venues, then re-enabling it could resume with a previous venue's stale credentials (`ModuleHost`
  skips venue-changed notifications for a disabled module). See `docs/MAIRS_TRIVIA_TOKEN_FIX.md`.
- **Macro — fixed the Live tile → faux hotbar drag/drop defect, live-QA confirmed working.** Root cause was a
  `NullReferenceException` in the drag-payload handling (`ImGuiPayloadPtr` dereferences a null native pointer
  unless its `IsNull` property is checked first — the ordinary state on almost every frame with no drag in
  progress), not the cross-window hover interaction originally suspected. Also added a dedicated drag-handle strip
  so repositioning a hotbar and dropping a macro onto a slot no longer share screen space. See
  `docs/MACRO_IMPLEMENTATION.md`.
- **Raffle — short viewer/player links.** Publishing a raffle now also mints a short `.../l/<code>` link (mirroring
  Bingo's proven `short_links` pattern) that's practical to paste into FFXIV chat, with the full-length link still
  available via a "Show Full Links" toggle. The long host/viewer token remains the real, unchanged credential — the
  short code is purely a shareable alias for it. See `docs/RAFFLE_RECONSTRUCTION.md`.
- **Central character-session presentation gate.** No VenueOS-generated UI (main tablet, detached module windows,
  the Macro faux hotbars, Bingo's/Giveaways' auxiliary windows) renders while genuinely logged out — previously
  there was no such gate at all, and a persisted, enabled Macro hotbar could appear over the FFXIV title screen.
  One deliberate exception: an already-active ShoutRunner operation's own UI stays visible through a temporary
  world/Data Center travel transition. See `docs/SESSION_PRESENTATION_GATE.md`.
- **Dialog/editor chrome standardized across the whole plugin.** Every VenueOS-generated window and popup now uses
  consistent VenueOS chrome instead of ImGui's raw native title bar — Create/Edit Macro, the Giveaway Preset
  editor, Add/Edit VIP, and the Venue Switch Failed dialog all gained a shared themed header; the smaller
  Confirm/Text-Input dialogs had their redundant native title bar removed. Also fixed a live, unfixed
  modal-identity-collision bug (Mair's Editor's "New Set"/"Import As New" dialogs shared one popup identity, the
  same bug class already found once in Giveaways) by giving every `ConfirmDialog`/`TextInputModal` instance its own
  identity at the class level, closing the whole bug class rather than just the one instance. See
  `docs/UI_QUALITY_AUDIT.md`.
- All 13 production modules remain enabled by default; none were touched functionally beyond the fixes above.

## 0.3.0 highlights

- **All modules promoted to production.** Raffle and Brackets (formerly TournamentControl) completed reconstruction and live QA and are no longer "Under Development"; three new greenfield modules — Block Letters, Giveaways, and Macro — completed their own build/automated-test/live-QA passes and ship as production modules from their first release. Every module VenueOS ships is now enabled by default and appears on Home; `UnderDevelopment` remains available as generic infrastructure for a future module, but no current module uses it.
- **Raffle reconstruction** — organizer-key backend authentication, confirmed-redraw/previous-winner-exclusion semantics, crash-safe backend persistence, HomeWorld-aware participant identity, archive/delete/reset lifecycle, and a live realtime-mirrored browser wheel. See `docs/RAFFLE_RECONSTRUCTION.md`.
- **Brackets reconstruction** (module ID `games.tournament` unchanged) — fixed a backend bye-progression defect that broke odd-sized brackets (17 players, etc.), added realtime bracket sync, result correction with downstream-rollback confirmation, and organizer-initiated tournament deletion. See `BRACKETS_RECONSTRUCTION.md`.
- **Block Letters** (new) — compose FFXIV block-letter text within real per-destination character limits (Chat, Party Finder Comment, Macro Line), with cursor/selection-aware glyph insertion and actual in-game glyph rendering in the palette. See `docs/BLOCK_LETTERS_IMPLEMENTATION.md`.
- **Giveaways** (new) — timed venue giveaways with automated Shout/Yell announcements and an FFXIV `/random` roll tracker (Highest/Lowest/Closest winner modes, per-person roll limits, special numbers, cross-world identity). See `docs/GIVEAWAYS_IMPLEMENTATION.md`.
- **Macro** (new) — a persistent per-venue macro library authored in a dedicated multiline editor, a live tile launcher, up to four faux FFXIV-style hotbars, nested macro invocation with cycle protection, `/actionready` action-readiness waiting, and `/venueos macro "Name"`. One known non-blocking issue: dragging a macro tile from the Live launcher directly onto a faux hotbar slot is not yet reliable in the live ImGui runtime — assign hotbar slots from Settings → Modules → Macro → Hotbars instead. See `docs/MACRO_IMPLEMENTATION.md`.
- **User Manual updated** to cover every production module, including the workflows above and the Known Issues section.

See `docs/RELEASE_PREPARATION.md` for the full release-preparation record (tests, builds, packaging, files changed).

## 0.2.2 hotfix

Live QA on 0.2.1 found the built-in User Manual reader (now loading correctly) didn't word-wrap: long prose,
table cells, and list/blockquote text ran off the right edge of the pane instead of wrapping. Root cause: the
wrap decision read `ImGui.GetCursorPosX()` to track "how far along the current line is", but every ImGui item —
including the `Dummy` calls used to place each word — resets the cursor to the window's left margin on the next
line regardless of whether that item was itself placed via `SameLine()`. That made the wrap check compare "left
margin + one word's width" against the right edge, which is almost always false, so every word kept chaining
onto one ever-widening line via `SameLine()` (which uses ImGui's own internal previous-line tracking, unrelated
to `GetCursorPosX()`). Fixed by extracting a pure, ImGui-free word-wrap algorithm (`ManualTextLayout`) that
tracks line width itself instead of trusting ImGui cursor state — the renderer now just draws whatever line/piece
layout that produces. See `ManualTextLayout.cs`'s doc comment for the full reasoning.

## 0.2.1 hotfix

The built-in User Manual failed to load on a live installed plugin ("User Manual could not be loaded.") even
though `USER_MANUAL.md` was genuinely inside the 0.2.0 release ZIP. Root cause: `typeof(Plugin).Assembly.Location`
is not reliable for a Dalamud-installed plugin — Dalamud does not necessarily load the plugin assembly the way a
normal `Assembly.LoadFrom(path)` would, so that property can be empty or point somewhere other than the real
installed plugin folder. Fixed by resolving the manual's directory from
`IDalamudPluginInterface.AssemblyLocation` first (Dalamud's own officially-documented, tracked DLL path), with the
reflection-based path kept only as a last-resort fallback. See `UserManualLoader.cs`'s doc comment for the full
reasoning. No packaging change was needed — `USER_MANUAL.md` was already at the correct flat path in the ZIP.

## 0.2.0 highlights

- **Bingo promoted to release-ready** — completed live QA and now ships enabled by default alongside VenueOS's other working modules (module ID `games.bingo` unchanged). Automated payout specifically remains an experimental, conservatively-documented convenience feature — see `BINGO_PAYOUT_AUTOMATION_DEFERRED.md` and the User Manual's Bingo section.
- **Built-in offline User Manual** — a "User Manual" tile on Home (just before Settings) opens a VenueOS-styled reader for the bundled `docs/USER_MANUAL.md`, no internet connection required. `docs/USER_MANUAL.md` remains the single authoritative manual source; the release package just includes a copy of it.
- **ShoutRunner crash recovery** — an interrupted RUN (FFXIV/Dalamud/VenueOS exiting unexpectedly mid-route) can now be resumed from where it left off via a "Resume Run" control; live-tested against a forced FFXIV termination mid-transfer.
- **ShoutRunner same-Data-Center reliability fix** — corrected a false-positive failure when Lifestream performs an intermediate city visit before completing a same-Data-Center World Visit; live-tested (Halicarnassus → Cuchulainn, both Dynamis).
- **Attendance: Venue Area Type moved to the Live screen** — the Normal/Outdoor Event Area choice is now made per-opening, directly above "Start New Opening," instead of buried in Settings.
- **About panel now shows the real version** — replaced a stale hard-coded "Phase 4" label with the actual running assembly version.

## Package

Local development never needs packaging: build `src/VenueOS.Plugin/VenueOS.Plugin.csproj` (Debug or Release) and load the resulting DLL directly via Dalamud's dev-plugin loader, same as any other iteration.

To build the distributable package for the experimental repository, run `scripts/Package-Release.ps1` from the repository root. It builds `VenueOS.Plugin` in Release, stages only the runtime files VenueOS actually needs (its own assemblies, ECommons, the Sqlite/ClosedXML dependency chain, the Windows x64 native Sqlite library, and the bundled `USER_MANUAL.md` and `CHANGELOG.md` — not the Debug/PDB output, not DalamudPackager's own default zip which bundles every platform's native Sqlite asset), and produces `release/VenueOS-<version>.zip`. `repo.json` at the repository root is the experimental-repository manifest; its `DownloadLinkInstall`/`DownloadLinkUpdate` point at a GitHub Release asset named to match that ZIP.

Publishing a new version is a deliberate act, never automatic on every commit:

1. Add the new version's entry to `CHANGELOG.md` (required — packaging fails without it).
2. Bump `<Version>`/`<AssemblyVersion>`/`<FileVersion>` in `src/VenueOS.Plugin/VenueOS.Plugin.csproj` if this is a new version (keep `VenueOS.json`'s `AssemblyVersion` and `repo.json`'s `AssemblyVersion`/download URLs in sync with it).
3. Run `scripts/Package-Release.ps1`.
4. Push the commit, create a GitHub Release for the matching tag, and upload `release/VenueOS-<version>.zip` as its asset.
5. Confirm `repo.json`'s download links resolve, then publish/update it wherever the experimental repository URL is hosted.

## Coexistence and migration

VenueOS never automatically imports, consumes, or overwrites standalone plugin configurations. Standalones remain independently usable. Any future import must be user-invoked, previewable, and copy-only.

## Deferred capabilities

- Any addon-memory automation not separately version-gated and in-game validated.

Bingo automated trade/payout operations are no longer deferred as of 0.3.2 — a full live end-to-end test (target verification, Trade UI interaction, actual gil transfer, multi-chunk payout, and server-ledger reconciliation) completed successfully; see `BINGO_PAYOUT_AUTOMATION_DEFERRED.md` for the current status and the three `BINGO_PAYOUT_*_HOTFIX.md` reports for what was fixed to get there.

ShoutRunner's own travel/World-Visit/teleport/Lifestream automation is no longer deferred as of 0.2.0 (crash recovery and the same-Data-Center reliability fix above were both live-tested). See `PARTY_FINDER_PHASE_2D.md` for Party Finder's own deferred items.

## First-release validation

Install the Release package with Dalamud's dev-plugin workflow, exercise `MANUAL_TEST_PLAN.md` on the exact game build, confirm venue isolation/reload persistence, then record observations in `OPERATOR_FEEDBACK.md` before public distribution.
