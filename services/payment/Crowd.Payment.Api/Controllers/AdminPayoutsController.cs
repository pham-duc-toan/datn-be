using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Auth.Jwt;
using Crowd.BuildingBlocks.Messaging;
using Crowd.Payment.Api.Dtos;
using Crowd.Payment.Api.Services;
using Crowd.Payment.Domain.Payouts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Crowd.Payment.Api.Controllers
{
    /// <summary>Admin chi tien rut bang tay: xem hang cho, xac nhan da chuyen / khong chuyen duoc.</summary>
    [ApiController]
    [Route("payments/admin/payouts")]
    [Authorize(Roles = CrowdRoles.Admin)]
    public sealed class AdminPayoutsController : ControllerBase
    {
        private readonly PayoutService _service;

        public AdminPayoutsController(PayoutService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            _service = service;
        }

        /// <summary>GET /payments/admin/payouts?status=requested&amp;page=&amp;pageSize= — mac dinh lenh cho chi, cu nhat truoc.</summary>
        [HttpGet]
        public async Task<IActionResult> DanhSach([FromQuery] PayoutStatus? status, [FromQuery] int page, [FromQuery] int pageSize, CancellationToken ct)
        {
            return Ok(await _service.DanhSachAsync(status, page, pageSize, ct));
        }

        /// <summary>POST /payments/admin/payouts/{id}/paid {"bankTxnRef": "..."} — da chuyen khoan cho nguoi nhan.</summary>
        [HttpPost("{id:guid}/paid")]
        public async Task<IActionResult> DaChuyen(Guid id, [FromBody] MarkPayoutPaidRequest? body, CancellationToken ct)
        {
            string? ma = body == null ? null : body.BankTxnRef;
            return Ok(await _service.DaChuyenAsync(id, ma, Caller.TuHttp(HttpContext, ActorRole.Admin), ct));
        }

        /// <summary>POST /payments/admin/payouts/{id}/fail {"reason": "..."} — khong chuyen duoc, tien tra lai vi.</summary>
        [HttpPost("{id:guid}/fail")]
        public async Task<IActionResult> KhongChuyenDuoc(Guid id, [FromBody] MarkPayoutFailedRequest? body, CancellationToken ct)
        {
            string? lyDo = body == null ? null : body.Reason;
            return Ok(await _service.KhongChuyenDuocAsync(id, lyDo, Caller.TuHttp(HttpContext, ActorRole.Admin), ct));
        }
    }
}
