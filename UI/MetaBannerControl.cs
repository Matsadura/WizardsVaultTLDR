using System;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using WizardsVaultGuide.Models;
using WizardsVaultGuide.Services;

namespace WizardsVaultGuide.UI {

    /// <summary>Summary card for the daily / weekly meta chest.</summary>
    internal class MetaBannerControl : Control {

        private const int Pad = 12;
        public const int BannerHeight = 78;

        private readonly VaultPeriod   _period;
        private readonly VaultResponse _data;

        public MetaBannerControl(VaultPeriod period, VaultResponse data) {
            _period = period;
            _data   = data;
            Height  = BannerHeight;
        }

        protected override void Paint(SpriteBatch spriteBatch, Rectangle bounds) {
            bool   complete = _data.MetaProgressCurrent >= _data.MetaProgressComplete;
            bool   claimed  = _data.MetaRewardClaimed;
            Color  accent   = claimed ? Theme.ClaimedGreen : complete ? Theme.ReadyGold : Theme.ProgressBlue;

            spriteBatch.FillRounded(this, bounds, Color.Black * 0.55f);
            if (complete && !claimed) spriteBatch.FillRounded(this, bounds, Theme.GoldTint);
            spriteBatch.OutlineRounded(this, bounds, complete && !claimed ? Theme.Gold * 0.9f : Theme.CardBorder);
            spriteBatch.Fill(this, new Rectangle(bounds.X, bounds.Y + 6, 3, bounds.Height - 12), accent);

            // Title row
            string title = $"{_period} Meta:  {_data.MetaProgressCurrent} / {_data.MetaProgressComplete}";
            var titleRect = new Rectangle(Pad + 4, Pad, bounds.Width - Pad * 2, 22);
            spriteBatch.DrawStringOnCtrl(this, title, Theme.Font18, titleRect, claimed ? Theme.TextMuted : Theme.TextPrimary,
                                         false, HorizontalAlignment.Left, VerticalAlignment.Middle);

            // Status badge
            string badge   = claimed ? "Claimed" : complete ? "Ready to Claim" : "In Progress";
            Color  badgeBg = claimed ? Theme.ClaimedGreen * 0.35f : complete ? Theme.ReadyGold : new Color(255, 255, 255) * 0.10f;
            Color  badgeFg = claimed ? Theme.TextTip : complete ? Theme.TextDark : Theme.TextTip;
            spriteBatch.Pill(this, bounds.Width - Pad, Pad + 1, 20, badge, Theme.Font12, badgeBg, badgeFg, alignRight: true);

            // Progress bar
            float fraction = _data.MetaProgressComplete > 0 ? (float)_data.MetaProgressCurrent / _data.MetaProgressComplete : 0f;
            spriteBatch.ProgressBar(this, new Rectangle(Pad + 4, 42, bounds.Width - Pad * 2 - 4, 8), fraction,
                                    claimed ? Theme.ClaimedGreen * 0.7f : complete ? Theme.ReadyGold : Theme.ProgressBlue);

            // Footer: reward + reset countdown
            var footer = new Rectangle(Pad + 4, 54, bounds.Width - Pad * 2 - 4, 18);
            if (_data.MetaRewardAstral > 0) {
                // "Meta reward 450 (icon)   |   620 (icon) left to earn", with the game's Astral Acclaim icon.
                int x = footer.X;
                x = Text(spriteBatch, "Meta reward ", x, footer);
                x = spriteBatch.AcclaimAmount(this, x, footer.Y, footer.Height, _data.MetaRewardAstral.ToString(), Theme.Font12, Theme.TextTip).Right;
                x = Text(spriteBatch, "   |   ", x, footer);
                x = spriteBatch.AcclaimAmount(this, x, footer.Y, footer.Height, AcclaimLeft().ToString(), Theme.Font12, Theme.TextTip).Right;
                Text(spriteBatch, " left to earn", x, footer);
            }
            spriteBatch.DrawStringOnCtrl(this, "Resets in " + FormatRemaining(VaultApiService.NextResetUtc(_period) - DateTime.UtcNow),
                                         Theme.Font12, footer, Theme.TextMuted, false, HorizontalAlignment.Right, VerticalAlignment.Middle);
        }

        private int Text(SpriteBatch spriteBatch, string text, int x, Rectangle row) {
            int w = (int)Math.Ceiling(Theme.Font12.MeasureString(text.Replace(' ', '_')).Width); // trailing spaces count
            spriteBatch.DrawStringOnCtrl(this, text, Theme.Font12, new Rectangle(x, row.Y, w + 2, row.Height), Theme.TextMuted,
                                         false, HorizontalAlignment.Left, VerticalAlignment.Middle);
            return x + w;
        }

        /// <summary>Acclaim still on the table this period: unclaimed objectives plus the unclaimed meta reward.</summary>
        private int AcclaimLeft() =>
            _data.Objectives.Where(o => !o.Claimed).Sum(o => o.Acclaim) + (_data.MetaRewardClaimed ? 0 : _data.MetaRewardAstral);

        private static string FormatRemaining(TimeSpan t) {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            if (t.TotalDays >= 1)  return $"{(int)t.TotalDays}d {t.Hours}h";
            if (t.TotalHours >= 1) return $"{(int)t.TotalHours}h {t.Minutes}m";
            return $"{t.Minutes}m";
        }
    }
}
