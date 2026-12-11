using System;
using System.Collections.Generic;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Crowd.Seeding
{
    /// <summary>
    /// Ten lop de doc cho du lieu mau. Kich ban va danh muc du lieu that viet lop dang ma ("meo_ba_tu", "an_toan") cho de
    /// go; nguoi xem giao dien thi phai thay "Mèo Ba Tư", "An toàn" — nguoi thue that tu go ten lop nen khong mac.
    /// Doi o MOT cho: luc dung model seed (tap nhan + dap an), nen file du lieu va kich ban giu nguyen.
    /// </summary>
    public static class TenLopMau
    {
        private static readonly Dictionary<string, string> Ten = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "TEN_NGUOI", "Tên người" },
            { "DIA_DIEM", "Địa điểm" },
            { "TO_CHUC", "Tổ chức" },
            { "an_toan", "An toàn" },
            { "khong_an_toan", "Không an toàn" },
            { "chai_lo", "Chai lọ" },
            { "lon", "Lon" },
            { "hop", "Hộp" },
            { "giay", "Giấy" },
            { "bia_carton", "Bìa carton" },
            { "nhua", "Nhựa" },
            { "kim_loai", "Kim loại" },
            { "thuy_tinh", "Thuỷ tinh" },
            { "rac_khac", "Rác khác" },
            { "giong_noi", "Giọng nói" },
            { "nhac", "Nhạc" },
            { "im_lang", "Im lặng" },
            { "khoe_manh", "Khoẻ mạnh" },
            { "dom_goc_la", "Đốm góc lá" },
            { "gi_sat", "Gỉ sắt" },
            { "meo_ba_tu", "Mèo Ba Tư" },
            { "meo_xiem", "Mèo Xiêm" },
            { "cho_shiba", "Chó Shiba" },
            { "cho_samoyed", "Chó Samoyed" },
            { "pin", "Pin" },
            { "man_hinh", "Màn hình" },
            { "camera", "Camera" },
            { "hieu_nang", "Hiệu năng" },
            { "am_thanh", "Âm thanh" },
            { "ket_noi", "Kết nối" },
            { "thiet_ke", "Thiết kế" },
            { "gia_ca", "Giá cả" },
            { "dich_vu", "Dịch vụ" },
            { "tam", "Tâm" },
            { "tich_cuc", "Tích cực" },
            { "tieu_cuc", "Tiêu cực" },
            { "trung_tinh", "Trung tính" },
            { "vat_the", "Vật thể" },
        };

        private static readonly JsonSerializerOptions Ghi = new JsonSerializerOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        /// <summary>Ten de doc cua mot ma lop; ma la thi giu nguyen.</summary>
        public static string Doc(string ma)
        {
            string? ten;
            return Ten.TryGetValue(ma, out ten) ? ten : ma;
        }

        /// <summary>Tap nhan: doi tools[].classes. Ten cong cu (khoa) giu nguyen.</summary>
        public static string TapNhan(string json)
        {
            JsonNode? goc = JsonNode.Parse(json);
            JsonArray? congCu = goc?["tools"] as JsonArray;
            if (congCu == null)
            {
                return json;
            }

            foreach (JsonNode? t in congCu)
            {
                DoiMang(t?["classes"] as JsonArray);
            }

            return goc!.ToJsonString(Ghi);
        }

        /// <summary>Dap an: doi moi "labelIds":[...] va "labelId":"..." o moi tang. Khoa cong cu giu nguyen.</summary>
        public static string DapAn(string json)
        {
            JsonNode? goc = JsonNode.Parse(json);
            if (goc == null)
            {
                return json;
            }

            Duyet(goc);
            return goc.ToJsonString(Ghi);
        }

        private static void Duyet(JsonNode nut)
        {
            JsonObject? o = nut as JsonObject;
            if (o != null)
            {
                List<string> khoa = new List<string>();
                foreach (KeyValuePair<string, JsonNode?> kv in o)
                {
                    khoa.Add(kv.Key);
                }

                foreach (string k in khoa)
                {
                    JsonNode? v = o[k];
                    if (v == null)
                    {
                        continue;
                    }

                    if (k == "labelIds")
                    {
                        DoiMang(v as JsonArray);
                    }
                    else if (k == "labelId" && v is JsonValue && v.GetValueKind() == JsonValueKind.String)
                    {
                        o[k] = Doc(v.GetValue<string>());
                    }
                    else
                    {
                        Duyet(v);
                    }
                }

                return;
            }

            JsonArray? a = nut as JsonArray;
            if (a != null)
            {
                foreach (JsonNode? x in a)
                {
                    if (x != null)
                    {
                        Duyet(x);
                    }
                }
            }
        }

        private static void DoiMang(JsonArray? mang)
        {
            if (mang == null)
            {
                return;
            }

            for (int i = 0; i < mang.Count; i++)
            {
                JsonNode? x = mang[i];
                if (x is JsonValue && x.GetValueKind() == JsonValueKind.String)
                {
                    mang[i] = Doc(x.GetValue<string>());
                }
            }
        }
    }
}
