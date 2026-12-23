using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Dalamud.IoC;
using Dalamud.Game.Command;
using Dalamud.Game.ClientState.Objects;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Chat;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Bindings.ImGui;
using ECommons;
using ECommons.Automation;
using FFXIVClientStructs.FFXIV.Client.System.Memory;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Shell;
using VenueOS.Core;
using VenueOS.Services;
using VenueOS.UI;
using VenueOS.Venues;
using VenueOS.Modules.Operations;
using VenueOS.Modules.Operations.BlockLetters;
using VenueOS.Plugin.BlockLetters;
using VenueOS.Modules.Operations.MairsEditor;
using VenueOS.Modules.Operations.PartyFinder;
using VenueOS.Modules.Operations.QuestionLibrary;
using VenueOS.Modules.Operations.Raffle;
using VenueOS.Plugin.Raffle;
using VenueOS.Modules.Operations.Trivia;
using VenueOS.Modules.Operations.Tournament;
using VenueOS.Modules.Operations.Bingo;
using VenueOS.Modules.Operations.Giveaways;
using VenueOS.Modules.Operations.Macro;
using VenueOS.Plugin.Macro;
using VenueOS.Modules.Operations.ShoutRunner;
using VenueOS.Plugin.Shell;

namespace VenueOS.Plugin;

public sealed class Plugin : IDalamudPlugin
{
    public string Name => "VenueOS";
    [PluginService] private static IDalamudPluginInterface PluginInterface { get; set; } = null!;
    [PluginService] private static IFramework Framework { get; set; } = null!;
    [PluginService] private static IObjectTable ObjectTable { get; set; } = null!;
    [PluginService] private static IClientState ClientState { get; set; } = null!;
    [PluginService] private static ICommandManager CommandManager { get; set; } = null!;
    [PluginService] private static IChatGui ChatGui { get; set; } = null!;
    [PluginService] private static ITargetManager TargetManager { get; set; } = null!;
    [PluginService] private static IGameGui GameGui { get; set; } = null!;
    [PluginService] private static IPlayerState PlayerState { get; set; } = null!;
    [PluginService] private static IDataManager DataManager { get; set; } = null!;
    [PluginService] private static IPluginLog Log { get; set; } = null!;
    [PluginService] private static Dalamud.Plugin.Services.ICondition Condition { get; set; } = null!;
    [PluginService] private static Dalamud.Plugin.Services.ITextureProvider TextureProvider { get; set; } = null!;
    [PluginService] private static IKeyState KeyState { get; set; } = null!;
    private const string CommandName = "/venueos";
    private readonly ModuleHost modules = new(); private readonly VenueProfileService venues; private readonly VenueShell shell; private readonly NotificationService notifications; private readonly SchedulerService scheduler;
    private readonly PresenceService presence; private readonly ChatCommandService chat; private readonly AttendanceModule attendance; private readonly VenueOperationsDashboard dashboard; private readonly DiagnosticsService diagnostics; private readonly SettingsScreen settingsScreen; private readonly VenueOS.Plugin.Shell.ModuleWindowManager windowManager; private readonly GlobalSettingsService globalSettings; private readonly SqliteVenueDatabase venueDatabase; private readonly VenueOS.Plugin.PartyFinder.PartyFinderAutomationService partyFinderAutomation; private readonly VenueOS.Plugin.ShoutRunner.ShoutRunnerAutomationService shoutRunnerAutomation; private readonly VenueOS.Plugin.Travel.DalamudTravelWorldCatalog travelWorlds; private readonly VenueOS.Plugin.Travel.DalamudNativeTravelPort nativeTravelPort; private readonly VenueOS.Modules.Operations.Travel.NativeTravelService nativeTravel; private readonly VenueOS.Plugin.Bingo.BingoPayoutAutomationService bingoPayoutAutomation; private readonly Shell.VenueSwitchCoordinator switchCoordinator;
    // Live-QA correction: Block Letters' palette must render the actual FFXIV glyph, not its hex codepoint — this is
    // the game's own AXIS font (auto-translate/symbol glyphs are part of it, same font FFXIV itself uses to display
    // this text), accessed through Dalamud's own font-atlas API rather than any bundled/custom font asset. One
    // handle is created here and shared by every palette button; disposed once in Dispose() like every other
    // long-lived resource this class owns.
    private readonly Dalamud.Interface.ManagedFontAtlas.IFontHandle blockLettersGlyphFont;
    // Live-QA correction (detached-window lifecycle): drawn directly from this class's own Draw() below, gated
    // only on bingoModule.IsEnabled — NOT nested inside VenueBingoOperatorPanel.Draw() any more, so they survive
    // the main Bingo window/tablet being closed or navigated away from. See VenueBingoOperatorPanel's doc comment.
    private readonly VenueOS.Plugin.Bingo.BingoCalledNumbersWindow bingoCalledNumbersWindow;
    private readonly VenueOS.Plugin.Bingo.BingoPlayerCardViewerWindow bingoPlayerCardViewerWindow;
    private readonly VenueOS.Plugin.Bingo.BingoCallAlertWindow bingoCallAlertWindow;
    private readonly VenueOS.Modules.Operations.Bingo.VenueBingoModule bingoModule;
    // Giveaways: a purely local module (no backend), following the same "own detached tracker window survives the
    // main panel closing" precedent as Bingo's auxiliary windows above — see Plugin.Draw for how it's kept rendering
    // independently of the main Giveaways window/tablet being open.
    private readonly VenueOS.Modules.Operations.Giveaways.GiveawaysModule giveawaysModule;
    private readonly VenueOS.Plugin.Giveaways.GiveawaysOperatorPanel giveawaysPanel;
    private readonly VenueOS.Plugin.Giveaways.GiveawaysRollChatAdapter giveawaysRollChatAdapter;
    // Macro: purely local (no backend — NEW_MODULE_GUIDE.md §34a). The faux hotbars are HUD overlays, NOT detached
    // module windows — rendered directly from Plugin.Draw, gated only on macroModule.IsEnabled, independently of
    // the main tablet/Macro screen being open, mirroring Bingo's/Giveaways' own auxiliary-window precedent.
    private readonly VenueOS.Modules.Operations.Macro.MacroService macroService;
    private readonly VenueOS.Modules.Operations.Macro.MacroModule macroModule;
    private readonly VenueOS.Plugin.Macro.MacroHotbarRenderer macroHotbarRenderer;
    // 0.3.0 character-session presentation gate (Plugin.Draw): the ShoutRunner service is needed there for its
    // IsActive signal (SessionPresentationGateService.CanRenderShoutRunnerUi's exception), so it's promoted to a
    // field like every other service Draw() reads, rather than staying a constructor-local var.
    private readonly VenueOS.Modules.Operations.ShoutRunner.ShoutRunnerService shoutRunnerServiceRef;
    // Ticked every framework update (see Update) so a greeting waiting out the Greeter delay starts on time whichever
    // modules are enabled — VIP Only Mode must honor the delay even with the Greeter module off (0.3.15).
    private readonly GreetingCoordinator greetingCoordinator;
    private readonly VenueOS.Services.SessionPresentationGateService sessionGate;
    // Reliability hardening (Party Finder refresh forensic pass): promoted to a field, and the chat subscription
    // below is wired through a named method rather than an inline lambda, specifically so Dispose can unsubscribe
    // with the exact same delegate reference. The lambda that used to be here was never unsubscribed anywhere —
    // unlike every sibling chat subscription in this constructor (giveawaysRollChatAdapter.Unsubscribe,
    // shoutRunnerAutomation/bingoPayoutAutomation's own Dispose() unhooking their chat events) — so a plugin
    // reload/disable left it permanently registered on Dalamud's shared IChatGui, still closed over the disposed
    // PartyFinderService/PartyFinderAutomationService from the old plugin instance. See
    // docs/PARTY_FINDER_HARDENING.md for the full analysis.
    private readonly VenueOS.Modules.Operations.PartyFinder.PartyFinderService partyFinderServiceRef;
    // The built-in offline manual — reads the bundled USER_MANUAL.md copy (see UserManualLoader's doc comment for
    // why that file, not this class, is the single source of truth) once at construction; a missing/unreadable file
    // renders a plain warning inside the screen itself rather than failing plugin construction.
    private readonly Shell.BundledDocumentScreen manualScreen;
    // Settings → Changelog: the same reader over the bundled CHANGELOG.md (repository root, the canonical release
    // history), resolved from the same candidate directories. No hard-coded release list exists anywhere in C#.
    private readonly Shell.BundledDocumentScreen changelogScreen;
    // The launcher's toggle hotkey and its temporary hidden state. Ticked from Draw, so it does nothing while Dalamud
    // is hiding plugin UI (cutscenes, group pose, hidden HUD) and the launcher couldn't be seen anyway.
    private readonly LauncherHotkeyService launcherHotkey;
    // Live-verified correction: this used to default to true, so the very first UiBuilder.Draw call after every
    // plugin load/enable rendered the main shell immediately — there is no persisted "was it open" state anywhere
    // (this field is never read from or written to Dalamud's plugin config), so this default was the entire root
    // cause. VenueOS must load quietly; it only opens from an explicit action (/venueos, a detached window's
    // Settings gear via RequestOpenAndFocusTablet, or a future Dalamud Open Main UI hookup) — never merely because
    // the plugin finished constructing.
    private bool open; private bool focusRequested;

    public Plugin()
    {
        var clock = new SystemClock(); notifications = new NotificationService(clock); scheduler = new SchedulerService(clock); chat = new ChatCommandService(clock, new InlineFrameworkDispatcher(), ExecuteChatCommand); presence = new PresenceService(clock, new DalamudObjectSnapshotProvider(ObjectTable, ClientState)); var targetedPlayerProvider = new DalamudTargetedPlayerProvider(TargetManager);
        // Loaded exactly once and shared by both stores below — see DalamudVenueStore's doc comment for why two
        // independently-loaded copies of this same config object risked silently discarding saved venue/module data.
        var pluginConfig = PluginInterface.GetPluginConfig() as VenueOsPluginConfiguration ?? new VenueOsPluginConfiguration();
        venues = new VenueProfileService(new DalamudVenueStore(PluginInterface, pluginConfig), modules); _ = new VenueUi(venues, notifications); shell = new VenueShell(modules, venues); globalSettings = new GlobalSettingsService(new DalamudGlobalSettingsStore(PluginInterface, pluginConfig));
        venueDatabase = new SqliteVenueDatabase($"Data Source={System.IO.Path.Combine(PluginInterface.ConfigDirectory.FullName, "attendance.db")}");
        var addressProvider = new DalamudVenueAddressProvider(ClientState, PlayerState, DataManager, Log);
        var exportService = new AttendanceExportService(venueDatabase);
        // ECommons is a shared, process-wide framework: initialized once here, before anything that depends on it
        // (promotion.partyfinder's automation engine, via ECommons' TaskManager/NeoTaskManager) is constructed, and
        // disposed once in Dispose(). Never initialized/disposed per-venue or per-module.
        ECommonsMain.Init(PluginInterface, this);
        // The About panel (Settings -> General) reads this back via DiagnosticsService.Capture().VenueOsVersion — it
        // used to show a hard-coded "Phase 4" label that silently stopped matching the real package version. Reading
        // it from this assembly's own AssemblyVersion means it can never drift from what was actually built/shipped.
        var venueOsVersion = typeof(Plugin).Assembly.GetName().Version?.ToString(3) ?? "unknown";
        diagnostics = new DiagnosticsService(modules, venues, clock, venueOsVersion);
        // USER_MANUAL.md is copied next to VenueOS.dll (see VenueOS.Plugin.csproj's Include+Link content item and
        // scripts/Package-Release.ps1), so it lives wherever that DLL actually is on disk. Live-verified bug:
        // typeof(Plugin).Assembly.Location is NOT reliable for a Dalamud-installed plugin — Dalamud does not
        // necessarily load the plugin assembly the way a normal LoadFrom(path) would, so that property can be
        // empty or point somewhere other than the real installed plugin folder. IDalamudPluginInterface.
        // AssemblyLocation is Dalamud's own officially-documented answer to exactly this problem (it's backed by
        // the DllFile path Dalamud itself tracked when it loaded the plugin), so it's tried first; the reflection-
        // based path is kept only as a last-resort fallback for a context where AssemblyLocation is somehow unset.
        // Both are single, specific, justified directories — never a filesystem search.
        var candidateDirectories = new List<string?> { PluginInterface.AssemblyLocation.DirectoryName };
        var reflectionDirectory = System.IO.Path.GetDirectoryName(typeof(Plugin).Assembly.Location);
        if (!string.Equals(reflectionDirectory, candidateDirectories[0], StringComparison.OrdinalIgnoreCase)) candidateDirectories.Add(reflectionDirectory);
        manualScreen = new Shell.BundledDocumentScreen("User Manual", "manual", () => VenueOS.Services.UserManualLoader.Load(candidateDirectories), diagnostics);
        changelogScreen = new Shell.BundledDocumentScreen("Changelog", "changelog", () => VenueOS.Services.ChangelogLoader.Load(candidateDirectories), diagnostics);
        // Attendance is the single authoritative source of greeted state (see AttendanceService.IsGreeted/MarkGreeted's
        // doc comments) — Greeter only queries it and reports completions back to it, never deciding or storing the
        // boolean itself. AttendanceService already takes an optional GreeterService reference (constructed second,
        // below), so the reverse direction here is wired through a captured variable assigned right after
        // AttendanceService is constructed, rather than a genuine circular constructor dependency.
        AttendanceService? attendanceServiceRef = null;
        var greeterService = new GreeterService(clock, chat, venueDatabase, guest => presence.IsPresent(guest), msg => Log.Debug($"[Greeter] {msg}"),
            isGreeted: guest => attendanceServiceRef?.IsGreeted(guest) ?? false,
            onGreetingCompleted: guest => attendanceServiceRef?.MarkGreeted(guest, true, DateTimeOffset.UtcNow));
        var attendanceService = new AttendanceService(presence, venueDatabase, clock, () => ClientState.TerritoryType, () => ObjectTable.LocalPlayer?.Position, greeterService);
        attendanceServiceRef = attendanceService;
        var vipService = new VipOrchestrationService();
        // The single greeting orchestration entry point (VIP recognition → Greeter handoff → optional VIP public
        // announcement) — used by the ONE automatic-arrival trigger below (AttendanceService.AutomaticGreetingEligible,
        // for VIP and non-VIP guests alike) and Attendance's manual "Greet" action. See GreetingCoordinator's
        // and VipOrchestrationService's type-level doc comments for exactly what this replaces and why.
        var coordinator = new GreetingCoordinator(guest => attendanceService.IsGreeted(guest), greeterService, vipService, chat, msg => Log.Debug($"[Greeting] {msg}"), clock, guest => presence.IsPresent(guest));
        greetingCoordinator = coordinator;
        // VIP Only Mode (0.3.11): the coordinator reads the active opening's session-local greeting mode and follows
        // its open/end lifecycle — see GreetingCoordinator.AttachSession.
        coordinator.AttachSession(attendanceService);
        // 0.3.14 native World Visit / Data Center travel: one shared service per client (ShoutRunner and the Native Travel
        // QA tool both use it; it refuses a second concurrent operation). No Lifestream dependency.
        travelWorlds = new VenueOS.Plugin.Travel.DalamudTravelWorldCatalog(DataManager, Log);
        nativeTravelPort = new VenueOS.Plugin.Travel.DalamudNativeTravelPort(Framework, ClientState, ObjectTable, Condition, GameGui, TargetManager, ChatGui, DataManager, travelWorlds, Log, ExecuteChatCommand);
        nativeTravel = new VenueOS.Modules.Operations.Travel.NativeTravelService(nativeTravelPort, travelWorlds);
        shoutRunnerAutomation = new VenueOS.Plugin.ShoutRunner.ShoutRunnerAutomationService(ClientState, ObjectTable, Condition, DataManager, Framework, nativeTravel, travelWorlds, () => shoutRunnerServiceRef?.Settings.Destinations ?? (IReadOnlyList<string>)[], Log);
        // Crash-recovery journal: a single small JSON file directly in the plugin's own Dalamud config directory,
        // matching attendance.db's own top-level placement — see FileShoutRunnerRecoveryStore's doc comment for the
        // atomic-write guarantee (same temp-file-then-move pattern already proven by FileQuestionSetRepository).
        var shoutRunnerRecoveryStore = new FileShoutRunnerRecoveryStore(PluginInterface.ConfigDirectory.FullName);
        var shoutRunnerService = new ShoutRunnerService(shoutRunnerAutomation, chat, venues, diagnostics, clock, shoutRunnerRecoveryStore, new VenueOS.Plugin.ShoutRunner.DalamudAetheryteCatalog(DataManager, Log));
        shoutRunnerServiceRef = shoutRunnerService;
        sessionGate = new VenueOS.Services.SessionPresentationGateService(new DalamudSessionStateProvider(ClientState));
        var raffleService = new VenueRaffleService(new VenueRaffleClient(new HttpClient { Timeout = TimeSpan.FromSeconds(15) }), venues, diagnostics);
        // The canonical question library is VenueOS-wide (not per-venue) and independent of either Trivia's or
        // Editor's enabled state — constructed once here, exactly like venueDatabase above.
        var questionLibrary = new FileQuestionSetRepository(System.IO.Path.Combine(PluginInterface.ConfigDirectory.FullName, "VenueOS", "question-sets"));
        var triviaService = new MairsTriviaService(new MairsTriviaClient(new HttpClient { Timeout = TimeSpan.FromSeconds(15) }), venues, questionLibrary, diagnostics);
        var editorService = new MairsEditorService(questionLibrary, id => triviaService.ActiveSourceSetIds.Contains(id));
        var tournamentService = new TournamentControlService(new TournamentControlClient(new HttpClient { Timeout = TimeSpan.FromSeconds(10) }), venues, new TournamentCalloutService(scheduler, chat), diagnostics);
        // Block Letters: a purely local utility (no backend, no game-state reads) — its only state is the per-venue
        // default destination (NEW_MODULE_GUIDE.md §34a), so it needs nothing beyond VenueProfileService.
        var blockLettersService = new BlockLettersService(venues);
        // Axis18 — legible at the palette's button size; the same family FFXIV itself renders chat/UI text in, so
        // it carries the auto-translate/symbol Private Use Area glyphs this module's whole catalog lives in.
        blockLettersGlyphFont = PluginInterface.UiBuilder.FontAtlas.NewGameFontHandle(new Dalamud.Interface.GameFonts.GameFontStyle(Dalamud.Interface.GameFonts.GameFontFamilyAndSize.Axis18));
        // Bingo: VenueOS-owned client + service (Modules.Operations/Bingo, per NEW_MODULE_GUIDE.md §21/§33) and the
        // unsafe in-game payout-trade automation engine (VenueOS.Plugin.Bingo.BingoPayoutAutomationService),
        // mirroring exactly how Party Finder's automation is wired above — see that engine's own doc comment for
        // the full list of LIVE VERIFICATION REQUIRED assumptions it makes (never exercised against a live client).
        var bingoClient = new VenueBingoClient(new HttpClient { Timeout = TimeSpan.FromSeconds(10) }); var bingoService = new VenueBingoService(bingoClient, venues, diagnostics, chat); bingoService.DiagnosticEvent += msg => Log.Debug($"[Bingo] {msg}"); bingoPayoutAutomation = new VenueOS.Plugin.Bingo.BingoPayoutAutomationService(ClientState, ChatGui, TargetManager, DataManager, Log, diagnostics, new DalamudFrameworkDispatcher(Framework)); var bingoPayoutOrchestrator = new BingoPayoutOrchestrator(bingoPayoutAutomation, bingoClient);
        // Party Finder is VenueOS-owned end to end: no live reference to the donor project. The unsafe automation
        // engine (VenueOS.Plugin.PartyFinder.PartyFinderAutomationService) depends only on VenueOS's own Dalamud
        // service instances and DiagnosticsService — never the donor's static Service locator or PluginConfiguration.
        partyFinderAutomation = new VenueOS.Plugin.PartyFinder.PartyFinderAutomationService(ClientState, Condition, Log, diagnostics); var partyFinderService = new PartyFinderService(partyFinderAutomation, venues, clock); partyFinderServiceRef = partyFinderService;
        // Giveaways: purely local (no backend, no shared/other-module state — NEW_MODULE_GUIDE.md §34a), so it needs
        // nothing beyond the shared SchedulerService/ChatCommandService/VenueProfileService every other timed-
        // announcement module already uses (mirrors TournamentCalloutService's own Scheduler+Chat composition).
        var giveawayService = new GiveawayService(scheduler, chat, venues, clock, diagnostics);
        // Macro: purely local (no backend, no shared/other-module state — NEW_MODULE_GUIDE.md §34a). The
        // action-readiness probe is the one unsafe/FFXIVClientStructs boundary this module has (NEW_MODULE_GUIDE.md
        // §30) — see DalamudActionReadyProbe's doc comment for the exact researched game-state signals it reads.
        var macroActionReadyProbe = new VenueOS.Plugin.Macro.DalamudActionReadyProbe(ObjectTable, Condition);
        macroService = new VenueOS.Modules.Operations.Macro.MacroService(scheduler, chat, venues, macroActionReadyProbe, diagnostics);
        // Low-frequency, operator-meaningful event (fires once per actual hotbar slot assignment, never per frame)
        // — kept in Dalamud's own log per the established VenueBingoService.DiagnosticEvent precedent, not routed
        // through DiagnosticsService since a successful assignment isn't an operator-facing failure.
        macroService.DiagnosticEvent += msg => Log.Debug($"[Macro] {msg}");
        var macroIconPicker = new VenueOS.Plugin.Macro.MacroIconPicker(TextureProvider, DataManager);
        macroHotbarRenderer = new VenueOS.Plugin.Macro.MacroHotbarRenderer(macroService, TextureProvider);
        var macroPanel = new VenueOS.Plugin.Macro.MacroOperatorPanel(macroService, venues, macroIconPicker, macroHotbarRenderer, TextureProvider);
        macroModule = new VenueOS.Modules.Operations.Macro.MacroModule(macroService, macroPanel.Draw, macroPanel.DrawSettings);
        // Shouts (generalized from DJ Shouts, VenueOS 0.3.4): a specialized sibling of Greeter (NEW_MODULE_GUIDE.md's
        // own framing) — purely local (no backend, no shared/other-module state, and no dependency on Greeter's own
        // runtime), reusing only the shared SchedulerService/ChatCommandService/VenueProfileService every other
        // timed-announcement module already uses. Module ID deliberately unchanged from the original release
        // ("communication.djshouts" — see ShoutsService.ModuleId's doc comment); only the display name/description
        // generalized to "Shouts". Live-tested and production since 0.3.4; the 15-slot expansion reuses the same
        // accepted execution engine.
        var shoutsService = new VenueOS.Modules.Operations.Shouts.ShoutsService(scheduler, chat, venues, clock, diagnostics);
        var shoutsPanel = new VenueOS.Plugin.Shouts.ShoutsOperatorPanel(shoutsService, venues);
        var shoutsModule = new VenueOS.Modules.Operations.Shouts.ShoutsModule(shoutsService, shoutsPanel.Draw, shoutsPanel.DrawSettings);
        // The ONE automatic-arrival trigger — for VIP and non-VIP guests alike. A dual-path design (this event plus
        // a second, independent GreetingCoordinator subscription to PresenceService.Arrived for VIP arrivals) used
        // to exist here and was a live-verified bug this consolidation fixed: the two event chains raced, and a
        // normal guest's arrival could silently never reach TryGreet at all. This handler's only job is "is this
        // arrival even eligible to be automatically evaluated" (never "is this guest a VIP" — that decision belongs
        // entirely to GreetingCoordinator.TryGreet, see its doc comment) — the sole guard kept out here is the
        // local-player exclusion, which is Plugin.cs-specific (needs ObjectTable.LocalPlayer) and unrelated to
        // VIP/normal routing. Deliberately AttendanceService.AutomaticGreetingEligible, NOT FirstVisitTonight — see
        // AutomaticGreetingEligible's doc comment for the second live-verified bug this fixes: FirstVisitTonight's
        // underlying database "first visit tonight" flag is consumed by opening-start seeding even though the event
        // itself is suppressed for the seed, so a seeded guest's later genuine arrival could never fire it again for
        // the rest of the calendar night. AutomaticGreetingEligible is a separate, in-memory, session-scoped signal
        // immune to that.
        attendanceService.AutomaticGreetingEligible += guest =>
        {
            Log.Debug($"[Greeting] Automatic greeting eligibility: {guest.Key}");
            if (IsLocalPlayer(guest)) { Log.Debug($"[Greeting] Skipped {guest.Key}: local player is never auto-greeted."); return; }
            coordinator.TryGreet(guest, GreetingSource.AutomaticArrival);
        };
        // Donor parity: the donor's tracker only scans while its venue is open, so opening one naturally
        // rediscovers everyone already inside as a fresh arrival. This shared PresenceService scans continuously
        // (VIP needs that with no session open), so PresenceService.ResetKnownPresence reproduces that effect
        // explicitly — AttendanceService.Arrive already excludes that seeded population from both FirstVisitTonight
        // and AutomaticGreetingEligible (see PresenceService.ResetKnownPresence's doc comment), so no further reset
        // is needed here now that GreetingCoordinator has no arrival-idempotence state of its own.
        attendanceService.SessionOpened += () => presence.ResetKnownPresence();
        var attendancePanel = new AttendanceOperatorPanel(attendanceService, venues, exportService, coordinator, addressProvider, TryTargetVisitor); var greeterPanel = new GreeterOperatorPanel(greeterService, venues, attendanceService); var vipPanel = new VipOperatorPanel(vipService, venues, targetedPlayerProvider); var shoutRunnerPanel = new ShoutRunnerOperatorPanel(shoutRunnerService, venues, new VenueOS.Plugin.Travel.NativeTravelQaPanel(nativeTravel, nativeTravelPort, travelWorlds, () => shoutRunnerService.IsActive, venues)); var rafflePanel = new RaffleOperatorPanel(raffleService, venues, targetedPlayerProvider); var triviaPanel = new MairsTriviaOperatorPanel(triviaService, venues, questionLibrary); var editorPanel = new MairsEditorOperatorPanel(editorService, venues); var tournamentPanel = new TournamentControlOperatorPanel(tournamentService, venues); var bingoPanel = new VenueBingoOperatorPanel(bingoService, bingoPayoutOrchestrator, bingoPayoutAutomation, venues, targetedPlayerProvider, () => { RequestOpenAndFocusTablet(); shell.SelectSettings(); settingsScreen!.FocusModuleConfiguration("games.bingo"); }, () => { RequestOpenAndFocusTablet(); shell.SelectModule("games.bingo"); }); var partyFinderPanel = new PartyFinderOperatorPanel(partyFinderService, VenueOS.Plugin.PartyFinder.PartyFinderDutyLoader.Build(DataManager), venues); var blockLettersPanel = new BlockLettersOperatorPanel(blockLettersService, venues, blockLettersGlyphFont); giveawaysPanel = new VenueOS.Plugin.Giveaways.GiveawaysOperatorPanel(giveawayService, venues, () => { RequestOpenAndFocusTablet(); shell.SelectSettings(); settingsScreen!.FocusModuleConfiguration("events.giveaways"); }); attendance = new AttendanceModule(attendanceService, presence, venues, attendancePanel.Draw, attendancePanel.DrawSettings); modules.Register(attendance); modules.Register(new GreeterModule(greeterService, venues, greeterPanel.Draw, greeterPanel.DrawSettings)); modules.Register(new VipModule(vipService, coordinator, venues, vipPanel.Draw, vipPanel.DrawSettings)); modules.Register(new ShoutRunnerModule(shoutRunnerService, shoutRunnerPanel.Draw, shoutRunnerPanel.DrawSettings)); modules.Register(new PartyFinderModule(partyFinderService, partyFinderPanel.Draw, partyFinderPanel.DrawSettings)); modules.Register(new VenueRaffleModule(raffleService, rafflePanel.Draw, rafflePanel.DrawSettings)); modules.Register(new MairsTriviaModule(triviaService, triviaPanel.Draw, triviaPanel.DrawSettings)); modules.Register(new MairsEditorModule(editorPanel.Draw)); modules.Register(new TournamentControlModule(tournamentService, tournamentPanel.Draw, tournamentPanel.DrawSettings)); modules.Register(new BlockLettersModule(blockLettersService, blockLettersPanel.Draw, blockLettersPanel.DrawSettings)); modules.Register(macroModule); modules.Register(shoutsModule); giveawaysModule = new GiveawaysModule(giveawayService, giveawaysPanel.Draw, giveawaysPanel.DrawSettings); modules.Register(giveawaysModule); bingoModule = new VenueBingoModule(bingoService, bingoPanel.Draw, bingoPanel.DrawSettings); modules.Register(bingoModule); bingoCalledNumbersWindow = bingoPanel.CalledNumbersWindow; bingoPlayerCardViewerWindow = bingoPanel.PlayerCardViewerWindow; bingoCallAlertWindow = bingoPanel.CallAlertWindow; ChatGui.ChatMessage += OnPartyFinderChatMessage; _ = new VenueOS.Plugin.Bingo.BingoRollChatAdapter(ChatGui, ObjectTable, bingoService.HandleRollObservation, msg => { Log.Debug($"[Bingo] {msg}"); bingoService.RecordAdapterDiagnostic(msg); }, () => bingoService.IsAwaitingRoll, bingoService.DescribePendingRoll); giveawaysRollChatAdapter = new VenueOS.Plugin.Giveaways.GiveawaysRollChatAdapter(ChatGui, ObjectTable, roll => giveawayService.HandleRollObservation(roll), () => giveawayService.IsAcceptingRolls, msg => Log.Debug($"[Giveaways] {msg}")); dashboard = new VenueOperationsDashboard(venues, modules, attendanceService, greeterService, vipService, shoutRunnerService, raffleService, triviaService, tournamentService, bingoService, diagnostics); var switchCoordinator = new VenueSwitchCoordinator(venues, [new TriviaVenueSwitchGuard(triviaService)]); var hotkeyInput = new VenueOS.Plugin.Hotkeys.DalamudHotkeyInput(KeyState, Log); launcherHotkey = new LauncherHotkeyService(globalSettings, new VenueOS.Plugin.Hotkeys.DalamudGameKeybindSource(KeyState, DataManager, Log), hotkeyInput); launcherHotkey.Blocked += message => ChatGui.Print($"[VenueOS] Launcher hotkey ignored. {message} You can change it in Settings → Launcher."); settingsScreen = new SettingsScreen(venues, modules, diagnostics, globalSettings, switchCoordinator, changelogScreen, new LauncherHotkeyEditor(launcherHotkey, globalSettings, hotkeyInput)); windowManager = new VenueOS.Plugin.Shell.ModuleWindowManager(diagnostics, shell, settingsScreen, RequestOpenAndFocusTablet, globalSettings); this.switchCoordinator = switchCoordinator;
        // Live QA follow-up: seeds the main tablet's own Collapse/Expand tracked entry (reserved-key reuse of the
        // same state machine every module's detached window uses — see Shell.ModuleWindowManager's own doc
        // comment). Never opens/shows anything by itself; `open` below remains the sole gate on visibility.
        windowManager.EnsureTabletTracked();
        modules.ModuleFailed += (message, exception) => { diagnostics.RecordFailure(exception is null ? message : $"{message} {exception.Message}"); notifications.Push(exception is null ? message : $"{message} {exception.Message}", ToastLevel.Error); }; venues.ConfigurationRecovered += warning => notifications.Push(warning, ToastLevel.Warning);
        // Applies the operator's own persisted Settings → Modules toggle over each module's code-level default —
        // a module with no override here has never been explicitly toggled, so it keeps whatever its own IsEnabled
        // initializer already set (this is also how an unfinished module can ship disabled-by-default without ever
        // touching an operator's prior explicit choice to enable it). Must run before InitializeAsync so a disabled
        // override actually skips that module's init (ModuleHost.IsolateAsync checks IsEnabled).
        foreach (var module in modules.Modules)
            if (globalSettings.GetModuleEnabledOverride(module.Descriptor.Id) is { } enabledOverride)
                module.IsEnabled = enabledOverride;
        modules.InitializeAsync().GetAwaiter().GetResult(); venues.InitializeAsync().GetAwaiter().GetResult(); PluginInterface.UiBuilder.Draw += Draw; Framework.Update += Update;
        CommandManager.AddHandler(CommandName, new CommandInfo(OnVenueOsCommand) { HelpMessage = "Open the VenueOS tablet. 'macro \"Name\"' launches a macro; 'launcher' toggles the module launcher.", ShowInHelp = true });
    }
    public void Dispose() { CommandManager.RemoveHandler(CommandName); PluginInterface.UiBuilder.Draw -= Draw; Framework.Update -= Update; ChatGui.ChatMessage -= OnPartyFinderChatMessage; giveawaysRollChatAdapter.Unsubscribe(ChatGui); windowManager.PersistAllOpenGeometry(); windowManager.PersistTabletGeometry(); modules.DisposeAsync().AsTask().GetAwaiter().GetResult(); partyFinderAutomation.Dispose(); shoutRunnerAutomation.Dispose(); nativeTravel.CancelActive("plugin unloading"); nativeTravelPort.Dispose(); bingoPayoutAutomation.Dispose(); blockLettersGlyphFont.Dispose(); venueDatabase.Dispose(); ECommonsMain.Dispose(); }

    /// <summary>Named (not an inline lambda) specifically so <see cref="Dispose"/> can unsubscribe it from Dalamud's
    /// shared <see cref="IChatGui"/> with the exact same delegate reference — see <c>partyFinderServiceRef</c>'s
    /// field doc comment for the leak this closes.</summary>
    private void OnPartyFinderChatMessage(IHandleableChatMessage message) => partyFinderServiceRef.HandleChatText(message.Message.TextValue);
    /// <summary>Extends `/venueos` with `/venueos macro "Macro Name"` (MACRO spec §11/§43) and `/venueos launcher`
    /// (Module Launcher & Window Management pass), both of which must work with the tablet open or closed — true
    /// here since this handler is the same <c>ICommandManager</c> handler <c>/venueos</c> always used, entirely
    /// independent of whether the tablet UI is currently drawn. Any other/blank argument preserves the pre-existing
    /// behavior (open/focus the tablet) rather than silently doing nothing, so this extension can never regress the
    /// plain `/venueos` case.</summary>
    private void OnVenueOsCommand(string command, string args)
    {
        var trimmed = (args ?? "").Trim();
        if (trimmed.Length > 0)
        {
            var macroMatch = VenueOsMacroCommandPattern.Match(trimmed);
            if (macroMatch.Success) { HandleVenueOsMacroCommand(macroMatch.Groups[1].Value); return; }
            if (trimmed.Equals("launcher", StringComparison.OrdinalIgnoreCase)) { ToggleLauncher(); return; }
        }
        RequestOpenAndFocusTablet();
    }

    /// <summary>`/venueos launcher` toggles <see cref="LauncherSettings.Enabled"/>. When turning it on, also applies
    /// the same offscreen-safe default-position fallback "Reset Launcher Position" uses if the stored position looks
    /// invalid (<see cref="LauncherLayout.LooksOffscreen"/>) — this command runs outside an ImGui frame, so it can't
    /// query <c>ImGui.GetMainViewport()</c> the way the in-frame Reset button does; it falls back to
    /// <see cref="LauncherSettings"/>'s own record defaults instead, which is exactly what "sensible defaults" means
    /// with no viewport to measure from. A launcher that is enabled but hidden by its hotkey is shown instead of being
    /// disabled: this command is the documented way to get a missing launcher back.</summary>
    private void ToggleLauncher()
    {
        if (launcherHotkey.IsLauncherHidden) { launcherHotkey.ShowLauncher(); return; }
        var launcher = globalSettings.Launcher;
        var updated = launcher with { Enabled = !launcher.Enabled };
        if (updated.Enabled && LauncherLayout.LooksOffscreen(updated.PositionX, updated.PositionY))
        {
            var defaults = new LauncherSettings();
            updated = updated with { PositionX = defaults.PositionX, PositionY = defaults.PositionY, Width = defaults.Width, Height = defaults.Height };
        }
        globalSettings.SetLauncher(updated);
    }

    private static readonly System.Text.RegularExpressions.Regex VenueOsMacroCommandPattern = new(
        "^macro\\s+\"([^\"]+)\"\\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>MACRO spec §11: if the Macro module is disabled, this must not run it silently — it returns an
    /// understandable chat message instead, matching the general "the operational UI must never fail silently"
    /// requirement (NEW_MODULE_GUIDE.md §36) extended to a chat-invoked command.</summary>
    private void HandleVenueOsMacroCommand(string macroName)
    {
        if (!macroModule.IsEnabled) { ChatGui.Print("[VenueOS] The Macro module is disabled — enable it in Settings → Modules → Macro to use /venueos macro."); return; }
        var result = macroService.LaunchByName(macroName);
        if (!result.Success) ChatGui.Print($"[VenueOS] {result.Error}");
    }
    /// <summary>Opens the main tablet if it's closed and focuses it either way — the same behavior `/venueos`
    /// provides, reused by a detached module window's Settings gear so it never opens a second tablet.</summary>
    private void RequestOpenAndFocusTablet() { open = true; focusRequested = true; }
    private void Update(IFramework framework) { presence.Tick(attendance.Policy, ObjectTable.LocalPlayer?.Position); scheduler.Tick(); chat.TickAsync().GetAwaiter().GetResult(); greetingCoordinator.Tick(); modules.Tick(DateTimeOffset.UtcNow); }

    /// <summary>Donor parity (<c>VenueTrackerService.OnFirstVisitTonightDetected</c>'s local-player check): the
    /// operator's own character is still tracked/counted like any other guest, but is excluded from Auto Greet so
    /// the operator never gets tell'd by their own venue.</summary>
    private static bool IsLocalPlayer(GuestIdentity guest)
    {
        var local = ObjectTable.LocalPlayer;
        if (local is null) return false;
        var localWorld = local.HomeWorld.ValueNullable?.Name.ExtractText().Trim() ?? local.CurrentWorld.ValueNullable?.Name.ExtractText().Trim();
        return string.Equals(local.Name.TextValue?.Trim(), guest.Name, StringComparison.OrdinalIgnoreCase) && string.Equals(localWorld, guest.HomeWorld, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Donor: <c>Plugin.ExecuteChatCommand</c> — the actual game-chat transport backing every AGV message
    /// (Greeter Lines 1-4, VIP recognition, VIP public /shout or /yell), wired as <see cref="ChatCommandService"/>'s
    /// <c>execute</c> delegate. <b>Do not replace this with <c>ICommandManager.ProcessCommand</c>.</b> The donor
    /// (<c>venuestatusandgreet</c>) proved live in FFXIV that <c>ProcessCommand</c> can appear to succeed internally
    /// (no exception, a `true`-ish return) while never actually submitting a message-sending command like
    /// <c>/tell</c>/<c>/shout</c>/<c>/yell</c> to the game server — <c>ProcessCommand</c> is reserved for genuinely
    /// client-local commands only (this plugin's own <c>/target</c>, in <see cref="TryTargetVisitor"/>). The donor's
    /// fix, reproduced here exactly: prefer <see cref="Chat.ExecuteCommand"/> (ECommons — "executes command as if it
    /// was typed in the chat box"), and if that throws, fall back to calling the game's own
    /// <see cref="RaptureShellModule.ExecuteCommandInner"/> directly. Only a genuine failure of both paths returns
    /// false, which aborts the in-flight greeting/announcement rather than marking it complete.</summary>
    private unsafe bool ExecuteChatCommand(string command)
    {
        var text = command.Trim();
        if (string.IsNullOrWhiteSpace(text)) return false;

        try { Chat.ExecuteCommand(text); return true; }
        catch (Exception ex) { Log.Debug(ex, $"ECommons chat execution failed for command: {text}"); }

        try
        {
            var uiModule = UIModule.Instance();
            var shellModule = RaptureShellModule.Instance();
            if (uiModule is null || shellModule is null) { Log.Warning($"RaptureShellModule unavailable; command not sent: {text}"); return false; }
            var utf8 = Utf8String.FromString(text);
            if (utf8 is null) { Log.Warning($"Could not allocate Utf8String for command: {text}"); return false; }
            try { shellModule->ExecuteCommandInner(utf8, uiModule); return true; }
            finally { utf8->Dtor(); IMemorySpace.Free(utf8); }
        }
        catch (Exception ex) { Log.Warning(ex, $"RaptureShellModule command execution failed: {text}"); return false; }
    }

    /// <summary>Donor: <c>Plugin.TryTargetVisitor</c> — targets the live game object if the visitor is still nearby,
    /// otherwise falls back to the client-side <c>/target</c> command (never sent to the server, so it doesn't need
    /// to go through the rate-limited <see cref="ChatCommandService"/> queue).</summary>
    private static void TryTargetVisitor(GuestIdentity guest)
    {
        var live = ObjectTable.OfType<IPlayerCharacter>().FirstOrDefault(player =>
            string.Equals(player.Name.TextValue, guest.Name, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(player.HomeWorld.ValueNullable?.Name.ExtractText() ?? player.CurrentWorld.ValueNullable?.Name.ExtractText(), guest.HomeWorld, StringComparison.OrdinalIgnoreCase));
        if (live is not null) { TargetManager.Target = live; return; }
        var safeName = guest.Name.Replace("\"", "'", StringComparison.Ordinal);
        var safeWorld = guest.HomeWorld.Replace("\"", "'", StringComparison.Ordinal);
        CommandManager.ProcessCommand($"/target \"{safeName}@{safeWorld}\"");
    }
    private void Draw()
    {
        var venueTheme = venues.Current.Theme;

        // 0.3.0 character-session presentation gate (SessionPresentationGateService): nothing VenueOS-generated
        // should normally render while genuinely logged out (title screen, character select), with the one
        // deliberate exception of an already-active ShoutRunner operation's own UI during a temporary world/DC
        // travel transition — see SessionPresentationGateService's doc comment for the full policy and the proof
        // that the exception can't leak UI at startup or persist indefinitely after a genuine logout. This is a
        // presentation-only gate: no service/config/lifecycle call below this point depends on it.
        var canRenderGeneral = sessionGate.CanRenderGeneralUi;
        var canRenderShoutRunner = sessionGate.CanRenderShoutRunnerUi(shoutRunnerServiceRef.IsActive);

        // Detached module windows are independent ImGui windows and must keep rendering even while the main
        // tablet is closed — closing the tablet is a UI action on the tablet only, not on any module. The gate
        // predicate lets ShoutRunner's own detached window (if the operator has it popped out) keep rendering
        // through its travel exception while every other detached module stays suppressed.
        windowManager.DrawAll(venueTheme, modules.Modules, moduleId => moduleId == VenueOS.Modules.Operations.ShoutRunner.ShoutRunnerService.ModuleId ? canRenderShoutRunner : canRenderGeneral);
        // Module Launcher: an always-available hotbar, independent of the main tablet — drawn through the exact
        // same central session-presentation gate every other VenueOS window uses (no ShoutRunner-style exception;
        // the launcher itself has no "active operation" to preserve visibility for). This is the documented future
        // Global UI Login Gate attachment point — no new gate is built here.
        launcherHotkey.Tick(canRenderGeneral);
        if (canRenderGeneral && launcherHotkey.IsLauncherVisible) ModuleLauncherWindow.Draw(venueTheme, modules, globalSettings, windowManager);
        // Bingo's two auxiliary windows (Called Numbers, Player Cards) are a second tier of detached window below
        // even that — they must survive not just the tablet closing, but the main Bingo screen itself being
        // closed/hidden or navigated away from (live-QA product requirement: the host wants to free screen space
        // by closing the main Bingo window while continuing to call numbers from Called Numbers alone). Gated on
        // bingoModule.IsEnabled AND the session gate — no ShoutRunner-style exception applies to these.
        if (canRenderGeneral && bingoModule.IsEnabled) { bingoCalledNumbersWindow.Draw(venueTheme); bingoPlayerCardViewerWindow.Draw(venueTheme); bingoCallAlertWindow.Draw(venueTheme); }
        if (canRenderGeneral && giveawaysModule.IsEnabled) giveawaysPanel.TrackerWindow.Draw(venueTheme, giveawaysPanel);
        // Faux Macro hotbars are HUD overlays, not detached module windows (MACRO spec §24/§37) — they render
        // regardless of the main tablet's open/closed state, gated on the module being enabled AND the session
        // gate. This is the exact defect the 0.3.0 pass fixes: a persisted hotbar could previously appear over the
        // FFXIV title/intro screen before character login.
        if (canRenderGeneral && macroModule.IsEnabled) macroHotbarRenderer.DrawAll();
        if (!open) return;
        // The main tablet itself: suppressed while genuinely logged out UNLESS the operator currently has it on
        // the ShoutRunner screen during an active operation's travel exception — never for Home/Settings/any other
        // module, so the exception can't leak unrelated VenueOS content through it.
        if (!canRenderGeneral && !(canRenderShoutRunner && shell.SelectedModuleId == VenueOS.Modules.Operations.ShoutRunner.ShoutRunnerService.ModuleId)) return;

        // Live QA follow-up: Collapse/Expand for the main tablet itself, reusing the exact same "force geometry once
        // on the transition frame, force the compact size while collapsed, skip content while collapsed" technique
        // Shell.ModuleWindowManager.DrawWindow already uses for every detached module window — see that class's
        // "Main tablet Collapse/Expand" region for the reserved-key state machine backing this. This is a new,
        // additional axis layered on top of the tablet's own pre-existing open/focusRequested gate above; it never
        // reads or writes those fields, and never calls anything on ModuleHost/IVenueModule/VenueProfileService/any
        // per-module service.
        var tabletState = windowManager.TabletState;
        var forceTabletGeometry = windowManager.ConsumeTabletForcedGeometryFrame();
        var tabletSnapshot = windowManager.GetTabletSnapshot();

        UiKit.PushWindowTheme(venueTheme);
        var tabletFlags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoCollapse;
        if (tabletState == VenueOS.Core.ModulePresentationState.Collapsed)
        {
            tabletFlags |= ImGuiWindowFlags.NoResize;
            if (forceTabletGeometry && tabletSnapshot is not null) ImGui.SetNextWindowPos(new System.Numerics.Vector2(tabletSnapshot.PosX, tabletSnapshot.PosY), ImGuiCond.Always);
            ImGui.SetNextWindowSize(new System.Numerics.Vector2(VenueOS.Plugin.Shell.ModuleWindowManager.TabletCollapsedWidth, VenueOS.Plugin.Shell.ModuleWindowManager.TabletCollapsedHeight), ImGuiCond.Always);
        }
        else
        {
            ImGui.SetNextWindowSizeConstraints(new System.Numerics.Vector2(900, 560), new System.Numerics.Vector2(float.MaxValue, float.MaxValue));
            if (forceTabletGeometry && tabletSnapshot is not null)
            {
                ImGui.SetNextWindowPos(new System.Numerics.Vector2(tabletSnapshot.PosX, tabletSnapshot.PosY), ImGuiCond.Always);
                ImGui.SetNextWindowSize(new System.Numerics.Vector2(tabletSnapshot.Width, tabletSnapshot.Height), ImGuiCond.Always);
            }
            else
            {
                ImGui.SetNextWindowSize(new System.Numerics.Vector2(980, 650), ImGuiCond.FirstUseEver);
            }
        }
        if (focusRequested) { ImGui.SetNextWindowFocus(); focusRequested = false; }
        // A stable "###" id keeps this ImGui window's identity (and therefore its remembered position/size)
        // constant across venue switches even though the visible label — irrelevant with NoTitleBar, but still
        // the string ImGui uses internally — changes with the active venue's name.
        if (!ImGui.Begin($"{shell.Header}###venueos-main-tablet", tabletFlags)) { ImGui.End(); UiKit.PopWindowTheme(); return; }

        var tabletPos = ImGui.GetWindowPos();
        windowManager.ReportTabletPosition(tabletPos.X, tabletPos.Y); // updated every frame regardless of state

        if (tabletState == VenueOS.Core.ModulePresentationState.Collapsed)
        {
            // Collapsed: header only (the same shared chrome every detached module window's own Collapsed state
            // uses), no tablet content, no venue frame — deliberately no Minimize (the tablet has its own
            // pre-existing Close, reused as-is via requestClose below; symmetry with modules' Minimize was
            // explicitly not wanted here per live QA).
            Shell.ModuleWindowHeader.Draw(venueTheme, "home", "VenueOS", "venueos-tablet",
                onSettings: () => { }, // unreachable while collapsed (ModuleWindowHeader skips the Settings button when collapsed) — harmless no-op
                onClose: () => open = false,
                collapsed: true,
                onToggleCollapse: () => windowManager.ExpandTablet());
        }
        else
        {
            if (venueTheme.Branding.ShowVenueFrame) UiKit.DrawVenueFrame(venueTheme);

            TabletHeader.Draw(venueTheme, venues, shell, () => open = false, switchCoordinator, onCollapse: () => windowManager.CollapseTablet());
            ImGui.Spacing();

            var tabletSize = ImGui.GetWindowSize();
            windowManager.ReportTabletExpandedSize(tabletSize.X, tabletSize.Y); // only while Expanded

            var footerReserve = venueTheme.Branding.ShowVenueOsBranding ? 22f : 0f;
            ImGui.BeginChild("content", new System.Numerics.Vector2(0, -footerReserve), false);
            if (shell.IsSettingsSelected) AppFrame.Draw(venueTheme, "gear", "Settings", "Venue management, theming and diagnostics.", () => settingsScreen.Draw(venueTheme));
            else if (shell.IsManualSelected) AppFrame.Draw(venueTheme, "book", "User Manual", "The complete VenueOS user manual, bundled offline with this release.", () => manualScreen.Draw(venueTheme));
            else if (shell.IsHome) HomeScreen.Draw(venueTheme, modules, shell, diagnostics, globalSettings, windowManager, dashboard.Draw);
            else
            {
                var selected = modules.Modules.SingleOrDefault(x => x.Descriptor.Id == shell.SelectedModuleId);
                if (selected is not null && selected.IsEnabled) AppFrame.DrawModule(venueTheme, selected, windowManager, diagnostics); else shell.SelectHome();
            }
            ImGui.EndChild();

            if (venueTheme.Branding.ShowVenueOsBranding) UiKit.DrawChassisBrand(venueTheme);
        }

        ImGui.End(); UiKit.PopWindowTheme();
    }
}

internal sealed class DalamudObjectSnapshotProvider(IObjectTable objects, IClientState clientState) : IObjectSnapshotProvider
{
    public IReadOnlyList<PlayerSnapshot> Snapshot() => objects.OfType<IPlayerCharacter>().Select(player => new PlayerSnapshot(player.Name.TextValue, player.HomeWorld.ValueNullable?.Name.ExtractText() ?? player.CurrentWorld.ValueNullable?.Name.ExtractText() ?? "Unknown", player.GameObjectId, clientState.TerritoryType, player.Position)).ToArray();
}

/// <summary>Backs the 0.3.0 character-session presentation gate (<see cref="VenueOS.Services.SessionPresentationGateService"/>).
/// Deliberately just <see cref="IClientState.IsLoggedIn"/> — the same property this codebase already uses
/// elsewhere for this exact distinction (<c>ShoutRunnerAutomationService</c>'s <c>GameState.IsLoggedIn</c>) —
/// never <c>ObjectTable.LocalPlayer is null</c>, which is also transiently true for one ordinary frame during a
/// zone transition while genuinely still logged in.</summary>
internal sealed class DalamudSessionStateProvider(IClientState clientState) : VenueOS.Services.ISessionStateProvider
{
    public bool IsLoggedIn => clientState.IsLoggedIn;
}

/// <summary>Production <see cref="IFrameworkDispatcher"/> backed by Dalamud's real <see cref="IFramework.RunOnFrameworkThread(Action)"/>
/// — the established mechanism this codebase already uses for marshaling unsafe/addon/target-table touches onto
/// the game's main/framework thread (see <c>ShoutRunnerAutomationService</c>'s own hand-rolled equivalent of this
/// exact TaskCompletionSource-plus-cancellation-registration pattern). Wired up for
/// <c>VenueOS.Plugin.Bingo.BingoPayoutAutomationService</c> (BINGO_PAYOUT_MAIN_THREAD_HOTFIX.md) so its async
/// payout-attempt flow never touches Dalamud game-state APIs from whatever arbitrary thread-pool thread an awaited
/// network call happened to resume on. <see cref="VenueOS.Services.InlineFrameworkDispatcher"/> remains the
/// Dalamud-free fake used by anything under test — this class is the only real implementation and, like every
/// other Dalamud-touching adapter in this file, is never itself unit-tested (NEW_MODULE_GUIDE.md §30).</summary>
internal sealed class DalamudFrameworkDispatcher(IFramework framework) : IFrameworkDispatcher
{
    public async Task<T> InvokeAsync<T>(Func<T> action, CancellationToken cancellationToken)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var reg = cancellationToken.Register(() => tcs.TrySetCanceled(cancellationToken));
        _ = framework.RunOnFrameworkThread(() =>
        {
            try { tcs.TrySetResult(action()); }
            catch (Exception ex) { tcs.TrySetException(ex); }
        });
        return await tcs.Task.ConfigureAwait(false);
    }
}

/// <summary>Backs VIP's "Use Current Target" autofill via Dalamud's supported <see cref="ITargetManager"/> — never
/// unsafe/manual memory access, matching the module-development guide's requirement.</summary>
internal sealed class DalamudTargetedPlayerProvider(ITargetManager targetManager) : ITargetedPlayerProvider
{
    public TargetedPlayerLookup GetTargetedPlayer()
    {
        if (targetManager.Target is null) return TargetedPlayerLookup.Failed("No target selected.");
        if (targetManager.Target is not IPlayerCharacter player) return TargetedPlayerLookup.Failed("Target is not a player character.");
        var name = player.Name.TextValue?.Trim();
        if (string.IsNullOrWhiteSpace(name)) return TargetedPlayerLookup.Failed("Target's name is not currently available.");
        var world = player.HomeWorld.ValueNullable?.Name.ExtractText().Trim() ?? player.CurrentWorld.ValueNullable?.Name.ExtractText().Trim();
        if (string.IsNullOrWhiteSpace(world)) return TargetedPlayerLookup.Failed("Target's home world is not currently available.");
        return TargetedPlayerLookup.Found(name, world);
    }
}

/// <summary>Donor: <c>VenueAddressService</c>, ported directly — DC/Server/District come from safe, documented
/// Dalamud APIs (<see cref="IPlayerState"/>/<see cref="IClientState"/>/<see cref="IDataManager"/>'s Excel sheets);
/// Ward/Plot/Subdivision require FFXIVClientStructs' <c>HousingManager</c> singleton, which has no safe-API
/// equivalent as of this Dalamud SDK version. This is the donor's own already-working implementation, unmodified
/// in behavior, wrapped in the same defensive try/catch — not new unsafe code written for this pass. It was not
/// possible to verify this against a live game session in this environment; see the reconstruction notes.</summary>
internal sealed class DalamudVenueAddressProvider(IClientState clientState, IPlayerState playerState, IDataManager dataManager, IPluginLog log) : IVenueAddressProvider
{
    private readonly Dictionary<uint, string> districtNameCache = [];

    public bool TryGetCurrentAddress(out VenueAddressSnapshot snapshot)
    {
        snapshot = new VenueAddressSnapshot("", "", "", null, null, false);
        var world = playerState.CurrentWorld.ValueNullable;
        if (!world.HasValue) return false;

        var server = Clean(world.Value.Name.ExtractText());
        var dc = Clean(world.Value.DataCenter.ValueNullable?.Name.ExtractText());
        if (string.IsNullOrWhiteSpace(server) || string.IsNullOrWhiteSpace(dc)) return false;

        var territoryId = clientState.TerritoryType;
        var districtTerritoryId = territoryId;
        int? ward = null; int? plot = null; var subdivision = false;

        try
        {
            unsafe
            {
                var housingManager = FFXIVClientStructs.FFXIV.Client.Game.HousingManager.Instance();
                if (housingManager is not null && housingManager->IsInside())
                {
                    var original = FFXIVClientStructs.FFXIV.Client.Game.HousingManager.GetOriginalHouseTerritoryTypeId();
                    if (original > 0 && original <= ushort.MaxValue) districtTerritoryId = (ushort)original;
                    var wardRaw = housingManager->GetCurrentWard(); if (wardRaw >= 0) ward = wardRaw + 1;
                    var plotRaw = housingManager->GetCurrentPlot(); if (plotRaw >= 0) plot = plotRaw + 1;
                    subdivision = housingManager->GetCurrentDivision() == 1;
                }
            }
        }
        catch (Exception ex) { log.Debug(ex, "Housing manager lookup failed while auto-detecting venue address."); }

        var district = ResolveDistrictName(districtTerritoryId);
        if (string.IsNullOrWhiteSpace(district)) district = ResolveDistrictName(territoryId);

        snapshot = new VenueAddressSnapshot(dc, server, string.IsNullOrWhiteSpace(district) ? "Unknown District" : district, ward, plot, subdivision);
        return true;
    }

    private string ResolveDistrictName(uint territoryTypeId)
    {
        if (territoryTypeId == 0) return string.Empty;
        if (districtNameCache.TryGetValue(territoryTypeId, out var cached)) return cached;
        var row = dataManager.GetExcelSheet<Lumina.Excel.Sheets.TerritoryType>()?.GetRow(territoryTypeId);
        if (!row.HasValue) return string.Empty;
        var placeName = Clean(row.Value.PlaceName.ValueNullable?.Name.ExtractText());
        if (string.IsNullOrWhiteSpace(placeName)) placeName = Clean(row.Value.PlaceNameZone.ValueNullable?.Name.ExtractText());
        if (string.IsNullOrWhiteSpace(placeName)) placeName = Clean(row.Value.PlaceNameRegion.ValueNullable?.Name.ExtractText());
        districtNameCache[territoryTypeId] = placeName;
        return placeName;
    }

    private static string Clean(string? text) => string.IsNullOrWhiteSpace(text) ? string.Empty : text.Trim();
}

public sealed class VenueOsPluginConfiguration : Dalamud.Configuration.IPluginConfiguration { public int Version { get; set; } = 1; public VenueStoreSnapshot? State { get; set; } public GlobalSettings? Global { get; set; } }

/// <summary>Both <see cref="DalamudVenueStore"/> and <see cref="DalamudGlobalSettingsStore"/> persist through the
/// same underlying Dalamud plugin-config file (<see cref="VenueOsPluginConfiguration"/>'s <c>State</c> and
/// <c>Global</c> properties respectively). They previously each called <c>pluginInterface.GetPluginConfig()</c>
/// independently and cached their own separate deserialized object. If <see cref="IDalamudPluginInterface.GetPluginConfig"/>
/// does not return the exact same cached instance on every call (deserializing fresh from the on-disk JSON each
/// time), those two independently-cached objects could drift: whichever store's <c>Write</c> ran second would
/// re-serialize its own stale copy — including whatever the OTHER store's property held at THAT store's own
/// construction time — silently discarding any edits the other store had already durably saved. Loading the config
/// exactly once, here, and handing the SAME instance to both stores removes that risk entirely: a write through
/// either store always includes the other's latest in-memory value, because they are the same object.</summary>
internal sealed class DalamudVenueStore(IDalamudPluginInterface pluginInterface, VenueOsPluginConfiguration config) : IVenueStore
{
    public VenueStoreSnapshot Read() => InMemoryVenueStore.DeepCopy(config.State ?? VenueProfileService.CreateInitialSnapshot());
    public void Write(VenueStoreSnapshot snapshot) { config.State = InMemoryVenueStore.DeepCopy(snapshot); pluginInterface.SavePluginConfig(config); }
}

/// <summary>Backs <see cref="GlobalSettingsService"/> with the same Dalamud plugin-config object venue data uses —
/// a distinct property on it (<see cref="VenueOsPluginConfiguration.Global"/>), not folded into <c>State</c>, so a
/// global preference is structurally incapable of being read/written per-venue by mistake. See
/// <see cref="DalamudVenueStore"/>'s doc comment for why this must share the exact same <paramref name="config"/>
/// instance as that store, not its own independently-loaded copy.</summary>
internal sealed class DalamudGlobalSettingsStore(IDalamudPluginInterface pluginInterface, VenueOsPluginConfiguration config) : IGlobalSettingsStore
{
    public GlobalSettings Read() => config.Global ?? new GlobalSettings();
    public void Write(GlobalSettings settings) { config.Global = settings; pluginInterface.SavePluginConfig(config); }
}
