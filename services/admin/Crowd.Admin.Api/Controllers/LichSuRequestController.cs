using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Admin.Api.Dtos;
using Crowd.Admin.Api.Services;
using Crowd.BuildingBlocks.Auth.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Crowd.Admin.Api.Controllers
{
    /// <summary>
    /// Lich su request (kien truc 3.56, mot bang 3.57): moi lan nguoi dung goi vao he thong (ghi o gateway) va moi lan he thong goi dich vu
    /// ben ngoai (cong thanh toan, Turnstile, Safe Browsing, nhap du lieu ngoai, may chu email) — day du header va body. Chi admin.
    /// </summary>
    [ApiController]
    [Route("admin/requests")]
    [Authorize(Roles = CrowdRoles.Admin)]
    public sealed class LichSuRequestController : ControllerBase
    {
        private readonly LichSuRequestStore _kho;

        public LichSuRequestController(LichSuRequestStore kho)
        {
            if (kho == null)
            {
                throw new ArgumentNullException(nameof(kho));
            }

            _kho = kho;
        }

        /// <summary>
        /// GET /admin/requests?direction=in|out&amp;status=404|4xx|0&amp;userId=&amp;correlationId=&amp;from=&amp;to=
        /// &amp;before=&lt;nextCursor&gt;&amp;limit=50 — moi nhat truoc, trang sau qua before. Chi loc tren cac cot loc cua bang
        /// (co chi muc / khoa sap xep) — khong loc theo noi dung JSON (se phai doc ca cot request cua moi dong).
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> DanhSach(
            [FromQuery] string? direction, [FromQuery] string? status, [FromQuery] string? userId, [FromQuery] string? correlationId,
            [FromQuery] DateTimeOffset? from, [FromQuery] DateTimeOffset? to, [FromQuery] string? before, [FromQuery] int limit,
            CancellationToken ct)
        {
            KiemCauHinh();
            LocRequest loc = new LocRequest
            {
                Direction = direction,
                Status = status,
                UserId = userId,
                CorrelationId = correlationId,
                From = from,
                To = to,
                Before = before,
                Limit = limit,
            };
            try
            {
                return Ok(await _kho.DanhSachAsync(loc, ct));
            }
            catch (Exception ex) when (KhoLoi(ex))
            {
                throw KhoChuaSanSang();
            }
        }

        /// <summary>GET /admin/requests/{id} — chi tiet: hai cot JSON request / response nguyen van.</summary>
        [HttpGet("{id}")]
        public async Task<IActionResult> ChiTiet(string id, CancellationToken ct)
        {
            KiemCauHinh();
            RequestLogDetail? d;
            try
            {
                d = await _kho.ChiTietAsync(id, ct);
            }
            catch (Exception ex) when (KhoLoi(ex))
            {
                throw KhoChuaSanSang();
            }

            if (d == null)
            {
                throw new AdminException(404, "khong_tim_thay_request", "Không tìm thấy request này (có thể đã quá hạn lưu).");
            }

            return Ok(d);
        }

        /// <summary>ClickHouse khong toi duoc / bang chua tao (lan dau, ClickHouse vua len) — loi tam thoi, khong phai 500.</summary>
        private static bool KhoLoi(Exception ex)
        {
            return ex is System.Net.Http.HttpRequestException || ex is ClickHouse.Client.ClickHouseServerException;
        }

        private static AdminException KhoChuaSanSang()
        {
            return new AdminException(503, "kho_lich_su_chua_san_sang", "Kho lịch sử request đang tạm thời không truy cập được, thử lại sau ít phút.");
        }

        private void KiemCauHinh()
        {
            if (!_kho.DaCauHinh)
            {
                throw new AdminException(503, "lich_su_request_chua_bat", "Lịch sử request chưa được bật trên máy chủ này.");
            }
        }
    }
}
