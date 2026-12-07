using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Blish_HUD;
using Blish_HUD.Modules.Managers;
using Gw2Sharp.WebApi.V2.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using WizardsVaultGuide.Models;
using File = System.IO.File;

namespace WizardsVaultGuide.Services {

    /// <summary>
    /// Reads /v2/account/wizardsvault/{daily,weekly,special} with the module's API subtoken.
    ///
    /// Gw2Sharp 1.7.4 — the version every Blish HUD release up to 1.3.0 ships — has no Wizard's Vault
    /// endpoints, so the requests are made directly, authenticated with the subtoken Blish HUD issues
    /// through <see cref="Gw2ApiManager"/>.
    /// </summary>
    public class VaultApiService : IDisposable {

        private static readonly Logger Logger = Logger.GetLogger<VaultApiService>();

        private const string BaseUrl       = "https://api.guildwars2.com/v2/account/wizardsvault/";
        private const string ObjectivesUrl = "https://api.guildwars2.com/v2/wizardsvault/objectives?ids=all&lang=";
        private const string StateFile = "vault_state.json";

        public static readonly TokenPermission[] RequiredPermissions = { TokenPermission.Account, TokenPermission.Progression };

        private readonly Gw2ApiManager _apiManager;
        private readonly HttpClient    _http;
        private readonly string        _statePath;
        private readonly SemaphoreSlim _refreshLock = new SemaphoreSlim(1, 1);
        private readonly Dictionary<VaultPeriod, VaultSnapshot> _snapshots;
        private Dictionary<VaultPeriod, PeriodMarker> _markers;

        // Objective titles in the player's language, keyed by id (the account endpoints are fetched in English).
        private Dictionary<int, string> _localTitles = new Dictionary<int, string>();
        private string                  _localTitlesLang;

        /// <summary>Raised (possibly off the UI thread) after every refresh.</summary>
        public event EventHandler SnapshotsUpdated;

        /// <summary>Raised with one message per objective or meta chest that became claimable since the last refresh.</summary>
        public event EventHandler<IReadOnlyList<string>> BecameClaimable;

        public DateTime? LastRefresh  { get; private set; }

        /// <summary>Astral Acclaim in the wallet, when the optional wallet permission is granted.</summary>
        public int?      AcclaimBalance { get; private set; }

        private const int AstralAcclaimCurrencyId = 63;
        public bool      IsRefreshing { get; private set; }

        public VaultApiService(Gw2ApiManager apiManager, string stateDirectory, string moduleVersion) {
            _apiManager = apiManager;
            _statePath  = Path.Combine(stateDirectory, StateFile);
            _http       = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd($"WizardsVaultGuide/{moduleVersion} (Blish HUD module)");
            // Always ask for the newest GW2 API response schema.
            _http.DefaultRequestHeaders.Add("X-Schema-Version", "latest");

            _snapshots = Enum.GetValues(typeof(VaultPeriod)).Cast<VaultPeriod>()
                             .ToDictionary(p => p, p => new VaultSnapshot { Period = p });
            _markers   = ReadMarkers();

            _apiManager.SubtokenUpdated += OnSubtokenUpdated;
        }

        public bool HasPermissions => _apiManager.HasPermissions(RequiredPermissions);

        public VaultSnapshot GetSnapshot(VaultPeriod period) => _snapshots[period];

        private void OnSubtokenUpdated(object sender, ValueEventArgs<IEnumerable<TokenPermission>> e) {
            _ = RefreshAsync();
        }

        /// <summary>Fetches all three tabs. Concurrent calls are collapsed into the one already running.</summary>
        public async Task RefreshAsync() {
            if (!await _refreshLock.WaitAsync(0).ConfigureAwait(false)) return;
            IsRefreshing = true;
            SnapshotsUpdated?.Invoke(this, EventArgs.Empty);

            try {
                string token = HasPermissions ? ReadSubtoken() : null;
                if (string.IsNullOrEmpty(token)) {
                    foreach (var s in _snapshots.Values) {
                        s.State   = VaultLoadState.MissingPermissions;
                        s.Message = null;
                    }
                    return;
                }

                var periods = _snapshots.Keys.ToList();
                var walletTask = FetchAcclaimBalanceAsync(token);
                var results    = await Task.WhenAll(periods.Select(p => FetchAsync(p, token))).ConfigureAwait(false);
                AcclaimBalance = await walletTask.ConfigureAwait(false) ?? AcclaimBalance;
                await ApplyLocalTitlesAsync(results).ConfigureAwait(false);

                var claimable = new List<string>();
                for (int i = 0; i < periods.Count; i++) claimable.AddRange(NewlyClaimable(_snapshots[periods[i]], results[i]));
                for (int i = 0; i < periods.Count; i++) {
                    // Don't let a transient network error wipe objectives we already have.
                    var previous = _snapshots[periods[i]];
                    if (results[i].State == VaultLoadState.Error && previous.State == VaultLoadState.Ready) {
                        previous.Message = results[i].Message;
                        continue;
                    }
                    _snapshots[periods[i]] = results[i];
                }

                LastRefresh = DateTime.Now;
                WriteMarkers();

                if (claimable.Count > 0) BecameClaimable?.Invoke(this, claimable);
            } catch (Exception ex) {
                Logger.Warn(ex, "Wizard's Vault refresh failed.");
            } finally {
                IsRefreshing = false;
                _refreshLock.Release();
                SnapshotsUpdated?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// The module's subtoken lives on the Gw2Sharp connection behind <see cref="Gw2ApiManager.Gw2ApiClient"/>,
        /// which neither Gw2Sharp 1.7.4 nor Blish HUD exposes publicly. Both are pinned by Blish HUD, so we read it
        /// via reflection: first Gw2Sharp's client, then Blish HUD's managed connection.
        /// </summary>
        private string ReadSubtoken() {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            try {
                object client = _apiManager.Gw2ApiClient?.V2;
                for (var type = client?.GetType(); type != null; type = type.BaseType) {
                    if (type.GetProperty("Connection", flags)?.GetValue(client) is Gw2Sharp.IConnection connection) {
                        return connection.AccessToken;
                    }
                }

                var managed = typeof(Gw2ApiManager).GetField("_connection", flags)?.GetValue(_apiManager);
                if (managed?.GetType().GetProperty("Connection", flags)?.GetValue(managed) is Gw2Sharp.IConnection blishConnection) {
                    return blishConnection.AccessToken;
                }
            } catch (Exception ex) {
                Logger.Warn(ex, "Could not read the module's API subtoken.");
            }

            Logger.Warn("Could not locate the module's API subtoken; this Blish HUD version may be unsupported.");
            return null;
        }

        /// <summary>Sets <see cref="VaultObjective.DisplayTitle"/> in the player's Blish HUD language.</summary>
        private async Task ApplyLocalTitlesAsync(IEnumerable<VaultSnapshot> snapshots) {
            var objectives = snapshots.Where(s => s.Data != null).SelectMany(s => s.Data.Objectives).ToList();
            string lang = LanguageCode();

            if (lang != "en" && (_localTitlesLang != lang || objectives.Any(o => !_localTitles.ContainsKey(o.Id)))) {
                try {
                    string body = await _http.GetStringAsync(ObjectivesUrl + lang).ConfigureAwait(false);
                    _localTitles = JArray.Parse(body)
                        .Where(t => t["id"] != null && t["title"] != null)
                        .GroupBy(t => (int)t["id"])
                        .ToDictionary(g => g.Key, g => (string)g.First()["title"]);
                    _localTitlesLang = lang;
                } catch (Exception ex) {
                    Logger.Warn(ex, $"Could not load Wizard's Vault titles for language '{lang}'; showing English.");
                }
            }

            foreach (var o in objectives) {
                o.DisplayTitle = lang != "en" && _localTitlesLang == lang && _localTitles.TryGetValue(o.Id, out string t) ? t : o.Title;
            }
        }

        private async Task<int?> FetchAcclaimBalanceAsync(string token) {
            if (!_apiManager.HasPermission(TokenPermission.Wallet)) return null;
            try {
                using (var request = new HttpRequestMessage(HttpMethod.Get, "https://api.guildwars2.com/v2/account/wallet")) {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    using (var response = await _http.SendAsync(request).ConfigureAwait(false)) {
                        if (!response.IsSuccessStatusCode) return null;
                        var wallet = JArray.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                        var entry  = wallet.FirstOrDefault(c => (int?)c["id"] == AstralAcclaimCurrencyId);
                        return entry == null ? 0 : (int?)entry["value"];
                    }
                }
            } catch (Exception ex) {
                Logger.Debug(ex, "Failed to fetch wallet.");
                return null;
            }
        }

        /// <summary>Objectives (and the meta chest) that are complete and unclaimed now but weren't complete before.</summary>
        private static IEnumerable<string> NewlyClaimable(VaultSnapshot before, VaultSnapshot after) {
            // Only compare two good reads; the first load and post-reset data must not announce anything.
            if (before.State != VaultLoadState.Ready || after.State != VaultLoadState.Ready || before.Data == null || after.Data == null) yield break;

            var wasComplete = before.Data.Objectives.ToDictionary(o => o.Id, o => o.IsComplete);
            foreach (var o in after.Data.Objectives) {
                if (o.IsComplete && !o.Claimed && wasComplete.TryGetValue(o.Id, out bool was) && !was) {
                    yield return $"Wizard's Vault: \"{o.DisplayTitle ?? o.Title}\" complete - claim it in the Vault!";
                }
            }

            bool metaBefore = before.Data.MetaProgressComplete > 0 && before.Data.MetaProgressCurrent >= before.Data.MetaProgressComplete;
            bool metaAfter  = after.Data.MetaProgressComplete  > 0 && after.Data.MetaProgressCurrent  >= after.Data.MetaProgressComplete;
            if (metaAfter && !metaBefore && !after.Data.MetaRewardClaimed) {
                yield return $"Wizard's Vault: {after.Period} meta chest is ready to claim!";
            }
        }

        private static string LanguageCode() {
            switch (GameService.Overlay.UserLocale.Value) {
                case Gw2Sharp.WebApi.Locale.German:  return "de";
                case Gw2Sharp.WebApi.Locale.French:  return "fr";
                case Gw2Sharp.WebApi.Locale.Spanish: return "es";
                case Gw2Sharp.WebApi.Locale.Korean:  return "ko";
                case Gw2Sharp.WebApi.Locale.Chinese: return "zh";
                default:                             return "en";
            }
        }

        private async Task<VaultSnapshot> FetchAsync(VaultPeriod period, string token) {
            var snapshot = new VaultSnapshot { Period = period, UpdatedAt = DateTime.Now };

            try {
                using (var request = new HttpRequestMessage(HttpMethod.Get, BaseUrl + period.ToString().ToLowerInvariant() + "?lang=en")) {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                    using (var response = await _http.SendAsync(request).ConfigureAwait(false)) {
                        string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

                        if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden) {
                            snapshot.State   = VaultLoadState.MissingPermissions;
                            snapshot.Message = ErrorText(body);
                            return snapshot;
                        }

                        if (!response.IsSuccessStatusCode) {
                            // The API answers with an error until the account has been loaded since the last reset.
                            snapshot.State   = response.StatusCode == HttpStatusCode.NotFound
                                             ? VaultLoadState.Stale : VaultLoadState.Error;
                            snapshot.Message = ErrorText(body) ?? $"The GW2 API answered {(int)response.StatusCode}.";
                            return snapshot;
                        }

                        snapshot.Data  = JsonConvert.DeserializeObject<VaultResponse>(body) ?? new VaultResponse();
                        snapshot.State = Classify(period, snapshot.Data);
                        return snapshot;
                    }
                }
            } catch (Exception ex) {
                Logger.Debug(ex, $"Failed to fetch Wizard's Vault {period}.");
                snapshot.State   = VaultLoadState.Error;
                snapshot.Message = ex is TaskCanceledException ? "The GW2 API timed out." : ex.Message;
                return snapshot;
            }
        }

        /// <summary>
        /// After a reset the API keeps returning the previous objectives until the player loads a map.
        /// We remember which objective set we saw in which reset period; seeing the same set again
        /// in a later period means the data is stale.
        /// </summary>
        private VaultLoadState Classify(VaultPeriod period, VaultResponse data) {
            if (data.Objectives == null || data.Objectives.Count == 0) {
                return period == VaultPeriod.Special ? VaultLoadState.Ready : VaultLoadState.Stale;
            }
            if (period == VaultPeriod.Special) return VaultLoadState.Ready;

            string   signature   = string.Join(",", data.Objectives.Select(o => o.Id).OrderBy(id => id));
            DateTime periodStart = CurrentPeriodStartUtc(period);

            if (_markers.TryGetValue(period, out var marker)) {
                if (marker.PeriodStartUtc < periodStart && marker.Signature == signature) return VaultLoadState.Stale;
                if (marker.PeriodStartUtc == periodStart && marker.Signature == signature) return VaultLoadState.Ready;
            }

            _markers[period] = new PeriodMarker { PeriodStartUtc = periodStart, Signature = signature };
            return VaultLoadState.Ready;
        }

        /// <summary>Daily resets at 00:00 UTC, weekly on Monday 07:30 UTC.</summary>
        public static DateTime CurrentPeriodStartUtc(VaultPeriod period, DateTime? nowUtc = null) {
            var now = nowUtc ?? DateTime.UtcNow;
            if (period == VaultPeriod.Daily) return now.Date;

            int sinceMonday = ((int)now.DayOfWeek + 6) % 7;
            var start = now.Date.AddDays(-sinceMonday).AddHours(7).AddMinutes(30);
            return now < start ? start.AddDays(-7) : start;
        }

        public static DateTime NextResetUtc(VaultPeriod period) {
            var start = CurrentPeriodStartUtc(period);
            return period == VaultPeriod.Daily ? start.AddDays(1) : start.AddDays(7);
        }

        private static string ErrorText(string body) {
            try { return JObject.Parse(body)["text"]?.ToString(); } catch { return null; }
        }

        // ------------------------------------------------------------------ persisted reset markers

        private class PeriodMarker {
            public DateTime PeriodStartUtc { get; set; }
            public string   Signature      { get; set; }
        }

        private Dictionary<VaultPeriod, PeriodMarker> ReadMarkers() {
            try {
                if (File.Exists(_statePath)) {
                    return JsonConvert.DeserializeObject<Dictionary<VaultPeriod, PeriodMarker>>(File.ReadAllText(_statePath))
                        ?? new Dictionary<VaultPeriod, PeriodMarker>();
                }
            } catch (Exception ex) {
                Logger.Warn(ex, "Ignoring unreadable vault state file.");
            }
            return new Dictionary<VaultPeriod, PeriodMarker>();
        }

        private void WriteMarkers() {
            try {
                File.WriteAllText(_statePath, JsonConvert.SerializeObject(_markers, Formatting.Indented));
            } catch (Exception ex) {
                Logger.Warn(ex, "Failed to save vault state.");
            }
        }

        public void Dispose() {
            _apiManager.SubtokenUpdated -= OnSubtokenUpdated;
            _http.Dispose();
            _refreshLock.Dispose();
        }
    }
}
