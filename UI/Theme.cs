using System;
using System.Collections.Generic;
using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MonoGame.Extended.BitmapFonts;

namespace WizardsVaultGuide.UI {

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
        public static readonly Color Acclaim      = new Color(96, 132, 232);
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

        /// <summary>10x10 pixel diamond, like the in-game waypoint marker.</summary>
        public static void WaypointIcon(this SpriteBatch sb, Control ctrl, int x, int y, bool hot) {
            Color outer = hot ? new Color(140, 200, 255) : new Color(70, 140, 220);
            Color inner = hot ? Color.White : new Color(200, 230, 255);
            for (int r = 0; r < 10; r++) {
                int half = r < 5 ? r + 1 : 10 - r;              // 1..5..1
                sb.Fill(ctrl, new Rectangle(x + 5 - half, y + r, half * 2, 1), outer);
                int innerHalf = half - 3;
                if (innerHalf > 0) sb.Fill(ctrl, new Rectangle(x + 5 - innerHalf, y + r, innerHalf * 2, 1), inner);
            }
        }

        /// <summary>10x10 square marker for points of interest.</summary>
        public static void PoiIcon(this SpriteBatch sb, Control ctrl, int x, int y, bool hot) {
            sb.Fill(ctrl, new Rectangle(x + 1, y + 1, 8, 8), hot ? new Color(255, 190, 110) : new Color(214, 140, 60));
            sb.Fill(ctrl, new Rectangle(x + 3, y + 3, 4, 4), new Color(60, 36, 16));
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
    }
}
