using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using WizardsVaultGuide.Models;
using WizardsVaultGuide.Services;

namespace WizardsVaultGuide.UI {

    internal class VaultGuideWindow : StandardWindow {

        private const int TabWidth  = 84;
        private const int RowHeight = 30;
        private const int ScrollbarAllowance = 20;

        private readonly VaultApiService         _vault;
        private readonly WikiGuideService        _wiki;
        private readonly SettingEntry<bool>        _hideClaimed;
        private readonly SettingEntry<VaultPeriod> _tab;

        private readonly Dictionary<VaultPeriod, FlatButton> _tabButtons = new Dictionary<VaultPeriod, FlatButton>();
        private readonly Checkbox   _hideClaimedBox;
        private readonly FlatButton _refreshButton;
        private readonly FlatButton _reloadWikiButton;
        private readonly Label      _statusLabel;
        private readonly FlowPanel  _list;

        // Expanded tip lists survive rebuilds.
        private readonly HashSet<int> _expanded = new HashSet<int>();

        private volatile bool _dirty = true;

        /// <summary>Which objectives to list besides the hide-claimed toggle (e.g. track filters). Null shows all.</summary>
        public Func<VaultObjective, bool> ObjectiveFilter { get; set; }

        /// <summary>Rebuilds the list on the next update.</summary>
        public void MarkDirty() => _dirty = true;

        public VaultGuideWindow(Texture2D background, Texture2D emblem, VaultApiService vault, WikiGuideService wiki,
                                SettingEntry<bool> hideClaimed, SettingEntry<VaultPeriod> tab)
            // The background is drawn at its full texture size, so it must be exactly the window region's size
            // (a larger stock texture would spill past the window's right and bottom edges).
            : base(background,
                   new Rectangle(0, 0, background.Width, background.Height),
                   // Content starts 26px down (as in Blish HUD's stock window regions) so it clears the title bar.
                   new Rectangle(10, 26, background.Width - 20, background.Height - 26)) {

            _vault       = vault;
            _wiki        = wiki;
            _hideClaimed = hideClaimed;
            _tab         = tab;

            Parent        = GameService.Graphics.SpriteScreen;
            Title         = "Wizard's Vault Guide";
            Subtitle      = "Objectives & tips";
            Emblem        = emblem;
            Id            = "WizardsVaultGuide_MainWindow";
            SavesPosition = true;
            CanResize     = true;
            Location      = new Point(320, 160);

            // Row 1: segmented tabs on the left, refresh on the right.
            foreach (VaultPeriod period in Enum.GetValues(typeof(VaultPeriod))) {
                var button = new FlatButton {
                    Parent    = this,
                    Text      = period.ToString(),
                    IsSegment = true,
                    Size      = new Point(TabWidth, RowHeight),
                    Selected  = period == _tab.Value
                };
                button.Click += (s, e) => _tab.Value = period;
                _tabButtons[period] = button;
            }

            _refreshButton = new FlatButton { Parent = this, Text = "Refresh", Size = new Point(84, RowHeight) };
            _refreshButton.Click += (s, e) => _ = _vault.RefreshAsync();

            // Row 2: hide-claimed toggle, status text, wiki reload.
            _hideClaimedBox = new Checkbox {
                Parent           = this,
                Text             = "Hide Claimed",
                Checked          = _hideClaimed.Value,
                BasicTooltipText = "Hide objectives you've already claimed in the Wizard's Vault."
            };
            _hideClaimedBox.CheckedChanged += (s, e) => _hideClaimed.Value = e.Checked;

            _statusLabel = new Label {
                Parent            = this,
                Font              = Theme.Font12,
                TextColor         = Theme.TextMuted,
                AutoSizeHeight    = false,
                Height            = 22,
                VerticalAlignment = VerticalAlignment.Middle
            };

            _reloadWikiButton = new FlatButton { Parent = this, Text = "Reload Wiki", Size = new Point(96, 22) };
            _reloadWikiButton.Click += (s, e) => _ = _wiki.LoadAsync(forceRefresh: true);

            _list = new FlowPanel {
                Parent              = this,
                FlowDirection       = ControlFlowDirection.SingleTopToBottom,
                ControlPadding      = new Vector2(0, 8),
                OuterControlPadding = new Vector2(0, 2),
                CanScroll           = true,
                ShowBorder          = false
            };

            _vault.SnapshotsUpdated  += OnDataChanged;
            _wiki.GuideUpdated       += OnDataChanged;
            _hideClaimed.SettingChanged += OnHideClaimedChanged;
            _tab.SettingChanged         += OnTabChanged;
            Resized += (s, e) => LayoutChrome();

            LayoutChrome();
        }

        // ------------------------------------------------------------------ events

        private void OnDataChanged(object sender, EventArgs e) => _dirty = true;

        private void OnHideClaimedChanged(object sender, ValueChangedEventArgs<bool> e) {
            _hideClaimedBox.Checked = e.NewValue;
            _dirty = true;
        }

        private void OnTabChanged(object sender, ValueChangedEventArgs<VaultPeriod> e) {
            foreach (var kv in _tabButtons) kv.Value.Selected = kv.Key == e.NewValue;
            _list.VerticalScrollOffset = 0;
            _dirty = true;
        }

        // Services raise their events on worker threads; the list is rebuilt here, on Blish HUD's update loop.
        public override void UpdateContainer(GameTime gameTime) {
            base.UpdateContainer(gameTime);
            if (_dirty) Rebuild();
        }

        // ------------------------------------------------------------------ layout

        private int ChildWidth => Math.Max(200, _list.ContentRegion.Width - ScrollbarAllowance);

        private void LayoutChrome() {
            if (_list == null) return;

            int width  = ContentRegion.Width;
            int height = ContentRegion.Height;

            int x = 0;
            foreach (var button in _tabButtons.Values) {
                button.Location = new Point(x, 0);
                x += TabWidth + 2;
            }
            _refreshButton.Location = new Point(width - _refreshButton.Width - ScrollbarAllowance + 4, 0);

            int row2 = RowHeight + 8;
            _hideClaimedBox.Location   = new Point(2, row2 + 3);
            _reloadWikiButton.Location = new Point(width - _reloadWikiButton.Width - ScrollbarAllowance + 4, row2);
            _statusLabel.Location      = new Point(_hideClaimedBox.Right + 16, row2);
            _statusLabel.Width         = Math.Max(0, _reloadWikiButton.Left - _statusLabel.Left - 8);

            int listTop = row2 + 22 + 12;
            _list.Location = new Point(0, listTop);
            _list.Size     = new Point(width, Math.Max(100, height - listTop));

            int childWidth = ChildWidth;
            foreach (var child in _list.Children) {
                child.Width = childWidth;
                child.RecalculateLayout();
            }
        }

        // ------------------------------------------------------------------ content

        private void Rebuild() {
            _dirty = false;

            int scroll = _list.VerticalScrollOffset;
            foreach (var child in _list.Children.ToList()) child.Dispose();

            var period   = _tab.Value;
            var snapshot = _vault.GetSnapshot(period);

            if (snapshot.State != VaultLoadState.Ready || snapshot.Data == null) {
                AddEmptyState(snapshot);
            } else {
                if (snapshot.HasMeta) Add(new MetaBannerControl(period, snapshot.Data));

                int mapId = GameService.Gw2Mumble.CurrentMap.Id;
                var objectives = snapshot.Data.Objectives
                    .Select((o, index) => (o, index, match: _wiki.Find(o.Title, period)))
                    .Where(t => !(_hideClaimed.Value && t.o.Claimed) && (ObjectiveFilter?.Invoke(t.o) ?? true))
                    // Ready to claim, then in progress with a tip on this map, then the rest; claimed last.
                    .OrderBy(t => t.o.Claimed ? 3 : t.o.IsComplete ? 0 : ObjectiveCardControl.HasTipOnMap(t.match, mapId) ? 1 : 2)
                    .ThenBy(t => t.index)
                    .ToList();

                if (objectives.Count == 0) {
                    bool anyObjectives = snapshot.Data.Objectives.Count > 0;
                    Add(new EmptyStateControl(
                        anyObjectives ? "All caught up!" : "No objectives right now",
                        anyObjectives ? "Everything on this tab is claimed or filtered out. Untick \"Hide Claimed\" or check the track filters to see more."
                                      : "There are no special objectives available at the moment. Check back during the next Wizard's Vault season.",
                        Theme.ClaimedGreen));
                }

                foreach (var (objective, _, match) in objectives) {
                    var card = new ObjectiveCardControl(objective, match, _expanded.Contains(objective.Id), mapId);
                    card.ExpandedChanged += (s, expanded) => {
                        if (expanded) _expanded.Add(card.ObjectiveId); else _expanded.Remove(card.ObjectiveId);
                    };
                    Add(card);
                }
            }

            _list.VerticalScrollOffset = scroll;
            UpdateStatus();
        }

        private void Add(Control control) {
            control.Width  = ChildWidth;
            control.RecalculateLayout();
            control.Parent = _list;
        }

        private void AddEmptyState(VaultSnapshot snapshot) {
            string when = snapshot.Period == VaultPeriod.Weekly ? "this week's" : "today's";

            switch (snapshot.State) {
                case VaultLoadState.MissingPermissions:
                    Add(new EmptyStateControl(
                        "Waiting for GW2 API permissions",
                        "Add a Guild Wars 2 API key with the \"account\" and \"progression\" permissions in Blish HUD's API settings, " +
                        "then make sure both permissions are enabled for this module.",
                        Theme.ProgressBlue));
                    break;

                case VaultLoadState.Stale:
                    Add(new EmptyStateControl(
                        $"Change maps in-game to load {when} objectives",
                        "The GW2 API is still serving objectives from before the last reset. " +
                        "Load into any map (or change maps) and this list refreshes automatically.",
                        Theme.Gold));
                    break;

                case VaultLoadState.Error:
                    Add(new EmptyStateControl(
                        "Couldn't reach the GW2 API",
                        (snapshot.Message ?? "The request failed.") + " Use Refresh to try again.",
                        Theme.TrackPvp));
                    break;

                default:
                    Add(new EmptyStateControl("Loading your Wizard's Vault...", "Fetching objectives from the GW2 API.", Theme.ProgressBlue));
                    break;
            }
        }

        private void UpdateStatus() {
            var parts = new List<string>();

            if (_vault.AcclaimBalance != null)  parts.Add($"{_vault.AcclaimBalance.Value:N0} AA");
            if (_vault.IsRefreshing)            parts.Add("Refreshing...");
            else if (_vault.LastRefresh != null) parts.Add($"Updated {_vault.LastRefresh.Value:HH:mm}");

            if (_wiki.IsLoading)                parts.Add("Loading wiki tips...");
            else if (_wiki.LastError != null)   parts.Add("Wiki unavailable");
            else if (_wiki.FetchedUtc != null)  parts.Add("Tips " + Age(DateTime.UtcNow - _wiki.FetchedUtc.Value));

            _statusLabel.Text = string.Join("  |  ", parts);

            _refreshButton.Text             = _vault.IsRefreshing ? "..." : "Refresh";
            _refreshButton.BasicTooltipText = "Refresh Wizard's Vault progress\nLast updated: "
                                            + (_vault.LastRefresh?.ToString("T") ?? "never");

            _reloadWikiButton.Enabled          = !_wiki.IsLoading;
            _reloadWikiButton.BasicTooltipText = (_wiki.LastError ?? (_wiki.FetchedUtc != null
                                                    ? $"Tips downloaded {_wiki.FetchedUtc.Value.ToLocalTime():g}"
                                                    : "Tips not downloaded yet"))
                                               + "\nClick to download the latest tips from the GW2 Wiki.";
        }

        private static string Age(TimeSpan t) {
            if (t.TotalMinutes < 1) return "just updated";
            if (t.TotalHours   < 1) return $"{(int)t.TotalMinutes}m old";
            return $"{(int)t.TotalHours}h old";
        }

        protected override void DisposeControl() {
            _vault.SnapshotsUpdated     -= OnDataChanged;
            _wiki.GuideUpdated          -= OnDataChanged;
            _hideClaimed.SettingChanged -= OnHideClaimedChanged;
            _tab.SettingChanged         -= OnTabChanged;
            base.DisposeControl();
        }
    }
}
