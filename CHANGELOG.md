# VenueOS Changelog

A short summary of each VenueOS release. Detailed notes are in `RELEASE.md`, and full investigation reports are under `docs/`. Dates are release dates (UTC). Entries before 0.3.10 were reconstructed from the repository's tags, GitHub Releases, `RELEASE.md` and release commits.

## 0.3.16 — 2026-12-23

- **Module Launcher:** you can assign a hotkey that shows and hides the launcher, in Settings → Launcher. None is assigned by default. A shortcut that would also trigger one of your FFXIV keybinds is refused, and VenueOS tells you which one. It can't see shortcuts used by Windows, other programs or other plugins.
- **Known limitation:** FFXIV can run a keybind even when you hold extra modifier keys. With Ctrl+F1 bound in game, Ctrl+Shift+F1 runs it too, so VenueOS refuses Ctrl+Shift+F1 as the launcher hotkey. This is deliberate.
- **Module Launcher:** the hotkey is ignored while you type and toggles once per press. If you later give the same key to something in FFXIV, the hotkey pauses until you change one of them.
- **Module Launcher:** Shift-click a module's icon to open that module's settings. A normal click works as before, and the tooltip shows both.
- **Settings → Launcher:** "Show launcher" is now called **Enable launcher**, because an enabled launcher can be temporarily hidden. `/venueos launcher` also brings back a launcher hidden by the hotkey.

## 0.3.15 — 2026-12-16

- **Greeter:** the greeting **Delay** setting (Settings → Modules → Greeter) can be changed again. Before, **+**, **−** and typing a number all snapped back to 0 because the change was saved but never applied, and greetings never used it. **Auto Greet First Visit Tonight** and **Greeter enabled**, in the same card, had the same problem and now apply right away too.
- **Greeter and VIP:** the Delay is how long VenueOS waits after a guest arrives (or you press **Greet**) before sending their first greeting message: the Greeter preset's first line, or a VIP's private tell. It is applied once, before the first message, and the rest of the greeting keeps its usual pacing. The range is 0–20 seconds; 0 sends right away, as before.
- **VIP Only Mode:** VIP greetings now wait for the Delay too, even with Greeter turned off.
- **Greeter and VIP:** a greeting that is still waiting is checked again before anything is sent. It is cancelled if the guest leaves, is marked greeted, or no longer qualifies, if the opening is paused or closed, or if you switch venues. A guest never has more than one greeting waiting.
- Your existing settings are kept. ShoutRunner is unchanged.

## 0.3.14 — 2026-11-22

- **ShoutRunner:** travels with VenueOS's own World Visit and no longer uses Lifestream, so you don't need Lifestream installed for ShoutRunner. It picks the World by name in the World Visit window and presses OK only when the dialog reads exactly "Travel to <World>?" for the World it wants. It never logs you out or sends you home.
- **ShoutRunner (Patch 7.58):** VenueOS can switch Data Center in the World Visit window by pressing its ◁ ▷ arrows one step at a time, checking each step. It is on by default. Native Travel QA can switch it off for the session; other Data Centers in your region are then skipped before anything is clicked.
- **ShoutRunner:** Data Centers are now read from the game's real logical Data Center. Patch 7.58 game data lists every North American World under "Aether" in the old field, which made 0.3.13 treat every NA World as Aether.
- **ShoutRunner:** a World that is greyed out or missing in the World Visit list is skipped, and the rest of its Data Center continues.
- **ShoutRunner:** the next RUN's start time (terminal and status) is now shown in your local time, like every other ShoutRunner time. It showed UTC before.
- **ShoutRunner:** World Visit starts from the city the character is already in (usually the World's last stop), with no teleport back to another city. Only outside the three World Visit cities does it teleport, to the first World Visit city on your destination list. If the teleport leaves the character out of reach of the aetheryte (Limsa Lominsa), it walks there and stops automatically.
- **ShoutRunner:** a World that opens no "Travel to …?" dialog when chosen (expected for a congested World) is skipped, and its Data Center continues. Two such Worlds in a row stop the run so it can be resumed.
- **Native Travel QA (new):** a diagnostic section at the bottom of ShoutRunner's settings. It tests a single trip without any announcement, and Inspect describes the World Visit window without clicking anything. If travel stops because the window looks unexpected, VenueOS records the same description automatically before closing the window.

## 0.3.13 — 2026-11-12

- **ShoutRunner (Patch 7.58):** travel between Data Centers in the same region (for example Aether → Primal) now happens in game through Visit Another World Server. The installed Lifestream still does it by logging out, so ShoutRunner no longer uses it: it runs the Data Center your character is on and reports other selected Data Centers in the region as skipped. It never logs you out, goes to character select or sends you home to change Data Center.
- **ShoutRunner:** a World that ends in the wrong place (a different World, or back where you started, for example because it was congested) is now skipped and the route continues with the next World. Only two wrong arrivals in a row stop the run.
- **ShoutRunner:** arrival and the check before every shout now verify the Data Center as well as the World.
- **ShoutRunner:** diagnostics now include the requested and observed Data Center, the transfer method and your Lifestream version. The Data Centers card in Settings explains the Patch 7.58 limitation.

## 0.3.12 — 2026-11-11

- **ShoutRunner:** a World now only counts as reached once your character's own current World matches it, stays settled, and Lifestream reports it has finished. One momentary reading can no longer stop the run as *"Arrived at X instead of Y"* while Lifestream is still retrying a World Visit on its own. A genuine wrong-World arrival still stops the run, and nothing is shouted there.
- **ShoutRunner:** before every shout, the current World is checked again. If the character is not on the World the destination belongs to, the shout is withheld and the run stops so it can be resumed.
- **ShoutRunner:** **Resume Run** no longer repeats an announcement that was already sent when an earlier destination in the same World had failed. The failed destination is retried instead.
- **ShoutRunner:** if Lifestream does not accept a travel request, the run stops within about 10 seconds with a clear message, instead of waiting out a 3–5 minute timeout. A World Lifestream cannot confirm it can reach is skipped and reported, instead of being treated as same-Data-Center travel.
- **ShoutRunner:** Lifestream is now always queried on the game's main thread. Every travel failure writes a detailed entry (requested and observed World with ids, Data Center, Worlds seen, Lifestream state, checkpoint) to **Settings → Diagnostics** and to `/xllog`.

## 0.3.11 — 2026-10-28

- **Attendance:** new **VIP Only Mode** checkbox on the Live tab, under Venue Area Type, unchecked by default. Check it before you start or resume an opening when this client is a dedicated VIP host.
- **Attendance:** in VIP Only Mode every guest is still tracked and recorded as usual. Only saved VIPs of the current venue are greeted, with their own private tell and public announcement. Normal Greeter messages are not sent from that client.
- **Attendance:** VIP Only Mode is never saved. It applies only to the opening you started with it, on your client, and does not change Greeter settings, the VIP list or other staff members' clients.

## 0.3.10 — 2026-10-04

- **Party Finder:** **End Party Finder** no longer turns off your **Auto Refresh on native 5 minute warning** setting. Whether the setting was on or off, it stays that way for the next recruitment.
- **Party Finder:** Auto Refresh does nothing when VenueOS has no active listing. It never refreshes while you are not recruiting.
- **Party Finder:** **End Party Finder** is only available while a listing is active, and its tooltip and status text no longer mention Auto Refresh being disabled.
- **Changelog:** this changelog now ships with VenueOS and can be read offline from **Settings → Changelog**.

## 0.3.9 — 2026-09-29

- **Mair's Editor:** a **Browse…** button opens a VenueOS-styled file picker for importing `.fftrivia` question sets. You no longer need to type the file's full path.
- **ShoutRunner:** the optional Shout Line 2 now waits at least 2 seconds after Line 1 is confirmed sent. Before this, FFXIV could drop it.

## 0.3.8 — 2026-09-21

- **Party Finder:** the first refresh after you start recruiting is more reliable. **Apply Changes** must be usable before it is clicked, and success is confirmed by the editor closing.
- **Bingo (web):** clicking a called ball marks every matching number on all cards and never un-marks one.
- **Brackets:** first-time Organizer sign-in no longer logs in twice in a row. If the server rate-limits you (HTTP 429), you see a clear "try again in N s" message.
- **ShoutRunner:** **Add Aetheryte** uses a searchable picker built from the game's Aetheryte data. There is also a new optional second shout line.
- **Attendance:** each Nearby Guests entry shows on one line as `Name — Home World`.
- **Raffle:** a running raffle's rules are locked on its live screen. Settings controls the defaults for future raffles.
- **Block Letters:** palette blocks are inserted at the real caret or replace the current selection, even after you have typed.
- **System Menu:** VenueOS no longer opens the FFXIV System Menu by sending a synthetic Escape on reload, venue switch or module disable.

## 0.3.7 — 2026-09-16

- **Party Finder:** refresh handling hardened. Buttons are disabled while a refresh is running, manual and automatic refreshes can no longer collide, and refreshes behave better while you are zoning or logged out.
- **Module Launcher (new):** a compact, icon-only hotbar for opening, focusing and restoring module windows. You can change its order, visibility and layout in **Settings → Launcher**, or toggle it with `/venueos launcher`.
- **Windows:** detached module windows can be collapsed, minimized and restored, and the main tablet can be collapsed and expanded.
- **Mair's Trivia:** the backend now applies scoring for unanswered questions and lets players change answers. Series Answer Reveal shows standings for the current game.

## 0.3.6 — 2026-09-12

- **Shouts:** the Live screen wraps hotbar slots at five per row.

## 0.3.5 — 2026-09-12

- **Shouts:** DJ Shouts was renamed Shouts and now has 15 slots. The Live screen shows only configured slots, and your existing DJ Shouts data migrates automatically.

## 0.3.4 — 2026-09-12

- **DJ Shouts (new):** reusable announcement presets with five slots, a Yell/Shout channel for each line, paced manual sending, and a "Last DJ Shout" timer.

## 0.3.3 — 2026-09-12

- **Giveaways:** a new **Announce Winner** button with a `<name>` template that handles ties grammatically and checks the chat length limit.

## 0.3.2 — 2026-09-12

- **Bingo:** automated payout now works end to end in a live test. This includes fixes for main-thread dispatch, gil entry, and the Trade Ready/Confirm step.

## 0.3.1 — 2026-09-10

- **Mair's Trivia:** fixed an intermittent "expired token" error.
- **Macro:** dragging a tile from the Live screen onto a faux hotbar now works.
- **Raffle:** publishing a raffle also creates short viewer and player links.
- No VenueOS windows appear while you are logged out.
- Dialogs and editors now share consistent VenueOS window styling.

## 0.3.0 — 2026-09-09

- Every module is now production-ready and enabled by default.
- Raffle and Brackets (formerly TournamentControl) were rebuilt.
- New modules: **Block Letters**, **Giveaways** and **Macro**.
- The User Manual now covers every module.

## 0.2.2 — 2026-09-07

- **User Manual:** long lines in the built-in reader now wrap.

## 0.2.1 — 2026-09-07

- **User Manual:** fixed "User Manual could not be loaded" on installed copies of the plugin.

## 0.2.0 — 2026-09-07

- **Bingo** is release-ready and enabled by default.
- New built-in offline **User Manual**.
- **ShoutRunner:** you can resume a run that was interrupted by a crash, and same-Data-Center World Visits are more reliable.
- **Attendance:** Venue Area Type moved to the Live screen.
- The About panel shows the real version number.

## 0.1.0 — 2026-09-06

- First public release. Working modules: ShoutRunner, Attendance, Greeter, VIP, Party Finder, Mair's Trivia and Mair's Editor.
- Bingo, Raffle and TournamentControl were included but disabled while still under development.
