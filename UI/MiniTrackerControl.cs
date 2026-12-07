using System;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Input;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using WizardsVaultGuide.Models;
using WizardsVaultGuide.Services;

namespace WizardsVaultGuide.UI {

    /// <summary>
    /// Small always-on-screen readout of daily / weekly meta progress and how many objectives are ready
    /// to claim. Drag to move (the position is saved); click to open the main window.
    /// </summary>
    internal class MiniTrackerControl : Control {

        private const int Pad = 8, RowHeight = 22, TrackerWidth = 220, DragThreshold = 4;

        private static readonly VaultPeriod[] Periods = { VaultPeriod.Daily, VaultPeriod.Weekly };

        private readonly VaultApiService     _vault;
        private readonly SettingEntry<Point> _position;

        private Point? _dragOffset;
        private Point  _pressPoint;
        private bool   _dragged;

        /// <summary>Raised on a click that wasn't a drag.</summary>
        public event EventHandler Activated;

        public MiniTrackerControl(VaultApiService vault, SettingEntry<Point> position) {
            _vault    = vault;
            _position = position;

            Parent           = GameService.Graphics.SpriteScreen;
            Size             = new Point(TrackerWidth, Pad * 2 + RowHeight * Periods.Length);
            Location         = position.Value;
            BasicTooltipText = "Wizard's Vault Guide\nClick to open - drag to move";
            ZIndex           = Screen.MENUUI_BASEINDEX;

            GameService.Input.Mouse.LeftMouseButtonReleased += OnGlobalLeftReleased;
        }

        // ------------------------------------------------------------------ dragging

        protected override void OnLeftMouseButtonPressed(MouseEventArgs e) {
            base.OnLeftMouseButtonPressed(e);
            _pressPoint = GameService.Input.Mouse.Position;
            _dragOffset = _pressPoint - Location;
            _dragged    = false;
        }

        // Blish HUD's own windows end drags on the global release event: the raw button state isn't
        // reliable while the game has focus, and the button can be released outside the control.
        private void OnGlobalLeftReleased(object sender, MouseEventArgs e) {
            if (_dragOffset == null) return;
            _dragOffset = null;

            if (_dragged) _position.Value = Location;
            else if (MouseOver) Activated?.Invoke(this, EventArgs.Empty);
        }

        protected override void DisposeControl() {
            GameService.Input.Mouse.LeftMouseButtonReleased -= OnGlobalLeftReleased;
            base.DisposeControl();
        }

        public override void DoUpdate(GameTime gameTime) {
            base.DoUpdate(gameTime);
            if (_dragOffset == null) return;

            var mouse = GameService.Input.Mouse.Position;
            if (!_dragged && Math.Abs(mouse.X - _pressPoint.X) + Math.Abs(mouse.Y - _pressPoint.Y) < DragThreshold) return;

            _dragged = true;
            var screen = GameService.Graphics.SpriteScreen.Size;
            var target = mouse - _dragOffset.Value;
            Location = new Point(MathHelper.Clamp(target.X, 0, Math.Max(0, screen.X - Width)),
                                 MathHelper.Clamp(target.Y, 0, Math.Max(0, screen.Y - Height)));
        }

        // ------------------------------------------------------------------ paint

        protected override void Paint(SpriteBatch spriteBatch, Rectangle bounds) {
            spriteBatch.FillRounded(this, bounds, Color.Black * 0.6f);
            spriteBatch.OutlineRounded(this, bounds, MouseOver ? new Color(255, 255, 255) * 0.25f : Theme.CardBorder);

            int y = Pad;
            foreach (var period in Periods) {
                PaintRow(spriteBatch, period, y);
                y += RowHeight;
            }
        }

        private void PaintRow(SpriteBatch spriteBatch, VaultPeriod period, int y) {
            spriteBatch.DrawOnCtrl(this, Theme.PeriodIcon(period), new Rectangle(Pad - 2, y + 1, RowHeight - 2, RowHeight - 2));
            var label = new Rectangle(Pad + RowHeight, y, 56, RowHeight);
            spriteBatch.DrawStringOnCtrl(this, period.ToString(), Theme.Font14, label, Theme.TextTip,
                                         false, HorizontalAlignment.Left, VerticalAlignment.Middle);

            var snapshot = _vault.GetSnapshot(period);
            var data     = snapshot.State == VaultLoadState.Ready ? snapshot.Data : null;
            var status   = new Rectangle(Width - Pad - 64, y, 64, RowHeight);

            if (data == null || data.MetaProgressComplete <= 0) {
                spriteBatch.DrawStringOnCtrl(this, "-", Theme.Font14, status, Theme.TextMuted,
                                             false, HorizontalAlignment.Right, VerticalAlignment.Middle);
                return;
            }

            bool  metaReady = data.MetaProgressCurrent >= data.MetaProgressComplete && !data.MetaRewardClaimed;
            int   toClaim   = data.Objectives.Count(o => o.IsComplete && !o.Claimed) + (metaReady ? 1 : 0);
            float fraction  = (float)data.MetaProgressCurrent / data.MetaProgressComplete;

            var bar = new Rectangle(label.Right + 4, y + RowHeight / 2 - 2, status.X - label.Right - 12, 4);
            spriteBatch.ProgressBar(this, bar, fraction,
                                    data.MetaRewardClaimed ? Theme.ClaimedGreen * 0.8f : metaReady ? Theme.ReadyGold : Theme.ProgressBlue);

            string text  = toClaim > 0 ? $"{toClaim} to claim" : $"{data.MetaProgressCurrent}/{data.MetaProgressComplete}";
            Color  color = toClaim > 0 ? Theme.ReadyGold : data.MetaRewardClaimed ? Theme.TextMuted : Theme.TextPrimary;
            spriteBatch.DrawStringOnCtrl(this, text, Theme.Font12, status, color, false,
                                         HorizontalAlignment.Right, VerticalAlignment.Middle);
        }
    }
}
