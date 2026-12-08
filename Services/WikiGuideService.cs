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
using WizardsVaultTLDR.Models;

namespace WizardsVaultTLDR.Services {

    /// <summary>
    /// Downloads "Wizard's Vault/Easy objectives" from the GW2 Wiki, parses it, resolves the
    /// referenced waypoints / points of interest to chat links and caches the result for 24 hours.
    /// </summary>
    public class WikiGuideService : IDisposable {

        private static readonly Logger Logger = Logger.GetLogger<WikiGuideService>();

        private const string ApiUrl    = "https://wiki.guildwars2.com/api.php";
        private const string PageTitle = "Wizard's Vault/Easy objectives";
        private const string CacheFile = "wiki_guide_cache.json";
        private const int    SchemaVersion = 4; // bump whenever parsing output changes
        // The wiki rejects #ask queries with too many OR'd conditions; 10 names per query is safe.
        private const int    PlaceBatchSize = 10;

        public static readonly TimeSpan CacheTtl = TimeSpan.FromHours(24);

        private readonly string        _cachePath;
        private readonly HttpClient    _http;
        private readonly SemaphoreSlim _loadLock = new SemaphoreSlim(1, 1);

        private WikiGuideCache _cache   = new WikiGuideCache();
        private TitleMatcher   _matcher = new TitleMatcher(null);

        public event EventHandler GuideUpdated;

        public DateTime? FetchedUtc => _cache.Entries.Count > 0 ? _cache.FetchedUtc : (DateTime?)null;
        public bool      IsLoading  { get; private set; }
        public string    LastError  { get; private set; }

        public WikiGuideService(string cacheDirectory, string moduleVersion) {
            _cachePath = Path.Combine(cacheDirectory, CacheFile);
            _http      = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd(
                $"WizardsVaultTLDR/{moduleVersion} (Blish HUD module; +https://wiki.guildwars2.com/wiki/Wizard%27s_Vault/Easy_objectives)");
        }

        /// <summary>Loads the guide from cache, downloading it when the cache is missing, expired or <paramref name="forceRefresh"/> is set.</summary>
        public async Task LoadAsync(bool forceRefresh = false) {
            await _loadLock.WaitAsync().ConfigureAwait(false);
            IsLoading = true;
            try {
                if (!forceRefresh && TryReadCache(out var cached)) {
                    SetCache(cached);
                    if (DateTime.UtcNow - cached.FetchedUtc < CacheTtl) {
                        LastError = null;
                        return;
                    }
                }

                try {
                    var fresh = await DownloadAsync().ConfigureAwait(false);
                    SetCache(fresh);
                    LastError = null;
                    WriteCache(fresh);
                    Logger.Info($"Loaded {fresh.Entries.Count} Wizard's Vault guide entries from the wiki.");
                } catch (Exception ex) {
                    // Keep whatever (possibly expired) cache we already have.
                    LastError = "Could not reach the GW2 Wiki: " + ex.Message;
                    Contingencies.CheckHttp(ex, "download Wizard's Vault tips from the GW2 Wiki");
                    Logger.Warn(ex, "Failed to download the Wizard's Vault guide from the wiki.");
                }
            } finally {
                IsLoading = false;
                _loadLock.Release();
                GuideUpdated?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>Finds the guide entry for an API objective title.</summary>
        public GuideMatch Find(string apiTitle, VaultPeriod period) => _matcher.Find(apiTitle, period);

        private void SetCache(WikiGuideCache cache) {
            _matcher = new TitleMatcher(cache.Entries.Values);
            _cache   = cache;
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
                        if (placeLinks.TryGetValue(place, out var resolved) && seen.Add(resolved.link)) {
                            entry.Waypoints.Add(new WikiWaypoint { Name = place, ChatLink = resolved.link, MapId = resolved.mapId });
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
        private async Task<Dictionary<string, (string link, int? mapId)>> ResolvePlacesAsync(List<string> names) {
            var result = new Dictionary<string, (string link, int? mapId)>(StringComparer.OrdinalIgnoreCase);

            foreach (string n in names.Where(n => int.TryParse(n, out _))) {
                result[n] = (WikitextParser.ChatLinkFromPoiId(int.Parse(n)), null);
            }

            var named = names.Where(n => !int.TryParse(n, out _) && n.IndexOfAny(new[] { '[', ']', '|' }) < 0).ToList();
            for (int i = 0; i < named.Count; i += PlaceBatchSize) {
                var batch = named.Skip(i).Take(PlaceBatchSize).ToList();
                string query = "[[Has location type::Waypoint||Point of Interest]][[Has canonical name::" + string.Join("||", batch) + "]]"
                             + "|?Has game id|?Has canonical name"
                             // The place sits in a map directly, or in an area inside a map.
                             + "|?Located in.Has map id=map1|?Located in.Located in.Has map id=map2|limit=500";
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
                        if (!int.TryParse(idToken.ToString(), out int id)) continue;

                        var mapToken = prop.Value.SelectToken("printouts.map1[0]") ?? prop.Value.SelectToken("printouts.map2[0]");
                        int? mapId   = mapToken != null && int.TryParse(mapToken.ToString(), out int m) ? m : (int?)null;
                        result[canonical] = (WikitextParser.ChatLinkFromPoiId(id), mapId);
                    }
                } catch (Exception ex) {
                    // A failed batch only costs us some chat links; tips still work.
                    Contingencies.CheckHttp(ex, "look up waypoints on the GW2 Wiki");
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
                Contingencies.CheckFile(ex, _cachePath, "read the cached Wizard's Vault tips");
                Logger.Warn(ex, "Ignoring unreadable wiki guide cache.");
                return false;
            }
        }

        private void WriteCache(WikiGuideCache cache) {
            try {
                string tmp = _cachePath + ".tmp";
                File.WriteAllText(tmp, JsonConvert.SerializeObject(cache, Formatting.Indented));
                if (File.Exists(_cachePath)) File.Replace(tmp, _cachePath, null); // one step: never leaves no cache
                else File.Move(tmp, _cachePath);
            } catch (Exception ex) {
                Contingencies.CheckFile(ex, _cachePath, "save the Wizard's Vault tips cache");
                Logger.Warn(ex, "Failed to write wiki guide cache.");
            }
        }

        private static string Key(VaultPeriod period, string normalizedTitle) => period + ":" + normalizedTitle;

        public void Dispose() {
            _http.Dispose();
            // _loadLock is not disposed: a download still running would throw when it releases it.
        }
    }
}
