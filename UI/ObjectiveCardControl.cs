using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Input;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using WizardsVaultGuide.Models;

namespace WizardsVaultGuide.UI {

    /// <summary>
    /// One Wizard's Vault objective: header (title, track, progress, acclaim), the wiki tips,
    /// and copyable waypoint pills. Height follows the content for the current width.
    /// </summary>
    internal class ObjectiveCardControl : Container {

        private enum CardState { InProgress, Completed, Claimed }

        private const int Pad          = 12;
        private const int RightMinW    = 96;
        private const int BarHeight    = 4;
        private const int BadgeHeight  = 18;
        private const int LineGap      = 3;
        private const int ParagraphGap = 7;
        private const int CollapsedTips = 3;

        private readonly VaultObjective _objective;
        private readonly WikiGuideEntry _guide;
        private readonly CardState      _state;
        private readonly string         _counter;
        private readonly string         _acclaim;

        private bool _expanded;
        private int  _laidOutWidth = -1;

        // Layout results
        private List<string>        _titleLines = new List<string>();
        private readonly List<(int y, string text, Color color)> _bodyLines = new List<(int, string, Color)>();
        private int                 _rightWidth;
        private int                 _badgeY;
        private int                 _dividerY;
        private readonly List<WaypointPill> _pills = new List<WaypointPill>();

        /// <summary>Raised when the user expands or collapses the tip list.</summary>
        public event EventHandler<bool> ExpandedChanged;

        public int ObjectiveId => _objective.Id;

        public ObjectiveCardControl(VaultObjective objective, WikiGuideEntry guide, bool expanded) {
            _objective = objective;
            _guide     = guide;
            _expanded  = expanded;
            _state     = objective.Claimed ? CardState.Claimed : objective.IsComplete ? CardState.Completed : CardState.InProgress;
            _counter   = $"{Math.Min(objective.ProgressCurrent, objective.ProgressComplete)} / {objective.ProgressComplete}";
            _acclaim   = $"+{objective.Acclaim} AA";

            if (_state == CardState.Claimed) Opacity = 0.45f;
            Height = 80;
        }

        private int TipCount     => _guide?.Tips.Count ?? 0;
        private bool CanExpand   => TipCount > CollapsedTips;
        private int  VisibleTips => _expanded || !CanExpand ? TipCount : CollapsedTips;

        // ------------------------------------------------------------------ layout

        public override void RecalculateLayout() {
            if (Width <= 0 || Width == _laidOutWidth) return;
            _laidOutWidth = Width;

            int innerW = Width - Pad * 2;

            // Header, right side: "3 / 10  [+10 AA]" over a thin bar.
            int counterW = (int)Math.Ceiling(Theme.Font14.MeasureString(_counter).Width);
            _rightWidth  = Math.Max(RightMinW, counterW + 8 + Theme.PillWidth(Theme.Font12, _acclaim));

            // Header, left side: wrapped title, then track / state badges.
            _titleLines = Theme.Wrap(Theme.Font16, _objective.Title ?? "", innerW - _rightWidth - 14);
            if (_titleLines.Count == 0) _titleLines.Add("");
            int titleBottom = Pad + _titleLines.Count * Theme.Font16.LineHeight;
            _badgeY  = titleBottom + 6;
            int headerBottom = Math.Max(_badgeY + BadgeHeight, Pad + 24 + BarHeight);

            _dividerY = headerBottom + 10;
            int y = _dividerY + 10;

            // Body: wiki tips.
            _bodyLines.Clear();
            Color tipColor = _state == CardState.Claimed ? Theme.TextMuted : Theme.TextTip;
            var tips = _guide?.Tips.Take(VisibleTips).ToList() ?? new List<WikiTip>();

            if (tips.Count == 0) {
                foreach (string line in Theme.Wrap(Theme.Font14, "No wiki tip for this objective yet - it's usually completed through normal play.", innerW)) {
                    _bodyLines.Add((y, line, Theme.TextMuted * 0.85f));
                    y += Theme.Font14.LineHeight + LineGap;
                }
            } else {
                for (int i = 0; i < tips.Count; i++) {
                    string text = FormatTip(tips[i]);
                    bool bullet = TipCount > 1;
                    var lines = Theme.Wrap(Theme.Font14, text, innerW - (bullet ? 14 : 0));
                    for (int l = 0; l < lines.Count; l++) {
                        string prefix = !bullet ? "" : l == 0 ? "-  " : "   ";
                        _bodyLines.Add((y, prefix + lines[l], tipColor));
                        y += Theme.Font14.LineHeight + LineGap;
                    }
                    if (i < tips.Count - 1) y += ParagraphGap - LineGap;
                }

                if (CanExpand) {
                    y += 4;
                    string toggle = _expanded ? "Show fewer tips" : $"Show {TipCount - CollapsedTips} more tips";
                    _bodyLines.Add((y, toggle, Theme.Link * 0.9f));
                    y += Theme.Font14.LineHeight + LineGap;
                }
            }

            // Footer: waypoint pills for the visible tips, wrapped into rows.
            foreach (var pill in _pills) pill.Dispose();
            _pills.Clear();

            var waypoints = VisibleWaypoints(tips);
            if (waypoints.Count > 0) {
                y += 8;
                int x = Pad;
                foreach (var wp in waypoints) {
                    var pill = new WaypointPill(wp) { Parent = this };
                    if (x > Pad && x + pill.Width > Width - Pad) {
                        x  = Pad;
                        y += WaypointPill.PillHeight + 6;
                    }
                    pill.Location = new Point(x, y);
                    x += pill.Width + 6;
                    _pills.Add(pill);
                }
                y += WaypointPill.PillHeight;
            } else {
                y -= LineGap;
            }

            Height = y + Pad;
        }

        private static string FormatTip(WikiTip tip) {
            bool hasLocation = !string.IsNullOrEmpty(tip.Location) && !tip.Location.Equals("assorted", StringComparison.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(tip.Text)) return hasLocation ? "Go to " + tip.Location + "." : "";
            return hasLocation ? $"{tip.Location}: {tip.Text}" : tip.Text;
        }

        private List<WikiWaypoint> VisibleWaypoints(List<WikiTip> tips) {
            if (_guide == null) return new List<WikiWaypoint>();
            var names = new HashSet<string>(tips.SelectMany(t => t.PlaceNames), StringComparer.OrdinalIgnoreCase);
            var raws  = new HashSet<string>(tips.SelectMany(t => t.RawChatLinks));
            return _guide.Waypoints.Where(w => names.Contains(w.Name ?? "") || raws.Contains(w.ChatLink)).ToList();
        }

        // ------------------------------------------------------------------ input

        protected override void OnClick(MouseEventArgs e) {
            base.OnClick(e);
            if (!CanExpand) return;

            _expanded     = !_expanded;
            _laidOutWidth = -1;
            RecalculateLayout();
            ExpandedChanged?.Invoke(this, _expanded);
        }

        // ------------------------------------------------------------------ paint

        public override void PaintBeforeChildren(SpriteBatch spriteBatch, Rectangle bounds) {
            Color border = _state == CardState.Completed ? Theme.Gold
                         : MouseOver && CanExpand        ? new Color(255, 255, 255) * 0.20f
                         :                                 Theme.CardBorder;

            spriteBatch.FillRounded(this, bounds, Theme.CardBackground);
            if (_state == CardState.Completed) spriteBatch.FillRounded(this, bounds, Theme.GoldTint);
            spriteBatch.OutlineRounded(this, bounds, border);

            int innerRight = bounds.Width - Pad;

            // Title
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
            if (_state == CardState.Completed) {
                spriteBatch.Pill(this, trackRect.Right + 6, _badgeY, BadgeHeight, "Claim in Vault", Theme.Font12, Theme.Gold, Theme.TextDark);
            } else if (_state == CardState.Claimed) {
                // Leading spaces leave room for a pixel-drawn checkmark.
                var badge = spriteBatch.Pill(this, trackRect.Right + 6, _badgeY, BadgeHeight, "    Claimed",
                                             Theme.Font12, Theme.ClaimedGreen * 0.35f, Theme.TextTip);
                spriteBatch.Checkmark(this, badge.X + 8, badge.Y + 5, Theme.TextTip);
            }

            // Right block: counter + acclaim pill, thin bar beneath.
            var acclaimRect = spriteBatch.Pill(this, innerRight, Pad, 20, _acclaim, Theme.Font12,
                                               Theme.Acclaim * 0.30f, Color.Lerp(Theme.Acclaim, Color.White, 0.6f), alignRight: true);
            spriteBatch.DrawStringOnCtrl(this, _counter, Theme.Font14, new Rectangle(innerRight - _rightWidth, Pad, acclaimRect.X - (innerRight - _rightWidth) - 8, 20),
                                         _state == CardState.Claimed ? Theme.TextMuted : Theme.TextPrimary,
                                         false, HorizontalAlignment.Right, VerticalAlignment.Middle);

            float fraction = _objective.ProgressComplete > 0 ? (float)_objective.ProgressCurrent / _objective.ProgressComplete : 0f;
            Color fill     = _state == CardState.Claimed ? Theme.ClaimedGreen * 0.8f : _state == CardState.Completed ? Theme.Gold : Theme.ProgressBlue;
            spriteBatch.ProgressBar(this, new Rectangle(innerRight - _rightWidth, Pad + 26, _rightWidth, BarHeight), fraction, fill);

            // Divider + tips
            spriteBatch.Fill(this, new Rectangle(Pad, _dividerY, bounds.Width - Pad * 2, 1), Theme.Divider);
            foreach (var (y, text, color) in _bodyLines) {
                spriteBatch.DrawStringOnCtrl(this, text, Theme.Font14, new Rectangle(Pad, y, bounds.Width - Pad * 2, Theme.Font14.LineHeight),
                                             color, false, HorizontalAlignment.Left, VerticalAlignment.Top);
            }
        }
    }
}
