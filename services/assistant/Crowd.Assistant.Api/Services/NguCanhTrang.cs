using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Assistant.Api.Helpers;
using Crowd.Assistant.Api.KienThuc;
using Microsoft.Extensions.Logging;

namespace Crowd.Assistant.Api.Services
{
    /// <summary>
    /// Trang nguoi dung dang dung, da khop voi kien thuc cua vai (ke hoach chatbot muc 2 buoc 5 va 3.2): trang, tab, bo loc,
    /// va doi tuong dang mo (vd du an) lay bang token nguoi dung.
    /// </summary>
    public sealed class NguCanhTrang
    {
        public NguCanhTrang(string role, KienThucVai vai, string page, KetQuaKhop khop)
        {
            Role = role;
            Vai = vai;
            Page = page;
            Khop = khop;
        }

        public string Role { get; }

        public KienThucVai Vai { get; }

        /// <summary>Chuoi trang FE gui nguyen van (pathname + search).</summary>
        public string Page { get; }

        public KetQuaKhop Khop { get; }

        /// <summary>Trang khop (null = khong khop / khong thuoc vai → chi dung phan tong quan).</summary>
        public KienThucTrang? Trang
        {
            get { return Khop.Trang; }
        }

        /// <summary>Gia tri ?tab= neu trang co tab do trong file kien thuc.</summary>
        public string? Tab { get; set; }

        public string? TabNoiDung { get; set; }

        /// <summary>Bo loc khac tren query, da viet thanh cau ngan ("nhóm: Cổng link").</summary>
        public List<string> BoLoc { get; } = new List<string>();

        /// <summary>Ma du an cua trang (trang co loaiDoiTuong = du_an). Cau hoi khong noi ten du an thi dung du an nay.</summary>
        public Guid? DuAnId { get; set; }

        public string? TenDuAn { get; set; }

        /// <summary>Cac dong mo ta doi tuong dang mo ("Trạng thái: Đang chạy").</summary>
        public List<string> DoiTuong { get; } = new List<string>();
    }

    /// <summary>Dung <see cref="NguCanhTrang"/> tu chuoi trang FE gui kem cau hoi.</summary>
    public sealed class DungNguCanh
    {
        private static readonly Dictionary<string, string> NhanBoLoc = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["group"] = "nhóm",
            ["status"] = "trạng thái",
            ["state"] = "trạng thái",
            ["q"] = "từ khoá",
            ["role"] = "vai trò",
            ["type"] = "loại",
            ["sort"] = "sắp xếp",
            ["minReward"] = "thưởng tối thiểu",
            ["maxQuestions"] = "số câu tối đa",
            ["noTest"] = "không cần bài test",
            ["unread"] = "chỉ chưa đọc",
            ["campaign"] = "chiến dịch",
            ["locked"] = "đang khoá",
        };

        // Tham so ky thuat / nhay cam tren URL (ma moi, ma giao dich...) khong dua vao loi dan.
        private static readonly string[] BoQua = new string[] { "tab", "id", "code", "intent", "orderId", "apptransid", "vnp_TxnRef", "page" };

        private const int ToiDaBoLoc = 6;

        private readonly IDichVuChu _dichVu;
        private readonly ILogger<DungNguCanh> _logger;

        public DungNguCanh(IDichVuChu dichVu, ILogger<DungNguCanh> logger)
        {
            if (dichVu == null)
            {
                throw new ArgumentNullException(nameof(dichVu));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _dichVu = dichVu;
            _logger = logger;
        }

        public async Task<NguCanhTrang> DungAsync(string role, KienThucVai vai, string page, string? authorization, CancellationToken ct)
        {
            if (vai == null)
            {
                throw new ArgumentNullException(nameof(vai));
            }

            // Chi khop voi trang CUA VAI nay: labeler gui /admin/... thi khong khop gi → khong nap kien thuc admin.
            KetQuaKhop khop = KhopTrang.Khop(vai, page);
            NguCanhTrang nc = new NguCanhTrang(role, vai, page, khop);
            AssistantMetrics.GhiNguCanhTrang(role, khop.Trang != null);
            if (khop.Trang == null)
            {
                return nc;
            }

            DocQuery(nc);
            if (khop.Trang.LoaiDoiTuong != null && khop.Id.HasValue)
            {
                nc.DuAnId = khop.Id.Value;
            }

            if (khop.Trang.DoiTuong != null && khop.Id.HasValue)
            {
                await DocDoiTuongAsync(nc, khop.Trang.DoiTuong, khop.Id.Value, authorization, ct);
            }

            return nc;
        }

        private static void DocQuery(NguCanhTrang nc)
        {
            KienThucTrang trang = nc.Trang!;
            foreach (KeyValuePair<string, string> kv in nc.Khop.Query)
            {
                if (string.Equals(kv.Key, "tab", StringComparison.OrdinalIgnoreCase))
                {
                    string? moTa;
                    if (trang.Tab.TryGetValue(kv.Value, out moTa))
                    {
                        nc.Tab = kv.Value;
                        nc.TabNoiDung = moTa;
                    }

                    continue;
                }

                if (nc.BoLoc.Count >= ToiDaBoLoc || kv.Value.Length == 0 || Array.IndexOf(BoQua, kv.Key) >= 0
                    || kv.Key.StartsWith("vnp_", StringComparison.Ordinal))
                {
                    continue;
                }

                string? nhan;
                string ten = NhanBoLoc.TryGetValue(kv.Key, out nhan) ? nhan : kv.Key;
                nc.BoLoc.Add(ten + ": " + HienThi.CatChu(kv.Value, 60));
            }
        }

        private async Task DocDoiTuongAsync(NguCanhTrang nc, KienThucDoiTuong doiTuong, Guid id, string? authorization, CancellationToken ct)
        {
            string duongDan = doiTuong.Api.Substring(4).Replace("{id}", id.ToString(), StringComparison.Ordinal);
            PhanHoiDichVu ph;
            try
            {
                ph = await _dichVu.GetAsync(duongDan, authorization, ct);
            }
            catch (DichVuChuException ex)
            {
                _logger.LogDebug("Khong doc duoc doi tuong cua trang {Trang}: {Loi}", nc.Trang!.Ma, ex.Message);
                return;
            }

            // 403 / 404 (khong xem duoc): bo qua, khong bao loi cho nguoi dung.
            JsonObject? obj = ph.Ok ? ph.Body as JsonObject : null;
            if (obj == null)
            {
                return;
            }

            foreach (KienThucTruong f in doiTuong.Truong)
            {
                JsonNode? v = TimThuocTinh(obj, f.Ten);
                string? text = v == null ? null : DinhDang(v, f.Kieu);
                if (string.IsNullOrEmpty(text))
                {
                    continue;
                }

                nc.DoiTuong.Add(f.Nhan + ": " + HienThi.CatChu(text, 120));
                if (nc.Trang!.LoaiDoiTuong != null && string.Equals(f.Ten, "name", StringComparison.OrdinalIgnoreCase))
                {
                    nc.TenDuAn = text;
                }
            }
        }

        private static JsonNode? TimThuocTinh(JsonObject obj, string ten)
        {
            foreach (KeyValuePair<string, JsonNode?> kv in obj)
            {
                if (string.Equals(kv.Key, ten, StringComparison.OrdinalIgnoreCase))
                {
                    return kv.Value;
                }
            }

            return null;
        }

        private static string? DinhDang(JsonNode v, string kieu)
        {
            JsonValue? jv = v as JsonValue;
            if (jv == null)
            {
                return null;
            }

            JsonValueKind loai = jv.GetValueKind();
            if (loai == JsonValueKind.Null)
            {
                return null;
            }

            string tho = loai == JsonValueKind.String ? jv.GetValue<string>() : jv.ToJsonString();
            switch (kieu)
            {
                case "tien":
                    long vnd;
                    return long.TryParse(tho, NumberStyles.Integer, CultureInfo.InvariantCulture, out vnd) ? HienThi.Tien(vnd) : null;
                case "ngay":
                    DateTimeOffset t;
                    return DateTimeOffset.TryParse(tho, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? HienThi.NgayGio(t) : null;
                case "trang_thai_du_an":
                    return HienThi.TrangThaiDuAnVn(tho);
                case "trang_thai_bai_lam":
                    return HienThi.TrangThaiBaiLamVn(tho);
                default:
                    return tho;
            }
        }
    }
}
