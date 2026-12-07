using System;
using System.ComponentModel.Composition;
using System.Threading.Tasks;
using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Modules;
using Blish_HUD.Modules.Managers;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using WizardsVaultGuide.Models;
using WizardsVaultGuide.Services;
using WizardsVaultGuide.UI;

namespace WizardsVaultGuide {

    [Export(typeof(Blish_HUD.Modules.Module))]
    public class WizardsVaultGuideModule : Blish_HUD.Modules.Module {

        private static readonly Logger Logger = Logger.GetLogger<WizardsVaultGuideModule>();

        private static readonly TimeSpan RefreshInterval  = TimeSpan.FromMinutes(5);
        // Give the game server a moment to update the account after a map load.
        private static readonly TimeSpan MapChangeDelay   = TimeSpan.FromSeconds(4);

        internal SettingsManager    SettingsManager    => ModuleParameters.SettingsManager;
        internal ContentsManager    ContentsManager    => ModuleParameters.ContentsManager;
        internal DirectoriesManager DirectoriesManager => ModuleParameters.DirectoriesManager;
        internal Gw2ApiManager      Gw2ApiManager      => ModuleParameters.Gw2ApiManager;

        private SettingEntry<bool>        _hideClaimed;
        private SettingEntry<VaultPeriod> _defaultTab;

        private Texture2D        _icon;
        private Texture2D        _iconHover;
        private Texture2D        _windowBackground;
        private CornerIcon       _cornerIcon;
        private VaultGuideWindow _window;

        private WikiGuideService _wiki;
        private VaultApiService  _vault;

        private double    _msSinceRefresh;
        private DateTime? _mapRefreshDue;

        [ImportingConstructor]
        public WizardsVaultGuideModule([Import("ModuleParameters")] ModuleParameters moduleParameters) : base(moduleParameters) { }

        protected override void DefineSettings(SettingCollection settings) {
            _hideClaimed = settings.DefineSetting("HideClaimed", false,
                () => "Hide claimed objectives",
                () => "Hide objectives that have already been claimed in the Wizard's Vault.");
            _defaultTab = settings.DefineSetting("SelectedTab", VaultPeriod.Daily,
                () => "Selected tab",
                () => "The Wizard's Vault tab shown when the window opens.");
        }

        protected override Task LoadAsync() {
            string dataDir = DirectoriesManager.GetFullDirectoryPath("wizardsvaultguide");
            string version = typeof(WizardsVaultGuideModule).Assembly.GetName().Version.ToString(3);

            _wiki  = new WikiGuideService(dataDir, version);
            _vault = new VaultApiService(Gw2ApiManager, dataDir, version);

            _icon      = ContentsManager.GetTexture("icon.png");
            _iconHover = ContentsManager.GetTexture("icon-hover.png");
            _windowBackground = ContentsManager.GetTexture("window-bg.png");

            return Task.CompletedTask;
        }

        protected override void OnModuleLoaded(EventArgs e) {
            _window = new VaultGuideWindow(_windowBackground, _icon, _vault, _wiki, _hideClaimed, _defaultTab);

            _cornerIcon = new CornerIcon(_icon, _iconHover, "Wizard's Vault Guide") {
                Priority = 1847293610 // stable, arbitrary slot among other modules' icons
            };
            _cornerIcon.Click += (s, args) => _window.ToggleWindow();

            var menu = new ContextMenuStrip();
            menu.AddMenuItem("Refresh Wizard's Vault").Click += (s, args) => _ = _vault.RefreshAsync();
            menu.AddMenuItem("Reload Wiki").Click            += (s, args) => _ = _wiki.LoadAsync(forceRefresh: true);
            _cornerIcon.Menu = menu;

            GameService.Gw2Mumble.CurrentMap.MapChanged += OnMapChanged;
            GameService.Overlay.UserLocale.SettingChanged += OnLocaleChanged;

            // Neither download blocks module loading.
            _ = _wiki.LoadAsync();
            _ = _vault.RefreshAsync();

            base.OnModuleLoaded(e);
        }

        private void OnMapChanged(object sender, ValueEventArgs<int> e) {
            // A map load is what makes the API serve post-reset objectives, so refresh shortly after.
            _mapRefreshDue = DateTime.UtcNow + MapChangeDelay;
        }

        private void OnLocaleChanged(object sender, ValueChangedEventArgs<Gw2Sharp.WebApi.Locale> e) {
            _ = _vault.RefreshAsync(); // re-fetches objective titles in the new language
        }

        protected override void Update(GameTime gameTime) {
            _msSinceRefresh += gameTime.ElapsedGameTime.TotalMilliseconds;

            bool mapRefresh = _mapRefreshDue != null && DateTime.UtcNow >= _mapRefreshDue.Value;
            if (mapRefresh || _msSinceRefresh >= RefreshInterval.TotalMilliseconds) {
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

            _cornerIcon?.Menu?.Dispose();
            _cornerIcon?.Dispose();
            _window?.Dispose();
            _vault?.Dispose();
            _wiki?.Dispose();
            _icon?.Dispose();
            _iconHover?.Dispose();
            _windowBackground?.Dispose();
        }
    }
}
