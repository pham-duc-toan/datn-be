using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Auth.Internal;
using Crowd.BuildingBlocks.Settings;
using Crowd.Ledger.Api.Dtos;
using Crowd.Ledger.Api.Exceptions;
using Crowd.Ledger.Api.Helpers;
using Crowd.Ledger.Domain.ChiTieu;
using Crowd.Ledger.Domain.Common;
using Crowd.Ledger.Domain.Escrows;
using Crowd.Ledger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Crowd.Ledger.Api.Services
{
    /// <summary>
    /// Màn "Thống kê chi tiêu" của người thuê (C30, thay trang Hoá đơn). Mọi số đọc từ BẢNG TỔNG HỢP business_spending_daily
    /// (người thuê, ngày VN, dự án) — bảng này được cộng TRONG CÙNG giao dịch ghi sổ (LedgerWriter.GhiAsync), nên xem không
    /// quét sổ cái: một truy vấn theo khoá chính (business_id, day) dù sổ cái có hàng triệu dòng.
    ///
    /// Khoảng ngày from..to tính theo ngày giờ Việt Nam, gồm cả hai đầu; thiếu thì lấy tháng này. Mọi người thuê chỉ thấy số của
    /// chính mình (id lấy từ token, không nhận từ query).
    ///
    /// Tên dự án: ledger đã có đường hỏi project-svc (gRPC LedgerData, kiến trúc 3.24) — hỏi MỘT lần cho cả trang (tối đa 100
    /// dự án), không đọc view và không giữ bản sao. project-svc không trả lời thì tên rút gọn "Dự án xxxxxxxx", số tiền vẫn đúng.
    /// </summary>
    public sealed class ChiTieuService
    {
        /// <summary>Khoảng xem trên màn hình: tối đa bấy nhiêu tháng lịch (chặn truy vấn / biểu đồ vô hạn).</summary>
        public const int SoThangToiDaKhiXem = 60;

        public const int TrangToiDa = 100;

        /// <summary>Bản kê xuất file không in quá bấy nhiêu dự án — vượt thì báo thu hẹp khoảng ngày.</summary>
        public const int DuAnToiDaTrenBanKe = 2000;

        private readonly LedgerDbContext _db;
        private readonly TenDuAnClient _tenDuAn;
        private readonly IdentityClient _identity;
        private readonly ISettings _settings;
        private readonly TimeProvider _clock;
        private readonly ILogger<ChiTieuService> _logger;

        public ChiTieuService(
            LedgerDbContext db,
            TenDuAnClient tenDuAn,
            IdentityClient identity,
            ISettings settings,
            TimeProvider clock,
            ILogger<ChiTieuService> logger)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (tenDuAn == null)
            {
                throw new ArgumentNullException(nameof(tenDuAn));
            }

            if (identity == null)
            {
                throw new ArgumentNullException(nameof(identity));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _db = db;
            _tenDuAn = tenDuAn;
            _identity = identity;
            _settings = settings;
            _clock = clock;
            _logger = logger;
        }

        // =====================================================================
        // SO TONG
        // =====================================================================

        public async Task<ChiTieuTongResponse> TongAsync(Caller caller, DateOnly? from, DateOnly? to, Guid? projectId, CancellationToken ct)
        {
            Guid uid = caller.LayUserId();
            DateOnly tu;
            DateOnly den;
            ChonKhoang(from, to, SoThangToiDaKhiXem, out tu, out den);
            return await DocTongAsync(uid, tu, den, projectId, ct);
        }

        private async Task<ChiTieuTongResponse> DocTongAsync(Guid uid, DateOnly tu, DateOnly den, Guid? projectId, CancellationToken ct)
        {
            bool loc = projectId.HasValue;
            Guid duAn = projectId.GetValueOrDefault();
            List<DongTong> dong = await _db.Database.SqlQuery<DongTong>($@"
                SELECT COALESCE(SUM(deposited_vnd), 0)::bigint AS ""Nap"",
                       COALESCE(SUM(reserved_vnd), 0)::bigint AS ""KyQuy"",
                       COALESCE(SUM(reward_paid_vnd), 0)::bigint AS ""Thuong"",
                       COALESCE(SUM(gate_paid_vnd), 0)::bigint AS ""CongLink"",
                       COALESCE(SUM(platform_fee_vnd), 0)::bigint AS ""Phi"",
                       COALESCE(SUM(refunded_vnd), 0)::bigint AS ""Hoan""
                FROM business_spending_daily
                WHERE business_id = {uid} AND day >= {tu} AND day <= {den}
                  AND ({loc} = false OR project_id = {duAn})").ToListAsync(ct);

            DongTong d = dong.Count > 0 ? dong[0] : new DongTong();
            return new ChiTieuTongResponse
            {
                From = tu,
                To = den,
                ProjectId = projectId,
                DepositedVnd = d.Nap,
                ReservedVnd = d.KyQuy,
                RewardPaidVnd = d.Thuong,
                GatePaidVnd = d.CongLink,
                PlatformFeeVnd = d.Phi,
                RefundedVnd = d.Hoan,
            };
        }

        // =====================================================================
        // BANG THEO DU AN
        // =====================================================================

        public async Task<PagedResponse<ChiTieuDuAnDto>> TheoDuAnAsync(
            Caller caller, DateOnly? from, DateOnly? to, Guid? projectId, int page, int pageSize, CancellationToken ct)
        {
            Guid uid = caller.LayUserId();
            DateOnly tu;
            DateOnly den;
            ChonKhoang(from, to, SoThangToiDaKhiXem, out tu, out den);

            int trang = page < 1 ? 1 : page;
            int co = pageSize < 1 || pageSize > TrangToiDa ? 20 : pageSize;

            long tong = await DemDuAnAsync(uid, tu, den, projectId, ct);
            List<DongDuAn> dong = await DocDuAnAsync(uid, tu, den, projectId, co, (trang - 1) * co, ct);
            List<ChiTieuDuAnDto> items = await GhepThongTinDuAnAsync(dong, true, ct);

            return new PagedResponse<ChiTieuDuAnDto> { Items = items, Page = trang, PageSize = co, Total = (int)Math.Min(tong, int.MaxValue) };
        }

        private async Task<long> DemDuAnAsync(Guid uid, DateOnly tu, DateOnly den, Guid? projectId, CancellationToken ct)
        {
            bool loc = projectId.HasValue;
            Guid duAn = projectId.GetValueOrDefault();
            Guid khong = ChiTieuNgay.KhongDuAn;
            List<long> kq = await _db.Database.SqlQuery<long>($@"
                SELECT COUNT(DISTINCT project_id)::bigint AS ""Value""
                FROM business_spending_daily
                WHERE business_id = {uid} AND day >= {tu} AND day <= {den}
                  AND project_id <> {khong} AND ({loc} = false OR project_id = {duAn})").ToListAsync(ct);
            return kq.Count > 0 ? kq[0] : 0;
        }

        private async Task<List<DongDuAn>> DocDuAnAsync(
            Guid uid, DateOnly tu, DateOnly den, Guid? projectId, int gioiHan, int boQua, CancellationToken ct)
        {
            bool loc = projectId.HasValue;
            Guid duAn = projectId.GetValueOrDefault();
            Guid khong = ChiTieuNgay.KhongDuAn;
            return await _db.Database.SqlQuery<DongDuAn>($@"
                SELECT project_id AS ""ProjectId"",
                       SUM(reserved_vnd)::bigint AS ""KyQuy"",
                       SUM(reward_paid_vnd)::bigint AS ""Thuong"",
                       SUM(gate_paid_vnd)::bigint AS ""CongLink"",
                       SUM(platform_fee_vnd)::bigint AS ""Phi"",
                       SUM(refunded_vnd)::bigint AS ""Hoan""
                FROM business_spending_daily
                WHERE business_id = {uid} AND day >= {tu} AND day <= {den}
                  AND project_id <> {khong} AND ({loc} = false OR project_id = {duAn})
                GROUP BY project_id
                ORDER BY MAX(day) DESC, project_id
                LIMIT {gioiHan} OFFSET {boQua}").ToListAsync(ct);
        }

        /// <summary>Ghép tên dự án (project-svc) và thời gian chạy (ký quỹ của ledger) vào các dòng.</summary>
        private async Task<List<ChiTieuDuAnDto>> GhepThongTinDuAnAsync(List<DongDuAn> dong, bool chiuLoiTen, CancellationToken ct)
        {
            List<Guid> ids = dong.Select(d => d.ProjectId).ToList();
            Dictionary<Guid, string> ten = new Dictionary<Guid, string>();
            Dictionary<Guid, ProjectEscrow> kyQuy = new Dictionary<Guid, ProjectEscrow>();

            if (ids.Count > 0)
            {
                // Ky quy dang hieu luc (khac Returned) — toi da mot dong moi du an (chi muc ux_project_escrows_dang_giu).
                List<ProjectEscrow> ds = await _db.Escrows.AsNoTracking()
                    .Where(e => ids.Contains(e.ProjectId) && e.State != EscrowState.Returned)
                    .ToListAsync(ct);
                foreach (ProjectEscrow e in ds)
                {
                    kyQuy[e.ProjectId] = e;
                }

                try
                {
                    ten = await _tenDuAn.LayAsync(ids, ct);
                }
                catch (DichVuKhongSanSangException ex) when (chiuLoiTen)
                {
                    _logger.LogWarning("Khong lay duoc ten du an cho man thong ke chi tieu: {Loi} — hien ten rut gon", ex.Message);
                }
            }

            List<ChiTieuDuAnDto> kq = new List<ChiTieuDuAnDto>();
            foreach (DongDuAn d in dong)
            {
                ProjectEscrow? e;
                kyQuy.TryGetValue(d.ProjectId, out e);
                string? t;
                ten.TryGetValue(d.ProjectId, out t);

                kq.Add(new ChiTieuDuAnDto
                {
                    ProjectId = d.ProjectId,
                    Name = string.IsNullOrWhiteSpace(t) ? TenRutGon(d.ProjectId) : t,
                    RunFrom = e == null ? (DateTimeOffset?)null : e.ReservedAt,
                    RunTo = e == null ? (DateTimeOffset?)null : e.ClosedAt,
                    Running = e != null && (e.State == EscrowState.Active || e.State == EscrowState.Closing),
                    ReservedVnd = d.KyQuy,
                    RewardPaidVnd = d.Thuong,
                    GatePaidVnd = d.CongLink,
                    PlatformFeeVnd = d.Phi,
                    RefundedVnd = d.Hoan,
                });
            }

            return kq;
        }

        public static string TenRutGon(Guid projectId)
        {
            return "Dự án " + projectId.ToString("N").Remove(8);
        }

        // =====================================================================
        // CHUOI THEO THANG
        // =====================================================================

        public async Task<ChiTieuThangResponse> TheoThangAsync(Caller caller, DateOnly? from, DateOnly? to, Guid? projectId, CancellationToken ct)
        {
            Guid uid = caller.LayUserId();
            DateOnly tu;
            DateOnly den;
            ChonKhoang(from, to, SoThangToiDaKhiXem, out tu, out den);
            return new ChiTieuThangResponse { From = tu, To = den, Items = await DocThangAsync(uid, tu, den, projectId, ct) };
        }

        private async Task<List<ChiTieuThangDto>> DocThangAsync(Guid uid, DateOnly tu, DateOnly den, Guid? projectId, CancellationToken ct)
        {
            bool loc = projectId.HasValue;
            Guid duAn = projectId.GetValueOrDefault();
            List<DongThang> dong = await _db.Database.SqlQuery<DongThang>($@"
                SELECT to_char(day, 'YYYY-MM') AS ""Thang"",
                       SUM(reward_paid_vnd)::bigint AS ""Thuong"",
                       SUM(gate_paid_vnd)::bigint AS ""CongLink"",
                       SUM(platform_fee_vnd)::bigint AS ""Phi""
                FROM business_spending_daily
                WHERE business_id = {uid} AND day >= {tu} AND day <= {den}
                  AND ({loc} = false OR project_id = {duAn})
                GROUP BY 1").ToListAsync(ct);

            return DienDuThang(tu, den, dong);
        }

        /// <summary>Đủ mọi tháng từ tháng của tu đến tháng của den; tháng không phát sinh = 0 (biểu đồ cột liên tục).</summary>
        public static List<ChiTieuThangDto> DienDuThang(DateOnly tu, DateOnly den, IReadOnlyCollection<DongThang> dong)
        {
            Dictionary<string, DongThang> theoThang = new Dictionary<string, DongThang>(StringComparer.Ordinal);
            foreach (DongThang d in dong)
            {
                theoThang[d.Thang] = d;
            }

            List<ChiTieuThangDto> kq = new List<ChiTieuThangDto>();
            DateOnly t = new DateOnly(tu.Year, tu.Month, 1);
            DateOnly cuoi = new DateOnly(den.Year, den.Month, 1);
            while (t <= cuoi)
            {
                string khoa = t.ToString("yyyy-MM", CultureInfo.InvariantCulture);
                DongThang? d;
                theoThang.TryGetValue(khoa, out d);
                kq.Add(new ChiTieuThangDto
                {
                    Month = khoa,
                    RewardPaidVnd = d == null ? 0 : d.Thuong,
                    GatePaidVnd = d == null ? 0 : d.CongLink,
                    PlatformFeeVnd = d == null ? 0 : d.Phi,
                });
                t = t.AddMonths(1);
            }

            return kq;
        }

        // =====================================================================
        // XUAT BAN KE (nut "Xuat hoa don")
        // =====================================================================

        /// <summary>
        /// Dựng dữ liệu bản kê cho ĐÚNG khoảng + dự án đang lọc. Tối đa 12 tháng (quá → 400 khoang_qua_dai), thiếu from / to → 400
        /// (xuất file phải biết rõ khoảng). Tạo KHI BẤM — không lưu gì. Giới hạn số lần xuất mỗi phút do gateway đếm (Redis dùng
        /// chung), xem GioiHanTanSuat.
        /// </summary>
        public async Task<BangKeChiTieu> DungBangKeAsync(Caller caller, DateOnly? from, DateOnly? to, Guid? projectId, CancellationToken ct)
        {
            Guid uid = caller.LayUserId();
            if (!from.HasValue || !to.HasValue)
            {
                throw new InvalidValueException("thieu_khoang_ngay", "Hãy chọn khoảng ngày cần xuất (từ ngày – đến ngày).");
            }

            DateOnly tu = from.Value;
            DateOnly den = to.Value;
            KhoangChiTieu.Kiem(tu, den, KhoangChiTieu.SoThangToiDaKhiXuat);

            long soDuAn = await DemDuAnAsync(uid, tu, den, projectId, ct);
            if (soDuAn > DuAnToiDaTrenBanKe)
            {
                throw new InvalidValueException(
                    "qua_nhieu_du_an",
                    "Khoảng này có hơn " + DuAnToiDaTrenBanKe.ToString(CultureInfo.InvariantCulture) + " dự án — hãy chọn khoảng ngắn hơn hoặc lọc theo một dự án.");
            }

            NguoiMuaHoaDon? nguoi = await _identity.LayNguoiMuaHoaDonAsync(uid, ct);
            if (nguoi == null)
            {
                throw new NotFoundException("Không tìm thấy tài khoản người thuê.");
            }

            ChiTieuTongResponse tong = await DocTongAsync(uid, tu, den, projectId, ct);
            List<DongDuAn> dong = await DocDuAnAsync(uid, tu, den, projectId, DuAnToiDaTrenBanKe, 0, ct);
            // Tên dự án in trên văn bản: không lấy được thì 503 để thử lại, không in tên rút gọn lên bản kê.
            List<ChiTieuDuAnDto> duAn = await GhepThongTinDuAnAsync(dong, false, ct);
            List<ChiTieuThangDto> thang = await DocThangAsync(uid, tu, den, projectId, ct);

            string? tenLoc = null;
            if (projectId.HasValue)
            {
                foreach (ChiTieuDuAnDto d in duAn)
                {
                    if (d.ProjectId == projectId.Value)
                    {
                        tenLoc = d.Name;
                    }
                }

                if (tenLoc == null)
                {
                    tenLoc = TenRutGon(projectId.Value);
                }
            }

            return new BangKeChiTieu
            {
                TenNguoiThue = nguoi.Name,
                EmailNguoiThue = nguoi.Email,
                TenDonViCungCap = _settings.Chuoi(SettingKeys.InvoiceSellerName),
                DiaChiDonViCungCap = _settings.Chuoi(SettingKeys.InvoiceSellerAddress),
                From = tu,
                To = den,
                TenDuAnLoc = tenLoc,
                NgayXuat = PhanTichChiTieu.NgayVietNam(_clock.GetUtcNow()),
                Tong = tong,
                DuAn = duAn,
                Thang = thang,
            };
        }

        // =====================================================================

        /// <summary>from / to bỏ trống → tháng này (từ mùng 1 đến hôm nay, giờ VN). Kiểm from &lt;= to và độ dài khoảng.</summary>
        private void ChonKhoang(DateOnly? from, DateOnly? to, int toiDaThang, out DateOnly tu, out DateOnly den)
        {
            DateOnly homNay = PhanTichChiTieu.NgayVietNam(_clock.GetUtcNow());
            den = to ?? homNay;
            tu = from ?? new DateOnly(den.Year, den.Month, 1);
            KhoangChiTieu.Kiem(tu, den, toiDaThang);
        }

        /// <summary>Dòng kết quả SQL số tổng (tên cột khớp alias).</summary>
        private sealed class DongTong
        {
            public long Nap { get; set; }

            public long KyQuy { get; set; }

            public long Thuong { get; set; }

            public long CongLink { get; set; }

            public long Phi { get; set; }

            public long Hoan { get; set; }
        }

        private sealed class DongDuAn
        {
            public Guid ProjectId { get; set; }

            public long KyQuy { get; set; }

            public long Thuong { get; set; }

            public long CongLink { get; set; }

            public long Phi { get; set; }

            public long Hoan { get; set; }
        }

        /// <summary>Dòng kết quả SQL theo tháng — công khai để test dựng chuỗi đủ tháng.</summary>
        public sealed class DongThang
        {
            public string Thang { get; set; } = string.Empty;

            public long Thuong { get; set; }

            public long CongLink { get; set; }

            public long Phi { get; set; }
        }
    }
}
