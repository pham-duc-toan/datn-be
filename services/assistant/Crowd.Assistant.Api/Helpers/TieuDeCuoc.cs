using System;
using Crowd.Assistant.Api.Entities;

namespace Crowd.Assistant.Api.Helpers
{
    /// <summary>Tieu de cuoc tro chuyen = cau hoi dau tien, gop khoang trang, cat 60 ky tu (khong goi model).</summary>
    public static class TieuDeCuoc
    {
        public static string Tao(string cauHoi)
        {
            if (cauHoi == null)
            {
                throw new ArgumentNullException(nameof(cauHoi));
            }

            string[] tu = cauHoi.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            string gon = string.Join(" ", tu);
            if (gon.Length <= CuocTroChuyen.CotTieuDe)
            {
                return gon;
            }

            int cat = CuocTroChuyen.CotTieuDe;
            // Khong cat doi cap thay the (ky tu ngoai BMP, emoji).
            if (char.IsHighSurrogate(gon[cat - 1]))
            {
                cat--;
            }

            return gon.Substring(0, cat);
        }
    }
}
