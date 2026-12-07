using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace WizardsVaultGuide.Models {

    public enum VaultPeriod {
        Daily,
        Weekly,
        Special
    }

    /// <summary>One objective from /v2/account/wizardsvault/{daily|weekly|special}.</summary>
    public class VaultObjective {
        [JsonProperty("id")]               public int    Id               { get; set; }
        [JsonProperty("title")]            public string Title            { get; set; }
        [JsonProperty("track")]            public string Track            { get; set; }
        [JsonProperty("acclaim")]          public int    Acclaim          { get; set; }
        [JsonProperty("progress_current")] public int    ProgressCurrent  { get; set; }
        [JsonProperty("progress_complete")]public int    ProgressComplete { get; set; }
        [JsonProperty("claimed")]          public bool   Claimed          { get; set; }

        [JsonIgnore] public bool IsComplete => ProgressComplete > 0 && ProgressCurrent >= ProgressComplete;

        /// <summary>Title in the player's Blish HUD language; <see cref="Title"/> stays English for wiki matching.</summary>
        [JsonIgnore] public string DisplayTitle { get; set; }
    }

    /// <summary>Raw response body of a Wizard's Vault account endpoint.</summary>
    public class VaultResponse {
        [JsonProperty("meta_progress_current")]  public int  MetaProgressCurrent  { get; set; }
        [JsonProperty("meta_progress_complete")] public int  MetaProgressComplete { get; set; }
        [JsonProperty("meta_reward_item_id")]    public int  MetaRewardItemId     { get; set; }
        [JsonProperty("meta_reward_astral")]     public int  MetaRewardAstral     { get; set; }
        [JsonProperty("meta_reward_claimed")]    public bool MetaRewardClaimed    { get; set; }
        [JsonProperty("objectives")]             public List<VaultObjective> Objectives { get; set; } = new List<VaultObjective>();
    }

    public enum VaultLoadState {
        /// <summary>Nothing fetched yet.</summary>
        Loading,
        /// <summary>Module has no API subtoken, or it lacks account/progression.</summary>
        MissingPermissions,
        /// <summary>The API still serves the previous reset's objectives (or none at all).</summary>
        Stale,
        /// <summary>The request failed.</summary>
        Error,
        Ready
    }

    /// <summary>Snapshot of one vault tab, as shown in the UI.</summary>
    public class VaultSnapshot {
        public VaultPeriod    Period    { get; set; }
        public VaultLoadState State     { get; set; } = VaultLoadState.Loading;
        public VaultResponse  Data      { get; set; }
        public string         Message   { get; set; }
        public DateTime       UpdatedAt { get; set; }

        public bool HasMeta => Period != VaultPeriod.Special && Data != null && Data.MetaProgressComplete > 0;
    }

    // ---------------------------------------------------------------- wiki guide

    public class WikiWaypoint {
        public string Name     { get; set; }
        public string ChatLink { get; set; }
        /// <summary>Game map id the place is on, when the wiki knows it.</summary>
        public int?   MapId    { get; set; }
    }

    public class WikiTip {
        /// <summary>Where to go, cleaned of markup (may be empty).</summary>
        public string Location { get; set; }
        /// <summary>The tip text, cleaned of markup.</summary>
        public string Text     { get; set; }
        /// <summary>Waypoint / point-of-interest names referenced by this tip, in order.</summary>
        public List<string> PlaceNames { get; set; } = new List<string>();
        /// <summary>Literal chat links ([&amp;...]) present in the raw wikitext.</summary>
        public List<string> RawChatLinks { get; set; } = new List<string>();
    }

    public class WikiGuideEntry {
        public string        Title  { get; set; }
        public VaultPeriod   Period { get; set; }
        public List<WikiTip> Tips   { get; set; } = new List<WikiTip>();
        /// <summary>Resolved chat links for every place in every tip (deduplicated).</summary>
        public List<WikiWaypoint> Waypoints { get; set; } = new List<WikiWaypoint>();
    }

    public class WikiGuideCache {
        public int      SchemaVersion { get; set; }
        public DateTime FetchedUtc    { get; set; }
        /// <summary>Keyed by normalized objective title.</summary>
        public Dictionary<string, WikiGuideEntry> Entries { get; set; } = new Dictionary<string, WikiGuideEntry>();
    }
}
