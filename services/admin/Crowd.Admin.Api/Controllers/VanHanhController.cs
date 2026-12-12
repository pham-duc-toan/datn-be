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
    /// <summary>Mau bai toan (FM-03). Chi admin.</summary>
    [ApiController]
    [Route("admin")]
    [Authorize(Roles = CrowdRoles.Admin)]
    public sealed class VanHanhController : ControllerBase
    {
        private readonly MauBaiToanService _mau;

        public VanHanhController(MauBaiToanService mau)
        {
            if (mau == null)
            {
                throw new ArgumentNullException(nameof(mau));
            }

            _mau = mau;
        }

        // ---- Mau bai toan ----

        /// <summary>GET /admin/templates?modality= — ca mau da tat.</summary>
        [HttpGet("templates")]
        public async Task<IActionResult> DanhSachMau([FromQuery] string? modality, CancellationToken ct)
        {
            return Ok(await _mau.DanhSachAsync(modality, true, ct));
        }

        [HttpGet("templates/{id:guid}")]
        public async Task<IActionResult> LayMau(Guid id, CancellationToken ct)
        {
            return Ok(await _mau.LayAsync(id, true, ct));
        }

        /// <summary>POST /admin/templates { name, description, labelSchema, suggestedUnitPriceVnd, suggestedRedundancy } — ma (code) he thong sinh tu ten.</summary>
        [HttpPost("templates")]
        public async Task<IActionResult> TaoMau([FromBody] TemplateRequest body, CancellationToken ct)
        {
            TemplateResponse m = await _mau.TaoAsync(body, AdminId(), ct);
            return Created("/templates/" + m.Id, m);
        }

        /// <summary>PUT /admin/templates/{id} — sua (code khong doi).</summary>
        [HttpPut("templates/{id:guid}")]
        public async Task<IActionResult> SuaMau(Guid id, [FromBody] TemplateRequest body, CancellationToken ct)
        {
            return Ok(await _mau.SuaAsync(id, body, AdminId(), ct));
        }

        [HttpPost("templates/{id:guid}/deactivate")]
        public async Task<IActionResult> TatMau(Guid id, CancellationToken ct)
        {
            return Ok(await _mau.DatHoatDongAsync(id, false, AdminId(), ct));
        }

        [HttpPost("templates/{id:guid}/activate")]
        public async Task<IActionResult> BatMau(Guid id, CancellationToken ct)
        {
            return Ok(await _mau.DatHoatDongAsync(id, true, AdminId(), ct));
        }

        private Guid AdminId()
        {
            return Caller.TuHttp(HttpContext, ActorRole.Admin).LayUserId();
        }
    }

    /// <summary>Danh muc mau bai toan cho MOI nguoi dang nhap (nguoi thue chon khi tao du an) — chi mau dang bat.</summary>
    [ApiController]
    [Route("templates")]
    [Authorize]
    public sealed class TemplatesController : ControllerBase
    {
        private readonly MauBaiToanService _mau;

        public TemplatesController(MauBaiToanService mau)
        {
            if (mau == null)
            {
                throw new ArgumentNullException(nameof(mau));
            }

            _mau = mau;
        }

        /// <summary>GET /templates?modality=image</summary>
        [HttpGet("")]
        public async Task<IActionResult> DanhSach([FromQuery] string? modality, CancellationToken ct)
        {
            return Ok(await _mau.DanhSachAsync(modality, false, ct));
        }

        [HttpGet("{id:guid}")]
        public async Task<IActionResult> Lay(Guid id, CancellationToken ct)
        {
            return Ok(await _mau.LayAsync(id, false, ct));
        }
    }
}
