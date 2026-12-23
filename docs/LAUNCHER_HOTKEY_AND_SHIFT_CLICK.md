# VenueOS 0.3.16 — Launcher Hotkey & Shift-Click Settings

Status: released in 0.3.16. Automated validation complete. **Live FFXIV QA: accepted by the owner on 2026-12-23**, using the 0.3.16 QA build; the released code is unchanged from it.

- Part 1: how it works and why (§1–§4)
- Part 2: rollback and live regression checklist (§5–§6)

## 1. Toggle hotkey

Location: **Settings → Launcher**, directly under **Enable launcher** (labelled "Show launcher" before 0.3.16). Unassigned by default.

| Piece | File |
|---|---|
| Allowed keys, conflict rule, one-press-per-keypress, capture | `src/VenueOS.Core/Hotkeys.cs` (pure) |
| Assign / clear / toggle / hidden state | `src/VenueOS.Services/LauncherHotkeyService.cs` |
| Reading FFXIV's keybinds | `src/VenueOS.Plugin/Hotkeys/DalamudGameKeybindSource.cs` |
| Polling the keyboard, text-entry detection | `src/VenueOS.Plugin/Hotkeys/DalamudHotkeyInput.cs` |
| Settings control | `src/VenueOS.Plugin/Shell/LauncherHotkeyEditor.cs` |

### Enabled vs. hidden

- **Enabled** (`LauncherSettings.Enabled`, persisted) is the feature switch. The hotkey never changes it, and does nothing while the launcher is disabled.
- **Hidden** (in memory only) is what the hotkey toggles. It is reset by a plugin reload, by turning the launcher off and on, and by clearing the hotkey, so the launcher can't get stuck invisible.
- `/venueos launcher` still toggles Enabled. The one new case: if the launcher is enabled but hidden by the hotkey, the command shows it instead of disabling it.

### When a press is ignored

While typing in FFXIV chat or any other game text box, in any plugin's text field, while capturing a new shortcut, while logged out, and while Dalamud hides plugin UI (cutscenes, group pose, hidden HUD). Holding the key counts once. The modifiers must match exactly. VenueOS only reads key states and never consumes one, so FFXIV always receives the keypress too.

## 2. Keybind conflict detection

**What is available.** Dalamud has no keybind service. FFXIVClientStructs, which ships with Dalamud, exposes the game's own live table: `UIInputData.Instance()->Keybinds` (`NumKeybinds` entries indexed by `InputId`, each with two keyboard slots of key + modifiers). It is the table the game consults for each keypress. VenueOS reads it; it installs no hook, uses no signature of its own and writes nothing. `IKeyState.TryGetSeVirtualKey` (public Dalamud API) converts Windows key codes to the game's. Action names come from the `ConfigKey` sheet, in the client's language.

**The rule is "subset", not "equal".** Disassembling the installed Patch 7.58 client's `InputData.IsInputIdPressed` (offline, from the exe) showed that a keybind fires when *its own* modifiers are held; other held modifiers don't matter:

```
movzx eax, byte [rdi+995h]   ; CurrentKeyModifier
and   al, bl                 ; & the keybind's modifiers
cmp   al, bl                 ; all of them held?
```

It then skips the keybind only if a more specific one on the same key also matches. So with Ctrl+F1 bound and nothing on Ctrl+Shift+F1, pressing Ctrl+Shift+F1 triggers the Ctrl+F1 action. A shortcut is therefore rejected if any keybind on its key uses the same modifiers **or fewer**. In practice, a key that FFXIV uses on its own can't be used with modifiers either.

**Confirmed live and accepted by the owner.** The owner reproduced exactly this case in FFXIV: with Ctrl+F1 assigned to an action, Ctrl+Shift+F1 still ran it. The refusal of overlapping combinations is a deliberate, owner-accepted limitation, not a bug. Do not loosen the rule to equality or try to work around FFXIV's keybind handling.

**Fail closed.** If the table is missing, empty, implausibly large or throws, or a key has no game code when it should, the result is "can't be checked" and the shortcut is not accepted.

**Checked again on every press.** Keybinds can be changed in game later and differ per character, while the hotkey is global. If the shortcut has since been taken, the press is ignored, a chat message says why (once), and Settings → Launcher shows "This hotkey is paused".

**What is not covered** (also stated next to the control):

- Hotkeys of other plugins, Windows and other programs. There is no way to list them. Only Alt+F4 and Ctrl+Alt+Delete are refused outright.
- Anything FFXIV might handle outside its keybind table. Esc, Enter, Tab, Space, Backspace and the lock keys are refused for that reason.
- F13–F24 have no code in the game's key table, so FFXIV can't react to them. They are always free.

## 3. Shift-click

`LauncherClicks.Resolve` returns exactly one action, so a Shift-click can't also run the normal one. Without Shift the routing is unchanged (closed → open, minimized → restore, showing → bring to front).

Shift-click calls `ModuleWindowManager.OpenModuleSettings`: it opens the tablet (expanding it if collapsed) on Settings → Modules → that module, the same page as **Configure** and the gear in a module's window. It never touches the module, its window or the venue.

**Mair's Editor** is the only module without settings of its own (`IVenueModule.HasDedicatedSettings` is false); its settings page would just repeat the editor. Shift-click opens the Settings → Modules list instead, and the tooltip says so.

## 4. Automated validation

- Unit tests: `HotkeyTests`, `LauncherClicksTests` (Core), `LauncherHotkeyServiceTests` (Services), `LauncherHotkeyPersistenceTests` (Venues, using Dalamud's serializer settings).
- Offline UI run: the real Settings → Launcher page and launcher window from the built `VenueOS.dll`, driven frame by frame in Dalamud's native ImGui with simulated input that follows Dalamud's key routing. 27 checks. This found one bug, now fixed: Enter and Tab ended capture without an explanation. The harness is not part of the repository.
- Deliberate regressions: 10 / 10 caught by the unit tests.
- Not covered by automation: the real keybind table's contents, real key states and FFXIV's text-input detection. These need the live game.

**Live testing.** The owner tested the QA build in FFXIV, reported the launcher hotkey working as intended, confirmed the modifier rule in §2 and approved the release. The checklist in §6 was not returned item by item, so its boxes are left blank for future use.

## 5. Going back to an older version

Settings stay compatible. 0.3.15 ignores the saved hotkey and drops it the next time it saves; nothing else is affected.

## 6. Live regression checklist

**Hotkey**

- [ ] Settings → Launcher shows "Not assigned". **Assign Hotkey**, then hold and release a key you know is bound (e.g. M for the map): it is refused, the right action is named, and the map does **not** open.
- [ ] Same with Ctrl+Shift+ that key: refused, with the "ignores extra held modifiers" explanation.
- [ ] To confirm that rule in game: close Settings and press Ctrl+Shift+M. The map should open.
- [ ] A key that isn't bound on its own is accepted, and the launcher hides and shows once per press. Holding it doesn't flicker.
- [ ] Esc, **Cancel** and clicking elsewhere all cancel and keep the old hotkey. **Clear** removes it.
- [ ] No toggle while typing in chat, in the Party Finder comment or in a VenueOS text field.
- [ ] `/xlreload` or a game restart: hotkey still assigned, launcher visible.
- [ ] With the launcher hidden: `/venueos launcher` shows it, and so does **Show Launcher** in Settings → Launcher.
- [ ] With **Enable launcher** off, the hotkey does nothing.
- [ ] In FFXIV's Keybind window, bind something to the hotkey's key. Pressing it now runs only the FFXIV action, with one chat message from VenueOS. Remove the bind and the hotkey works again.
- [ ] Optional: a second character with different keybinds.

**Shift-click**

- [ ] Hover a launcher icon: the tooltip shows the name, what a click does and "Shift-click for settings".
- [ ] Shift-click each module with left Shift, and a few with right Shift: that module's settings open and its own window doesn't.
- [ ] Mair's Editor opens the Settings → Modules list.
- [ ] Shift-click ShoutRunner or Party Finder while running: it keeps running.
- [ ] Shift-click with the tablet closed, and with it collapsed: it opens on the settings page.
- [ ] Normal clicks behave as before, and the active venue doesn't change.
