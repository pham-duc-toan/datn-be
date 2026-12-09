using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using ClickHouse.Client.ADO;
using ClickHouse.Client.Copy;
using ClickHouse.Client.Utility;
using Crowd.Admin.Api.Dtos;
using Microsoft.Extensions.Options;

namespace Crowd.Admin.Api.Services
{
    /// <summary>Cau hinh muc "AdminClickHouse" (kien truc 3.57): database ClickHouse "admin" cua admin-svc.</summary>
    public sealed class AdminClickHouseOptions
    {
        public const string SectionName = "AdminClickHouse";

        /// <summary>Chuoi ket noi (user admin_ch — chi SELECT + INSERT). Rong = tat lich su request va thong ke ngay.</summary>
        public string ConnectionString { get; set; } = string.Empty;
    }

    /// <summary>Bo loc danh sach lich su request — chi tren cac cot loc co chi muc / khoa sap xep.</summary>
    public sealed class LocRequest
    {
        public string? Direction { get; set; }

        /// <summary>"200" (dung ma) | "2xx" / "4xx" / "5xx" (nhom) | "0" (khong co tra loi).</summary>
        public string? Status { get; set; }

        public string? UserId { get; set; }

        public string? CorrelationId { get; set; }

        public DateTimeOffset? From { get; set; }

        public DateTimeOffset? To { get; set; }

        /// <summary>Con tro "timeMs_id" cua dong cuoi trang truoc.</summary>
        public string? Before { get; set; }

        public int Limit { get; set; }
    }

    /// <summary>Mot dong da doc tu Kafka, san sang ghi vao admin.request_log.</summary>
    public sealed class DongRequestLog
    {
        public DongRequestLog(Guid id, DateTime timeUtc, string direction, string userId, string correlationId, int status,
            string request, string response)
        {
            Id = id;
            TimeUtc = timeUtc;
            Direction = direction;
            UserId = userId;
            CorrelationId = correlationId;
            Status = status;
            Request = request;
            Response = response;
        }

        public Guid Id { get; }

        public DateTime TimeUtc { get; }

        public string Direction { get; }

        public string UserId { get; }

        public string CorrelationId { get; }

        public int Status { get; }

        /// <summary>JSON nguyen van cua phan request (dung tung byte nhu service da ghi).</summary>
        public string Request { get; }

        public string Response { get; }
    }

    /// <summary>
    /// Bang ClickHouse admin.request_log (kien truc 3.57, tao boi ch-init tu infra/clickhouse/admin.sql) — MOT bang:
    ///   cot loc  id, time, direction, user_id, correlation_id, status  (ORDER BY (time, id); bloom filter id /
    ///            correlation_id / user_id)
    ///   request  JSON nguyen van phan gui di; response  JSON nguyen van phan nhan ve.
    /// admin-svc chi SELECT + INSERT (khong sua / xoa duoc). Giu 30 ngay bang TTL cua bang (ClickHouse tu xoa ca phan).
    /// Doc: Kafka giao it nhat mot lan → hiem khi co dong trung id; danh sach / chi tiet chi lay mot dong moi id.
    /// </summary>
    public sealed class LichSuRequestStore
    {
        public const int SoDongToiDa = 200;

        private static readonly string[] CotGhi = new string[]
        {
            "id", "time", "direction", "user_id", "correlation_id", "status", "request", "response",
        };

        // Tom tat cho danh sach: tach tu JSON (chi 50–200 dong moi trang).
        private const string CotTomTat = @"id, time, direction, user_id, correlation_id, status,
    JSONExtractString(request, 'protocol'), JSONExtractString(request, 'from'), JSONExtractString(request, 'to'),
    JSONExtractString(request, 'service'), JSONExtractString(request, 'client_ip'), JSONExtractString(request, 'method'),
    JSONExtractString(request, 'url'), JSONExtractInt(response, 'duration_ms'), JSONExtractString(response, 'error'),
    JSONExtractString(request, 'body', 'kind'), JSONExtractInt(request, 'body', 'size'),
    JSONExtractString(response, 'body', 'kind'), JSONExtractInt(response, 'body', 'size')";

        private readonly AdminClickHouseOptions _o;

        public LichSuRequestStore(IOptions<AdminClickHouseOptions> options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            _o = options.Value;
        }

        public bool DaCauHinh
        {
            get { return !string.IsNullOrWhiteSpace(_o.ConnectionString); }
        }

        /// <summary>
        /// Ghi mot lo dong. maChongTrung: ClickHouse bo qua lo GIONG HET da ghi (insert_deduplication_token) — ghi lai cung
        /// lo sau khi khong ro lan truoc thanh cong hay chua thi khong nhan doi.
        /// </summary>
        public async Task GhiLoAsync(IReadOnlyList<DongRequestLog> lo, string maChongTrung, CancellationToken ct)
        {
            if (lo == null)
            {
                throw new ArgumentNullException(nameof(lo));
            }

            if (lo.Count == 0)
            {
                return;
            }

            List<object[]> hang = new List<object[]>(lo.Count);
            foreach (DongRequestLog d in lo)
            {
                hang.Add(new object[] { d.Id, d.TimeUtc, d.Direction, d.UserId, d.CorrelationId, d.Status, d.Request, d.Response });
            }

            using (ClickHouseConnection c = new ClickHouseConnection(_o.ConnectionString))
            {
                if (!string.IsNullOrEmpty(maChongTrung))
                {
                    c.CustomSettings["insert_deduplication_token"] = maChongTrung;
                }

                await c.OpenAsync(ct);
                using (ClickHouseBulkCopy copy = new ClickHouseBulkCopy(c) { DestinationTableName = "request_log", ColumnNames = CotGhi })
                {
                    await copy.InitAsync();
                    await copy.WriteToServerAsync(hang, ct);
                }
            }
        }

        public async Task<RequestLogPage> DanhSachAsync(LocRequest loc, CancellationToken ct)
        {
            if (loc == null)
            {
                throw new ArgumentNullException(nameof(loc));
            }

            int soDong = loc.Limit < 1 || loc.Limit > SoDongToiDa ? 50 : loc.Limit;
            Dictionary<string, object> thamSo = new Dictionary<string, object>();
            string dieuKien = DieuKien(loc, thamSo);
            thamSo.Add("n", soDong);
            string sql = "SELECT " + CotTomTat + " FROM request_log" + dieuKien + " ORDER BY time DESC, id DESC LIMIT {n:UInt32}";

            List<RequestLogItem> ds = new List<RequestLogItem>();
            HashSet<string> daCo = new HashSet<string>(StringComparer.Ordinal);
            using (ClickHouseConnection c = new ClickHouseConnection(_o.ConnectionString))
            {
                await c.OpenAsync(ct);
                using (ClickHouseCommand cmd = c.CreateCommand())
                {
                    cmd.CommandText = sql;
                    GanThamSo(cmd, thamSo);
                    using (DbDataReader r = await cmd.ExecuteReaderAsync(ct))
                    {
                        while (await r.ReadAsync(ct))
                        {
                            RequestLogItem i = DocTomTat(r);
                            // Kafka giao it nhat mot lan: ban trung (hiem) chi hien mot lan.
                            if (daCo.Add(i.Id))
                            {
                                ds.Add(i);
                            }
                        }
                    }
                }
            }

            string? tiep = null;
            if (ds.Count == soDong)
            {
                RequestLogItem cuoi = ds[ds.Count - 1];
                tiep = cuoi.Time.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture) + "_" + cuoi.Id;
            }

            return new RequestLogPage { Items = ds, NextCursor = tiep };
        }

        /// <summary>
        /// Chi tiet theo id. Id la UUIDv7 (48 bit dau = mili giay luc tao) → chi doc partition / khoang khoa quanh thoi diem
        /// do (± 1 gio), khong quet ca bang.
        /// </summary>
        public async Task<RequestLogDetail?> ChiTietAsync(string id, CancellationToken ct)
        {
            Guid g;
            if (!Guid.TryParse(id, out g))
            {
                return null;
            }

            long ms = ThoiDiemUuidV7(g);
            Dictionary<string, object> thamSo = new Dictionary<string, object>();
            thamSo.Add("id", g);
            thamSo.Add("tu", ms - 3600000L);
            thamSo.Add("den", ms + 3600000L);
            string sql = "SELECT " + CotTomTat + @", request, response FROM request_log
WHERE time >= fromUnixTimestamp64Milli({tu:Int64}, 'UTC') AND time <= fromUnixTimestamp64Milli({den:Int64}, 'UTC') AND id = {id:UUID}
LIMIT 1";
            using (ClickHouseConnection c = new ClickHouseConnection(_o.ConnectionString))
            {
                await c.OpenAsync(ct);
                using (ClickHouseCommand cmd = c.CreateCommand())
                {
                    cmd.CommandText = sql;
                    GanThamSo(cmd, thamSo);
                    using (DbDataReader r = await cmd.ExecuteReaderAsync(ct))
                    {
                        if (!await r.ReadAsync(ct))
                        {
                            return null;
                        }

                        return new RequestLogDetail
                        {
                            Summary = DocTomTat(r),
                            Request = DocJson(r.GetString(19)),
                            Response = DocJson(r.GetString(20)),
                        };
                    }
                }
            }
        }

        /// <summary>Mili giay Unix trong 48 bit dau cua UUIDv7. Ham thuan — test duoc.</summary>
        public static long ThoiDiemUuidV7(Guid g)
        {
            byte[] b = g.ToByteArray(true);
            long ms = 0;
            for (int i = 0; i < 6; i++)
            {
                ms = (ms << 8) | b[i];
            }

            return ms;
        }

        /// <summary>WHERE tu bo loc (tham so hoa, khong ghep chuoi nguoi dung). Ham thuan — test duoc.</summary>
        public static string DieuKien(LocRequest loc, Dictionary<string, object> thamSo)
        {
            if (loc == null)
            {
                throw new ArgumentNullException(nameof(loc));
            }

            if (thamSo == null)
            {
                throw new ArgumentNullException(nameof(thamSo));
            }

            List<string> dk = new List<string>();
            if (!string.IsNullOrWhiteSpace(loc.Direction))
            {
                string d = loc.Direction.Trim().ToLowerInvariant();
                if (d != "in" && d != "out")
                {
                    throw new AdminException(400, "chieu_khong_hop_le", "direction: in | out.");
                }

                dk.Add("direction = {dir:String}");
                thamSo.Add("dir", d);
            }

            if (!string.IsNullOrWhiteSpace(loc.Status))
            {
                string s = loc.Status.Trim().ToLowerInvariant();
                int ma;
                if (s.Length == 3 && s.EndsWith("xx", StringComparison.Ordinal) && char.IsDigit(s[0]))
                {
                    int nhom = s[0] - '0';
                    dk.Add("status >= {st_tu:Int32} AND status < {st_den:Int32}");
                    thamSo.Add("st_tu", nhom * 100);
                    thamSo.Add("st_den", (nhom + 1) * 100);
                }
                else if (int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out ma))
                {
                    dk.Add("status = {st:Int32}");
                    thamSo.Add("st", ma);
                }
                else
                {
                    throw new AdminException(400, "ma_tra_ve_khong_hop_le", "status: một mã (vd 404), một nhóm (2xx, 4xx, 5xx) hoặc 0.");
                }
            }

            Bang(dk, thamSo, "user_id", "uid", loc.UserId);
            Bang(dk, thamSo, "correlation_id", "cid", loc.CorrelationId);
            if (loc.From.HasValue)
            {
                dk.Add("time >= fromUnixTimestamp64Milli({tu:Int64}, 'UTC')");
                thamSo.Add("tu", loc.From.Value.ToUnixTimeMilliseconds());
            }

            if (loc.To.HasValue)
            {
                dk.Add("time < fromUnixTimestamp64Milli({den:Int64}, 'UTC')");
                thamSo.Add("den", loc.To.Value.ToUnixTimeMilliseconds());
            }

            if (!string.IsNullOrWhiteSpace(loc.Before))
            {
                string[] phan = loc.Before.Split('_', 2);
                long ms;
                Guid idTruoc;
                if (phan.Length != 2 || !long.TryParse(phan[0], NumberStyles.None, CultureInfo.InvariantCulture, out ms)
                    || !Guid.TryParse(phan[1], out idTruoc))
                {
                    throw new AdminException(400, "con_tro_khong_hop_le", "before không hợp lệ — dùng nextCursor của trang trước.");
                }

                dk.Add("(time, id) < (fromUnixTimestamp64Milli({ct_ms:Int64}, 'UTC'), {ct_id:UUID})");
                thamSo.Add("ct_ms", ms);
                thamSo.Add("ct_id", idTruoc);
            }

            if (dk.Count == 0)
            {
                return string.Empty;
            }

            StringBuilder sb = new StringBuilder(" WHERE ");
            for (int i = 0; i < dk.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append(" AND ");
                }

                sb.Append(dk[i]);
            }

            return sb.ToString();
        }

        private static void Bang(List<string> dk, Dictionary<string, object> thamSo, string cot, string ten, string? giaTri)
        {
            if (string.IsNullOrWhiteSpace(giaTri))
            {
                return;
            }

            dk.Add(cot + " = {" + ten + ":String}");
            thamSo.Add(ten, giaTri.Trim());
        }

        private static RequestLogItem DocTomTat(DbDataReader r)
        {
            DateTime t = DateTime.SpecifyKind(Convert.ToDateTime(r.GetValue(1), CultureInfo.InvariantCulture), DateTimeKind.Utc);
            return new RequestLogItem
            {
                Id = Convert.ToString(r.GetValue(0), CultureInfo.InvariantCulture) ?? string.Empty,
                Time = new DateTimeOffset(t),
                Direction = r.GetString(2),
                UserId = r.GetString(3),
                CorrelationId = r.GetString(4),
                Status = Convert.ToInt32(r.GetValue(5), CultureInfo.InvariantCulture),
                Protocol = r.GetString(6),
                From = r.GetString(7),
                To = r.GetString(8),
                Service = r.GetString(9),
                ClientIp = r.GetString(10),
                Method = r.GetString(11),
                Url = r.GetString(12),
                DurationMs = Convert.ToInt64(r.GetValue(13), CultureInfo.InvariantCulture),
                Error = r.GetString(14),
                RequestBodyKind = r.GetString(15),
                RequestBodySize = Convert.ToInt64(r.GetValue(16), CultureInfo.InvariantCulture),
                ResponseBodyKind = r.GetString(17),
                ResponseBodySize = Convert.ToInt64(r.GetValue(18), CultureInfo.InvariantCulture),
            };
        }

        private static JsonNode? DocJson(string s)
        {
            if (string.IsNullOrWhiteSpace(s))
            {
                return null;
            }

            try
            {
                return JsonNode.Parse(s);
            }
            catch (System.Text.Json.JsonException)
            {
                return JsonValue.Create(s);
            }
        }

        private static void GanThamSo(ClickHouseCommand cmd, Dictionary<string, object>? thamSo)
        {
            if (thamSo == null)
            {
                return;
            }

            foreach (KeyValuePair<string, object> p in thamSo)
            {
                cmd.AddParameter(p.Key, p.Value);
            }
        }
    }
}
