using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Assistant.Api.Dtos;
using Crowd.Assistant.Api.Helpers;
using Crowd.Assistant.Api.KienThuc;
using Crowd.Assistant.Api.Services;
using Crowd.BuildingBlocks.Auth.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Crowd.Assistant.Api.Controllers
{
    /// <summary>Tro ly tro chuyen cho ca ba vai (ke hoach chatbot muc 5). Chi kiem dau vao + map HTTP; luat nam o HoiThoaiService.</summary>
    [ApiController]
    [Authorize]
    [Route("assistant")]
    public sealed class AssistantController : ControllerBase
    {
        private readonly HoiThoaiService _hoiThoai;
        private readonly KienThucStore _kienThuc;

        public AssistantController(HoiThoaiService hoiThoai, KienThucStore kienThuc)
        {
            if (hoiThoai == null)
            {
                throw new ArgumentNullException(nameof(hoiThoai));
            }

            if (kienThuc == null)
            {
                throw new ArgumentNullException(nameof(kienThuc));
            }

            _hoiThoai = hoiThoai;
            _kienThuc = kienThuc;
        }

        /// <summary>POST /assistant/conversations → 201 { id, title: null, createdAt }.</summary>
        [HttpPost("conversations")]
        public async Task<IActionResult> TaoCuoc(CancellationToken ct)
        {
            string role = VaiTroNguoiDung.Lay(User);
            CuocTroChuyenDto cuoc = await _hoiThoai.TaoCuocAsync(CrowdClaims.GetUserId(User), role, ct);
            return Created("/assistant/conversations/" + cuoc.Id, cuoc);
        }

        /// <summary>GET /assistant/conversations?cursor=&amp;limit=20 → { items, nextCursor }.</summary>
        [HttpGet("conversations")]
        public async Task<IActionResult> LietKeCuoc([FromQuery] string? cursor, [FromQuery] int? limit, CancellationToken ct)
        {
            VaiTroNguoiDung.Lay(User);
            return Ok(await _hoiThoai.LietKeCuocAsync(CrowdClaims.GetUserId(User), cursor, limit, ct));
        }

        /// <summary>GET /assistant/conversations/{id}/messages?beforeSeq=&amp;limit=30 → { items (cu → moi), hasMore }.</summary>
        [HttpGet("conversations/{id:guid}/messages")]
        public async Task<IActionResult> LietKeTin(Guid id, [FromQuery] int? beforeSeq, [FromQuery] int? limit, CancellationToken ct)
        {
            VaiTroNguoiDung.Lay(User);
            return Ok(await _hoiThoai.LietKeTinAsync(CrowdClaims.GetUserId(User), id, beforeSeq, limit, ct));
        }

        /// <summary>POST /assistant/conversations/{id}/messages { clientMessageId, text, page } → { question, reply }.</summary>
        [HttpPost("conversations/{id:guid}/messages")]
        public async Task<IActionResult> GuiTin(Guid id, [FromBody] GuiTinRequest body, CancellationToken ct)
        {
            string role = VaiTroNguoiDung.Lay(User);
            string? authorization = Request.Headers.Authorization.ToString();
            CapHoiDapDto kq = await _hoiThoai.GuiTinAsync(CrowdClaims.GetUserId(User), role, authorization, id, body, ct);
            return Ok(kq);
        }

        /// <summary>DELETE /assistant/conversations/{id} → 204.</summary>
        [HttpDelete("conversations/{id:guid}")]
        public async Task<IActionResult> XoaCuoc(Guid id, CancellationToken ct)
        {
            VaiTroNguoiDung.Lay(User);
            await _hoiThoai.XoaCuocAsync(CrowdClaims.GetUserId(User), id, ct);
            return NoContent();
        }

        /// <summary>
        /// GET /assistant/suggestions?page= → { items: [] } — cau hoi mau cua trang dang dung (khop theo vai cua nguoi goi);
        /// khong khop thi cua trang tong quan cua vai.
        /// </summary>
        [HttpGet("suggestions")]
        public IActionResult GoiY([FromQuery] string? page)
        {
            string role = VaiTroNguoiDung.Lay(User);
            KienThucVai? vai = _kienThuc.TheoVai(role);
            if (vai == null)
            {
                return Ok(new GoiYDto { Items = new List<string>() });
            }

            return Ok(new GoiYDto { Items = new List<string>(KhopTrang.TrangGoiY(vai, page).CauHoiMau) });
        }
    }
}
