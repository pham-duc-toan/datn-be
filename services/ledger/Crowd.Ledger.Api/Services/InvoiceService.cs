using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Persistence;
using Crowd.BuildingBlocks.Settings;
using Crowd.Ledger.Api.Dtos;
using Crowd.Ledger.Api.Exceptions;
using Crowd.Ledger.Api.Helpers;
using Crowd.Ledger.Domain.Accounts;
using Crowd.Ledger.Domain.Common;
using Crowd.Ledger.Domain.Invoices;
using Crowd.Ledger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Crowd.Ledger.Api.Services
{
    /// <summary>
    /// Hoa don GTGT hang thang (FB-05). Moi thang, moi doanh nghiep mot hoa don cho PHI NEN TANG da
    /// thu trong thang — tinh thang tu SO CAI (khong co bang tong hop rieng de lech):
    ///   phi    = tong cac lan chuyen trong thang TU ky quy cac du an cua doanh nghiep SANG platform:fee
    ///            (thuong bai dat, chi tra cong link);
    ///   chi ho = tong cac lan chuyen tu cung cac ky quy do SANG labeler:*:pending (bang ke, khong chiu VAT).
    ///
    /// Xuat: doanh nghiep tu bam (POST /ledger/invoices) hoac worker dau thang. Idempotent: UNIQUE
    /// (business, period) — hai ben cung xuat thi mot ben thua va doc lai hoa don cua ben kia. So hoa
    /// don = MAX(so cung ky hieu) + 1, tinh trong CUNG transaction khi dang khoa ghi bang invoices:
    /// khong trung (UNIQUE serial + number chan them lop nua), khong nhay so (rollback thi khong co
    /// dong nao, so do duoc cap lai).
    /// </summary>
    public sealed class InvoiceService
    {
        private static readonly TimeSpan LechVietNam = TimeSpan.FromHours(7);

        private readonly LedgerDbContext _db;
        private readonly IdentityClient _identity;
        private readonly TenDuAnClient _tenDuAn;
        private readonly ISettings _settings;
        private readonly TimeProvider _clock;
        private readonly ILogger<InvoiceService> _logger;

        public InvoiceService(
            LedgerDbContext db,
            IdentityClient identity,
            TenDuAnClient tenDuAn,
            ISettings settings,
            TimeProvider clock,
            ILogger<InvoiceService> logger)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (identity == null)
            {
                throw new ArgumentNullException(nameof(identity));
            }

            if (tenDuAn == null)
            {
                throw new ArgumentNullException(nameof(tenDuAn));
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
            _identity = identity;
            _tenDuAn = tenDuAn;
            _settings = settings;
            _clock = clock;
            _logger = logger;
        }

        public static DateOnly HomNay(DateTimeOffset luc)
        {
            return DateOnly.FromDateTime(luc.ToOffset(LechVietNam).DateTime);
        }

        // =====================================================================
        // XUAT
        // =====================================================================

        /// <summary>Doanh nghiep xuat hoa don thang da ket thuc cua chinh minh. Da co thi tra lai.</summary>
        public async Task<InvoiceResponse> XuatAsync(string? ky, Caller caller, CancellationToken ct)
        {
            Guid businessId = caller.LayUserId();
            string period = Invoice.ChuanHoaKy(ky, HomNay(_clock.GetUtcNow()), _settings.DungSai(SettingKeys.InvoiceAllowOpenPeriod));
            Invoice h = await XuatChoAsync(businessId, period, ct);
            return TaoResponse(h);
        }

        /// <summary>
        /// Tam tinh (KHONG luu, khong cap so): phi + chi ho cua mot thang, ke ca thang dang chay — de
        /// doanh nghiep theo doi truoc khi hoa don duoc xuat.
        /// </summary>
        public async Task<InvoicePreviewResponse> TamTinhAsync(string? ky, Caller caller, CancellationToken ct)
        {
            Guid businessId = caller.LayUserId();
            string period = Invoice.ChuanHoaKy(ky, HomNay(_clock.GetUtcNow()), true);
            DateOnly dau = DateOnly.ParseExact(period + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);
            TinhKetQuaThang kq = await TinhThangAsync(businessId, dau, ct);
            int vat = _settings.SoNguyen(SettingKeys.InvoiceVatPercent);

            List<InvoiceItemDto> dong = new List<InvoiceItemDto>();
            foreach (DongPhi d in kq.Phi)
            {
                long chuaThue = Invoice.TachChuaThue(d.PhiDaGomThueVnd, vat);
                dong.Add(new InvoiceItemDto
                {
                    ProjectId = d.ProjectId,
                    Description = d.MoTa,
                    Quantity = d.SoLuong,
                    NetVnd = chuaThue,
                    VatVnd = d.PhiDaGomThueVnd - chuaThue,
                    TotalVnd = d.PhiDaGomThueVnd,
                });
            }

            return new InvoicePreviewResponse
            {
                Period = period,
                VatPercent = vat,
                Items = dong,
                TotalVnd = dong.Sum(x => x.TotalVnd),
                TotalNetVnd = dong.Sum(x => x.NetVnd),
                TotalVatVnd = dong.Sum(x => x.VatVnd),
                PassThroughVnd = kq.ChiHo.Sum(x => x.AmountVnd),
                Issued = await _db.Invoices.AnyAsync(x => x.BusinessId == businessId && x.Period == period, ct),
            };
        }

        /// <summary>
        /// Xuat (hoac lay lai) hoa don cua doanh nghiep cho ky. Khong co phi → 409 khong_co_phi; chua
        /// xac minh KYB → 409 chua_xac_minh_doanh_nghiep (hoa don GTGT can ma so thue nguoi mua).
        /// </summary>
        public async Task<Invoice> XuatChoAsync(Guid businessId, string period, CancellationToken ct)
        {
            Invoice? co = await _db.Invoices.AsNoTracking().FirstOrDefaultAsync(x => x.BusinessId == businessId && x.Period == period, ct);
            if (co != null)
            {
                return co;
            }

            DateOnly dau = DateOnly.ParseExact(period + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);
            List<DongPhi> phi;
            List<PassThroughItem> chiHo;
            TinhKetQuaThang kq = await TinhThangAsync(businessId, dau, ct);
            phi = kq.Phi;
            chiHo = kq.ChiHo;
            if (phi.Sum(p => p.PhiDaGomThueVnd) <= 0)
            {
                throw new RuleViolationException("khong_co_phi", "Tháng " + period + " không có phí nền tảng nào để xuất hoá đơn.");
            }

            HoSoDoanhNghiep? hs = await _identity.LayDoanhNghiepAsync(businessId, ct);
            if (hs == null || hs.Status != "verified")
            {
                throw new RuleViolationException("chua_xac_minh_doanh_nghiep", "Doanh nghiệp chưa được xác minh (KYB) — hoá đơn GTGT cần tên và mã số thuế đã xác minh.");
            }

            DateTimeOffset bayGio = _clock.GetUtcNow();
            int nam = HomNay(bayGio).Year;
            string serial = _settings.Chuoi(SettingKeys.InvoiceSerialTemplate)
                .Replace("{yy}", (nam % 100).ToString("D2", CultureInfo.InvariantCulture), StringComparison.Ordinal);

            var tx = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                int so = await CapSoAsync(serial, ct);
                Invoice h = Invoice.Xuat(
                    businessId,
                    period,
                    serial,
                    so,
                    new NguoiMua { Ten = hs.CompanyName, MaSoThue = hs.TaxCode, DiaChi = hs.Address, Email = hs.Email },
                    new NguoiBan
                    {
                        Ten = _settings.Chuoi(SettingKeys.InvoiceSellerName),
                        MaSoThue = _settings.Chuoi(SettingKeys.InvoiceSellerTaxCode),
                        DiaChi = _settings.Chuoi(SettingKeys.InvoiceSellerAddress),
                    },
                    _settings.SoNguyen(SettingKeys.InvoiceVatPercent),
                    phi,
                    chiHo,
                    bayGio);

                _db.Invoices.Add(h);
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                _logger.LogInformation("Xuat hoa don {Serial}-{So} ky {Ky} cho doanh nghiep {BusinessId}: {Tong}d",
                    serial, so, period, businessId, h.TotalVnd);
                return h;
            }
            catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex, "ux_invoices_business_period"))
            {
                // Hai yeu cau cung xuat mot ky: ben thua rollback (so hoa don cung rollback), doc ban cua ben thang.
                await tx.RollbackAsync(ct);
                _db.ChangeTracker.Clear();
                return await _db.Invoices.AsNoTracking().FirstAsync(x => x.BusinessId == businessId && x.Period == period, ct);
            }
            finally
            {
                await tx.DisposeAsync();
            }
        }

        /// <summary>
        /// Worker: xuat hoa don THANG TRUOC cho moi doanh nghiep co phi ma chua co hoa don. Doanh nghiep
        /// chua KYB thi bo qua (tu xuat sau khi xac minh). Tra so hoa don vua xuat.
        /// </summary>
        public async Task<int> TuXuatThangTruocAsync(CancellationToken ct)
        {
            DateOnly homNay = HomNay(_clock.GetUtcNow());
            DateOnly dauThangTruoc = new DateOnly(homNay.Year, homNay.Month, 1).AddMonths(-1);
            string period = dauThangTruoc.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            DateTimeOffset tu = DauNgayVietNam(dauThangTruoc);
            DateTimeOffset den = DauNgayVietNam(dauThangTruoc.AddMonths(1));

            List<Guid> coPhi = await _db.Database.SqlQuery<Guid>($@"
                SELECT DISTINCT pe.owner_id AS ""Value""
                FROM transfers t
                JOIN project_escrows pe ON 'escrow:project:' || pe.project_id = t.from_account
                WHERE t.to_account = 'platform:fee'
                  AND t.created_at >= {tu} AND t.created_at < {den}
                  AND NOT EXISTS (SELECT 1 FROM invoices i WHERE i.business_id = pe.owner_id AND i.period = {period})")
                .ToListAsync(ct);

            int daXuat = 0;
            foreach (Guid b in coPhi)
            {
                try
                {
                    await XuatChoAsync(b, period, ct);
                    daXuat++;
                }
                catch (RuleViolationException ex)
                {
                    _logger.LogInformation("Bo qua tu xuat hoa don {Ky} cho {BusinessId}: {Ma}", period, b, ex.Code);
                }
            }

            return daXuat;
        }

        // =====================================================================
        // DOC
        // =====================================================================

        public async Task<List<InvoiceResponse>> CuaToiAsync(Caller caller, CancellationToken ct)
        {
            Guid uid = caller.LayUserId();
            List<Invoice> ds = await _db.Invoices.AsNoTracking().Where(x => x.BusinessId == uid).OrderByDescending(x => x.Period).ToListAsync(ct);
            return ds.Select(TaoResponse).ToList();
        }

        public async Task<PagedResponse<InvoiceResponse>> AdminDanhSachAsync(string? period, int page, int pageSize, CancellationToken ct)
        {
            int trang = page < 1 ? 1 : page;
            int co = pageSize < 1 || pageSize > 100 ? 20 : pageSize;
            IQueryable<Invoice> q = _db.Invoices.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(period))
            {
                string p = period.Trim();
                q = q.Where(x => x.Period == p);
            }

            int tong = await q.CountAsync(ct);
            List<Invoice> ds = await q.OrderByDescending(x => x.IssuedAt).Skip((trang - 1) * co).Take(co).ToListAsync(ct);
            return new PagedResponse<InvoiceResponse> { Items = ds.Select(TaoResponse).ToList(), Page = trang, PageSize = co, Total = tong };
        }

        /// <summary>Chu hoa don hoac admin; nguoi khac → 404 (BOLA).</summary>
        public async Task<Invoice> LayAsync(Guid id, Caller caller, CancellationToken ct)
        {
            Invoice? h = await _db.Invoices.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (h == null || (h.BusinessId != caller.LayUserId() && !caller.IsAdmin))
            {
                throw new NotFoundException("Không tìm thấy hoá đơn.");
            }

            return h;
        }

        // =====================================================================

        private sealed class TinhKetQuaThang
        {
            public required List<DongPhi> Phi { get; init; }

            public required List<PassThroughItem> ChiHo { get; init; }
        }

        private sealed class DongTongHop
        {
            public Guid? ProjectId { get; set; }

            public long Phi { get; set; }

            public long ChiHo { get; set; }

            public long SoLuot { get; set; }
        }

        private async Task<TinhKetQuaThang> TinhThangAsync(Guid businessId, DateOnly dauThang, CancellationToken ct)
        {
            DateTimeOffset tu = DauNgayVietNam(dauThang);
            DateTimeOffset den = DauNgayVietNam(dauThang.AddMonths(1));
            // Moi lan chuyen trong thang RA KHOI ky quy mot du an cua doanh nghiep: sang platform:fee la
            // phi, sang labeler:*:pending la chi ho. Moi luot (bai dat / luot link) mot reference.
            List<DongTongHop> dong = await _db.Database.SqlQuery<DongTongHop>($@"
                WITH du_an AS (
                    SELECT project_id, 'escrow:project:' || project_id AS ma FROM project_escrows WHERE owner_id = {businessId}
                )
                SELECT d.project_id AS ""ProjectId"",
                       COALESCE(SUM(CASE WHEN t.to_account = 'platform:fee' THEN t.amount ELSE 0 END), 0)::bigint AS ""Phi"",
                       COALESCE(SUM(CASE WHEN t.to_account LIKE 'labeler:%:pending' THEN t.amount ELSE 0 END), 0)::bigint AS ""ChiHo"",
                       COUNT(DISTINCT CASE WHEN t.to_account = 'platform:fee' THEN t.reference END)::bigint AS ""SoLuot""
                FROM transfers t JOIN du_an d ON d.ma = t.from_account
                WHERE t.created_at >= {tu} AND t.created_at < {den}
                GROUP BY d.project_id").ToListAsync(ct);

            List<Guid> ids = dong.Where(d => d.ProjectId.HasValue).Select(d => d.ProjectId!.Value).ToList();
            // Ten du an la cua project-svc — hoi qua gRPC luc xuat (3.24), roi chup vao dong hoa don.
            Dictionary<Guid, string> ten = await _tenDuAn.LayAsync(ids, ct);

            List<DongPhi> phi = new List<DongPhi>();
            List<PassThroughItem> chiHo = new List<PassThroughItem>();
            foreach (DongTongHop d in dong.OrderBy(x => x.ProjectId))
            {
                string tenDuAn = TenDuAn(d.ProjectId, ten);
                if (d.Phi != 0)
                {
                    phi.Add(new DongPhi
                    {
                        ProjectId = d.ProjectId,
                        MoTa = "Phí dịch vụ nền tảng gán nhãn dữ liệu — " + tenDuAn,
                        SoLuong = d.SoLuot,
                        PhiDaGomThueVnd = d.Phi,
                    });
                }

                if (d.ChiHo != 0)
                {
                    chiHo.Add(new PassThroughItem
                    {
                        ProjectId = d.ProjectId,
                        Description = "Thù lao chi hộ người gán nhãn / chia sẻ link — " + tenDuAn,
                        AmountVnd = d.ChiHo,
                    });
                }
            }

            return new TinhKetQuaThang { Phi = phi, ChiHo = chiHo };
        }

        private static string TenDuAn(Guid? projectId, Dictionary<Guid, string> ten)
        {
            if (!projectId.HasValue)
            {
                return "điều chỉnh";
            }

            string? t;
            if (ten.TryGetValue(projectId.Value, out t) && !string.IsNullOrWhiteSpace(t))
            {
                return "dự án " + t;
            }

            return "dự án " + projectId.Value.ToString("N").Remove(8);
        }

        /// <summary>
        /// Cap so ke tiep cua ky hieu (ky hieu co nam, vd C26TDA → moi nam danh so lai tu 1). Goi TRONG
        /// transaction xuat hoa don. Khoa GHI bang invoices toi het transaction (SHARE ROW EXCLUSIVE:
        /// doc van chay, hai lan xuat cung luc thi lan sau doi) → hai hoa don khong nhan cung mot so.
        /// </summary>
        private async Task<int> CapSoAsync(string serial, CancellationToken ct)
        {
            await _db.Database.ExecuteSqlRawAsync("LOCK TABLE invoices IN SHARE ROW EXCLUSIVE MODE", ct);
            List<int> so = await _db.Database.SqlQuery<int>($@"
                SELECT (COALESCE(MAX(number), 0) + 1)::int AS ""Value"" FROM invoices WHERE serial = {serial}").ToListAsync(ct);
            return so[0];
        }

        private static DateTimeOffset DauNgayVietNam(DateOnly ngay)
        {
            return new DateTimeOffset(ngay.Year, ngay.Month, ngay.Day, 0, 0, 0, LechVietNam).ToUniversalTime();
        }

        public static InvoiceResponse TaoResponse(Invoice h)
        {
            return new InvoiceResponse
            {
                InvoiceId = h.Id,
                BusinessId = h.BusinessId,
                Period = h.Period,
                Serial = h.Serial,
                Number = h.SoHienThi,
                IssuedAt = h.IssuedAt,
                BuyerName = h.BuyerName,
                BuyerTaxCode = h.BuyerTaxCode,
                BuyerAddress = h.BuyerAddress,
                SellerName = h.SellerName,
                SellerTaxCode = h.SellerTaxCode,
                SellerAddress = h.SellerAddress,
                VatPercent = h.VatPercent,
                TotalNetVnd = h.TotalNetVnd,
                TotalVatVnd = h.TotalVatVnd,
                TotalVnd = h.TotalVnd,
                AmountInWords = h.AmountInWords,
                Items = h.Items.Select(i => new InvoiceItemDto
                {
                    ProjectId = i.ProjectId,
                    Description = i.Description,
                    Quantity = i.Quantity,
                    NetVnd = i.NetVnd,
                    VatVnd = i.VatVnd,
                    TotalVnd = i.TotalVnd,
                }).ToList(),
                PassThrough = h.PassThrough.Select(p => new PassThroughItemDto
                {
                    ProjectId = p.ProjectId,
                    Description = p.Description,
                    AmountVnd = p.AmountVnd,
                }).ToList(),
                PassThroughVnd = h.PassThroughVnd,
            };
        }
    }
}
