using System;
using System.Threading.Tasks;
using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Input;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using WizardsVaultGuide.Models;

namespace WizardsVaultGuide.UI {

    /// <summary>Compact pill that copies a waypoint chat link to the clipboard.</summary>
    internal class WaypointPill : Control {

        private static readonly Logger Logger = Logger.GetLogger<WaypointPill>();

        public const int PillHeight = 22;
        private const int Pad = 8, Gap = 6;

        private readonly string _label;
        private readonly string _code;

        public WaypointPill(WikiWaypoint waypoint) {
            _label = ShortName(waypoint.Name);
            _code  = waypoint.ChatLink;

            int width = Theme.PillWidth(Theme.Font12, _label, Pad) + Gap + Theme.PillWidth(Theme.Font12, _code, 0);
            Size = new Point(width, PillHeight);
            BasicTooltipText = $"{waypoint.Name}\nClick to copy {_code}";
        }

        /// <summary>"Soulkeeper's Airship Waypoint" -> "Soulkeeper's Airship WP".</summary>
        private static string ShortName(string name) {
            if (string.IsNullOrEmpty(name)) return "Copy Waypoint";
            return name.EndsWith(" Waypoint", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 9) + " WP" : name;
        }

        protected override void Paint(SpriteBatch spriteBatch, Rectangle bounds) {
            spriteBatch.FillRounded(this, bounds, MouseOver ? Theme.Link * 0.30f : new Color(255, 255, 255) * 0.07f);
            spriteBatch.OutlineRounded(this, bounds, MouseOver ? Theme.Link * 0.85f : new Color(255, 255, 255) * 0.14f);

            int labelWidth = Theme.PillWidth(Theme.Font12, _label, Pad);
            var labelRect  = new Rectangle(bounds.X, bounds.Y, labelWidth, bounds.Height);
            var codeRect   = new Rectangle(labelRect.Right + Gap - Pad, bounds.Y, bounds.Width - labelWidth - Gap + Pad, bounds.Height);

            spriteBatch.DrawStringOnCtrl(this, _label, Theme.Font12, labelRect, MouseOver ? Color.White : Theme.TextTip,
                                         false, HorizontalAlignment.Center, VerticalAlignment.Middle);
            spriteBatch.DrawStringOnCtrl(this, _code, Theme.Font12, codeRect, Theme.Link,
                                         false, HorizontalAlignment.Left, VerticalAlignment.Middle);
        }

        protected override void OnClick(MouseEventArgs e) {
            base.OnClick(e);
            CopyAsync(_code);
        }

        private static async void CopyAsync(string code) {
            try {
                bool ok = await ClipboardUtil.WindowsClipboardService.SetTextAsync(code);
                ScreenNotification.ShowNotification(ok ? "Copied waypoint to clipboard!" : "Couldn't access the clipboard.",
                                                    ok ? ScreenNotification.NotificationType.Info : ScreenNotification.NotificationType.Warning);
            } catch (Exception ex) {
                Logger.Warn(ex, "Failed to copy waypoint chat link.");
                ScreenNotification.ShowNotification("Couldn't access the clipboard.", ScreenNotification.NotificationType.Warning);
            }
        }
    }
}
