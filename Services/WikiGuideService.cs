using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Blish_HUD;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using WizardsVaultGuide.Models;

namespace WizardsVaultGuide.Services {

    /// <summary>
    /// Downloads "Wizard's Vault/Easy objectives" from the GW2 Wiki, parses it, resolves the
    /// referenced waypoints / points of interest to chat links and caches the result for 24 hours.
    /// </summary>
    public class WikiGuideService : IDisposable {

        private static readonly Logger Logger = Logger.GetLogger<WikiGuideService>();

        private const string ApiUrl    = "https://wiki.guildwars2.com/api.php";
        private const string PageTitle = "Wizard's Vault/Easy objectives";
        private const string CacheFile = "wiki_guide_cache.json";
        private const int    SchemaVersion = 2; // 2: tip text carries inline place-link markers
        // The wiki rejects #ask queries with too many OR'd conditions; 10 names per query is safe.
        private const int    PlaceBatchSize = 10;

        public static readonly TimeSpan CacheTtl = TimeSpan.FromHours(24);

        private readonly string        _cachePath;
        private readonly HttpClient    _http;
        private readonly SemaphoreSlim _loadLock = new SemaphoreSlim(1, 1);

        private WikiGuideCache _cache = new WikiGuideCache();

        public event EventHandler GuideUpdated;

        public DateTime? FetchedUtc => _cache.Entries.Count > 0 ? _cache.FetchedUtc : (DateTime?)null;
        public bool      IsLoading  { get; private set; }
        public string    LastError  { get; private set; }

        public WikiGuideService(string cacheDirectory, string moduleVersion) {
            _cachePath = Path.Combine(cacheDirectory, CacheFile);
            _http      = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd(
                $"WizardsVaultGuide/{moduleVersion} (Blish HUD module; +https://wiki.guildwars2.com/wiki/Wizard%27s_Vault/Easy_objectives)");
        }

        /// <summary>Loads the guide from cache, downloading it when the cache is missing, expired or <paramref name="forceRefresh"/> is set.</summary>
        public async Task LoadAsync(bool forceRefresh = false) {
            await _loadLock.WaitAsync().ConfigureAwait(false);
            IsLoading = true;
            try {
                if (!forceRefresh && TryReadCache(out var cached)) {
                    _cache = cached;
                    if (DateTime.UtcNow - cached.FetchedUtc < CacheTtl) {
                        LastError = null;
                        return;
                    }
                }

                try {
                    var fresh = await DownloadAsync().ConfigureAwait(false);
                    _cache    = fresh;
                    LastError = null;
                    WriteCache(fresh);
                    Logger.Info($"Loaded {fresh.Entries.Count} Wizard's Vault guide entries from the wiki.");
                } catch (Exception ex) {
                    // Keep whatever (possibly expired) cache we already have.
                    LastError = "Could not reach the GW2 Wiki: " + ex.Message;
                    Logger.Warn(ex, "Failed to download the Wizard's Vault guide from the wiki.");
                }
            } finally {
                IsLoading = false;
                _loadLock.Release();
                GuideUpdated?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>Finds the guide entry for an API objective title.</summary>
        public WikiGuideEntry Find(string apiTitle, VaultPeriod period) {
            var entries = _cache.Entries;
            if (entries.Count == 0 || string.IsNullOrEmpty(apiTitle)) return null;

            string exact = WikitextParser.NormalizeTitle(apiTitle);
            string loose = WikitextParser.NormalizeTitle(apiTitle, ignoreNumbers: true);

            // 1. Same period, exact title. 2. Any period, exact. 3. Same period, numbers ignored. 4. Any period, numbers ignored.
            if (entries.TryGetValue(Key(period, exact), out var hit)) return hit;

            var all = entries.Values;
            return all.FirstOrDefault(e => WikitextParser.NormalizeTitle(e.Title) == exact)
                ?? all.FirstOrDefault(e => e.Period == period && WikitextParser.NormalizeTitle(e.Title, true) == loose)
                ?? all.FirstOrDefault(e => WikitextParser.NormalizeTitle(e.Title, true) == loose);
        }

        // ------------------------------------------------------------------ download

        private async Task<WikiGuideCache> DownloadAsync() {
            string url = ApiUrl + "?action=query&prop=revisions&rvprop=content&rvslots=main&format=json&titles="
                       + Uri.EscapeDataString(PageTitle);
            string json = await _http.GetStringAsync(url).ConfigureAwait(false);

            string wikitext = JObject.Parse(json)
                .SelectToken("query.pages")?
                .Children<JProperty>().FirstOrDefault()?.Value
                .SelectToken("revisions[0].slots.main['*']")?
                .ToString();

            if (string.IsNullOrWhiteSpace(wikitext)) throw new InvalidDataException("The wiki returned no page content.");

            var entries = WikitextParser.Parse(wikitext);
            if (entries.Count == 0) throw new InvalidDataException("No objectives found in the wiki page; its layout may have changed.");

            var placeNames = entries.SelectMany(e => e.Tips).SelectMany(t => t.PlaceNames).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var placeLinks = await ResolvePlacesAsync(placeNames).ConfigureAwait(false);

            var cache = new WikiGuideCache { SchemaVersion = SchemaVersion, FetchedUtc = DateTime.UtcNow };
            foreach (var entry in entries) {
                var seen = new HashSet<string>();
                foreach (var tip in entry.Tips) {
                    foreach (string place in tip.PlaceNames) {
                        if (placeLinks.TryGetValue(place, out string link) && seen.Add(link)) {
                            entry.Waypoints.Add(new WikiWaypoint { Name = place, ChatLink = link });
                        }
                    }
                    foreach (string raw in tip.RawChatLinks) {
                        if (seen.Add(raw)) entry.Waypoints.Add(new WikiWaypoint { Name = raw, ChatLink = raw });
                    }
                }

                string key = Key(entry.Period, WikitextParser.NormalizeTitle(entry.Title));
                if (!cache.Entries.ContainsKey(key)) cache.Entries[key] = entry;
            }
            return cache;
        }

        /// <summary>
        /// Resolves waypoint / POI names to chat links through Semantic MediaWiki, the same lookup the
        /// wiki's {{waypoint}} template performs. Places given as a numeric id are encoded directly.
        /// </summary>
        private async Task<Dictionary<string, string>> ResolvePlacesAsync(List<string> names) {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (string n in names.Where(n => int.TryParse(n, out _))) {
                result[n] = WikitextParser.ChatLinkFromPoiId(int.Parse(n));
            }

            var named = names.Where(n => !int.TryParse(n, out _) && n.IndexOfAny(new[] { '[', ']', '|' }) < 0).ToList();
            for (int i = 0; i < named.Count; i += PlaceBatchSize) {
                var batch = named.Skip(i).Take(PlaceBatchSize).ToList();
                string query = "[[Has location type::Waypoint||Point of Interest]][[Has canonical name::" + string.Join("||", batch) + "]]"
                             + "|?Has game id|?Has canonical name|limit=500";
                string url   = ApiUrl + "?action=ask&format=json&query=" + Uri.EscapeDataString(query);

                try {
                    var json    = JObject.Parse(await _http.GetStringAsync(url).ConfigureAwait(false));
                    var results = json.SelectToken("query.results") as JObject;
                    if (results == null) {
                        Logger.Warn($"Wiki place lookup returned no results for: {string.Join(", ", batch)}");
                        continue;
                    }

                    foreach (var prop in results.Properties()) {
                        string canonical = prop.Value.SelectToken("printouts['Has canonical name'][0]")?.ToString();
                        var    idToken   = prop.Value.SelectToken("printouts['Has game id'][0]");
                        if (canonical == null || idToken == null || result.ContainsKey(canonical)) continue;
                        if (int.TryParse(idToken.ToString(), out int id)) result[canonical] = WikitextParser.ChatLinkFromPoiId(id);
                    }
                } catch (Exception ex) {
                    // A failed batch only costs us some chat links; tips still work.
                    Logger.Warn(ex, "Wiki place lookup failed.");
                }
            }
            return result;
        }

        // ------------------------------------------------------------------ cache

        private bool TryReadCache(out WikiGuideCache cache) {
            cache = null;
            try {
                if (!File.Exists(_cachePath)) return false;
                cache = JsonConvert.DeserializeObject<WikiGuideCache>(File.ReadAllText(_cachePath));
                return cache != null && cache.SchemaVersion == SchemaVersion && cache.Entries.Count > 0;
            } catch (Exception ex) {
                Logger.Warn(ex, "Ignoring unreadable wiki guide cache.");
                return false;
            }
        }

        private void WriteCache(WikiGuideCache cache) {
            try {
                string tmp = _cachePath + ".tmp";
                File.WriteAllText(tmp, JsonConvert.SerializeObject(cache, Formatting.Indented));
                if (File.Exists(_cachePath)) File.Delete(_cachePath);
                File.Move(tmp, _cachePath);
            } catch (Exception ex) {
                Logger.Warn(ex, "Failed to write wiki guide cache.");
            }
        }

        private static string Key(VaultPeriod period, string normalizedTitle) => period + ":" + normalizedTitle;

        public void Dispose() {
            _http.Dispose();
            _loadLock.Dispose();
        }
    }
}
