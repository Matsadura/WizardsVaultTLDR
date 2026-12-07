using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MonoGame.Extended.BitmapFonts;
using WizardsVaultGuide.Services;

namespace WizardsVaultGuide.UI {

    /// <summary>A clickable chat link inside laid-out rich text.</summary>
    internal class LinkHotspot {
        public string          Label    { get; set; }
        public string          ChatLink { get; set; }
        public List<Rectangle> Areas    { get; } = new List<Rectangle>();

        public bool Contains(Point p) => Areas.Exists(r => r.Contains(p));
    }

    /// <summary>
    /// Word-wrapped text where waypoint / point-of-interest markers (see <see cref="WikitextParser.Mark"/>)
    /// become link pieces: a map marker, the place name and its chat code, all one click target.
    /// Coordinates are relative to the owning control.
    /// </summary>
    internal class RichTextBlock {

        public enum PieceKind { Text, WaypointIcon, PoiIcon }

        public class Piece {
            public PieceKind   Kind;
            public Rectangle   Bounds;
            public string      Text;
            public BitmapFont  Font;
            public Color       Color;
            public LinkHotspot Link;
        }

        private class Token {
            public PieceKind   Kind;
            public string      Text;
            public BitmapFont  Font;
            public Color       Color;
            public LinkHotspot Link;
            public bool        SpaceBefore;
            public bool        StickToNext;
            public bool        LineBreak;
            public int         Width;
        }

        private const int IconSize = 16;

        private static readonly Regex Marker = new Regex(@"\u0001(.)([^\u0002]*)\u0002", RegexOptions.Compiled);

        public List<Piece>       Pieces { get; } = new List<Piece>();
        public List<LinkHotspot> Links  { get; } = new List<LinkHotspot>();
        public int               Height { get; private set; }

        public static RichTextBlock Layout(string marked, Point origin, int width, BitmapFont font, Color textColor,
                                           IReadOnlyDictionary<string, string> chatLinks, int lineGap = 3) {
            var block  = new RichTextBlock();
            var tokens = Tokenize(marked ?? "", font, textColor, chatLinks, block.Links);
            if (tokens.Count == 0) return block;

            int lineHeight = font.LineHeight;
            int spaceWidth = SpaceWidth(font);
            int x = 0, y = 0;

            for (int i = 0; i < tokens.Count; i++) {
                var t = tokens[i];
                if (t.LineBreak) { x = 0; y += lineHeight + lineGap; continue; }

                // Tokens glued together (icon + first word of a link) wrap as one group.
                int groupWidth = t.Width;
                for (int j = i; j < tokens.Count - 1 && tokens[j].StickToNext; j++) {
                    groupWidth += (tokens[j + 1].SpaceBefore ? spaceWidth : 0) + tokens[j + 1].Width;
                }

                int lead = x > 0 && t.SpaceBefore ? spaceWidth : 0;
                if (x > 0 && x + lead + groupWidth > width) {
                    x = 0; y += lineHeight + lineGap; lead = 0;
                }
                x += lead;

                int h  = t.Kind == PieceKind.Text ? t.Font.LineHeight : IconSize;
                int dy = (lineHeight - h) / 2;
                var bounds = new Rectangle(origin.X + x, origin.Y + y + dy, t.Width, h);

                block.Pieces.Add(new Piece { Kind = t.Kind, Bounds = bounds, Text = t.Text, Font = t.Font, Color = t.Color, Link = t.Link });

                if (t.Link != null) {
                    // One hit area per piece, padded to the full line height and including the gap before it.
                    int hitLeft = origin.X + x - lead;
                    t.Link.Areas.Add(new Rectangle(hitLeft, origin.Y + y, bounds.Right - hitLeft, lineHeight));
                }
                x += t.Width;
            }

            block.Height = y + lineHeight;
            return block;
        }

        private static List<Token> Tokenize(string marked, BitmapFont font, Color textColor,
                                            IReadOnlyDictionary<string, string> chatLinks, List<LinkHotspot> links) {
            var tokens = new List<Token>();
            int pos = 0;
            bool spaceBefore = false;

            void AddText(string text, BitmapFont f, Color color, LinkHotspot link) {
                string[] lines = text.Split('\n');
                for (int li = 0; li < lines.Length; li++) {
                    if (li > 0) { tokens.Add(new Token { LineBreak = true }); spaceBefore = false; }
                    string line = lines[li];
                    int k = 0;
                    while (k < line.Length) {
                        if (line[k] == ' ') { spaceBefore = true; k++; continue; }
                        int end = line.IndexOf(' ', k);
                        if (end < 0) end = line.Length;
                        string word = line.Substring(k, end - k);
                        tokens.Add(new Token {
                            Kind = PieceKind.Text, Text = word, Font = f, Color = color, Link = link,
                            SpaceBefore = spaceBefore, Width = Measure(f, word)
                        });
                        spaceBefore = false;
                        k = end;
                    }
                }
            }

            foreach (Match m in Marker.Matches(marked)) {
                if (m.Index > pos) AddText(marked.Substring(pos, m.Index - pos), font, textColor, null);
                pos = m.Index + m.Length;

                char   kind    = m.Groups[1].Value[0];
                string payload = m.Groups[2].Value;
                string display = WikitextParser.DisplayName(kind, payload);

                string code = kind == WikitextParser.KindChatLink ? payload
                            : chatLinks != null && chatLinks.TryGetValue(payload, out string c) ? c
                            : null;

                if (code == null) {
                    // Unresolved place: plain text, but still recognisable.
                    AddText(display, font, Theme.TextPrimary, null);
                    continue;
                }

                var link = new LinkHotspot { Label = display, ChatLink = code };
                links.Add(link);

                if (kind != WikitextParser.KindChatLink) {
                    tokens.Add(new Token {
                        Kind = kind == WikitextParser.KindPoi ? PieceKind.PoiIcon : PieceKind.WaypointIcon,
                        Link = link, SpaceBefore = spaceBefore, StickToNext = true, Width = IconSize + 4
                    });
                    spaceBefore = false;
                    AddText(display, font, Theme.Link, link);
                    spaceBefore = true;
                }
                AddText(code, Theme.Font12, Theme.LinkCode, link);
            }
            if (pos < marked.Length) AddText(marked.Substring(pos), font, textColor, null);

            return tokens;
        }

        private static int Measure(BitmapFont font, string text) => (int)Math.Ceiling(font.MeasureString(text).Width);

        // MeasureString can ignore trailing whitespace, so derive the space advance from a pair of words.
        private static int SpaceWidth(BitmapFont font) => Math.Max(3, Measure(font, "a a") - Measure(font, "aa"));

        // ------------------------------------------------------------------ paint

        public void Paint(SpriteBatch sb, Control ctrl, LinkHotspot hovered) {
            foreach (var p in Pieces) {
                bool hot = p.Link != null && p.Link == hovered;
                switch (p.Kind) {
                    case PieceKind.WaypointIcon:
                        sb.WaypointIcon(ctrl, new Rectangle(p.Bounds.X, p.Bounds.Y, IconSize, IconSize), hot);
                        break;
                    case PieceKind.PoiIcon:
                        sb.PoiIcon(ctrl, new Rectangle(p.Bounds.X, p.Bounds.Y, IconSize, IconSize), hot);
                        break;
                    default:
                        Color color = hot ? Color.White : p.Color;
                        sb.DrawStringOnCtrl(ctrl, p.Text, p.Font, p.Bounds, color, false,
                                            HorizontalAlignment.Left, VerticalAlignment.Top);
                        if (hot) sb.Fill(ctrl, new Rectangle(p.Bounds.X, p.Bounds.Bottom, p.Bounds.Width, 1), Theme.Link * 0.8f);
                        break;
                }
            }
        }
    }
}
