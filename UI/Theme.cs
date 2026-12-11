using System;
using System.Collections.Generic;
using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MonoGame.Extended.BitmapFonts;

namespace WizardsVaultTLDR.UI {

    /// <summary>Colors, fonts and drawing primitives shared by the module's controls.</summary>
    internal static class Theme {

        // Surfaces
        public static readonly Color CardBackground = Color.Black * 0.45f;
        public static readonly Color CardBorder     = new Color(255, 255, 255) * 0.10f;
        public static readonly Color Divider        = new Color(255, 255, 255) * 0.08f;
        public static readonly Color TrackBack      = new Color(255, 255, 255) * 0.12f;

        // Text
        public static readonly Color TextPrimary = Color.White;
        public static readonly Color TextTip     = new Color(0xDC, 0xDC, 0xDC);
        public static readonly Color TextMuted   = new Color(150, 150, 155);
        public static readonly Color TextDark    = new Color(28, 24, 16);

        // Accents
        public static readonly Color Gold         = new Color(0xE6, 0xB8, 0x4C);
        public static readonly Color ReadyGold    = new Color(0xF5, 0xC5, 0x42);
        public static readonly Color GoldTint     = new Color(0xE6, 0xB8, 0x4C) * 0.07f;
        public static readonly Color ClaimedGreen = new Color(118, 158, 120);
        public static readonly Color ProgressBlue = new Color(84, 160, 226);
        public static readonly Color Link         = new Color(120, 200, 230);
        public static readonly Color LinkCode     = new Color(120, 200, 230) * 0.60f;
        public static readonly Color RowStripe    = new Color(255, 255, 255) * 0.035f;

        // Tracks
        public static readonly Color TrackPve = new Color(32, 160, 150);
        public static readonly Color TrackPvp = new Color(196, 48, 68);
        public static readonly Color TrackWvw = new Color(226, 140, 30);

        public static Color TrackColor(string track) {
            switch ((track ?? "").ToLowerInvariant()) {
                case "pvp": return TrackPvp;
                case "wvw": return TrackWvw;
                default:    return TrackPve;
            }
        }

        public static string TrackLabel(string track) {
            switch ((track ?? "").ToLowerInvariant()) {
                case "pvp": return "PvP";
                case "wvw": return "WvW";
                default:    return "PvE";
            }
        }

        // Game textures, by asset id.
        public static readonly AsyncTexture2D EmblemTexture   = AsyncTexture2D.FromAssetId(3594051); // Wizard's Vault
        public static readonly AsyncTexture2D AcclaimTexture  = AsyncTexture2D.FromAssetId(3124964); // Astral Acclaim
        public static readonly AsyncTexture2D WaypointTexture = AsyncTexture2D.FromAssetId(157353);
        public static readonly AsyncTexture2D PoiTexture      = AsyncTexture2D.FromAssetId(97461);

        // The game's achievement category icons for the Wizard's Vault.
        private static readonly AsyncTexture2D DailyTexture   = AsyncTexture2D.FromAssetId(42684);
        private static readonly AsyncTexture2D WeeklyTexture  = AsyncTexture2D.FromAssetId(602781);
        private static readonly AsyncTexture2D SpecialTexture = AsyncTexture2D.FromAssetId(3124848); // The Wizard's Tower

        public static AsyncTexture2D PeriodIcon(WizardsVaultTLDR.Models.VaultPeriod period) {
            switch (period) {
                case WizardsVaultTLDR.Models.VaultPeriod.Weekly:  return WeeklyTexture;
                case WizardsVaultTLDR.Models.VaultPeriod.Special: return SpecialTexture;
                default:                                           return DailyTexture;
            }
        }

        public static BitmapFont Font12 => GameService.Content.DefaultFont12;
        public static BitmapFont Font14 => GameService.Content.DefaultFont14;
        public static BitmapFont Font16 => GameService.Content.DefaultFont16;
        public static BitmapFont Font18 => GameService.Content.DefaultFont18;

        // ------------------------------------------------------------------ primitives

        public static void Fill(this SpriteBatch sb, Control ctrl, Rectangle r, Color color) {
            if (r.Width <= 0 || r.Height <= 0) return;
            sb.DrawOnCtrl(ctrl, ContentService.Textures.Pixel, r, color);
        }

        public static void Outline(this SpriteBatch sb, Control ctrl, Rectangle r, Color color, int t = 1) {
            sb.Fill(ctrl, new Rectangle(r.Left, r.Top, r.Width, t), color);
            sb.Fill(ctrl, new Rectangle(r.Left, r.Bottom - t, r.Width, t), color);
            sb.Fill(ctrl, new Rectangle(r.Left, r.Top + t, t, r.Height - 2 * t), color);
            sb.Fill(ctrl, new Rectangle(r.Right - t, r.Top + t, t, r.Height - 2 * t), color);
        }

        /// <summary>Filled rectangle with 2px chamfered corners; the slices don't overlap, so translucent colors stay even.</summary>
        public static void FillRounded(this SpriteBatch sb, Control ctrl, Rectangle r, Color color) {
            if (r.Width < 6 || r.Height < 6) { sb.Fill(ctrl, r, color); return; }
            sb.Fill(ctrl, new Rectangle(r.X + 2, r.Y,              r.Width - 4, 1), color);
            sb.Fill(ctrl, new Rectangle(r.X + 1, r.Y + 1,          r.Width - 2, 1), color);
            sb.Fill(ctrl, new Rectangle(r.X,     r.Y + 2,          r.Width,     r.Height - 4), color);
            sb.Fill(ctrl, new Rectangle(r.X + 1, r.Bottom - 2,     r.Width - 2, 1), color);
            sb.Fill(ctrl, new Rectangle(r.X + 2, r.Bottom - 1,     r.Width - 4, 1), color);
        }

        /// <summary>1px outline following the same chamfered shape as <see cref="FillRounded"/>.</summary>
        public static void OutlineRounded(this SpriteBatch sb, Control ctrl, Rectangle r, Color color) {
            if (r.Width < 6 || r.Height < 6) { sb.Outline(ctrl, r, color); return; }
            sb.Fill(ctrl, new Rectangle(r.X + 2,     r.Y,          r.Width - 4, 1), color);
            sb.Fill(ctrl, new Rectangle(r.X + 2,     r.Bottom - 1, r.Width - 4, 1), color);
            sb.Fill(ctrl, new Rectangle(r.X,         r.Y + 2,      1, r.Height - 4), color);
            sb.Fill(ctrl, new Rectangle(r.Right - 1, r.Y + 2,      1, r.Height - 4), color);
            sb.Fill(ctrl, new Rectangle(r.X + 1,     r.Y + 1,      1, 1), color);
            sb.Fill(ctrl, new Rectangle(r.Right - 2, r.Y + 1,      1, 1), color);
            sb.Fill(ctrl, new Rectangle(r.X + 1,     r.Bottom - 2, 1, 1), color);
            sb.Fill(ctrl, new Rectangle(r.Right - 2, r.Bottom - 2, 1, 1), color);
        }

        public static void ProgressBar(this SpriteBatch sb, Control ctrl, Rectangle r, float fraction, Color fill) {
            sb.Fill(ctrl, r, TrackBack);
            int w = (int)Math.Round(r.Width * MathHelper.Clamp(fraction, 0f, 1f));
            sb.Fill(ctrl, new Rectangle(r.X, r.Y, w, r.Height), fill);
        }

        /// <summary>Small 8x7 checkmark drawn from pixels (the bitmap fonts don't include U+2713).</summary>
        public static void Checkmark(this SpriteBatch sb, Control ctrl, int x, int y, Color color) {
            int[,] points = { { 0, 3 }, { 1, 4 }, { 2, 5 }, { 3, 4 }, { 4, 3 }, { 5, 2 }, { 6, 1 }, { 7, 0 } };
            for (int i = 0; i < points.GetLength(0); i++) {
                sb.Fill(ctrl, new Rectangle(x + points[i, 0], y + points[i, 1], 2, 2), color);
            }
        }

        /// <summary>The game's waypoint marker.</summary>
        public static void WaypointIcon(this SpriteBatch sb, Control ctrl, Rectangle r, bool hot) =>
            sb.DrawOnCtrl(ctrl, WaypointTexture, r, hot ? Color.White : Color.White * 0.9f);

        /// <summary>The game's point-of-interest marker (its texture has a wide transparent margin, so draw it larger).</summary>
        public static void PoiIcon(this SpriteBatch sb, Control ctrl, Rectangle r, bool hot) =>
            sb.DrawOnCtrl(ctrl, PoiTexture, new Rectangle(r.X - r.Width / 2, r.Y - r.Height / 2, r.Width * 2, r.Height * 2),
                          hot ? Color.White : Color.White * 0.9f);

        public static int AmountWidth(BitmapFont font, string amount, int iconSize) =>
            (int)Math.Ceiling(font.MeasureString(amount).Width) + 2 + iconSize;

        /// <summary>A number followed by the Astral Acclaim icon, as the game shows rewards. Returns its bounds.</summary>
        public static Rectangle AcclaimAmount(this SpriteBatch sb, Control ctrl, int x, int y, int height, string amount,
                                        BitmapFont font, Color color, bool alignRight = false) {
            int iconSize = height;
            int w = AmountWidth(font, amount, iconSize);
            var r = new Rectangle(alignRight ? x - w : x, y, w, height);
            sb.DrawStringOnCtrl(ctrl, amount, font, new Rectangle(r.X, r.Y, w - iconSize - 2, height), color, false,
                                HorizontalAlignment.Left, VerticalAlignment.Middle);
            sb.DrawOnCtrl(ctrl, AcclaimTexture, new Rectangle(r.Right - iconSize, r.Y, iconSize, iconSize));
            return r;
        }

        public static int PillWidth(BitmapFont font, string text, int padding = 8) =>
            (int)Math.Ceiling(font.MeasureString(text).Width) + padding * 2;

        /// <summary>Draws a compact label pill and returns its bounds.</summary>
        public static Rectangle Pill(this SpriteBatch sb, Control ctrl, int x, int y, int height, string text,
                                     BitmapFont font, Color background, Color foreground, bool alignRight = false) {
            int w = PillWidth(font, text);
            var r = new Rectangle(alignRight ? x - w : x, y, w, height);
            sb.FillRounded(ctrl, r, background);
            sb.DrawStringOnCtrl(ctrl, text, font, r, foreground, false, HorizontalAlignment.Center, VerticalAlignment.Middle);
            return r;
        }

        /// <summary>Word-wraps text to a width and returns the lines (blank paragraphs preserved).</summary>
        public static List<string> Wrap(BitmapFont font, string text, int width) {
            var lines = new List<string>();
            if (string.IsNullOrEmpty(text) || width <= 10) return lines;
            foreach (string paragraph in text.Split('\n')) {
                string wrapped = DrawUtil.WrapText(font, paragraph, width);
                lines.AddRange(wrapped.Split('\n'));
            }
            return lines;
        }

        /// <summary>Shortens a single line to fit a width, replacing the tail with an ellipsis.</summary>
        public static string Ellipsize(BitmapFont font, string text, int width) {
            if (string.IsNullOrEmpty(text) || width <= 0) return string.Empty;
            if (font.MeasureString(text).Width <= width) return text;

            const string ellipsis = "...";
            int available = width - (int)Math.Ceiling(font.MeasureString(ellipsis).Width);
            if (available <= 0) return ellipsis;

            int low = 0, high = text.Length;
            while (low < high) {
                int middle = (low + high + 1) / 2;
                if (font.MeasureString(text.Substring(0, middle)).Width <= available) low = middle;
                else high = middle - 1;
            }

            return text.Substring(0, low).TrimEnd() + ellipsis;
        }
    }
}
