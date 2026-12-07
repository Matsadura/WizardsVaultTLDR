using System.Collections.Generic;
using WizardsVaultTLDR.Models;
using WizardsVaultTLDR.Services;
using Xunit;

namespace WizardsVaultTLDR.Tests {

    public class MatcherTests {

        private static readonly List<WikiGuideEntry> Entries = new List<WikiGuideEntry> {
            new WikiGuideEntry { Title = "Complete 3 Events",                              Period = VaultPeriod.Daily },
            new WikiGuideEntry { Title = "Complete 10 Events",                             Period = VaultPeriod.Weekly },
            new WikiGuideEntry { Title = "Complete 1 Event in the Heart of Maguuma",       Period = VaultPeriod.Daily },
            new WikiGuideEntry { Title = "Complete 1 Fractal in the Fractal of the Mists", Period = VaultPeriod.Weekly },
            new WikiGuideEntry { Title = "Complete the Antre of Adjournment Jumping Puzzle", Period = VaultPeriod.Weekly },
            new WikiGuideEntry { Title = "Defeat the Megadestroyer World Boss",            Period = VaultPeriod.Weekly },
            new WikiGuideEntry { Title = "View a Vista in the Crystal Desert",             Period = VaultPeriod.Daily },
        };

        [Theory]
        [InlineData("Complete 3 Events",  VaultPeriod.Daily,  "Complete 3 Events")]
        [InlineData("Complete 10 Events", VaultPeriod.Weekly, "Complete 10 Events")]
        [InlineData("Complete 3 Fractals in the Fractals of the Mists", VaultPeriod.Weekly, "Complete 1 Fractal in the Fractal of the Mists")]
        public void Matches_exact_and_loose_titles(string title, VaultPeriod period, string expected) {
            var match = new TitleMatcher(Entries).Find(title, period);
            Assert.Equal(expected, match?.Entry.Title);
            Assert.False(match.IsSimilar);
        }

        [Fact]
        public void Borrows_tips_from_a_narrower_objective() {
            var match = new TitleMatcher(Entries).Find("Complete a Meta-Event or Events in Heart of Maguuma or Events in Ascalon", VaultPeriod.Weekly);
            Assert.Equal("Complete 1 Event in the Heart of Maguuma", match?.Entry.Title);
            Assert.True(match.IsSimilar);
        }

        [Theory]
        [InlineData("Complete the Clocktower Jumping Puzzle")]   // another puzzle's tips would send players elsewhere
        [InlineData("Defeat the Tequatl World Boss")]            // likewise for another boss
        [InlineData("Defeat 10 Enemies in the Crystal Desert")]  // same region, different activity
        public void Rejects_partial_overlaps(string title) {
            Assert.Null(new TitleMatcher(Entries).Find(title, VaultPeriod.Weekly));
        }
    }
}
