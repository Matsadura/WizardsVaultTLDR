using System.IO;
using System.Linq;
using WizardsVaultGuide.Models;
using WizardsVaultGuide.Services;
using Xunit;

namespace WizardsVaultGuide.Tests {

    public class ParserTests {

        private static readonly string Fixture = File.ReadAllText(Path.Combine("Fixtures", "easy_objectives.wiki"));

        private static string Show(string s) =>
            s.Replace(WikitextParser.MarkStart, '{').Replace(WikitextParser.MarkEnd, '}');

        [Fact]
        public void Parses_daily_and_weekly_tables_and_skips_other_sections() {
            var entries = WikitextParser.Parse(Fixture);

            Assert.Equal(new[] { "Break 1 Enemy's Defiance Bar", "Catch 5 Fish", "Complete 3 Events", "Complete 1 Event in Cantha" },
                         entries.Where(e => e.Period == VaultPeriod.Daily).Select(e => e.Title));
            Assert.Equal(new[] { "Complete 1 Fractal in the Fractal of the Mists", "Complete 10 Events" },
                         entries.Where(e => e.Period == VaultPeriod.Weekly).Select(e => e.Title));
            Assert.DoesNotContain(entries, e => e.Title == "Old Objective");
        }

        [Fact]
        public void Groups_rowspan_rows_into_one_objective() {
            var defiance = WikitextParser.Parse(Fixture).First();
            Assert.Equal(6, defiance.Tips.Count);
            Assert.Equal("Use Armistice Bastion Pass", defiance.Tips[5].Location);
        }

        [Fact]
        public void Keeps_places_inline_as_markers() {
            var tip = WikitextParser.Parse(Fixture).First().Tips[3];
            Assert.Equal("{WChak Hollow Waypoint}", Show(tip.Location));
            Assert.Equal("Just south of {PEndurance Crash Site} you can find a number of Rolling Devils.", Show(tip.Text));
            Assert.Equal(new[] { "Chak Hollow Waypoint", "Endurance Crash Site" }, tip.PlaceNames);
        }

        [Fact]
        public void Joins_multi_line_notes() {
            var events = WikitextParser.Parse(Fixture).First(e => e.Title == "Complete 3 Events");
            Assert.Contains("\n", events.Tips[2].Text);
            Assert.Contains("Mistlock Observatory", events.Tips[2].Text);
        }

        [Theory]
        [InlineData("'''Bold''' [[Fish (consumable)|Fish]] and [[Arrowhead Hatchling]]s", "Bold Fish and Arrowhead Hatchlings")]
        [InlineData("costs {{coin|160}} and {{karma|14}}", "costs 1s 60c and 14 karma")]
        [InlineData("{{item icon|Apple|Apples}} from {{item icon|Apples in Bulk}}", "Apples from Apples in Bulk")]
        [InlineData("grants {{swiftness}} and {{effect|Encroaching Darkness (effect)}}", "grants Swiftness and Encroaching Darkness")]
        [InlineData("Various locations (see link)", "Various locations")]
        [InlineData("text{{verify|https://example.com}}", "text")]
        public void Cleans_wiki_markup(string wikitext, string expected) {
            Assert.Equal(expected, WikitextParser.Clean(wikitext));
        }

        [Fact]
        public void Strips_markers_for_plain_text() {
            Assert.Equal("north of Gladiator Pits Waypoint",
                         WikitextParser.StripMarkers(WikitextParser.Clean("north of {{waypoint|Gladiator Pits Waypoint}}", keepPlaceLinks: true)));
        }

        [Theory]
        [InlineData(1354, "[&BEoFAAA=]")] // Combat Training Waypoint
        [InlineData(3448, "[&BHgNAAA=]")] // Danika's Respite
        public void Encodes_poi_chat_links(int id, string expected) {
            Assert.Equal(expected, WikitextParser.ChatLinkFromPoiId(id));
        }
    }
}
