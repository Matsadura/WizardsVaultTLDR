using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using WizardsVaultGuide.Models;

namespace WizardsVaultGuide.Services {

    public class GuideMatch {
        public WikiGuideEntry Entry { get; set; }
        /// <summary>True when no wiki entry has this objective's title and the tips come from the closest similar one.</summary>
        public bool IsSimilar { get; set; }
    }

    /// <summary>Matches API objective titles (English) to wiki guide entries.</summary>
    public static class TitleMatcher {

        // Filler words that say nothing about what the objective asks for. Verbs ("defeat", "view") are kept on
        // purpose, so "Defeat enemies in X" never borrows the tips of "View a vista in X".
        private static readonly HashSet<string> Stopwords = new HashSet<string> {
            "the", "and", "any", "with", "while", "under", "using", "for", "from", "your", "per"
        };

        private const int MinKeywords = 3;

        public static GuideMatch Find(IEnumerable<WikiGuideEntry> entries, string title, VaultPeriod period) {
            var all = entries as IList<WikiGuideEntry> ?? entries.ToList();
            if (all.Count == 0 || string.IsNullOrEmpty(title)) return null;

            string exact = WikitextParser.NormalizeTitle(title);
            string loose = WikitextParser.NormalizeTitle(title, ignoreNumbers: true);

            // 1. Exact title, same period first. 2. Ignoring numbers and plurals, same period first.
            var hit = all.FirstOrDefault(e => e.Period == period && WikitextParser.NormalizeTitle(e.Title) == exact)
                   ?? all.FirstOrDefault(e => WikitextParser.NormalizeTitle(e.Title) == exact)
                   ?? all.FirstOrDefault(e => e.Period == period && WikitextParser.NormalizeTitle(e.Title, true) == loose)
                   ?? all.FirstOrDefault(e => WikitextParser.NormalizeTitle(e.Title, true) == loose);
            if (hit != null) return new GuideMatch { Entry = hit };

            // 3. A narrower wiki objective: every keyword of its title appears in this one, so its tips still
            //    apply ("Events in Heart of Maguuma" covers part of "Events in Heart of Maguuma or Events in Ascalon").
            //    Partial overlaps are rejected: "Clocktower Jumping Puzzle" must not borrow another puzzle's tips.
            var keywords = Keywords(title);

            var best = all
                .Select(e => (entry: e, words: Keywords(e.Title)))
                .Where(x => x.words.Count >= MinKeywords && x.words.IsSubsetOf(keywords))
                .OrderByDescending(x => x.words.Count)
                .ThenByDescending(x => x.entry.Period == period)
                .FirstOrDefault();

            return best.entry == null ? null : new GuideMatch { Entry = best.entry, IsSimilar = true };
        }

        /// <summary>Lower-case content words of a title, plurals folded, numbers and filler dropped.</summary>
        public static HashSet<string> Keywords(string title) {
            var words = Regex.Split((title ?? "").ToLowerInvariant().Replace("'s", ""), "[^a-z]+")
                             .Where(w => w.Length >= 3 && !Stopwords.Contains(w))
                             .Select(w => w.Length > 3 && w.EndsWith("s") && !w.EndsWith("ss") ? w.Substring(0, w.Length - 1) : w);
            return new HashSet<string>(words);
        }
    }
}
