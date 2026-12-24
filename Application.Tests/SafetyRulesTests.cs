using Application.Helpers;
using Application.Services;
using Domain.Constants;
using Domain.Entities;
using Xunit;

namespace Application.Tests
{
    public class BusinessYearTests
    {
        private static readonly DateTime Dec31 = new(2026, 12, 31);
        private static readonly DateTime Jan1 = new(2027, 1, 1);

        [Fact]
        public void Active_year_stays_on_the_open_business_day_after_new_year()
        {
            Assert.Equal(2026, YearCloseService.ResolveActiveYear(Jan1, Dec31, new List<int>()));
            Assert.Equal(2027, YearCloseService.ResolveActiveYear(Jan1, Jan1, new List<int>()));
        }

        [Fact]
        public void Active_year_skips_closed_years()
            => Assert.Equal(2027, YearCloseService.ResolveActiveYear(Jan1, Jan1, new List<int> { 2026 }));

        [Fact]
        public void Today_is_one_day_even_outside_the_active_year()
        {
            var (start, end) = OrderDateRanges.Today(Dec31, 2027);
            Assert.Equal(Dec31, start);
            Assert.Equal(Dec31, end.Date);
        }

        [Fact]
        public void Last_seven_days_covers_seven_days()
        {
            var (start, end) = OrderDateRanges.Last7Days(new DateTime(2026, 12, 24));
            Assert.Equal(new DateTime(2026, 12, 18), start);
            Assert.Equal(7, (end.Date - start).Days + 1);
        }
    }

    public class OrderVersionTests
    {
        private static Order Sample() => new()
        {
            Id = 5, CustomerId = 1, DriverId = 2, DeliveryFee = 25m, Title = "A",
            DeliveryTime = new DateTime(2026, 12, 24, 12, 0, 0), orderStatus = OrderStatus.Processing
        };

        [Fact]
        public void Same_order_has_same_version()
        {
            var other = Sample();
            other.DeliveryFee = 25.00m;
            Assert.Equal(Sample().Version, other.Version);
        }

        [Fact]
        public void Any_edited_field_changes_the_version()
        {
            var status = Sample(); status.orderStatus = OrderStatus.Delivered;
            var driver = Sample(); driver.DriverId = 9;
            var notice = Sample(); notice.Notice = "x";
            Assert.NotEqual(Sample().Version, status.Version);
            Assert.NotEqual(Sample().Version, driver.Version);
            Assert.NotEqual(Sample().Version, notice.Version);
        }
    }

    public class OrderRankingTests
    {
        [Fact]
        public void Rank_is_overall_and_ties_share_a_place()
        {
            var ranking = new OrderRanking(new Dictionary<int, int> { [1] = 10, [2] = 7, [3] = 7, [4] = 1 });
            Assert.Equal(1, ranking.RankOf(1));
            Assert.Equal(2, ranking.RankOf(2));
            Assert.Equal(2, ranking.RankOf(3));
            Assert.Equal(4, ranking.RankOf(4));
        }

        [Fact]
        public void No_orders_means_zero_and_no_rank()
        {
            var ranking = new OrderRanking(new Dictionary<int, int>());
            Assert.Equal(0, ranking.CountOf(8));
            Assert.Null(ranking.RankOf(8));
        }
    }

    public class LoginAttemptLimiterTests
    {
        [Fact]
        public void Blocks_one_account_then_releases_it()
        {
            var now = new DateTime(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc);
            var limiter = new LoginAttemptLimiter(() => now);
            for (var i = 0; i < LoginAttemptLimiter.MaxFailures; i++)
                limiter.RecordFailure("A@x.com");

            Assert.True(limiter.IsBlocked("a@x.com "));
            Assert.False(limiter.IsBlocked("b@x.com"));
            now += LoginAttemptLimiter.Window;
            Assert.False(limiter.IsBlocked("a@x.com"));
        }

        [Fact]
        public void Successful_login_clears_failures()
        {
            var limiter = new LoginAttemptLimiter();
            for (var i = 0; i < LoginAttemptLimiter.MaxFailures; i++)
                limiter.RecordFailure("a@x.com");
            limiter.Reset("a@x.com");
            Assert.False(limiter.IsBlocked("a@x.com"));
        }
    }

    public class PermissionTests
    {
        [Fact]
        public void Admin_has_all_and_staff_only_assigned()
        {
            Assert.Equal(StaffPermissions.All.Length, UserService.EffectivePermissions(Roles.Admin, "").Count);
            Assert.Equal(new[] { StaffPermissions.Orders }, UserService.EffectivePermissions(Roles.Staff, "Orders"));
        }
    }
}
