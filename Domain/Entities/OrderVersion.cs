using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Domain.Entities
{
    /// <summary>
    /// Fingerprint of an order's editable fields. Sent to clients and returned on update so a stale
    /// screen cannot silently overwrite someone else's change. Computed only: no database column.
    /// </summary>
    public static class OrderVersion
    {
        public static string Compute(Order o)
        {
            var c = CultureInfo.InvariantCulture;
            var raw = string.Join("\u001f",
                o.Id.ToString(c),
                o.CustomerId.ToString(c),
                o.DriverId.ToString(c),
                o.DeliveryTime.Ticks.ToString(c),
                ((int)o.PaymentMethod).ToString(c),
                o.DeliveryFee.ToString("0.00", c),
                ((int)o.DiscountType).ToString(c),
                o.DiscountValue.ToString("0.00", c),
                ((int)o.orderStatus).ToString(c),
                o.Title ?? string.Empty,
                o.Notice ?? string.Empty);
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)))[..16];
        }
    }
}
