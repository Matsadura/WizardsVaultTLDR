using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Input;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using WizardsVaultTLDR.Models;
using WizardsVaultTLDR.Services;

namespace WizardsVaultTLDR.UI {

    /// <summary>
    /// Condensed, read-only daily view for the Home Tab module. It follows the module's track and
    /// hide-claimed settings and opens the full window when an objective is clicked.
    /// </summary>
    internal sealed class HomeTabDailyBlockControl : FlowPanel {

        private const int ScrollbarAllowance = 20;

        private readonly VaultApiService           _vault;
        private readonly SettingEntry<bool>        _hideClaimed;
        private readonly SettingEntry<bool>[]      _trackSettings;
        private readonly Func<VaultObjective,bool> _trackFilter;
        private readonly Action                    _openWindow;

        private volatile bool _dirty = true;

        public HomeTabDailyBlockControl(VaultApiService vault, SettingEntry<bool> hideClaimed,
                                        SettingEntry<bool>[] trackSettings, Func<VaultObjective,bool> trackFilter,
                                        Action openWindow) {
            _vault         = vault;
            _hideClaimed   = hideClaimed;
            _trackSettings = trackSettings ?? Array.Empty<SettingEntry<bool>>();
            _trackFilter   = trackFilter;
            _openWindow    = openWindow;

            FlowDirection       = ControlFlowDirection.SingleTopToBottom;
            ControlPadding      = new Vector2(0, 4);
            OuterControlPadding = Vector2.Zero;
            CanScroll           = true;
            ShowBorder          = false;

            _vault.SnapshotsUpdated += OnSnapshotsUpdated;
            if (_hideClaimed != null) _hideClaimed.SettingChanged += OnSettingChanged;
            foreach (var setting in _trackSettings) {
                if (setting != null) setting.SettingChanged += OnSettingChanged;
            }

            ContentResized += OnContentResized;
        }

        private int ChildWidth {
            get {
                int width = ContentRegion.Width > 0 ? ContentRegion.Width : Width;
                return Math.Max(80, width - ScrollbarAllowance);
            }
        }

        // Services raise their events on worker threads; rebuild only on the update loop.
        private void OnSnapshotsUpdated(object sender, EventArgs e) => _dirty = true;
        private void OnSettingChanged(object sender, ValueChangedEventArgs<bool> e) => _dirty = true;

        private void OnContentResized(object sender, RegionChangedEventArgs e) => UpdateChildWidths();

        public override void UpdateContainer(GameTime gameTime) {
            base.UpdateContainer(gameTime);
            if (_dirty) Rebuild();
        }

        private void Rebuild() {
            _dirty = false;

            int scroll = VerticalScrollOffset;
            foreach (var child in Children.ToList()) child.Dispose();

            var snapshot = _vault.GetSnapshot(VaultPeriod.Daily);

            if (snapshot.State != VaultLoadState.Ready || snapshot.Data == null) {
                AddMessage(MessageFor(snapshot));
            } else {
                var data = snapshot.Data;

                if (data.MetaProgressComplete > 0) {
                    Add(new HomeTabDailyMetaControl(data, _openWindow));
                }

                bool hideClaimed = _hideClaimed?.Value ?? false;
                var objectives = data.Objectives
                    .Select((objective, index) => (objective, index))
                    .Where(t => !(hideClaimed && t.objective.Claimed)
                             && (_trackFilter?.Invoke(t.objective) ?? true))
                    // Ready to claim first, then in-progress, claimed last; keep the API order otherwise.
                    .OrderBy(t => t.objective.Claimed ? 2 : t.objective.IsComplete ? 0 : 1)
                    .ThenBy(t => t.index)
                    .Select(t => t.objective)
                    .ToList();

                if (objectives.Count == 0) {
                    AddMessage(data.Objectives.Count > 0
                        ? "All daily objectives are claimed or filtered out."
                        : "No daily objectives available right now.");
                } else {
                    foreach (var objective in objectives) {
                        Add(new HomeTabDailyObjectiveControl(objective, _openWindow));
                    }
                }
            }

            VerticalScrollOffset = scroll;
            UpdateChildWidths();
        }

        private static string MessageFor(VaultSnapshot snapshot) {
            switch (snapshot.State) {
                case VaultLoadState.MissingPermissions:
                    return "Waiting for GW2 API permissions (account and progression).";
                case VaultLoadState.Stale:
                    return "Change maps in-game to load today's objectives.";
                case VaultLoadState.Error:
                    return (snapshot.Message ?? "Couldn't reach the GW2 API.") + " Use the main window to retry.";
                default:
                    return "Loading your Wizard's Vault...";
            }
        }

        private void AddMessage(string text) {
            Add(new Label {
                Text           = text,
                Font           = Theme.Font14,
                TextColor      = Theme.TextMuted,
                WrapText       = true,
                AutoSizeWidth  = false,
                AutoSizeHeight = true,
                BasicTooltipText = text
            });
        }

        private void Add(Control control) {
            control.Width = ChildWidth;
            control.RecalculateLayout();
            control.Parent = this;
        }

        private void UpdateChildWidths() {
            int width = ChildWidth;
            foreach (var child in Children) {
                if (child.Width != width) child.Width = width;
                child.RecalculateLayout();
            }
        }

        protected override void DisposeControl() {
            _vault.SnapshotsUpdated -= OnSnapshotsUpdated;
            if (_hideClaimed != null) _hideClaimed.SettingChanged -= OnSettingChanged;
            foreach (var setting in _trackSettings) {
                if (setting != null) setting.SettingChanged -= OnSettingChanged;
            }

            ContentResized -= OnContentResized;
            base.DisposeControl();
        }
    }

    /// <summary>Compact daily meta-chest progress header.</summary>
    internal sealed class HomeTabDailyMetaControl : Control {

        private const int Pad = 8, HeaderHeight = 44, BarHeight = 5, BarTop = 30;

        private readonly VaultResponse _data;
        private readonly Action        _openWindow;

        public HomeTabDailyMetaControl(VaultResponse data, Action openWindow) {
            _data       = data;
            _openWindow = openWindow;
            Height      = HeaderHeight;

            bool complete = data.MetaProgressCurrent >= data.MetaProgressComplete;
            bool claimed  = data.MetaRewardClaimed;
            BasicTooltipText = $"Daily Meta: {data.MetaProgressCurrent} / {data.MetaProgressComplete}"
                             + (claimed ? "\nClaimed" : complete ? "\nReady to claim" : string.Empty)
                             + "\nClick to open Wizard's Vault TLDR";
        }

        protected override void OnClick(MouseEventArgs e) {
            base.OnClick(e);
            _openWindow?.Invoke();
        }

        protected override void Paint(SpriteBatch spriteBatch, Rectangle bounds) {
            bool  complete = _data.MetaProgressCurrent >= _data.MetaProgressComplete;
            bool  claimed  = _data.MetaRewardClaimed;
            Color accent   = claimed ? Theme.ClaimedGreen : complete ? Theme.ReadyGold : Theme.ProgressBlue;

            spriteBatch.FillRounded(this, bounds, Theme.CardBackground);
            if (complete && !claimed) spriteBatch.FillRounded(this, bounds, Theme.GoldTint);
            spriteBatch.OutlineRounded(this, bounds, complete && !claimed ? Theme.Gold * 0.7f : Theme.CardBorder);
            spriteBatch.Fill(this, new Rectangle(0, 6, 3, bounds.Height - 12), accent);

            int titleWidth = Math.Max(0, bounds.Width - Pad * 2 - 98);
            spriteBatch.DrawStringOnCtrl(this, Theme.Ellipsize(Theme.Font14,
                                          $"Daily Meta   {_data.MetaProgressCurrent} / {_data.MetaProgressComplete}",
                                          titleWidth),
                                         Theme.Font14, new Rectangle(Pad, 4, titleWidth, 20),
                                         claimed ? Theme.TextMuted : Theme.TextPrimary,
                                         false, HorizontalAlignment.Left, VerticalAlignment.Middle);

            int ready = _data.Objectives.Count(o => o.IsComplete && !o.Claimed);
            string status = claimed ? "Claimed"
                          : complete ? "Ready to claim"
                          : ready > 0 ? $"{ready} to claim"
                          : "In progress";
            Color statusColor = claimed ? Theme.TextMuted : complete ? Theme.ReadyGold : Theme.TextTip;

            int statusWidth = Math.Min(86, Math.Max(0, bounds.Width - Pad * 2));
            spriteBatch.DrawStringOnCtrl(this, status, Theme.Font12,
                                         new Rectangle(bounds.Width - Pad - statusWidth, 4, statusWidth, 20), statusColor,
                                         false, HorizontalAlignment.Right, VerticalAlignment.Middle);

            float fraction = _data.MetaProgressComplete > 0
                ? (float)_data.MetaProgressCurrent / _data.MetaProgressComplete
                : 0f;
            spriteBatch.ProgressBar(this, new Rectangle(Pad, BarTop, Math.Max(0, bounds.Width - Pad * 2), BarHeight), fraction,
                                    claimed ? Theme.ClaimedGreen * 0.8f : complete ? Theme.ReadyGold : Theme.ProgressBlue);
        }
    }

    /// <summary>One condensed daily objective row.</summary>
    internal sealed class HomeTabDailyObjectiveControl : Control {

        private const int Pad = 8, RowHeight = 32, AccentWidth = 3, BadgeHeight = 16, AcclaimIcon = 16;

        private readonly VaultObjective _objective;
        private readonly Action         _openWindow;
        private readonly string         _title;
        private readonly string         _progress;
        private readonly string         _acclaim;
        private readonly string         _trackLabel;
        private readonly Color          _trackColor;
        private readonly Color          _accent;

        public HomeTabDailyObjectiveControl(VaultObjective objective, Action openWindow) {
            _objective  = objective;
            _openWindow = openWindow;
            _title      = objective.DisplayTitle ?? objective.Title ?? string.Empty;
            _progress   = objective.Claimed
                ? "Claimed"
                : $"{Math.Min(objective.ProgressCurrent, objective.ProgressComplete)}/{objective.ProgressComplete}";
            _acclaim    = objective.Acclaim.ToString();
            _trackLabel = Theme.TrackLabel(objective.Track);
            _trackColor = Theme.TrackColor(objective.Track);
            _accent     = objective.Claimed ? Theme.ClaimedGreen
                        : objective.IsComplete ? Theme.Gold
                        : Theme.ProgressBlue;

            Height = RowHeight;
            BasicTooltipText = $"{_title}\n{_trackLabel}  {objective.ProgressCurrent}/{objective.ProgressComplete}"
                             + $"  •  {objective.Acclaim} Astral Acclaim"
                             + (objective.Claimed ? "\nClaimed" : objective.IsComplete ? "\nReady to claim" : string.Empty)
                             + "\nClick to open Wizard's Vault TLDR";
        }

        protected override void OnClick(MouseEventArgs e) {
            base.OnClick(e);
            _openWindow?.Invoke();
        }

        protected override void Paint(SpriteBatch spriteBatch, Rectangle bounds) {
            if (MouseOver) spriteBatch.Fill(this, bounds, new Color(255, 255, 255) * 0.06f);
            spriteBatch.Fill(this, new Rectangle(0, 6, AccentWidth, bounds.Height - 12), _accent);

            int x = Pad;
            var badge = spriteBatch.Pill(this, x, (bounds.Height - BadgeHeight) / 2, BadgeHeight, _trackLabel,
                                         Theme.Font12, _trackColor * 0.30f,
                                         Color.Lerp(_trackColor, Color.White, 0.55f));
            x = badge.Right + 8;

            int right = bounds.Width - Pad;
            var acclaimRect = spriteBatch.AcclaimAmount(this, right, (bounds.Height - AcclaimIcon) / 2, AcclaimIcon,
                                                        _acclaim, Theme.Font12,
                                                        _objective.Claimed ? Theme.TextMuted : Theme.TextTip,
                                                        alignRight: true);
            int progressRight = acclaimRect.X - 10;
            int progressWidth = (int)Math.Ceiling(Theme.Font12.MeasureString(_progress).Width);
            var progressRect  = new Rectangle(progressRight - progressWidth, 0, progressWidth, bounds.Height);
            var titleRect     = new Rectangle(x, 0, Math.Max(0, progressRect.X - 10 - x), bounds.Height);

            spriteBatch.DrawStringOnCtrl(this, _progress, Theme.Font12, progressRect,
                                         _objective.Claimed ? Theme.TextMuted
                                       : _objective.IsComplete ? Theme.ReadyGold : Theme.TextTip,
                                         false, HorizontalAlignment.Right, VerticalAlignment.Middle);

            spriteBatch.DrawStringOnCtrl(this, Theme.Ellipsize(Theme.Font14, _title, titleRect.Width), Theme.Font14, titleRect,
                                         _objective.Claimed ? Theme.TextMuted : Theme.TextPrimary,
                                         false, HorizontalAlignment.Left, VerticalAlignment.Middle);
        }
    }
}
