using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using Newtonsoft.Json.Linq;
using WizardsVaultGuide.Models;
using WizardsVaultGuide.Services;
using Xunit;

namespace WizardsVaultGuide.Tests {

    /// <summary>
    /// Parses the live wiki page. Fails when the page's layout changes in a way the parser no longer understands.
    /// Needs network access; filter with --filter Category!=Live to skip.
    /// </summary>
    [Trait("Category", "Live")]
    public class LiveWikiTests {

        [Fact]
        public void Live_page_still_parses() {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var http = new HttpClient()) {
                http.DefaultRequestHeaders.UserAgent.ParseAdd("WizardsVaultGuide-tests (Blish HUD module CI)");
                string json = http.GetStringAsync("https://wiki.guildwars2.com/api.php?action=query&prop=revisions&rvprop=content"
                                                + "&rvslots=main&format=json&titles=" + Uri.EscapeDataString("Wizard's Vault/Easy objectives"))
                                  .GetAwaiter().GetResult();

                string wikitext = JObject.Parse(json).SelectToken("query.pages")?.Children<JProperty>().First().Value
                                         .SelectToken("revisions[0].slots.main['*']")?.ToString();
                var entries = WikitextParser.Parse(wikitext);

                Assert.True(entries.Count(e => e.Period == VaultPeriod.Daily)  >= 20, "too few daily objectives parsed");
                Assert.True(entries.Count(e => e.Period == VaultPeriod.Weekly) >= 20, "too few weekly objectives parsed");
                Assert.True(entries.SelectMany(e => e.Tips).Count(t => t.PlaceNames.Count > 0) >= 50, "too few tips with waypoints");
                Assert.DoesNotContain(entries.SelectMany(e => e.Tips), t => t.Text.Contains("{{") || t.Text.Contains("[["));
            }
        }
    }
}
