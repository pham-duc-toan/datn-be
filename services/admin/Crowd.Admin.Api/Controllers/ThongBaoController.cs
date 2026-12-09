using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Admin.Api.Dtos;
using Crowd.Admin.Api.Services;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Auth.Jwt;
using Crowd.BuildingBlocks.Messaging;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Crowd.Admin.Api.Controllers
{
    /// <summary>Thong bao toan he thong (FM-09). Chi admin.</summary>
    [ApiController]
    [Route("admin/announcements")]
    [Authorize(Roles = CrowdRoles.Admin)]
    public sealed class ThongBaoController : ControllerBase
    {
        private readonly AnnouncementService _thongBao;

        public ThongBaoController(AnnouncementService thongBao)
        {
            if (thongBao == null)
            {
                throw new ArgumentNullException(nameof(thongBao));
            }

            _thongBao = thongBao;
        }

        /// <summary>POST /admin/announcements { title, body, audience: all|business|labeler, sendEmail } → 201</summary>
        [HttpPost]
        public async Task<IActionResult> GuiThongBao([FromBody] CreateAnnouncementRequest body, CancellationToken ct)
        {
            Caller caller = Caller.TuHttp(HttpContext, ActorRole.Admin);
            AnnouncementResponse a = await _thongBao.GuiAsync(body, caller.LayUserId(), caller.CorrelationId, ct);
            return Created("/admin/announcements/" + a.Id, a);
        }

        /// <summary>GET /admin/announcements?limit=20 — moi nhat truoc.</summary>
        [HttpGet]
        public async Task<IActionResult> DanhSachThongBao([FromQuery] int limit, CancellationToken ct)
        {
            return Ok(await _thongBao.DanhSachAsync(limit, ct));
        }
    }
}
