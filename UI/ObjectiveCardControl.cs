using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Input;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using WizardsVaultGuide.Models;
using WizardsVaultGuide.Services;

namespace WizardsVaultGuide.UI {

    /// <summary>
    /// One Wizard's Vault objective: a header (title, track, progress, acclaim) above the wiki tips, laid out
    /// like the wiki's table — location on the left, notes on the right, waypoints and points of interest
    /// inline as click-to-copy links. Everything is drawn by this control and clicks are hit-tested here, so
    /// clicking a link only copies it; only the "Show more tips" row expands or collapses the card.
    /// </summary>
    internal class ObjectiveCardControl : Control {

        private static readonly Logger Logger = Logger.GetLogger<ObjectiveCardControl>();

        private enum CardState { InProgress, Completed, Claimed }

        private const int Pad           = 12;
        private const int RightMinW     = 96;
        private const int BarHeight     = 4;
        private const int BadgeHeight   = 18;
        private const int CellPadX      = 8;
        private const int CellPadY      = 6;
        private const int ColumnGap     = 12;
        private const int CollapsedTips = 3;
        private const int AcclaimIcon   = 20;

        private readonly VaultObjective _objective;
        private readonly WikiGuideEntry _guide;
        private readonly bool           _similar;
        private readonly CardState      _state;
        private readonly string         _counter;
        private readonly string         _acclaim;
        private readonly Dictionary<string, string> _chatLinks;

        private bool _expanded;
        private int  _laidOutWidth = -1;

        // Layout results
        private List<string>  _titleLines = new List<string>();
        private int           _rightWidth;
        private int           _badgeY;
        private int           _dividerY;
        private readonly List<(Rectangle bounds, RichTextBlock location, RichTextBlock notes, bool onMap)> _rows =
            new List<(Rectangle, RichTextBlock, RichTextBlock, bool)>();

        // Tips ordered with the ones for the player's current map first.
        private readonly List<WikiTip>   _orderedTips;
        private readonly HashSet<WikiTip> _onMapTips;
        private List<string>  _fallbackLines = new List<string>();
        private List<string>  _similarLines  = new List<string>();
        private int           _similarY;
        private int           _fallbackY;
        private Rectangle     _toggleBounds;
        private string        _toggleText;

        private LinkHotspot _hoveredLink;
        private bool        _toggleHovered;

        /// <summary>Raised when the user expands or collapses the tip list.</summary>
        public event EventHandler<bool> ExpandedChanged;

        public int ObjectiveId => _objective.Id;

        /// <summary>True when one of the wiki tips points to a place on <paramref name="mapId"/>.</summary>
        public static bool HasTipOnMap(GuideMatch match, int mapId) =>
            mapId > 0 && (match?.Entry?.Waypoints.Any(w => w.MapId == mapId) ?? false);

        public ObjectiveCardControl(VaultObjective objective, GuideMatch match, bool expanded, int currentMapId) {
            _objective = objective;
            _guide     = match?.Entry;
            _similar   = match?.IsSimilar ?? false;
            _expanded  = expanded;
            _state     = objective.Claimed ? CardState.Claimed : objective.IsComplete ? CardState.Completed : CardState.InProgress;
            _counter   = $"{Math.Min(objective.ProgressCurrent, objective.ProgressComplete)} / {objective.ProgressComplete}";
            _acclaim   = objective.Acclaim.ToString();

            _chatLinks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var wp in _guide?.Waypoints ?? Enumerable.Empty<WikiWaypoint>()) {
                if (!string.IsNullOrEmpty(wp.Name) && !_chatLinks.ContainsKey(wp.Name)) _chatLinks[wp.Name] = wp.ChatLink;
            }

            var placeMaps = (_guide?.Waypoints ?? new List<WikiWaypoint>())
                .Where(w => w.MapId != null && !string.IsNullOrEmpty(w.Name))
                .GroupBy(w => w.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().MapId.Value, StringComparer.OrdinalIgnoreCase);
            var tipsIn = _guide?.Tips ?? new List<WikiTip>();
            _onMapTips   = new HashSet<WikiTip>(tipsIn.Where(t => currentMapId > 0 &&
                               t.PlaceNames.Any(n => placeMaps.TryGetValue(n, out int m) && m == currentMapId)));
            _orderedTips = tipsIn.OrderBy(t => _onMapTips.Contains(t) ? 0 : 1).ToList(); // stable: wiki order otherwise

            if (_state == CardState.Claimed) Opacity = 0.45f;
            Height = 80;
        }

        private int  TipCount    => _guide?.Tips.Count ?? 0;
        private bool CanExpand   => TipCount > CollapsedTips;
        private int  VisibleTips => _expanded || !CanExpand ? TipCount : CollapsedTips;

        // ------------------------------------------------------------------ layout

        public override void RecalculateLayout() {
            if (Width <= 0 || Width == _laidOutWidth) return;
            _laidOutWidth = Width;

            int innerW = Width - Pad * 2;

            // Header, right side: "3 / 10   10 <acclaim icon>" over a thin bar.
            int counterW = (int)Math.Ceiling(Theme.Font14.MeasureString(_counter).Width);
            _rightWidth  = Math.Max(RightMinW, counterW + 12 + Theme.AmountWidth(Theme.Font14, _acclaim, AcclaimIcon));

            // Header, left side: wrapped title, then track / state badges.
            _titleLines = Theme.Wrap(Theme.Font16, _objective.DisplayTitle ?? _objective.Title ?? "", innerW - _rightWidth - 14);
            if (_titleLines.Count == 0) _titleLines.Add("");
            _badgeY = Pad + _titleLines.Count * Theme.Font16.LineHeight + 6;
            int headerBottom = Math.Max(_badgeY + BadgeHeight, Pad + 24 + BarHeight);

            _dividerY = headerBottom + 10;
            int y = _dividerY + 8;

            _rows.Clear();
            _fallbackLines = new List<string>();
            _toggleBounds  = Rectangle.Empty;
            _hoveredLink   = null;

            var tips = _orderedTips.Take(VisibleTips).ToList();

            _similarLines = new List<string>();
            if (_similar && tips.Count > 0) {
                _similarY     = y;
                _similarLines = Theme.Wrap(Theme.Font12, "Tips from a similar objective: " + _guide.Title, innerW);
                y += _similarLines.Count * (Theme.Font12.LineHeight + 2) + 4;
            }

            if (tips.Count == 0) {
                _fallbackY     = y;
                _fallbackLines = Theme.Wrap(Theme.Font14, "No wiki tip for this objective yet - it's usually completed through normal play.", innerW);
                y += _fallbackLines.Count * (Theme.Font14.LineHeight + 3);
            } else {
                // Two columns when any tip names a location, like the wiki table; otherwise notes use the full width.
                bool twoColumns = _guide.Tips.Any(t => !string.IsNullOrEmpty(t.Location));
                int  locationW  = twoColumns ? MathHelper.Clamp((int)(innerW * 0.34f), 120, 190) : 0;
                int  notesX     = Pad + CellPadX + (twoColumns ? locationW + ColumnGap : 0);
                int  notesW     = Pad + innerW - CellPadX - notesX;

                foreach (var tip in tips) {
                    RichTextBlock location = null;
                    if (twoColumns) {
                        // Blank on the wiki stays blank; only the wiki's own "assorted" gets a label.
                        bool various = string.Equals(tip.Location, "assorted", StringComparison.OrdinalIgnoreCase);
                        location = RichTextBlock.Layout(various ? "Various locations" : tip.Location ?? "",
                                                        new Point(Pad + CellPadX, y + CellPadY), locationW,
                                                        Theme.Font14, various ? Theme.TextMuted : Theme.TextPrimary, _chatLinks);
                    }

                    var notes = RichTextBlock.Layout(tip.Text, new Point(notesX, y + CellPadY), notesW,
                                                     Theme.Font14, Theme.TextTip, _chatLinks);

                    int contentH = Math.Max(location?.Height ?? 0, string.IsNullOrEmpty(tip.Text) ? 0 : notes.Height);
                    int rowH     = Math.Max(contentH, Theme.Font14.LineHeight) + CellPadY * 2;
                    _rows.Add((new Rectangle(Pad, y, innerW, rowH), location, notes, _onMapTips.Contains(tip)));
                    y += rowH;
                }

                if (CanExpand) {
                    _toggleText   = _expanded ? "Show fewer tips" : $"Show {TipCount - CollapsedTips} more tips";
                    int toggleW   = (int)Math.Ceiling(Theme.Font14.MeasureString(_toggleText).Width);
                    y += 6;
                    _toggleBounds = new Rectangle(Pad + CellPadX, y, toggleW, Theme.Font14.LineHeight + 4);
                    y += _toggleBounds.Height;
                }
            }

            Height = y + Pad;
        }

        private IEnumerable<LinkHotspot> AllLinks() =>
            _rows.SelectMany(r => (r.location?.Links ?? Enumerable.Empty<LinkHotspot>()).Concat(r.notes.Links));

        // ------------------------------------------------------------------ input

        protected override void OnMouseMoved(MouseEventArgs e) {
            base.OnMouseMoved(e);
            var p = RelativeMousePosition;

            var link = AllLinks().FirstOrDefault(l => l.Contains(p));
            _toggleHovered = link == null && _toggleBounds.Contains(p);

            if (link != _hoveredLink || BasicTooltipText == null) {
                _hoveredLink     = link;
                BasicTooltipText = link != null ? $"{link.Label}\nClick to copy {link.ChatLink}" : "Right-click to open on the GW2 Wiki";
            }
        }

        protected override void OnMouseLeft(MouseEventArgs e) {
            base.OnMouseLeft(e);
            _hoveredLink     = null;
            _toggleHovered   = false;
            BasicTooltipText = null;
        }

        protected override void OnRightMouseButtonReleased(MouseEventArgs e) {
            base.OnRightMouseButtonReleased(e);
            // The guide page has one section per period; objectives without a wiki entry fall back to a search.
            string url = _guide != null && _guide.Period != VaultPeriod.Special
                ? "https://wiki.guildwars2.com/wiki/Wizard%27s_Vault/Easy_objectives#" + _guide.Period
                : "https://wiki.guildwars2.com/index.php?search=" + Uri.EscapeDataString(_objective.Title ?? "");
            try {
                System.Diagnostics.Process.Start(url);
            } catch (Exception ex) {
                Logger.Warn(ex, "Could not open the wiki in a browser.");
            }
        }

        protected override void OnClick(MouseEventArgs e) {
            base.OnClick(e);
            var p = RelativeMousePosition;

            var link = AllLinks().FirstOrDefault(l => l.Contains(p));
            if (link != null) {
                ChatLinkClipboard.Copy(link.ChatLink);
                return;
            }

            if (CanExpand && _toggleBounds.Contains(p)) {
                _expanded     = !_expanded;
                _laidOutWidth = -1;
                RecalculateLayout();
                ExpandedChanged?.Invoke(this, _expanded);
            }
        }

        // ------------------------------------------------------------------ paint

        protected override void Paint(SpriteBatch spriteBatch, Rectangle bounds) {
            spriteBatch.FillRounded(this, bounds, Theme.CardBackground);
            if (_state == CardState.Completed) spriteBatch.FillRounded(this, bounds, Theme.GoldTint);
            spriteBatch.OutlineRounded(this, bounds, _state == CardState.Completed ? Theme.Gold : Theme.CardBorder);

            PaintHeader(spriteBatch, bounds);

            spriteBatch.Fill(this, new Rectangle(Pad, _dividerY, bounds.Width - Pad * 2, 1), Theme.Divider);

            for (int i = 0; i < _fallbackLines.Count; i++) {
                string line = _fallbackLines[i];
                spriteBatch.DrawStringOnCtrl(this, line, Theme.Font14,
                                             new Rectangle(Pad, _fallbackY + i * (Theme.Font14.LineHeight + 3), bounds.Width - Pad * 2, Theme.Font14.LineHeight),
                                             Theme.TextMuted * 0.85f, false, HorizontalAlignment.Left, VerticalAlignment.Top);
            }

            for (int i = 0; i < _similarLines.Count; i++) {
                spriteBatch.DrawStringOnCtrl(this, _similarLines[i], Theme.Font12,
                                             new Rectangle(Pad, _similarY + i * (Theme.Font12.LineHeight + 2), bounds.Width - Pad * 2, Theme.Font12.LineHeight),
                                             Theme.TextMuted, false, HorizontalAlignment.Left, VerticalAlignment.Top);
            }

            var hovered = MouseOver ? _hoveredLink : null;
            for (int i = 0; i < _rows.Count; i++) {
                var row = _rows[i];
                if (i % 2 == 0) spriteBatch.Fill(this, row.bounds, Theme.RowStripe);
                if (row.onMap)  spriteBatch.Fill(this, new Rectangle(row.bounds.X, row.bounds.Y + 3, 2, row.bounds.Height - 6), Theme.TrackPve);
                if (i > 0)      spriteBatch.Fill(this, new Rectangle(row.bounds.X, row.bounds.Y, row.bounds.Width, 1), Theme.Divider);
                row.location?.Paint(spriteBatch, this, hovered);
                row.notes.Paint(spriteBatch, this, hovered);
            }

            if (_toggleBounds != Rectangle.Empty) {
                bool hot = MouseOver && _toggleHovered;
                spriteBatch.DrawStringOnCtrl(this, _toggleText, Theme.Font14, _toggleBounds, hot ? Color.White : Theme.Link,
                                             false, HorizontalAlignment.Left, VerticalAlignment.Middle);
                if (hot) spriteBatch.Fill(this, new Rectangle(_toggleBounds.X, _toggleBounds.Bottom - 2, _toggleBounds.Width, 1), Theme.Link * 0.8f);
            }
        }

        private void PaintHeader(SpriteBatch spriteBatch, Rectangle bounds) {
            int innerRight = bounds.Width - Pad;

            Color titleColor = _state == CardState.Claimed ? Theme.TextMuted : Theme.TextPrimary;
            int ty = Pad;
            foreach (string line in _titleLines) {
                spriteBatch.DrawStringOnCtrl(this, line, Theme.Font16, new Rectangle(Pad, ty, bounds.Width, Theme.Font16.LineHeight),
                                             titleColor, false, HorizontalAlignment.Left, VerticalAlignment.Top);
                ty += Theme.Font16.LineHeight;
            }

            // Track pill + state badge
            Color trackColor = Theme.TrackColor(_objective.Track);
            var trackRect = spriteBatch.Pill(this, Pad, _badgeY, BadgeHeight, Theme.TrackLabel(_objective.Track), Theme.Font12,
                                             trackColor * 0.30f, Color.Lerp(trackColor, Color.White, 0.55f));
            int badgeX = trackRect.Right + 6;
            if (_state == CardState.Completed) {
                badgeX = spriteBatch.Pill(this, badgeX, _badgeY, BadgeHeight, "Claim in Vault", Theme.Font12, Theme.Gold, Theme.TextDark).Right + 6;
            } else if (_state == CardState.Claimed) {
                // Leading spaces leave room for a pixel-drawn checkmark.
                var badge = spriteBatch.Pill(this, badgeX, _badgeY, BadgeHeight, "    Claimed",
                                             Theme.Font12, Theme.ClaimedGreen * 0.35f, Theme.TextTip);
                spriteBatch.Checkmark(this, badge.X + 8, badge.Y + 5, Theme.TextTip);
                badgeX = badge.Right + 6;
            }
            if (_onMapTips.Count > 0 && _state != CardState.Claimed) {
                spriteBatch.Pill(this, badgeX, _badgeY, BadgeHeight, "On this map", Theme.Font12,
                                 Theme.TrackPve * 0.30f, Color.Lerp(Theme.TrackPve, Color.White, 0.55f));
            }

            // Right block: counter + acclaim pill, thin bar beneath.
            var acclaimRect = spriteBatch.AcclaimAmount(this, innerRight, Pad, AcclaimIcon, _acclaim, Theme.Font14,
                                                  _state == CardState.Claimed ? Theme.TextMuted : Theme.TextPrimary, alignRight: true);
            spriteBatch.DrawStringOnCtrl(this, _counter, Theme.Font14,
                                         new Rectangle(innerRight - _rightWidth, Pad, acclaimRect.X - (innerRight - _rightWidth) - 12, AcclaimIcon),
                                         _state == CardState.Claimed ? Theme.TextMuted : Theme.TextPrimary,
                                         false, HorizontalAlignment.Right, VerticalAlignment.Middle);

            float fraction = _objective.ProgressComplete > 0 ? (float)_objective.ProgressCurrent / _objective.ProgressComplete : 0f;
            Color fill     = _state == CardState.Claimed ? Theme.ClaimedGreen * 0.8f : _state == CardState.Completed ? Theme.Gold : Theme.ProgressBlue;
            spriteBatch.ProgressBar(this, new Rectangle(innerRight - _rightWidth, Pad + 26, _rightWidth, BarHeight), fraction, fill);
        }
    }
}
