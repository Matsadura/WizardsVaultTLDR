using System;
using System.Collections.Generic;
using System.Linq;
using WizardsVaultTLDR.Models;

namespace WizardsVaultTLDR.Services {

    /// <summary>Wizard's Vault reset times: daily at 00:00 UTC, weekly on Monday at 07:30 UTC.</summary>
    public static class ResetClock {

        public static DateTime CurrentPeriodStartUtc(VaultPeriod period, DateTime? nowUtc = null) {
            var now = nowUtc ?? DateTime.UtcNow;
            if (period == VaultPeriod.Daily) return now.Date;

            int sinceMonday = ((int)now.DayOfWeek + 6) % 7;
            var start = now.Date.AddDays(-sinceMonday).AddHours(7).AddMinutes(30);
            return now < start ? start.AddDays(-7) : start;
        }

        public static DateTime NextResetUtc(VaultPeriod period, DateTime? nowUtc = null) {
            var start = CurrentPeriodStartUtc(period, nowUtc);
            return period == VaultPeriod.Daily ? start.AddDays(1) : start.AddDays(7);
        }
    }

    public class PeriodMarker {
        public DateTime PeriodStartUtc { get; set; }
        public string   Signature      { get; set; }
    }

    /// <summary>
    /// After a reset the API keeps returning the previous objectives until the player loads a map.
    /// We remember which objective set we saw in which reset period; seeing the same set again
    /// in a later period means the data is stale.
    /// </summary>
    public class StaleDetector {

        public Dictionary<VaultPeriod, PeriodMarker> Markers { get; }

        public StaleDetector(Dictionary<VaultPeriod, PeriodMarker> markers) {
            Markers = markers ?? new Dictionary<VaultPeriod, PeriodMarker>();
        }

        /// <summary>Not thread-safe: call for one period at a time.</summary>
        public VaultLoadState Classify(VaultPeriod period, VaultResponse data, DateTime? nowUtc = null) {
            if (data.Objectives == null || data.Objectives.Count == 0) {
                return period == VaultPeriod.Special ? VaultLoadState.Ready : VaultLoadState.Stale;
            }
            if (period == VaultPeriod.Special) return VaultLoadState.Ready;

            string   signature   = string.Join(",", data.Objectives.Select(o => o.Id).OrderBy(id => id));
            DateTime periodStart = ResetClock.CurrentPeriodStartUtc(period, nowUtc);

            if (Markers.TryGetValue(period, out var marker) && marker.Signature == signature) {
                if (marker.PeriodStartUtc < periodStart)  return VaultLoadState.Stale;
                if (marker.PeriodStartUtc == periodStart) return VaultLoadState.Ready;
            }

            Markers[period] = new PeriodMarker { PeriodStartUtc = periodStart, Signature = signature };
            return VaultLoadState.Ready;
        }
    }
}
