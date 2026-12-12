using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Auth.Jwt;
using Crowd.BuildingBlocks.Messaging;
using Crowd.Ledger.Api.Dtos;
using Crowd.Ledger.Api.Helpers;
using Crowd.Ledger.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Crowd.Ledger.Api.Controllers
{
    /// <summary>
    /// Thống kê chi tiêu của người thuê (C30, thay trang Hoá đơn). Chỉ đọc bảng tổng hợp theo (người thuê, ngày VN, dự án);
    /// from / to là ngày giờ Việt Nam (yyyy-MM-dd), gồm cả hai đầu — bỏ trống thì lấy tháng này.
    /// </summary>
    [ApiController]
    [Route("ledger/me/spending")]
    [Authorize(Roles = CrowdRoles.Business)]
    public sealed class ChiTieuController : ControllerBase
    {
        private readonly ChiTieuService _service;

        public ChiTieuController(ChiTieuService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            _service = service;
        }

        /// <summary>GET /ledger/me/spending/summary?from=&amp;to=&amp;projectId= — đã nạp / ký quỹ / thưởng / cổng link / phí / hoàn.</summary>
        [HttpGet("summary")]
        public async Task<IActionResult> Tong(
            [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] Guid? projectId, CancellationToken ct)
        {
            return Ok(await _service.TongAsync(NguoiThue(), from, to, projectId, ct));
        }

        /// <summary>GET /ledger/me/spending/projects?from=&amp;to=&amp;projectId=&amp;page=&amp;pageSize= — bảng theo dự án (dự án mới phát sinh trước).</summary>
        [HttpGet("projects")]
        public async Task<IActionResult> TheoDuAn(
            [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] Guid? projectId,
            [FromQuery] int page, [FromQuery] int pageSize, CancellationToken ct)
        {
            return Ok(await _service.TheoDuAnAsync(NguoiThue(), from, to, projectId, page, pageSize, ct));
        }

        /// <summary>GET /ledger/me/spending/monthly?from=&amp;to=&amp;projectId= — chuỗi theo tháng cho biểu đồ cột chồng.</summary>
        [HttpGet("monthly")]
        public async Task<IActionResult> TheoThang(
            [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] Guid? projectId, CancellationToken ct)
        {
            return Ok(await _service.TheoThangAsync(NguoiThue(), from, to, projectId, ct));
        }

        /// <summary>
        /// GET /ledger/me/spending/statement?from=&amp;to=&amp;projectId= — "Xuất hoá đơn": file PDF bản kê chi tiêu + phí dịch vụ của đúng
        /// khoảng và dự án đang lọc (tải về, tên bang-ke-chi-tieu-{from}-{to}.pdf). Bắt buộc from + to, tối đa 12 tháng (quá → 400
        /// khoang_qua_dai). Tạo khi bấm, không lưu; gateway giới hạn số lần mỗi phút mỗi người.
        /// </summary>
        [HttpGet("statement")]
        public async Task<IActionResult> BanKe(
            [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] Guid? projectId, CancellationToken ct)
        {
            BangKeChiTieu b = await _service.DungBangKeAsync(NguoiThue(), from, to, projectId, ct);
            Response.Headers["Cache-Control"] = "no-store";
            return File(HoaDonRenderer.Pdf(b), "application/pdf", HoaDonRenderer.TenFile(b.From, b.To));
        }

        private Caller NguoiThue()
        {
            return Caller.TuHttp(HttpContext, ActorRole.Business);
        }
    }
}
