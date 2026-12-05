using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Jwt;
using Crowd.Payment.Api.Services;
using Crowd.Payment.Api.Workers;
using Crowd.Payment.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Payment.Api.Controllers
{
    /// <summary>Mot dong ket qua doi soat voi cong (mot ngay, mot cong; provider "*" = tong cua ngay).</summary>
    public sealed class GatewayReconciliationResponse
    {
        public required string Day { get; init; }

        public required string Provider { get; init; }

        /// <summary>khop | lech | khong_ho_tro.</summary>
        public required string GatewayStatus { get; init; }

        /// <summary>khop | lech.</summary>
        public required string LedgerStatus { get; init; }

        public required int GatewayCount { get; init; }

        public required long GatewayTotalVnd { get; init; }

        public required int SystemCount { get; init; }

        public required long SystemTotalVnd { get; init; }

        public required int LedgerCount { get; init; }

        public required long LedgerTotalVnd { get; init; }

        public required int MismatchCount { get; init; }

        public required string Summary { get; init; }

        public required string TechnicalDetail { get; init; }

        public required DateTimeOffset CheckedAt { get; init; }
    }

    /// <summary>Doi soat voi cong thanh toan (kien truc 3.48) — admin xem ket qua theo ngay.</summary>
    [ApiController]
    [Route("payments/admin/reconciliation")]
    [Authorize(Roles = CrowdRoles.Admin)]
    public sealed class DoiSoatCongController : ControllerBase
    {
        private readonly PaymentDbContext _db;
        private readonly DoiSoatCongTrigger _trigger;

        public DoiSoatCongController(PaymentDbContext db, DoiSoatCongTrigger trigger)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (trigger == null)
            {
                throw new ArgumentNullException(nameof(trigger));
            }

            _db = db;
            _trigger = trigger;
        }

        /// <summary>GET /payments/admin/reconciliation?days=30 — moi nhat truoc, dong tong ("*") va tung cong.</summary>
        [HttpGet]
        public async Task<IActionResult> DanhSach([FromQuery] int days, CancellationToken ct)
        {
            int n = days < 1 || days > 366 ? 30 : days;
            List<DateOnly> ngay = await _db.DoiSoatCong.AsNoTracking()
                .Where(x => x.Provider == DoiSoatCongService.TatCa)
                .OrderByDescending(x => x.Day)
                .Select(x => x.Day)
                .Take(n)
                .ToListAsync(ct);
            if (ngay.Count == 0)
            {
                return Ok(new List<GatewayReconciliationResponse>());
            }

            DateOnly tu = ngay[ngay.Count - 1];
            List<DoiSoatCongNgay> ds = await _db.DoiSoatCong.AsNoTracking()
                .Where(x => x.Day >= tu)
                .OrderByDescending(x => x.Day)
                .ThenBy(x => x.Provider)
                .ToListAsync(ct);
            return Ok(ds.Select(x => new GatewayReconciliationResponse
            {
                Day = x.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Provider = x.Provider,
                GatewayStatus = x.GatewayStatus,
                LedgerStatus = x.LedgerStatus,
                GatewayCount = x.GatewayCount,
                GatewayTotalVnd = x.GatewayTotalVnd,
                SystemCount = x.SystemCount,
                SystemTotalVnd = x.SystemTotalVnd,
                LedgerCount = x.LedgerCount,
                LedgerTotalVnd = x.LedgerTotalVnd,
                MismatchCount = x.MismatchCount,
                Summary = x.Summary,
                TechnicalDetail = x.Detail,
                CheckedAt = x.CheckedAt,
            }).ToList());
        }

        /// <summary>POST /payments/admin/reconciliation/run[?day=yyyy-MM-dd] — danh thuc job ngay; co day = doi soat lai
        /// ngay do (vd cong gui file quyet toan dieu chinh). 202.</summary>
        [HttpPost("run")]
        public IActionResult Chay([FromQuery] string? day)
        {
            DateOnly? ngay = null;
            if (!string.IsNullOrEmpty(day))
            {
                DateOnly d;
                if (!DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d))
                {
                    return BadRequest(new { code = "ngay_khong_hop_le", message = "Ngày phải có dạng năm-tháng-ngày, ví dụ 2026-12-04." });
                }

                ngay = d;
            }

            _trigger.Goi(ngay);
            return Accepted();
        }
    }
}
