using System;
using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace Crowd.Assistant.Api.Helpers
{
    /// <summary>
    /// Con tro keyset cua danh sach cuoc tro chuyen: cap (last_message_at, id) cua dong cuoi trang truoc, ma hoa base64url
    /// "ticks.idN". Khong ky: sua con tro chi lam nguoi dung tu nhay vi tri trong danh sach CUA CHINH HO (loc theo user_id).
    /// </summary>
    public static class ConTroPhanTrang
    {
        public static string Ma(DateTimeOffset lastMessageAt, Guid id)
        {
            string chu = lastMessageAt.UtcTicks.ToString(CultureInfo.InvariantCulture) + "." + id.ToString("N");
            return Base64Url.EncodeToString(Encoding.ASCII.GetBytes(chu));
        }

        /// <summary>false neu con tro khong dung dinh dang.</summary>
        public static bool TryGiai(string? conTro, out DateTimeOffset lastMessageAt, out Guid id)
        {
            lastMessageAt = default;
            id = default;
            if (string.IsNullOrEmpty(conTro))
            {
                return false;
            }

            string chu;
            try
            {
                chu = Encoding.ASCII.GetString(Base64Url.DecodeFromChars(conTro));
            }
            catch (FormatException)
            {
                return false;
            }

            int cham = chu.IndexOf('.', StringComparison.Ordinal);
            if (cham <= 0)
            {
                return false;
            }

            long ticks;
            if (!long.TryParse(chu.AsSpan(0, cham), NumberStyles.None, CultureInfo.InvariantCulture, out ticks)
                || ticks < DateTimeOffset.MinValue.UtcTicks
                || ticks > DateTimeOffset.MaxValue.UtcTicks)
            {
                return false;
            }

            if (!Guid.TryParseExact(chu.Substring(cham + 1), "N", out id))
            {
                return false;
            }

            lastMessageAt = new DateTimeOffset(ticks, TimeSpan.Zero);
            return true;
        }
    }
}
