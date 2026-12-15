using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crowd.Assistant.Api.Services;

namespace Crowd.Assistant.Api.CongCu
{
    /// <summary>Doc an toan JSON dich vu chu tra ve (thieu truong / sai kieu → null, khong nem loi).</summary>
    public static class JsonDoc
    {
        public static string? Chuoi(JsonNode? n)
        {
            JsonValue? v = n as JsonValue;
            if (v == null)
            {
                return null;
            }

            JsonValueKind loai = v.GetValueKind();
            if (loai == JsonValueKind.String)
            {
                return v.GetValue<string>();
            }

            if (loai == JsonValueKind.Null || loai == JsonValueKind.Undefined)
            {
                return null;
            }

            return v.ToJsonString();
        }

        public static long? So(JsonNode? n)
        {
            string? s = Chuoi(n);
            if (s == null)
            {
                return null;
            }

            long kq;
            if (long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out kq))
            {
                return kq;
            }

            double d;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
            {
                return (long)Math.Round(d);
            }

            return null;
        }

        public static bool? Logic(JsonNode? n)
        {
            JsonValue? v = n as JsonValue;
            if (v == null)
            {
                return null;
            }

            JsonValueKind loai = v.GetValueKind();
            if (loai == JsonValueKind.True)
            {
                return true;
            }

            if (loai == JsonValueKind.False)
            {
                return false;
            }

            return null;
        }

        public static DateTimeOffset? Ngay(JsonNode? n)
        {
            string? s = Chuoi(n);
            DateTimeOffset t;
            if (s != null && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out t))
            {
                return t;
            }

            return null;
        }

        /// <summary>Gan vao <paramref name="dich"/> neu <paramref name="giaTri"/> khac null (tranh dua truong rong cho model).</summary>
        public static void Them(JsonObject dich, string khoa, string? giaTri)
        {
            if (!string.IsNullOrEmpty(giaTri))
            {
                dich[khoa] = giaTri;
            }
        }

        /// <summary>Loi chung cho phan hoi khong thanh cong; null = phan hoi OK.</summary>
        public static KetQuaCongCu? LoiPhanHoi(PhanHoiDichVu ph)
        {
            if (ph.Ok)
            {
                return null;
            }

            if (ph.Status == 401 || ph.Status == 403)
            {
                return KetQuaCongCu.LoiDichVu("Bạn không có quyền xem thông tin này.");
            }

            if (ph.Status == 404)
            {
                return KetQuaCongCu.LoiDichVu("Không tìm thấy dữ liệu được hỏi.");
            }

            return KetQuaCongCu.LoiDichVu("Hệ thống đang bận, chưa lấy được số liệu. Hãy báo người dùng thử lại sau.");
        }
    }
}
