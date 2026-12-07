using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using WizardsVaultGuide.Models;

namespace WizardsVaultGuide.Services {

    /// <summary>
    /// Parses the wikitext of "Wizard's Vault/Easy objectives".
    ///
    /// The page holds one wikitable per section ("== Daily ==", "== Weekly =="), with the columns
    /// Objective | Waypoint | Notes. An objective with several tips spans rows via rowspan="N",
    /// so its follow-up rows only carry the Waypoint and Notes cells:
    /// <code>
    /// |- class="line-top"
    /// | rowspan="2" style="..." | Catch 5 [[Fish (consumable)|Fish]] || {{waypoint|Village Waypoint}} || Anywhere in open water...
    /// |-
    /// | {{point of interest|Danika's Respite}} || [[Deep Fishing Hole]] in [[Arborstone]]
    /// </code>
    /// Notes may continue over several lines until the next row marker.
    /// Waypoints are referenced by name ({{waypoint|Name}}) and resolved to chat links separately.
    /// </summary>
    public static class WikitextParser {

        public static readonly Regex ChatLinkRegex = new Regex(@"\[&[A-Za-z0-9+/=]+\]", RegexOptions.Compiled);

        private static readonly Regex PlaceTemplateRegex = new Regex(
            @"\{\{\s*(?:waypoint|point of interest|poi)\s*\|\s*([^|}]+?)\s*(?:\|[^}]*)?\}\}",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex RowspanRegex   = new Regex(@"rowspan\s*=\s*""?(\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex InnerTemplate  = new Regex(@"\{\{([^{}]*)\}\}", RegexOptions.Compiled);
        private static readonly Regex PipedLink      = new Regex(@"\[\[([^\[\]|]*)\|([^\[\]]*)\]\]", RegexOptions.Compiled);
        private static readonly Regex PlainLink      = new Regex(@"\[\[:?([^\[\]]*)\]\]", RegexOptions.Compiled);
        private static readonly Regex ExternalLink   = new Regex(@"\[(?:https?:)?//[^\s\]]+(?:\s+([^\]]*))?\]", RegexOptions.Compiled);
        private static readonly Regex RefTag         = new Regex(@"<ref[^>/]*/>|<ref[^>]*>.*?</ref>", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        private static readonly Regex BrTag          = new Regex(@"<br\s*/?>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex AnyTag         = new Regex(@"<[^>]+>", RegexOptions.Compiled);
        private static readonly Regex Disambiguation = new Regex(@"\s*\([^)]*\)\s*$", RegexOptions.Compiled);
        private static readonly Regex SpaceRun       = new Regex(@"[ \t]+", RegexOptions.Compiled);
        private static readonly Regex BlankLines     = new Regex(@"\n\s*\n+", RegexOptions.Compiled);

        // Templates that only add decoration (icons, maintenance banners) and carry no readable text.
        private static readonly HashSet<string> DroppedTemplates = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "icon", "map icon", "verify", "bug", "outdated", "otheruses", "otheruses redirect", "slash wiki",
            "stdt", "clear", "anchor", "main", "see also", "cn", "citation needed", "!"
        };

        // Templates whose second argument, when present, is the display text.
        private static readonly HashSet<string> DisplayTextIsSecondArg = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "item icon", "skill icon", "trait icon", "item", "skill"
        };

        // ------------------------------------------------------------------ table parsing

        public static List<WikiGuideEntry> Parse(string wikitext) {
            var entries = new List<WikiGuideEntry>();
            if (string.IsNullOrWhiteSpace(wikitext)) return entries;

            VaultPeriod?   section     = null;
            bool           inTable     = false;
            WikiGuideEntry current     = null;
            int            rowspanLeft = 0;
            var            cells       = new List<string>();

            void FlushRow() {
                if (cells.Count == 0 || section == null) { cells.Clear(); return; }

                var parsed = cells.Select(SplitAttributes).ToList();
                cells.Clear();

                string location, notes;
                if (rowspanLeft > 0 && current != null && parsed.Count <= 2) {
                    // Continuation row of a multi-tip objective.
                    rowspanLeft--;
                    location = parsed[0].content;
                    notes    = parsed.Count > 1 ? parsed[1].content : "";
                } else if (parsed.Count >= 2) {
                    string title = Clean(parsed[0].content);
                    if (string.IsNullOrWhiteSpace(title)) return;

                    var m = RowspanRegex.Match(parsed[0].attributes);
                    rowspanLeft = (m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 1) - 1;

                    current = new WikiGuideEntry { Title = title, Period = section.Value };
                    entries.Add(current);

                    location = parsed[1].content;
                    notes    = parsed.Count > 2 ? string.Join(" ", parsed.Skip(2).Select(p => p.content)) : "";
                } else {
                    return;
                }

                var tip = BuildTip(location, notes);
                if (tip != null) current.Tips.Add(tip);
            }

            foreach (string rawLine in wikitext.Replace("\r\n", "\n").Split('\n')) {
                string line = rawLine.TrimEnd();

                if (line.StartsWith("==")) {
                    FlushRow();
                    string heading = line.Trim('=', ' ');
                    section = heading.Equals("Daily", StringComparison.OrdinalIgnoreCase)  ? VaultPeriod.Daily
                            : heading.Equals("Weekly", StringComparison.OrdinalIgnoreCase) ? VaultPeriod.Weekly
                            : (VaultPeriod?)null;
                    inTable     = false;
                    current     = null;
                    rowspanLeft = 0;
                    continue;
                }

                if (section == null) continue;

                if (line.StartsWith("{|")) { inTable = true; continue; }
                if (!inTable) continue;
                if (line.StartsWith("|}")) { FlushRow(); inTable = false; continue; }
                if (line.StartsWith("|-")) { FlushRow(); continue; }
                if (line.StartsWith("!"))  { cells.Clear(); continue; } // header row
                if (line.StartsWith("|"))  { cells.AddRange(SplitCells(line.Substring(1))); continue; }

                // Multi-line cell content: belongs to the last cell of the row.
                if (cells.Count > 0) cells[cells.Count - 1] += "\n" + line;
            }
            FlushRow();

            return entries;
        }

        private static WikiTip BuildTip(string rawLocation, string rawNotes) {
            var tip = new WikiTip {
                Location = Clean(rawLocation, keepPlaceLinks: true),
                Text     = Clean(rawNotes, keepPlaceLinks: true)
            };

            foreach (string raw in new[] { rawLocation, rawNotes }) {
                foreach (Match m in PlaceTemplateRegex.Matches(raw)) {
                    string name = WebUtility.HtmlDecode(m.Groups[1].Value).Trim();
                    if (name.Length > 0 && !tip.PlaceNames.Contains(name)) tip.PlaceNames.Add(name);
                }
                foreach (Match m in ChatLinkRegex.Matches(raw)) {
                    if (!tip.RawChatLinks.Contains(m.Value)) tip.RawChatLinks.Add(m.Value);
                }
            }

            bool empty = tip.Location.Length == 0 && tip.Text.Length == 0 && tip.RawChatLinks.Count == 0;
            return empty ? null : tip;
        }

        /// <summary>Splits a table row line on "||", ignoring separators inside {{templates}} and [[links]].</summary>
        internal static List<string> SplitCells(string line) {
            var result = new List<string>();
            var sb     = new StringBuilder();
            int depth  = 0;

            for (int i = 0; i < line.Length; i++) {
                char c    = line[i];
                char next = i + 1 < line.Length ? line[i + 1] : '\0';

                if ((c == '{' && next == '{') || (c == '[' && next == '[')) { depth++; sb.Append(c).Append(next); i++; continue; }
                if ((c == '}' && next == '}') || (c == ']' && next == ']')) { depth = Math.Max(0, depth - 1); sb.Append(c).Append(next); i++; continue; }
                if (depth == 0 && c == '|' && next == '|') { result.Add(sb.ToString()); sb.Clear(); i++; continue; }

                sb.Append(c);
            }
            result.Add(sb.ToString());
            return result;
        }

        /// <summary>Separates a cell's leading HTML attributes (rowspan="2" style="..." | content) from its content.</summary>
        internal static (string attributes, string content) SplitAttributes(string cell) {
            int depth = 0;
            for (int i = 0; i < cell.Length; i++) {
                char c    = cell[i];
                char next = i + 1 < cell.Length ? cell[i + 1] : '\0';

                if ((c == '{' && next == '{') || (c == '[' && next == '[')) { depth++; i++; continue; }
                if ((c == '}' && next == '}') || (c == ']' && next == ']')) { depth = Math.Max(0, depth - 1); i++; continue; }

                if (depth == 0 && c == '|') {
                    string prefix = cell.Substring(0, i);
                    return prefix.Contains("=") ? (prefix, cell.Substring(i + 1)) : ("", cell);
                }
            }
            return ("", cell);
        }

        // ------------------------------------------------------------------ markup cleaning

        /// <summary>Turns wikitext into plain readable text.</summary>
        // Inline link markers kept in tip text: MarkStart + kind + payload + MarkEnd.
        public const char MarkStart = '\u0001', MarkEnd = '\u0002';
        public const char KindWaypoint = 'W', KindPoi = 'P', KindChatLink = 'C';

        private static readonly Regex MarkerRegex = new Regex(@"\u0001(.)([^\u0002]*)\u0002", RegexOptions.Compiled);

        public static string Mark(char kind, string payload) => MarkStart + kind.ToString() + payload + MarkEnd;

        /// <summary>Replaces inline link markers with their plain display text.</summary>
        public static string StripMarkers(string s) =>
            string.IsNullOrEmpty(s) ? s ?? "" : MarkerRegex.Replace(s, m => DisplayName(m.Groups[1].Value[0], m.Groups[2].Value));

        /// <summary>What a marker shows: the place name, "Waypoint" for numeric ids, or the chat link itself.</summary>
        public static string DisplayName(char kind, string payload) =>
            kind == KindChatLink ? payload
          : int.TryParse(payload, out _) ? (kind == KindPoi ? "Point of interest" : "Waypoint")
          : payload;

        /// <summary>
        /// Turns wikitext into plain readable text. With <paramref name="keepPlaceLinks"/>, waypoints, points of
        /// interest and literal chat links stay in the text as markers (see <see cref="Mark"/>) so the UI can make them clickable.
        /// </summary>
        public static string Clean(string wikitext, bool keepPlaceLinks = false) {
            if (string.IsNullOrEmpty(wikitext)) return "";

            string s = RefTag.Replace(wikitext, "");
            s = BrTag.Replace(s, "\n");
            s = AnyTag.Replace(s, "");

            // Links first, so "|" inside [[target|text]] doesn't split template arguments.
            s = PipedLink.Replace(s, "$2");
            s = PlainLink.Replace(s, m => m.Groups[1].Value.StartsWith("Category:", StringComparison.OrdinalIgnoreCase) ? "" : m.Groups[1].Value);
            s = ExternalLink.Replace(s, "$1");

            // Templates, innermost first.
            for (int guard = 0; guard < 10 && s.Contains("{{"); guard++) {
                string next = InnerTemplate.Replace(s, m => TemplateToText(m.Groups[1].Value, keepPlaceLinks));
                if (next == s) break;
                s = next;
            }

            s = s.Replace("'''", "").Replace("''", "");
            s = WebUtility.HtmlDecode(s);
            s = ToFontSafe(s);

            // Wiki bullet lines ("* foo") read better with a dash.
            s = Regex.Replace(s, @"(^|\n)\s*[*#]+\s*", "$1- ");

            s = SpaceRun.Replace(s, " ");
            s = Regex.Replace(s, @" *\n *", "\n");
            s = BlankLines.Replace(s, "\n");
            s = Regex.Replace(s, @"\s+([.,;:!?])", "$1");
            s = Regex.Replace(s, @"\s*\(see (?:the )?links?\)", "", RegexOptions.IgnoreCase); // refers to wiki links we don't show
            if (keepPlaceLinks) s = ChatLinkRegex.Replace(s, m => Mark(KindChatLink, m.Value));
            return s.Trim();
        }

        private static string TemplateToText(string inner, bool keepPlaceLinks) {
            var parts = inner.Split('|').Select(p => p.Trim()).ToList();
            string name = parts[0].ToLowerInvariant();
            var args = parts.Skip(1).Where(a => !a.Contains("=")).ToList();

            if (DroppedTemplates.Contains(name)) return "";

            switch (name) {
                case "coin":
                    return args.Count > 0 && long.TryParse(args[0], out long copper) ? FormatCoin(copper) : "";
                case "karma":
                    return args.Count > 0 ? args[0] + " karma" : "karma";
                case "waypoint":
                case "point of interest":
                case "poi":
                    if (keepPlaceLinks && args.Count > 0 && args[0].Length > 0) {
                        return Mark(name == "waypoint" ? KindWaypoint : KindPoi, WebUtility.HtmlDecode(args[0]).Trim());
                    }
                    return args.Count > 0 ? Disambiguation.Replace(args[0], "") : "";
                case "effect":
                case "event":
                case "heart":
                    return args.Count > 0 ? Disambiguation.Replace(args[0], "") : "";
            }

            if (DisplayTextIsSecondArg.Contains(name)) {
                if (args.Count > 1 && args[1].Length > 0) return args[1];
                return args.Count > 0 ? Disambiguation.Replace(args[0], "") : "";
            }

            if (args.Count > 0) return args[0];

            // Argument-less templates are boons/conditions ({{swiftness}}, {{might}}...).
            return name.Length > 0 ? char.ToUpperInvariant(name[0]) + name.Substring(1) : "";
        }

        private static string FormatCoin(long copper) {
            long g = copper / 10000, s = copper / 100 % 100, c = copper % 100;
            var bits = new List<string>();
            if (g > 0) bits.Add(g + "g");
            if (s > 0) bits.Add(s + "s");
            if (c > 0 || bits.Count == 0) bits.Add(c + "c");
            return string.Join(" ", bits);
        }

        /// <summary>Blish HUD's bitmap fonts cover Latin-1 only; swap typographic characters for safe ones.</summary>
        public static string ToFontSafe(string s) {
            return s.Replace('—', '-').Replace('–', '-').Replace('−', '-')
                    .Replace('‘', '\'').Replace('’', '\'')
                    .Replace('“', '"').Replace('”', '"')
                    .Replace(' ', ' ').Replace('\t', ' ')
                    .Replace("…", "...").Replace("•", "-");
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>Key used to match API titles with wiki titles.</summary>
        public static string NormalizeTitle(string title, bool ignoreNumbers = false) {
            if (string.IsNullOrEmpty(title)) return "";
            string s = title.ToLowerInvariant().Replace("&", " and ");
            s = Regex.Replace(s, @"\bthe\b", " ");
            if (!ignoreNumbers) return Regex.Replace(s, "[^a-z0-9]", "");

            // Loose form: no numbers, and plurals folded ("3 Fractals" vs "1 Fractal") — counts differ between seasons.
            var words = Regex.Split(s, "[^a-z]+").Where(w => w.Length > 0)
                             .Select(w => w.Length > 3 && w.EndsWith("s") && !w.EndsWith("ss") ? w.Substring(0, w.Length - 1) : w);
            return string.Concat(words);
        }

        /// <summary>Builds a point-of-interest/waypoint chat link: 0x04 followed by the id as little-endian uint32.</summary>
        public static string ChatLinkFromPoiId(int id) {
            var bytes = new byte[5];
            bytes[0] = 0x04;
            BitConverter.GetBytes(id).CopyTo(bytes, 1);
            if (!BitConverter.IsLittleEndian) Array.Reverse(bytes, 1, 4);
            return "[&" + Convert.ToBase64String(bytes) + "]";
        }
    }
}
