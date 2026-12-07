using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Microsoft.Xna.Framework;
using WizardsVaultGuide.Models;

namespace WizardsVaultGuide.UI {

    /// <summary>One tab of the main window: a toolbar (Hide Claimed, status, Refresh, Reload Wiki) over the objective list.</summary>
    internal class VaultTabView : View {

        private const int ToolbarHeight      = 26;
        private const int ScrollbarAllowance = 20;

        private readonly VaultGuideWindow _window;
        private readonly VaultPeriod      _period;

        private Container      _panel;
        private Checkbox       _hideClaimedBox;
        private Label          _statusLabel;
        private StandardButton _refreshButton;
        private StandardButton _reloadWikiButton;
        private FlowPanel      _list;

        public bool IsBuilt      { get; private set; }
        public bool NeedsRebuild { get; private set; } = true;

        public VaultTabView(VaultGuideWindow window, VaultPeriod period) {
            _window = window;
            _period = period;
        }

        protected override void Build(Container buildPanel) {
            _panel = buildPanel;

            _hideClaimedBox = new Checkbox {
                Parent           = buildPanel,
                Text             = "Hide Claimed",
                Checked          = _window.HideClaimed.Value,
                BasicTooltipText = "Hide objectives you've already claimed in the Wizard's Vault."
            };
            _hideClaimedBox.CheckedChanged += OnHideClaimedBoxChanged;

            _statusLabel = new Label {
                Parent            = buildPanel,
                Font              = Theme.Font12,
                TextColor         = Theme.TextMuted,
                AutoSizeHeight    = false,
                Height            = ToolbarHeight,
                VerticalAlignment = VerticalAlignment.Middle
            };

            _reloadWikiButton = new StandardButton { Parent = buildPanel, Text = "Reload Wiki", Width = 110, Height = ToolbarHeight };
            _reloadWikiButton.Click += OnReloadWikiClicked;

            _refreshButton = new StandardButton { Parent = buildPanel, Text = "Refresh", Width = 90, Height = ToolbarHeight };
            _refreshButton.Click += OnRefreshClicked;

            _list = new FlowPanel {
                Parent              = buildPanel,
                FlowDirection       = ControlFlowDirection.SingleTopToBottom,
                ControlPadding      = new Vector2(0, 6),
                OuterControlPadding = new Vector2(0, 2),
                CanScroll           = true,
                ShowBorder          = false
            };

            _window.HideClaimed.SettingChanged += OnHideClaimedSettingChanged;
            buildPanel.ContentResized          += OnContentResized;

            Layout();
            IsBuilt = true;
        }

        private void OnHideClaimedBoxChanged(object sender, CheckChangedEvent e) => _window.HideClaimed.Value = e.Checked;
        private void OnHideClaimedSettingChanged(object sender, ValueChangedEventArgs<bool> e) => _hideClaimedBox.Checked = e.NewValue;
        private void OnRefreshClicked(object sender, Blish_HUD.Input.MouseEventArgs e) => _ = _window.Vault.RefreshAsync();
        private void OnReloadWikiClicked(object sender, Blish_HUD.Input.MouseEventArgs e) => _ = _window.Wiki.LoadAsync(forceRefresh: true);
        private void OnContentResized(object sender, RegionChangedEventArgs e) => Layout();

        // ------------------------------------------------------------------ layout

        private int ChildWidth => Math.Max(200, _list.ContentRegion.Width - ScrollbarAllowance);

        private void Layout() {
            if (_list == null) return;

            int width  = _panel.ContentRegion.Width;
            int height = _panel.ContentRegion.Height;
            int right  = width - ScrollbarAllowance + 4;

            _refreshButton.Location    = new Point(right - _refreshButton.Width, 0);
            _reloadWikiButton.Location = new Point(_refreshButton.Left - 6 - _reloadWikiButton.Width, 0);
            _hideClaimedBox.Location   = new Point(2, (ToolbarHeight - _hideClaimedBox.Height) / 2);
            _statusLabel.Location      = new Point(_hideClaimedBox.Right + 14, 0);
            _statusLabel.Width         = Math.Max(0, _reloadWikiButton.Left - _statusLabel.Left - 8);

            int listTop = ToolbarHeight + 10;
            _list.Location = new Point(0, listTop);
            _list.Size     = new Point(width, Math.Max(100, height - listTop));

            int childWidth = ChildWidth;
            foreach (var child in _list.Children) {
                child.Width = childWidth;
                child.RecalculateLayout();
            }
        }

        // ------------------------------------------------------------------ content

        public void Rebuild() {
            NeedsRebuild = false;

            int scroll = _list.VerticalScrollOffset;
            foreach (var child in _list.Children.ToList()) child.Dispose();

            var snapshot = _window.Vault.GetSnapshot(_period);

            if (snapshot.State != VaultLoadState.Ready || snapshot.Data == null) {
                AddEmptyState(snapshot);
            } else {
                if (snapshot.HasMeta) Add(new MetaBannerControl(_period, snapshot.Data));

                int  mapId       = GameService.Gw2Mumble.CurrentMap.Id;
                bool hideClaimed = _window.HideClaimed.Value;
                var  filter      = _window.ObjectiveFilter;
                var  objectives  = snapshot.Data.Objectives
                    .Select((o, index) => (o, index, match: _window.Wiki.Find(o.Title, _period)))
                    .Where(t => !(hideClaimed && t.o.Claimed) && (filter?.Invoke(t.o) ?? true))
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
                    var card = new ObjectiveCardControl(objective, match, _window.Expanded.Contains(objective.Id), mapId);
                    card.ExpandedChanged += (s, expanded) => {
                        if (expanded) _window.Expanded.Add(card.ObjectiveId); else _window.Expanded.Remove(card.ObjectiveId);
                    };
                    Add(card);
                }
            }

            _list.VerticalScrollOffset = scroll;
            UpdateStatus();
        }

        private void Add(Control control) {
            control.Width = ChildWidth;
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
            var vault = _window.Vault;
            var wiki  = _window.Wiki;
            var parts = new List<string>();

            if (vault.AcclaimBalance != null)   parts.Add($"{vault.AcclaimBalance.Value:N0} Astral Acclaim");
            if (vault.IsRefreshing)             parts.Add("Refreshing...");
            else if (vault.LastRefresh != null) parts.Add($"Updated {vault.LastRefresh.Value:HH:mm}");

            if (wiki.IsLoading)                 parts.Add("Loading wiki tips...");
            else if (wiki.LastError != null)    parts.Add("Wiki unavailable");
            else if (wiki.FetchedUtc != null)   parts.Add("Tips " + Age(DateTime.UtcNow - wiki.FetchedUtc.Value));

            _statusLabel.Text = string.Join("  |  ", parts);

            _refreshButton.Enabled          = !vault.IsRefreshing;
            _refreshButton.BasicTooltipText = "Refresh Wizard's Vault progress\nLast updated: "
                                            + (vault.LastRefresh?.ToString("T") ?? "never");

            _reloadWikiButton.Enabled          = !wiki.IsLoading;
            _reloadWikiButton.BasicTooltipText = (wiki.LastError ?? (wiki.FetchedUtc != null
                                                    ? $"Tips downloaded {wiki.FetchedUtc.Value.ToLocalTime():g}"
                                                    : "Tips not downloaded yet"))
                                               + "\nClick to download the latest tips from the GW2 Wiki.";
        }

        private static string Age(TimeSpan t) {
            if (t.TotalMinutes < 1) return "just updated";
            if (t.TotalHours   < 1) return $"{(int)t.TotalMinutes}m old";
            return $"{(int)t.TotalHours}h old";
        }

        protected override void Unload() {
            IsBuilt = false;
            _window.HideClaimed.SettingChanged -= OnHideClaimedSettingChanged;
            if (_panel != null) _panel.ContentResized -= OnContentResized;
            if (_hideClaimedBox != null) _hideClaimedBox.CheckedChanged -= OnHideClaimedBoxChanged;
            if (_refreshButton != null) _refreshButton.Click -= OnRefreshClicked;
            if (_reloadWikiButton != null) _reloadWikiButton.Click -= OnReloadWikiClicked;
        }
    }
}
