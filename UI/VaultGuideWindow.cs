using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;
using WizardsVaultGuide.Models;
using WizardsVaultGuide.Services;

namespace WizardsVaultGuide.UI {

    /// <summary>
    /// The main window, built like Blish HUD's own: the game's window texture with Daily / Weekly / Special
    /// as side tabs. Each tab shows a <see cref="VaultTabView"/>.
    /// </summary>
    internal class VaultGuideWindow : TabbedWindow2 {

        // Blish HUD's standard window texture and regions; the window is then sized down and the texture scales with it.
        private const int BackgroundAssetId = 155985;
        private static readonly Rectangle StandardWindowRegion  = new Rectangle(40, 26, 913, 691);
        private static readonly Rectangle StandardContentRegion = new Rectangle(100, 36, 839, 605);
        private static readonly Point     DefaultSize           = new Point(660, 760);

        internal VaultApiService    Vault       { get; }
        internal WikiGuideService   Wiki        { get; }
        internal SettingEntry<bool> HideClaimed { get; }

        // Expanded tip lists survive rebuilds and tab switches.
        internal HashSet<int> Expanded { get; } = new HashSet<int>();

        private readonly SettingEntry<VaultPeriod>    _tab;
        private readonly Dictionary<VaultPeriod, Tab> _tabs = new Dictionary<VaultPeriod, Tab>();

        private volatile bool _dirty = true;

        /// <summary>Which objectives to list besides the hide-claimed toggle (e.g. track filters). Null shows all.</summary>
        public Func<VaultObjective, bool> ObjectiveFilter { get; set; }

        /// <summary>Rebuilds the list on the next update.</summary>
        public void MarkDirty() => _dirty = true;

        public VaultGuideWindow(VaultApiService vault, WikiGuideService wiki,
                                SettingEntry<bool> hideClaimed, SettingEntry<VaultPeriod> tab)
            : base(AsyncTexture2D.FromAssetId(BackgroundAssetId), StandardWindowRegion, StandardContentRegion, DefaultSize) {

            Vault       = vault;
            Wiki        = wiki;
            HideClaimed = hideClaimed;
            _tab        = tab;

            Parent        = GameService.Graphics.SpriteScreen;
            Title         = "Wizard's Vault Guide";
            Emblem        = Theme.EmblemTexture;
            Id            = "WizardsVaultGuide_MainWindow2"; // new id: the old saved size belongs to the old layout
            SavesPosition = true;
            SavesSize     = true;
            CanResize     = true;
            Location      = new Point(320, 120);

            foreach (VaultPeriod period in Enum.GetValues(typeof(VaultPeriod))) {
                var p = period;
                var t = new Tab(Theme.PeriodIcon(p), () => new VaultTabView(this, p), p.ToString());
                _tabs[p] = t;
                Tabs.Add(t);
            }

            SelectedTab = _tabs[_tab.Value];
            Subtitle    = _tab.Value.ToString();
            TabChanged += OnWindowTabChanged;

            Vault.SnapshotsUpdated     += OnDataChanged;
            Wiki.GuideUpdated          += OnDataChanged;
            HideClaimed.SettingChanged += OnHideClaimedChanged;
            _tab.SettingChanged        += OnTabSettingChanged;
        }

        private void OnWindowTabChanged(object sender, ValueChangedEventArgs<Tab> e) {
            var period = _tabs.FirstOrDefault(kv => kv.Value == e.NewValue).Key;
            Subtitle   = period.ToString();
            _tab.Value = period;
        }

        private void OnTabSettingChanged(object sender, ValueChangedEventArgs<VaultPeriod> e) => SelectedTab = _tabs[e.NewValue];

        private void OnDataChanged(object sender, EventArgs e) => _dirty = true;

        private void OnHideClaimedChanged(object sender, ValueChangedEventArgs<bool> e) => _dirty = true;

        // Services raise their events on worker threads; the list is rebuilt here, on Blish HUD's update loop.
        public override void UpdateContainer(GameTime gameTime) {
            base.UpdateContainer(gameTime);
            if (CurrentView is VaultTabView view && view.IsBuilt && (_dirty || view.NeedsRebuild)) {
                _dirty = false;
                view.Rebuild();
            }
        }

        protected override void DisposeControl() {
            TabChanged                 -= OnWindowTabChanged;
            Vault.SnapshotsUpdated     -= OnDataChanged;
            Wiki.GuideUpdated          -= OnDataChanged;
            HideClaimed.SettingChanged -= OnHideClaimedChanged;
            _tab.SettingChanged        -= OnTabSettingChanged;
            base.DisposeControl();
        }
    }
}
