using System.Collections.Generic;
using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace WizardsVaultGuide.UI {

    /// <summary>Centered card explaining why there is nothing to show and what to do about it.</summary>
    internal class EmptyStateControl : Control {

        private const int Pad = 20, LineGap = 4;

        private readonly string _title;
        private readonly string _body;
        private readonly Color  _accent;

        private List<string> _lines = new List<string>();
        private int          _laidOutWidth = -1;

        public EmptyStateControl(string title, string body, Color accent) {
            _title  = title;
            _body   = body ?? "";
            _accent = accent;
            Height  = 120;
        }

        public override void RecalculateLayout() {
            if (Width == _laidOutWidth) return;
            _laidOutWidth = Width;
            _lines = Theme.Wrap(Theme.Font14, _body, Width - Pad * 2);
            Height = Pad + 26 + 10 + _lines.Count * (Theme.Font14.LineHeight + LineGap) + Pad;
        }

        protected override void Paint(SpriteBatch spriteBatch, Rectangle bounds) {
            spriteBatch.FillRounded(this, bounds, Theme.CardBackground);
            spriteBatch.OutlineRounded(this, bounds, Theme.CardBorder);
            spriteBatch.Fill(this, new Rectangle(bounds.Width / 2 - 20, Pad - 6, 40, 2), _accent);

            spriteBatch.DrawStringOnCtrl(this, _title, Theme.Font18, new Rectangle(Pad, Pad, bounds.Width - Pad * 2, 26),
                                         Theme.TextPrimary, false, HorizontalAlignment.Center, VerticalAlignment.Middle);

            int y = Pad + 26 + 10;
            foreach (string line in _lines) {
                spriteBatch.DrawStringOnCtrl(this, line, Theme.Font14, new Rectangle(Pad, y, bounds.Width - Pad * 2, Theme.Font14.LineHeight),
                                             Theme.TextMuted, false, HorizontalAlignment.Center, VerticalAlignment.Top);
                y += Theme.Font14.LineHeight + LineGap;
            }
        }
    }
}
