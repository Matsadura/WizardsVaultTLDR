using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using WizardsVaultTLDR.Models;

namespace WizardsVaultTLDR.Services {

    public class GuideMatch {
        public WikiGuideEntry Entry { get; set; }
        /// <summary>True when no wiki entry has this objective's title and the tips come from the closest similar one.</summary>
        public bool IsSimilar { get; set; }
    }

    /// <summary>
    /// Matches API objective titles (English) to wiki guide entries. The wiki titles are normalized once,
    /// when the matcher is built, not on every lookup.
    /// </summary>
    public class TitleMatcher {

        // Filler words that say nothing about what the objective asks for. Verbs ("defeat", "view") are kept on
        // purpose, so "Defeat enemies in X" never borrows the tips of "View a vista in X".
        private static readonly HashSet<string> Stopwords = new HashSet<string> {
            "the", "and", "any", "with", "while", "under", "using", "for", "from", "your", "per"
        };

        private const int MinKeywords = 3;

        private class Candidate {
            public WikiGuideEntry  Entry;
            public string          Exact;
            public string          Loose;
            public HashSet<string> Keywords;
        }

        private readonly List<Candidate> _candidates;

        public TitleMatcher(IEnumerable<WikiGuideEntry> entries) {
            _candidates = (entries ?? Enumerable.Empty<WikiGuideEntry>()).Select(e => new Candidate {
                Entry    = e,
                Exact    = WikitextParser.NormalizeTitle(e.Title),
                Loose    = WikitextParser.NormalizeTitle(e.Title, ignoreNumbers: true),
                Keywords = Keywords(e.Title)
            }).ToList();
        }

        public GuideMatch Find(string title, VaultPeriod period) {
            if (_candidates.Count == 0 || string.IsNullOrEmpty(title)) return null;

            string exact = WikitextParser.NormalizeTitle(title);
            string loose = WikitextParser.NormalizeTitle(title, ignoreNumbers: true);

            // 1. Exact title, same period first. 2. Ignoring numbers and plurals, same period first.
            var hit = _candidates.FirstOrDefault(c => c.Entry.Period == period && c.Exact == exact)
                   ?? _candidates.FirstOrDefault(c => c.Exact == exact)
                   ?? _candidates.FirstOrDefault(c => c.Entry.Period == period && c.Loose == loose)
                   ?? _candidates.FirstOrDefault(c => c.Loose == loose);
            if (hit != null) return new GuideMatch { Entry = hit.Entry };

            // 3. A narrower wiki objective: every keyword of its title appears in this one, so its tips still
            //    apply ("Events in Heart of Maguuma" covers part of "Events in Heart of Maguuma or Events in Ascalon").
            //    Partial overlaps are rejected: "Clocktower Jumping Puzzle" must not borrow another puzzle's tips.
            var keywords = Keywords(title);

            var best = _candidates
                .Where(c => c.Keywords.Count >= MinKeywords && c.Keywords.IsSubsetOf(keywords))
                .OrderByDescending(c => c.Keywords.Count)
                .ThenByDescending(c => c.Entry.Period == period)
                .FirstOrDefault();

            return best == null ? null : new GuideMatch { Entry = best.Entry, IsSimilar = true };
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
