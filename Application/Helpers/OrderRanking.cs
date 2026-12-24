using System.Linq.Expressions;
using Domain.Constants;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Application.Helpers
{
    /// <summary>Delivered-order counts per customer or driver, and their overall rank.</summary>
    public sealed class OrderRanking
    {
        private readonly Dictionary<int, int> _counts;

        public OrderRanking(Dictionary<int, int> counts) => _counts = counts;

        public int CountOf(int id) => _counts.TryGetValue(id, out var count) ? count : 0;

        /// <summary>1 = most orders. Equal counts share a rank. Null when there are no orders.</summary>
        public int? RankOf(int id)
        {
            var count = CountOf(id);
            return count == 0 ? null : _counts.Values.Count(c => c > count) + 1;
        }

        public static IQueryable<Order> Delivered(DbContext db, DateTime? start, DateTime? end)
        {
            var query = db.Set<Order>().AsNoTracking().Where(o => o.orderStatus == OrderStatus.Delivered);
            if (start.HasValue)
                query = query.Where(o => o.DeliveryTime >= start.Value);
            if (end.HasValue)
                query = query.Where(o => o.DeliveryTime <= end.Value);
            return query;
        }

        public static async Task<OrderRanking> LoadAsync(
            DbContext db,
            Expression<Func<Order, int>> owner,
            DateTime? start,
            DateTime? end)
        {
            var counts = await Delivered(db, start, end)
                .GroupBy(owner)
                .Select(g => new { Id = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Id, x => x.Count);
            return new OrderRanking(counts);
        }
    }
}
