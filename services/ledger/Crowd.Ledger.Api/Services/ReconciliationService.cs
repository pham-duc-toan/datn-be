using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Ledger.Api.Dtos;
using Crowd.Ledger.Infrastructure.ClickHouse;
using Microsoft.Extensions.Logging;

namespace Crowd.Ledger.Api.Services
{
    /// <summary>
    /// DOI SOAT (FM-05) — trang admin chi DOC ket qua cua job doi soat (DoiSoatSoCaiService, kien truc 3.48):
    /// mo trang khong quet gi tren database phuc vu nguoi dung. Truoc 3.48 moi lan mo trang la mot lan quet
    /// toan bo bang transfers.
    /// </summary>
    public sealed class ReconciliationService
    {
        private const int SoNgayHienThi = 30;

        private readonly SoCaiClickStore _kho;
        private readonly ILogger<ReconciliationService> _logger;

        public ReconciliationService(SoCaiClickStore kho, ILogger<ReconciliationService> logger)
        {
            if (kho == null)
            {
                throw new ArgumentNullException(nameof(kho));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _kho = kho;
            _logger = logger;
        }

        public async Task<ReconciliationResponse> KetQuaAsync(CancellationToken ct)
        {
            List<DongDoiSoat> ngay;
            List<DongDoiSoat> toanBo;
            List<DongDoiSoat> treo;
            try
            {
                ngay = await _kho.GanNhatAsync(DoiSoatSoCaiService.LoaiNgay, SoNgayHienThi, ct);
                toanBo = await _kho.GanNhatAsync(DoiSoatSoCaiService.LoaiToanBo, 1, ct);
                treo = await _kho.GanNhatAsync(DoiSoatSoCaiService.LoaiTienTreo, 1, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Kho doi soat (ClickHouse) chua san sang / chua tao bang: khong biet, KHONG bao la lech.
                _logger.LogWarning(ex, "Doc ket qua doi soat loi");
                return new ReconciliationResponse
                {
                    Status = "khong_ro",
                    Healthy = true,
                    LastClosedDay = null,
                    Days = new List<ReconciliationDayResponse>(),
                    LastFullCheck = null,
                    Stuck = null,
                };
            }

            DongDoiSoat? ngayCuoi = ngay.Count > 0 ? ngay[0] : null;
            DongDoiSoat? toanBoCuoi = toanBo.Count > 0 ? toanBo[0] : null;
            string? ngayKhep = null;
            foreach (DongDoiSoat d in ngay)
            {
                if (d.TrangThai != "loi")
                {
                    ngayKhep = d.Ngay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    break;
                }
            }

            // Trang thai chung: lech (tien sai) > loi (chua doi soat duoc) > khop. Tien treo la viec nghiep vu cho
            // admin, khong lam so "lech".
            string status;
            if (ngayCuoi == null)
            {
                status = "chua_doi_soat";
            }
            else if (ngayCuoi.TrangThai == "lech" || (toanBoCuoi != null && toanBoCuoi.TrangThai == "lech"))
            {
                status = "lech";
            }
            else if (ngayCuoi.TrangThai == "loi")
            {
                status = "loi";
            }
            else
            {
                status = "khop";
            }

            List<ReconciliationDayResponse> ds = new List<ReconciliationDayResponse>();
            foreach (DongDoiSoat d in ngay)
            {
                ds.Add(Tao(d));
            }

            return new ReconciliationResponse
            {
                Status = status,
                Healthy = status != "lech",
                LastClosedDay = ngayKhep,
                Days = ds,
                LastFullCheck = toanBoCuoi == null ? null : Tao(toanBoCuoi),
                Stuck = treo.Count == 0 ? null : Tao(treo[0]),
            };
        }

        private static ReconciliationDayResponse Tao(DongDoiSoat d)
        {
            return new ReconciliationDayResponse
            {
                Day = d.Ngay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Status = d.TrangThai,
                TransferCount = d.SoLanChuyen,
                AccountCount = d.SoTaiKhoan,
                MismatchCount = d.SoLech,
                Summary = d.TomTat,
                TechnicalDetail = d.ChiTiet,
                CheckedAt = d.LanChay,
            };
        }
    }
}
