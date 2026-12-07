using System;
using System.Linq;
using WizardsVaultTLDR.Models;
using WizardsVaultTLDR.Services;
using Xunit;

namespace WizardsVaultTLDR.Tests {

    public class ResetTests {

        private static DateTime Utc(int day, int hour, int minute = 0) => new DateTime(2026, 12, day, hour, minute, 0, DateTimeKind.Utc);

        [Theory]
        // 2026-12-07 is a Monday; the weekly reset is Monday 07:30 UTC.
        [InlineData(7, 7, 29, 30)]  // a minute before reset: last week's period
        [InlineData(7, 7, 30, 7)]   // at reset: this week's
        [InlineData(13, 23, 59, 7)] // Sunday night: still this week's
        [InlineData(14, 7, 30, 14)] // next Monday's reset
        public void Weekly_period_starts_monday_0730(int day, int hour, int minute, int expectedDay) {
            var start = ResetClock.CurrentPeriodStartUtc(VaultPeriod.Weekly, Utc(day, hour, minute));
            var expected = expectedDay == 30 ? new DateTime(2026, 11, 30, 7, 30, 0, DateTimeKind.Utc) : Utc(expectedDay, 7, 30);
            Assert.Equal(expected, start);
        }

        [Fact]
        public void Daily_resets_at_midnight_utc() {
            Assert.Equal(Utc(7, 0), ResetClock.CurrentPeriodStartUtc(VaultPeriod.Daily, Utc(7, 23, 59)));
            Assert.Equal(Utc(8, 0), ResetClock.NextResetUtc(VaultPeriod.Daily, Utc(7, 0)));
        }

        private static VaultResponse Objectives(params int[] ids) =>
            new VaultResponse { Objectives = ids.Select(id => new VaultObjective { Id = id }).ToList() };

        [Fact]
        public void Same_objectives_after_a_reset_are_stale() {
            var detector = new StaleDetector(null);

            Assert.Equal(VaultLoadState.Ready, detector.Classify(VaultPeriod.Daily, Objectives(1, 2, 3), Utc(7, 22)));
            Assert.Equal(VaultLoadState.Ready, detector.Classify(VaultPeriod.Daily, Objectives(3, 2, 1), Utc(7, 23)));
            // Past midnight the API still serves yesterday's set until the player changes maps.
            Assert.Equal(VaultLoadState.Stale, detector.Classify(VaultPeriod.Daily, Objectives(1, 2, 3), Utc(8, 0, 5)));
            Assert.Equal(VaultLoadState.Ready, detector.Classify(VaultPeriod.Daily, Objectives(4, 5, 6), Utc(8, 0, 10)));
        }

        [Fact]
        public void Empty_lists_are_stale_except_special() {
            var detector = new StaleDetector(null);
            Assert.Equal(VaultLoadState.Stale, detector.Classify(VaultPeriod.Weekly, Objectives()));
            Assert.Equal(VaultLoadState.Ready, detector.Classify(VaultPeriod.Special, Objectives()));
        }
    }
}
