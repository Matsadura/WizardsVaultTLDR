using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Input;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace WizardsVaultGuide.UI {

    /// <summary>Minimal flat button used for the segmented tabs and the toolbar actions.</summary>
    internal class FlatButton : Control {

        private string _text = "";
        private bool   _selected;

        public string Text     { get => _text;     set => SetProperty(ref _text, value ?? ""); }
        public bool   Selected { get => _selected; set => SetProperty(ref _selected, value); }

        /// <summary>Segmented tabs show a gold underline when selected; toolbar buttons don't.</summary>
        public bool IsSegment { get; set; }

        protected override void Paint(SpriteBatch spriteBatch, Rectangle bounds) {
            Color bg = _selected  ? new Color(255, 255, 255) * 0.16f
                     : MouseOver  ? new Color(255, 255, 255) * 0.10f
                     :              Color.Black * 0.40f;

            spriteBatch.FillRounded(this, bounds, bg);

            if (IsSegment && _selected) {
                spriteBatch.Fill(this, new Rectangle(bounds.X + 6, bounds.Bottom - 2, bounds.Width - 12, 2), Theme.Gold);
            } else if (MouseOver) {
                spriteBatch.OutlineRounded(this, bounds, new Color(255, 255, 255) * 0.18f);
            }

            Color fg = !Enabled ? Theme.TextMuted : _selected || MouseOver ? Theme.TextPrimary : Theme.TextTip;
            spriteBatch.DrawStringOnCtrl(this, _text, Theme.Font14, bounds, fg, false,
                                         HorizontalAlignment.Center, VerticalAlignment.Middle);
        }

        protected override void OnClick(MouseEventArgs e) {
            if (Enabled) base.OnClick(e);
        }
    }
}
