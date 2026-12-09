using System;
using System.Text;
using System.Text.Json;

namespace Crowd.Admin.Api.Services
{
    /// <summary>
    /// Message topic request-log (JSON cua BanGhiRequest — shared/request-log) → mot dong admin.request_log (kien truc 3.57):
    ///   id, time_ms, direction, user_id, correlation_id  → cot loc;  response.status → cot status;
    ///   request / response                              → hai cot JSON, lay NGUYEN VAN tung byte cua doan JSON con
    ///                                                      (khong phan tich roi ghi lai — giu dung thu tu, khoang trang).
    /// Ham thuan — test duoc. Message hong → FormatException kem ly do (worker ghi log Error kem message goc roi bo qua).
    /// </summary>
    public static class DocBanGhiKafka
    {
        public static DongRequestLog Doc(byte[] message)
        {
            if (message == null || message.Length == 0)
            {
                throw new FormatException("Message rong.");
            }

            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(message);
            }
            catch (JsonException ex)
            {
                throw new FormatException("Khong phai JSON: " + ex.Message);
            }

            using (doc)
            {
                JsonElement goc = doc.RootElement;
                if (goc.ValueKind != JsonValueKind.Object)
                {
                    throw new FormatException("JSON goc phai la object.");
                }

                Guid id;
                if (!Guid.TryParse(Chuoi(goc, "id", true), out id))
                {
                    throw new FormatException("id khong phai UUID.");
                }

                JsonElement thoiDiem;
                long ms;
                if (!goc.TryGetProperty("time_ms", out thoiDiem) || thoiDiem.ValueKind != JsonValueKind.Number || !thoiDiem.TryGetInt64(out ms)
                    || ms <= 0)
                {
                    throw new FormatException("time_ms phai la so mili giay Unix.");
                }

                string chieu = Chuoi(goc, "direction", true);
                if (chieu != "in" && chieu != "out")
                {
                    throw new FormatException("direction phai la in | out.");
                }

                JsonElement request = Doan(goc, "request");
                JsonElement response = Doan(goc, "response");
                int status = 0;
                JsonElement ma;
                if (response.TryGetProperty("status", out ma))
                {
                    if (ma.ValueKind != JsonValueKind.Number || !ma.TryGetInt32(out status))
                    {
                        throw new FormatException("response.status phai la so nguyen.");
                    }
                }

                DateTime luc = DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime;
                return new DongRequestLog(id, luc, chieu, Chuoi(goc, "user_id", false), Chuoi(goc, "correlation_id", false), status,
                    request.GetRawText(), response.GetRawText());
            }
        }

        /// <summary>Message goc de ghi log khi hong: UTF-8 neu doc duoc, khong thi base64.</summary>
        public static string ChoLog(byte[]? message)
        {
            if (message == null)
            {
                return string.Empty;
            }

            try
            {
                return new UTF8Encoding(false, true).GetString(message);
            }
            catch (DecoderFallbackException)
            {
                return "base64:" + Convert.ToBase64String(message);
            }
        }

        private static string Chuoi(JsonElement goc, string ten, bool batBuoc)
        {
            JsonElement v;
            if (!goc.TryGetProperty(ten, out v) || v.ValueKind == JsonValueKind.Null)
            {
                if (batBuoc)
                {
                    throw new FormatException("Thieu " + ten + ".");
                }

                return string.Empty;
            }

            if (v.ValueKind != JsonValueKind.String)
            {
                throw new FormatException(ten + " phai la chuoi.");
            }

            return v.GetString() ?? string.Empty;
        }

        private static JsonElement Doan(JsonElement goc, string ten)
        {
            JsonElement v;
            if (!goc.TryGetProperty(ten, out v) || v.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException(ten + " phai la object.");
            }

            return v;
        }
    }
}
