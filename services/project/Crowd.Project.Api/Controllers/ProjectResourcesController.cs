using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Auth.Jwt;
using Crowd.BuildingBlocks.Messaging;
using Crowd.Project.Api.Dtos;
using Crowd.Project.Api.Helpers;
using Crowd.Project.Api.Services;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Members;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Crowd.Project.Api.Controllers
{
    /// <summary>Thanh vien du an + labeler tu tham gia.</summary>
    [ApiController]
    [Route("projects/{projectId:guid}")]
    [Authorize]
    public sealed class MembersController : ControllerBase
    {
        private readonly MemberService _service;

        public MembersController(MemberService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            _service = service;
        }

        [HttpGet("members")]
        public async Task<IActionResult> DanhSach(Guid projectId, CancellationToken ct)
        {
            return Ok(await _service.DanhSachAsync(projectId, ChuDuAn(), ct));
        }

        /// <summary>POST /projects/{id}/members — chu du an moi MOT nguoi theo userId hoac email (FP-05).</summary>
        [HttpPost("members")]
        public async Task<IActionResult> Them(Guid projectId, [FromBody] AddMemberRequest body, CancellationToken ct)
        {
            ThemMotKetQua kq = await _service.ThemAsync(projectId, body, ChuDuAn(), ct);
            if (kq.Invitation != null)
            {
                // Chua them thang duoc (email chua co tai khoan / du an can nguoi do tu dong y): 202 + loi moi cho.
                return Accepted(kq.Invitation);
            }

            return Ok(kq.Member);
        }

        /// <summary>POST /projects/{id}/members/batch — moi nhieu nguoi (userIds / emails), ket qua tung nguoi.</summary>
        [HttpPost("members/batch")]
        public async Task<IActionResult> ThemNhieu(Guid projectId, [FromBody] AddMembersBatchRequest body, CancellationToken ct)
        {
            return Ok(await _service.ThemNhieuAsync(projectId, body, ChuDuAn(), ct));
        }

        /// <summary>POST /projects/{id}/members/{userId}/block (FB-23)</summary>
        [HttpPost("members/{userId:guid}/block")]
        public async Task<IActionResult> Chan(Guid projectId, Guid userId, CancellationToken ct)
        {
            return Ok(await _service.ChanAsync(projectId, userId, ChuDuAn(), ct));
        }

        [HttpPost("members/{userId:guid}/unblock")]
        public async Task<IActionResult> BoChan(Guid projectId, Guid userId, CancellationToken ct)
        {
            return Ok(await _service.BoChanAsync(projectId, userId, ChuDuAn(), ct));
        }

        [HttpDelete("members/{userId:guid}")]
        public async Task<IActionResult> Xoa(Guid projectId, Guid userId, CancellationToken ct)
        {
            await _service.XoaAsync(projectId, userId, ChuDuAn(), ct);
            return NoContent();
        }

        /// <summary>POST /projects/{id}/leave — labeler / reviewer tu roi du an (muc 2.9: bat ky luc nao, khong bi phat).</summary>
        [HttpPost("leave")]
        public async Task<IActionResult> Roi(Guid projectId, CancellationToken ct)
        {
            await _service.RoiAsync(projectId, Caller.TuHttp(HttpContext, ActorRole.Labeler), ct);
            return NoContent();
        }

        /// <summary>GET /projects/{id}/join-check — labeler xem truoc minh co tham gia duoc khong (ly do neu khong).</summary>
        [HttpGet("join-check")]
        [Authorize(Roles = CrowdRoles.Labeler)]
        public async Task<IActionResult> KiemTruocThamGia(Guid projectId, CancellationToken ct)
        {
            return Ok(await _service.KiemTruocThamGiaAsync(projectId, Caller.TuHttp(HttpContext, ActorRole.Labeler), ct));
        }

        /// <summary>POST /projects/{id}/join — labeler tu tham gia du an khong can test.</summary>
        [HttpPost("join")]
        [Authorize(Roles = CrowdRoles.Labeler)]
        public async Task<IActionResult> ThamGia(Guid projectId, CancellationToken ct)
        {
            return Ok(await _service.ThamGiaAsync(projectId, Caller.TuHttp(HttpContext, ActorRole.Labeler), ct));
        }

        private Caller ChuDuAn()
        {
            return Caller.TuHttp(HttpContext, ActorRole.Business);
        }
    }

    /// <summary>Ma moi tham gia du an: chu du an tao / xem / thu hoi; labeler nhap ma de vao.</summary>
    [ApiController]
    [Route("projects")]
    [Authorize]
    public sealed class InviteCodesController : ControllerBase
    {
        private readonly InviteCodeService _service;

        public InviteCodesController(InviteCodeService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            _service = service;
        }

        /// <summary>POST /projects/{id}/invite-codes — { maxUses?, expiresInHours?, note? }.</summary>
        [HttpPost("{projectId:guid}/invite-codes")]
        public async Task<IActionResult> Tao(Guid projectId, [FromBody] CreateInviteCodeRequest body, CancellationToken ct)
        {
            InviteCodeResponse ma = await _service.TaoAsync(projectId, body, ChuDuAn(), ct);
            return Created("/projects/" + projectId + "/invite-codes", ma);
        }

        [HttpGet("{projectId:guid}/invite-codes")]
        public async Task<IActionResult> DanhSach(Guid projectId, CancellationToken ct)
        {
            return Ok(await _service.DanhSachAsync(projectId, ChuDuAn(), ct));
        }

        /// <summary>DELETE /projects/{id}/invite-codes/{codeId} — thu hoi (giu lai dong de xem lich su).</summary>
        [HttpDelete("{projectId:guid}/invite-codes/{codeId:guid}")]
        public async Task<IActionResult> ThuHoi(Guid projectId, Guid codeId, CancellationToken ct)
        {
            return Ok(await _service.ThuHoiAsync(projectId, codeId, ChuDuAn(), ct));
        }

        /// <summary>POST /projects/join-by-code — { code }: labeler vao du an cua ma (ke ca rieng tu).</summary>
        [HttpPost("join-by-code")]
        [Authorize(Roles = CrowdRoles.Labeler)]
        public async Task<IActionResult> VaoBangMa([FromBody] JoinByCodeRequest body, CancellationToken ct)
        {
            string? ip = HttpContext.Connection.RemoteIpAddress == null ? null : HttpContext.Connection.RemoteIpAddress.ToString();
            string? ua = Request.Headers.UserAgent;
            return Ok(await _service.VaoBangMaAsync(body, ip, ua, Caller.TuHttp(HttpContext, ActorRole.Labeler), ct));
        }

        /// <summary>
        /// POST /projects/join-by-code/preview — { code }: ten du an + dieu khoan (canh bao / NDA) cua ma, KHONG ton
        /// luot. Trang nhap ma hien o dong y truoc khi goi join-by-code kem consent.
        /// </summary>
        [HttpPost("join-by-code/preview")]
        [Authorize(Roles = CrowdRoles.Labeler)]
        public async Task<IActionResult> XemTruocMa([FromBody] JoinByCodeRequest body, CancellationToken ct)
        {
            return Ok(await _service.XemTruocAsync(body, Caller.TuHttp(HttpContext, ActorRole.Labeler), ct));
        }

        private Caller ChuDuAn()
        {
            return Caller.TuHttp(HttpContext, ActorRole.Business);
        }
    }

    /// <summary>Don xin tham gia du an che do approval.</summary>
    [ApiController]
    [Route("projects")]
    [Authorize]
    public sealed class JoinRequestsController : ControllerBase
    {
        private readonly JoinRequestService _service;

        public JoinRequestsController(JoinRequestService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            _service = service;
        }

        /// <summary>POST /projects/{id}/join-requests — labeler gui don { message? }.</summary>
        [HttpPost("{projectId:guid}/join-requests")]
        [Authorize(Roles = CrowdRoles.Labeler)]
        public async Task<IActionResult> Gui(Guid projectId, [FromBody] CreateJoinRequestRequest body, CancellationToken ct)
        {
            JoinRequestResponse don = await _service.GuiAsync(projectId, body, Labeler(), ct);
            return Created("/projects/join-requests/mine", don);
        }

        /// <summary>DELETE /projects/{id}/join-requests/mine — labeler rut don dang cho.</summary>
        [HttpDelete("{projectId:guid}/join-requests/mine")]
        [Authorize(Roles = CrowdRoles.Labeler)]
        public async Task<IActionResult> Rut(Guid projectId, CancellationToken ct)
        {
            return Ok(await _service.RutAsync(projectId, Labeler(), ct));
        }

        /// <summary>GET /projects/join-requests/mine — moi don cua toi.</summary>
        [HttpGet("join-requests/mine")]
        [Authorize(Roles = CrowdRoles.Labeler)]
        public async Task<IActionResult> CuaToi(CancellationToken ct)
        {
            return Ok(await _service.CuaToiAsync(Labeler(), ct));
        }

        /// <summary>GET /projects/{id}/join-requests?status=pending — hang doi cua chu du an.</summary>
        [HttpGet("{projectId:guid}/join-requests")]
        public async Task<IActionResult> DanhSach(Guid projectId, [FromQuery] JoinRequestStatus? status, CancellationToken ct)
        {
            return Ok(await _service.DanhSachAsync(projectId, status, ChuDuAn(), ct));
        }

        [HttpPost("{projectId:guid}/join-requests/{requestId:guid}/approve")]
        public async Task<IActionResult> Duyet(Guid projectId, Guid requestId, CancellationToken ct)
        {
            return Ok(await _service.DuyetAsync(projectId, requestId, ChuDuAn(), ct));
        }

        /// <summary>POST .../reject — { reason? }.</summary>
        [HttpPost("{projectId:guid}/join-requests/{requestId:guid}/reject")]
        public async Task<IActionResult> TuChoi(Guid projectId, Guid requestId, [FromBody] RejectJoinRequestRequest body, CancellationToken ct)
        {
            return Ok(await _service.TuChoiAsync(projectId, requestId, body, ChuDuAn(), ct));
        }

        private Caller Labeler()
        {
            return Caller.TuHttp(HttpContext, ActorRole.Labeler);
        }

        private Caller ChuDuAn()
        {
            return Caller.TuHttp(HttpContext, ActorRole.Business);
        }
    }

    /// <summary>Nap va xem mau (FB-11).</summary>
    [ApiController]
    [Route("projects/{projectId:guid}")]
    [Authorize]
    public sealed class MauController : ControllerBase
    {
        private readonly MauService _service;
        private readonly UploadService _uploads;

        public MauController(MauService service, UploadService uploads)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            if (uploads == null)
            {
                throw new ArgumentNullException(nameof(uploads));
            }

            _service = service;
            _uploads = uploads;
        }

        /// <summary>
        /// POST /projects/{id}/uploads — xin link ky san de PUT file THANG len MinIO
        /// (audio / video / anh lon). Moi file mot { key, uploadUrl }.
        /// </summary>
        [HttpPost("uploads")]
        public async Task<IActionResult> XinLinkUpload(Guid projectId, [FromBody] CreateUploadsRequest body, CancellationToken ct)
        {
            return Ok(await _uploads.TaoLinkAsync(projectId, body, Caller.TuHttp(HttpContext, ActorRole.Business), ct));
        }

        /// <summary>
        /// POST /projects/{id}/samples — them mau bang dong JSON: {"rows":[...]}. File da upload (khoa tu /uploads) thanh
        /// mau "queued" cho worker xu ly nen (202); text / pair / list ready ngay. Theo doi o GET samples/status.
        /// </summary>
        [HttpPost("samples")]
        public async Task<IActionResult> ThemMau(Guid projectId, [FromBody] ThemMauRequest body, CancellationToken ct)
        {
            NapMauResponse r = await _service.ThemMauAsync(projectId, body, Caller.TuHttp(HttpContext, ActorRole.Business), ct);
            return Accepted("/projects/" + projectId + "/samples/status", r);
        }

        /// <summary>
        /// POST /projects/{id}/samples/import — nhap tu nguon ngoai (FB-11): { source: urls|s3|gdrive,
        /// urls | s3 {endpoint?, region?, bucket, prefix?, accessKey, secretKey} | googleDrive {links} }.
        /// 202: moi file la mot mau "queued" kem link tai; worker tai ve roi nap. Theo doi o GET samples/status.
        /// </summary>
        [HttpPost("samples/import")]
        public async Task<IActionResult> NhapNguonNgoai(
            Guid projectId, [FromBody] ImportMauRequest body, [FromServices] NhapNguonNgoaiService nhap, CancellationToken ct)
        {
            NapMauResponse r = await _service.NhapNguonNgoaiAsync(projectId, body, nhap, Caller.TuHttp(HttpContext, ActorRole.Business), ct);
            return Accepted("/projects/" + projectId + "/samples/status", r);
        }

        /// <summary>
        /// POST /projects/{id}/samples/zip — {"key": "&lt;key tu POST /uploads, file .zip&gt;", "name": "anh.zip"} (kien truc 3.41).
        /// ZIP da PUT thang len kho; endpoint chi dang ky phieu giai nen → 202, worker giai nen nen. Theo doi o
        /// GET samples/status (zipImports). Body nho nen khong con phai nang tran kich thuoc request.
        /// </summary>
        [HttpPost("samples/zip")]
        public async Task<IActionResult> NapZip(Guid projectId, [FromBody] DangKyZipRequest body, CancellationToken ct)
        {
            ZipImportResponse r = await _service.DangKyZipAsync(projectId, body, Caller.TuHttp(HttpContext, ActorRole.Business), ct);
            return Accepted("/projects/" + projectId + "/samples/status", r);
        }

        /// <summary>GET /projects/{id}/samples/status — dem mau: queued | processing | ready | failed (+ video dang chuan bi).</summary>
        [HttpGet("samples/status")]
        public async Task<IActionResult> TrangThaiNap(Guid projectId, CancellationToken ct)
        {
            return Ok(await _service.TrangThaiNapAsync(projectId, Caller.TuHttp(HttpContext, ActorRole.Business), ct));
        }

        /// <summary>
        /// PUT /projects/{id}/samples/{sampleId}/question — {"question": "..."} dat cau hoi RIENG cho mau (null / rong =
        /// bo). Chi khi du an con Nhap.
        /// </summary>
        [HttpPut("samples/{sampleId:guid}/question")]
        public async Task<IActionResult> DatCauHoi(Guid projectId, Guid sampleId, [FromBody] DatCauHoiMauRequest body, CancellationToken ct)
        {
            return Ok(await _service.DatCauHoiAsync(projectId, sampleId, body, Caller.TuHttp(HttpContext, ActorRole.Business), ct));
        }

        /// <summary>DELETE /projects/{id}/samples/failed — xoa cac mau nap loi (de nap lai). Chi khi du an con Nhap.</summary>
        [HttpDelete("samples/failed")]
        public async Task<IActionResult> XoaMauLoi(Guid projectId, CancellationToken ct)
        {
            int so = await _service.XoaMauLoiAsync(projectId, Caller.TuHttp(HttpContext, ActorRole.Business), ct);
            return Ok(new { deleted = so });
        }

        /// <summary>
        /// GET /projects/{id}/samples?page=&amp;pageSize=&amp;ids=a,b,c&amp;state= — kem ten file goc va link xem file
        /// 5 phut (hoac noi dung text). ids: chi lay cac mau nay (toi da 100). state: ready | failed | processing | all
        /// (mac dinh all = ca mau chua nap xong / loi — man Du lieu; cho chon cau vang, bai test, xem truoc goi state=ready).
        /// trangThai (san_sang | loi | dang_xu_ly) la ten cu cua cung bo loc.
        /// </summary>
        [HttpGet("samples")]
        public async Task<IActionResult> Mau(
            Guid projectId, [FromQuery] int page, [FromQuery] int pageSize, [FromQuery] string? ids, [FromQuery] string? state,
            [FromQuery] string? trangThai, CancellationToken ct)
        {
            List<Guid>? loc = null;
            if (!string.IsNullOrWhiteSpace(ids))
            {
                loc = new List<Guid>();
                foreach (string phan in ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    Guid g;
                    if (!Guid.TryParse(phan, out g))
                    {
                        throw new InvalidValueException("ma_mau_khong_hop_le", "Mã mẫu '" + phan + "' không hợp lệ.");
                    }

                    loc.Add(g);
                }
            }

            return Ok(await _service.DanhSachMauAsync(
                projectId, page, pageSize, loc, state, trangThai, Caller.TuHttp(HttpContext, ActorRole.Business), ct));
        }
    }

    /// <summary>Cau hoi vang (FB-16).</summary>
    [ApiController]
    [Route("projects/{projectId:guid}/gold-items")]
    [Authorize]
    public sealed class GoldItemsController : ControllerBase
    {
        private readonly GoldSetService _service;

        public GoldItemsController(GoldSetService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            _service = service;
        }

        [HttpGet]
        public async Task<IActionResult> DanhSach(Guid projectId, CancellationToken ct)
        {
            return Ok(await _service.DanhSachAsync(projectId, ChuDuAn(), ct));
        }

        [HttpPost]
        public async Task<IActionResult> Them(Guid projectId, [FromBody] AddGoldItemsRequest body, CancellationToken ct)
        {
            return Ok(await _service.ThemAsync(projectId, body, ChuDuAn(), ct));
        }

        [HttpDelete("{goldItemId:guid}")]
        public async Task<IActionResult> Xoa(Guid projectId, Guid goldItemId, CancellationToken ct)
        {
            await _service.XoaAsync(projectId, goldItemId, ChuDuAn(), ct);
            return NoContent();
        }

        private Caller ChuDuAn()
        {
            return Caller.TuHttp(HttpContext, ActorRole.Business);
        }
    }

    /// <summary>Bai test dau vao (FL-03). Chi labeler.</summary>
    [ApiController]
    [Route("projects/{projectId:guid}/entrance-test")]
    [Authorize(Roles = CrowdRoles.Labeler)]
    public sealed class EntranceTestController : ControllerBase
    {
        private readonly EntranceTestService _service;

        public EntranceTestController(EntranceTestService service)
        {
            if (service == null)
            {
                throw new ArgumentNullException(nameof(service));
            }

            _service = service;
        }

        /// <summary>POST /projects/{id}/entrance-test/attempts — bat dau, nhan cau hoi.</summary>
        [HttpPost("attempts")]
        public async Task<IActionResult> BatDau(Guid projectId, CancellationToken ct)
        {
            return Ok(await _service.BatDauAsync(projectId, Labeler(), ct));
        }

        /// <summary>POST /projects/{id}/entrance-test/attempts/{attemptId}/submit</summary>
        [HttpPost("attempts/{attemptId:guid}/submit")]
        public async Task<IActionResult> Nop(
            Guid projectId, Guid attemptId, [FromBody] SubmitEntranceTestRequest body, CancellationToken ct)
        {
            return Ok(await _service.NopAsync(projectId, attemptId, body, Labeler(), ct));
        }

        [HttpGet("attempts")]
        public async Task<IActionResult> LichSu(Guid projectId, CancellationToken ct)
        {
            return Ok(await _service.LichSuAsync(projectId, Labeler(), ct));
        }

        private Caller Labeler()
        {
            return Caller.TuHttp(HttpContext, ActorRole.Labeler);
        }
    }
}
