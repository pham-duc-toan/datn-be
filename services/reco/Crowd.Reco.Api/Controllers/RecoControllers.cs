using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Internal;
using Crowd.BuildingBlocks.Auth.Jwt;
using Crowd.Reco.Api.Dtos;
using Crowd.Reco.Api.Services;
using Crowd.Reco.Infrastructure.Search;
using Crowd.Reco.Api.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Crowd.Reco.Api.Controllers
{
    /// <summary>
    /// Feed cho du an cua LABELER (kien truc 3.39). Gateway chuyen GET /projects/feed toi day; reco-svc sap thi frontend
    /// tu chuyen sang GET /projects/market cua project-svc (danh sach moi nhat, khong ca nhan hoa).
    /// </summary>
    [ApiController]
    [Authorize(Roles = CrowdRoles.Labeler)]
    public sealed class FeedController : ControllerBase
    {
        private readonly FeedService _feed;

        public FeedController(FeedService feed)
        {
            if (feed == null)
            {
                throw new ArgumentNullException(nameof(feed));
            }

            _feed = feed;
        }

        /// <summary>
        /// GET /projects/feed?cursor=&amp;pageSize=&amp;order= — order = for_you (mac dinh, xep theo goi y; khong co cursor = luot
        /// moi) | newest (du an lam duoc ngay, moi mo truoc — cung dang the, khong qua mo hinh).
        /// </summary>
        [HttpGet("projects/feed")]
        public async Task<IActionResult> Feed([FromQuery] string? cursor, [FromQuery] int pageSize, [FromQuery] string? order, CancellationToken ct)
        {
            if (string.Equals(order, "newest", StringComparison.Ordinal))
            {
                return Ok(await _feed.LayMoiNhatAsync(User, cursor, pageSize, ct));
            }

            if (string.Equals(order, "liked", StringComparison.Ordinal))
            {
                return Ok(await _feed.LayDaThichAsync(User, cursor, pageSize, ct));
            }

            return Ok(await _feed.LayAsync(User, cursor, pageSize, ct));
        }
    }

    /// <summary>
    /// Tim kiem du an (kien truc 3.62) — Elasticsearch rieng, cung bo loc dieu kien voi feed. Cum tim kiem sap → 503 kem
    /// loi dan bang loi (feed van chay vi khong dung ES).
    /// </summary>
    [ApiController]
    [Authorize(Roles = CrowdRoles.Labeler)]
    public sealed class TimKiemController : ControllerBase
    {
        public const string LoiTamNgung = "Tìm kiếm đang tạm ngừng. Bạn vẫn xem được Chợ dự án — thử tìm lại sau ít phút.";

        private readonly TimKiemService _timKiem;
        private readonly ILogger<TimKiemController> _logger;

        public TimKiemController(TimKiemService timKiem, ILogger<TimKiemController> logger)
        {
            if (timKiem == null)
            {
                throw new ArgumentNullException(nameof(timKiem));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _timKiem = timKiem;
            _logger = logger;
        }

        /// <summary>
        /// GET /projects/search?q=&amp;modality=&amp;domain=&amp;language=&amp;tool=&amp;minReward=&amp;maxMinutes=&amp;deadlineBefore=
        /// &amp;noEntranceTest=&amp;sort=relevance|reward|deadline|newest&amp;cursor=&amp;pageSize=
        /// </summary>
        [HttpGet("projects/search")]
        public async Task<IActionResult> Tim(
            [FromQuery] string? q,
            [FromQuery] string? modality,
            [FromQuery] string? domain,
            [FromQuery] string? language,
            [FromQuery] string? tool,
            [FromQuery] long? minReward,
            [FromQuery] int? maxMinutes,
            [FromQuery] DateTimeOffset? deadlineBefore,
            [FromQuery] bool noEntranceTest,
            [FromQuery] string? sort,
            [FromQuery] string? cursor,
            [FromQuery] int pageSize,
            CancellationToken ct)
        {
            string xep = string.IsNullOrWhiteSpace(sort) ? BoLocTimKiem.XepPhuHop : sort.Trim();
            if (!BoLocTimKiem.XepHopLe(xep))
            {
                throw new RecoException(400, "sap_xep_khong_hop_le", "Cách sắp xếp không hợp lệ.");
            }

            if ((minReward.HasValue && minReward.Value < 0) || (maxMinutes.HasValue && maxMinutes.Value < 1))
            {
                throw new RecoException(400, "bo_loc_khong_hop_le", "Bộ lọc không hợp lệ.");
            }

            BoLocTimKiem loc = new BoLocTimKiem
            {
                Q = q,
                Modality = modality,
                Domain = domain,
                Language = language,
                Tool = tool,
                MinReward = minReward,
                MaxMinutes = maxMinutes,
                DeadlineBefore = deadlineBefore,
                NoEntranceTest = noEntranceTest,
                Sort = xep,
            };

            try
            {
                return Ok(await _timKiem.TimAsync(User, loc, cursor, pageSize, ct));
            }
            catch (TimKiemKhongSanSangException ex)
            {
                _logger.LogWarning(ex, "Tim kiem tam ngung — cum tim kiem khong tra loi");
                throw new RecoException(503, "tim_kiem_tam_ngung", LoiTamNgung);
            }
        }

        /// <summary>GET /projects/search/suggest?q= — toi da 8 ten du an khi dang go.</summary>
        [HttpGet("projects/search/suggest")]
        public async Task<IActionResult> GoiY([FromQuery] string? q, CancellationToken ct)
        {
            try
            {
                return Ok(await _timKiem.GoiYAsync(User, q, ct));
            }
            catch (TimKiemKhongSanSangException ex)
            {
                _logger.LogWarning(ex, "Goi y tim kiem tam ngung");
                throw new RecoException(503, "tim_kiem_tam_ngung", LoiTamNgung);
            }
        }
    }

    /// <summary>POST /reco/events — frontend gui theo lo luot hien the (that su tren man hinh), mo the, "khong quan tam".</summary>
    [ApiController]
    [Authorize]
    public sealed class RecoEventsController : ControllerBase
    {
        private readonly HanhViService _hanhVi;

        public RecoEventsController(HanhViService hanhVi)
        {
            if (hanhVi == null)
            {
                throw new ArgumentNullException(nameof(hanhVi));
            }

            _hanhVi = hanhVi;
        }

        [HttpPost("reco/events")]
        public async Task<IActionResult> Ghi([FromBody] RecoEventsRequest body, CancellationToken ct)
        {
            int n = await _hanhVi.GhiTuFrontendAsync(CrowdClaims.GetUserId(User), body, ct);
            return Ok(new RecoEventsResponse { Accepted = n });
        }
    }

    /// <summary>Thich / bo thich du an de lam sau (kien truc 3.40). Danh sach: GET /projects/feed?order=liked.</summary>
    [ApiController]
    [Authorize(Roles = CrowdRoles.Labeler)]
    public sealed class LikesController : ControllerBase
    {
        private readonly HanhViService _hanhVi;

        public LikesController(HanhViService hanhVi)
        {
            if (hanhVi == null)
            {
                throw new ArgumentNullException(nameof(hanhVi));
            }

            _hanhVi = hanhVi;
        }

        /// <summary>PUT /reco/likes/{projectId}?sessionId= — sessionId (tuy chon) de biet bam tim o feed nao.</summary>
        [HttpPut("reco/likes/{projectId:guid}")]
        public async Task<IActionResult> Thich(Guid projectId, [FromQuery] string? sessionId, CancellationToken ct)
        {
            await _hanhVi.ThichAsync(CrowdClaims.GetUserId(User), projectId, sessionId, ct);
            return Ok(new LikeResponse { ProjectId = projectId, Liked = true });
        }

        [HttpDelete("reco/likes/{projectId:guid}")]
        public async Task<IActionResult> BoThich(Guid projectId, [FromQuery] string? sessionId, CancellationToken ct)
        {
            await _hanhVi.BoThichAsync(CrowdClaims.GetUserId(User), projectId, sessionId, ct);
            return Ok(new LikeResponse { ProjectId = projectId, Liked = false });
        }
    }

    /// <summary>
    /// Suc khoe (probe K8s / docker, doi ky thuat) — gateway khong dinh tuyen toi day.
    ///   /health/live  : tien trinh con chay;  /health/ready : bo nho du an da nap (warm-up).
    /// </summary>
    [ApiController]
    [AllowAnonymous]
    public sealed class HealthController : ControllerBase
    {
        private readonly CatalogGoiY _catalog;

        public HealthController(CatalogGoiY catalog)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            _catalog = catalog;
        }

        [HttpGet("health/live")]
        public IActionResult Live()
        {
            return Ok(new { status = "live" });
        }

        [HttpGet("health/ready")]
        public IActionResult Ready()
        {
            if (!_catalog.DaNap)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new { status = "warming_up" });
            }

            return Ok(new { status = "ready" });
        }
    }

    /// <summary>
    /// GET /reco/internal/catalog — tom tat bo nho (doi ky thuat, E2E). POST /reco/internal/refresh — nap lai ngay.
    /// Khoa noi bo (X-Internal-Key), khong co so lieu tung nguoi.
    /// </summary>
    [ApiController]
    [AllowAnonymous]
    [InternalApi]
    public sealed class InternalRecoController : ControllerBase
    {
        private readonly CatalogGoiY _catalog;
        private readonly MoHinhDangChay _moHinh;

        public InternalRecoController(CatalogGoiY catalog, MoHinhDangChay moHinh)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            if (moHinh == null)
            {
                throw new ArgumentNullException(nameof(moHinh));
            }

            _catalog = catalog;
            _moHinh = moHinh;
        }

        [HttpGet("reco/internal/catalog")]
        public IActionResult Catalog()
        {
            AnhCatalog a = _catalog.Anh;
            return Ok(new CatalogSummary
            {
                OpenProjects = a.DuAn.Count,
                ProjectsWithPreview = a.MauXemTruoc.Count,
                LoadedAt = a.NapLuc,
                ProductionModel = _moHinh.Production.PhienBan,
                CandidateModel = _moHinh.Candidate == null ? null : _moHinh.Candidate.PhienBan,
            });
        }

        [HttpPost("reco/internal/refresh")]
        public async Task<IActionResult> NapLai(CancellationToken ct)
        {
            int so = await _catalog.NapAsync(false, ct);
            await _moHinh.KiemTraAsync(ct);
            return Ok(new { openProjects = so, productionModel = _moHinh.Production.PhienBan });
        }
    }

    /// <summary>POST /reco/internal/remind-liked — chay ngay mot vong nhac du an da thich (E2E / doi ky thuat). Khoa noi bo.</summary>
    [ApiController]
    [AllowAnonymous]
    [InternalApi]
    public sealed class InternalNhacController : ControllerBase
    {
        private readonly NhacDaThichService _nhac;

        public InternalNhacController(NhacDaThichService nhac)
        {
            if (nhac == null)
            {
                throw new ArgumentNullException(nameof(nhac));
            }

            _nhac = nhac;
        }

        [HttpPost("reco/internal/remind-liked")]
        public async Task<IActionResult> Nhac(CancellationToken ct)
        {
            return Ok(new { reminded = await _nhac.QuetAsync(ct) });
        }
    }
}
