using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading.Tasks;
using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Input;
using Blish_HUD.Modules;
using Blish_HUD.Modules.Managers;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using WizardsVaultTLDR.Models;
using WizardsVaultTLDR.Services;
using WizardsVaultTLDR.UI;

namespace WizardsVaultTLDR {

    [Export(typeof(Blish_HUD.Modules.Module))]
    public class WizardsVaultTLDRModule : Blish_HUD.Modules.Module {

        private static readonly Logger Logger = Logger.GetLogger<WizardsVaultTLDRModule>();

        private static readonly TimeSpan RefreshInterval  = TimeSpan.FromMinutes(5);
        // Give the game server a moment to update the account after a map load.
        private static readonly TimeSpan MapChangeDelay   = TimeSpan.FromSeconds(4);

        internal SettingsManager    SettingsManager    => ModuleParameters.SettingsManager;
        internal ContentsManager    ContentsManager    => ModuleParameters.ContentsManager;
        internal DirectoriesManager DirectoriesManager => ModuleParameters.DirectoriesManager;
        internal Gw2ApiManager      Gw2ApiManager      => ModuleParameters.Gw2ApiManager;

        private SettingEntry<bool>        _hideClaimed;
        private SettingEntry<VaultPeriod> _defaultTab;
        private SettingEntry<bool>        _notify;
        private SettingEntry<KeyBinding>  _toggleKey;
        private SettingEntry<bool>        _showPve;
        private SettingEntry<bool>        _showPvp;
        private SettingEntry<bool>        _showWvw;
        private SettingEntry<bool>        _showTracker;
        private SettingEntry<bool>        _showCornerIcon;
        private SettingEntry<Point>       _trackerPosition;
        private MiniTrackerControl        _tracker;

        private Texture2D        _icon;
        private Texture2D        _iconHover;
        private CornerIcon       _cornerIcon;
        private VaultGuideWindow _window;
        private Integrations.HomeTabIntegration _homeTab;

        private WikiGuideService _wiki;
        private VaultApiService  _vault;

        private double    _msSinceRefresh;
        private DateTime? _mapRefreshDue;
        private DateTime  _nextResetUtc;

        [ImportingConstructor]
        public WizardsVaultTLDRModule([Import("ModuleParameters")] ModuleParameters moduleParameters) : base(moduleParameters) { }

        protected override void DefineSettings(SettingCollection settings) {
            _hideClaimed = settings.DefineSetting("HideClaimed", false,
                () => "Hide claimed objectives",
                () => "Hide objectives that have already been claimed in the Wizard's Vault.");
            _defaultTab = settings.DefineSetting("SelectedTab", VaultPeriod.Daily,
                () => "Selected tab",
                () => "The Wizard's Vault tab shown when the window opens.");
            _notify = settings.DefineSetting("NotifyClaimable", true,
                () => "Notify when claimable",
                () => "Show an on-screen alert when an objective or meta chest becomes ready to claim.");
            _toggleKey = settings.DefineSetting("ToggleWindowKey", new KeyBinding(Keys.None),
                () => "Toggle window",
                () => "Key binding that opens or closes the Wizard's Vault TLDR window.");
            _showPve = settings.DefineSetting("ShowPvE", true, () => "Show PvE objectives", () => "List objectives of the PvE track.");
            _showPvp = settings.DefineSetting("ShowPvP", true, () => "Show PvP objectives", () => "List objectives of the PvP track.");
            _showWvw = settings.DefineSetting("ShowWvW", true, () => "Show WvW objectives", () => "List objectives of the WvW track.");
            _showTracker = settings.DefineSetting("ShowMiniTracker", true,
                () => "Show mini tracker",
                () => "Small on-screen readout of daily / weekly progress. Drag it to move it; click it to open the window.");

            _showCornerIcon = settings.DefineSetting("ShowCornerIcon", true,
                () => "Show corner icon",
                () => "Show the Wizard's Vault TLDR icon at the top left of the screen. Without it, open the window with the key binding or the mini tracker.");

            // Not shown in the settings panel.
            var internalSettings = settings.AddSubCollection("Internal");
            _trackerPosition = internalSettings.DefineSetting("MiniTrackerPosition", new Point(260, 120));
        }

        private bool IsTrackShown(VaultObjective objective) {
            switch ((objective.Track ?? "").ToLowerInvariant()) {
                case "pvp": return _showPvp.Value;
                case "wvw": return _showWvw.Value;
                default:    return _showPve.Value;
            }
        }

        private void OnTrackFilterChanged(object sender, ValueChangedEventArgs<bool> e) => _window?.MarkDirty();

        private void OnToggleKeyActivated(object sender, EventArgs e) => _window?.ToggleWindow();

        private void OnShowCornerIconChanged(object sender, ValueChangedEventArgs<bool> e) {
            if (_cornerIcon != null) _cornerIcon.Visible = e.NewValue;
        }

        protected override Task LoadAsync() {
            string dataDir = DirectoriesManager.GetFullDirectoryPath("wizardsvaulttldr");
            string version = typeof(WizardsVaultTLDRModule).Assembly.GetName().Version.ToString(3);

            _wiki  = new WikiGuideService(dataDir, version);
            _vault = new VaultApiService(Gw2ApiManager, dataDir, version);

            _icon      = ContentsManager.GetTexture("icon.png");
            _iconHover = ContentsManager.GetTexture("icon-hover.png");

            return Task.CompletedTask;
        }

        protected override void OnModuleLoaded(EventArgs e) {
            _window = new VaultGuideWindow(_vault, _wiki, _hideClaimed, _defaultTab) {
                ObjectiveFilter = IsTrackShown
            };

            _cornerIcon = new CornerIcon(_icon, _iconHover, "Wizard's Vault TLDR") {
                Priority = 1847293610 // stable, arbitrary slot among other modules' icons
            };
            _cornerIcon.Click += (s, args) => _window.ToggleWindow();

            _cornerIcon.Visible = _showCornerIcon.Value;
            _showCornerIcon.SettingChanged += OnShowCornerIconChanged;
            foreach (var setting in new[] { _showPve, _showPvp, _showWvw }) setting.SettingChanged += OnTrackFilterChanged;

            GameService.Gw2Mumble.CurrentMap.MapChanged += OnMapChanged;
            GameService.Overlay.UserLocale.SettingChanged += OnLocaleChanged;
            _vault.BecameClaimable += OnBecameClaimable;

            _tracker = new MiniTrackerControl(_vault, _trackerPosition) { Visible = false }; // shown by Update
            _tracker.Activated += (s, args) => _window.ToggleWindow();
            _toggleKey.Value.Enabled    = true;
            _toggleKey.Value.Activated += OnToggleKeyActivated;
            _nextResetUtc = NextResetUtc();

            try {
                _homeTab = new Integrations.HomeTabIntegration(
                    _vault, _hideClaimed, new[] { _showPve, _showPvp, _showWvw }, IsTrackShown,
                    () => _window?.ToggleWindow());
            } catch (Exception ex) {
                Logger.Warn(ex, "Could not initialize the optional Home Tab block.");
            }

            // Neither download blocks module loading.
            _ = _wiki.LoadAsync();
            _ = _vault.RefreshAsync();

            base.OnModuleLoaded(e);
        }

        private void OnMapChanged(object sender, ValueEventArgs<int> e) {
            // A map load is what makes the API serve post-reset objectives, so refresh shortly after.
            _mapRefreshDue = DateTime.UtcNow + MapChangeDelay;
            _window?.MarkDirty(); // re-sort tips for the new map right away
        }

        private void OnLocaleChanged(object sender, ValueChangedEventArgs<Gw2Sharp.WebApi.Locale> e) {
            _ = _vault.RefreshAsync(); // re-fetches objective titles in the new language
        }

        private void OnBecameClaimable(object sender, IReadOnlyList<string> messages) {
            if (!_notify.Value) return;
            // One alert per item, but don't flood the screen.
            if (messages.Count <= 3) {
                foreach (string m in messages) ScreenNotification.ShowNotification(m, ScreenNotification.NotificationType.Info);
            } else {
                ScreenNotification.ShowNotification($"Wizard's Vault: {messages.Count} objectives are ready to claim!",
                                                    ScreenNotification.NotificationType.Info);
            }
        }

        private static DateTime NextResetUtc() {
            var daily  = ResetClock.NextResetUtc(VaultPeriod.Daily);
            var weekly = ResetClock.NextResetUtc(VaultPeriod.Weekly);
            return daily < weekly ? daily : weekly;
        }

        protected override void Update(GameTime gameTime) {
            // Screen controls hide on character select, loading screens and the world map.
            if (_tracker != null) {
                _tracker.Visible = _showTracker.Value
                                && GameService.GameIntegration.Gw2Instance.IsInGame
                                && !GameService.Gw2Mumble.UI.IsMapOpen;
            }

            _msSinceRefresh += gameTime.ElapsedGameTime.TotalMilliseconds;

            bool mapRefresh   = _mapRefreshDue != null && DateTime.UtcNow >= _mapRefreshDue.Value;
            bool resetPassed  = DateTime.UtcNow >= _nextResetUtc;
            if (mapRefresh || resetPassed || _msSinceRefresh >= RefreshInterval.TotalMilliseconds) {
                if (resetPassed) _nextResetUtc = NextResetUtc();
                _mapRefreshDue  = null;
                _msSinceRefresh = 0;
                _ = _vault.RefreshAsync();

                if (!_wiki.IsLoading && (_wiki.FetchedUtc == null || DateTime.UtcNow - _wiki.FetchedUtc.Value >= WikiGuideService.CacheTtl)) {
                    _ = _wiki.LoadAsync();
                }
            }
        }

        protected override void Unload() {
            GameService.Gw2Mumble.CurrentMap.MapChanged -= OnMapChanged;
            GameService.Overlay.UserLocale.SettingChanged -= OnLocaleChanged;
            if (_vault != null) _vault.BecameClaimable -= OnBecameClaimable;
            if (_showCornerIcon != null) _showCornerIcon.SettingChanged -= OnShowCornerIconChanged;
            _tracker?.Dispose();
            if (_toggleKey != null) {
                _toggleKey.Value.Activated -= OnToggleKeyActivated;
                _toggleKey.Value.Enabled    = false;
            }
            foreach (var setting in new[] { _showPve, _showPvp, _showWvw }) {
                if (setting != null) setting.SettingChanged -= OnTrackFilterChanged;
            }

            _cornerIcon?.Dispose();
            _window?.Dispose();
            _homeTab?.Dispose();
            _homeTab = null;
            _vault?.Dispose();
            _wiki?.Dispose();
            _icon?.Dispose();
            _iconHover?.Dispose();
        }
    }
}
