using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Admin.Api.Dtos;
using Crowd.Admin.Api.Services;
using Crowd.BuildingBlocks.Auth.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Crowd.Admin.Api.Controllers
{
    /// <summary>Thong ke tong quan (FM-09, kien truc 3.57). Chi admin.</summary>
    [ApiController]
    [Route("admin/stats")]
    [Authorize(Roles = CrowdRoles.Admin)]
    public sealed class TongQuanController : ControllerBase
    {
        private readonly TongQuanService _tongQuan;
        private readonly TongHopThongKeService _tongHop;
        private readonly ThongKeNgayStore _kho;

        public TongQuanController(TongQuanService tongQuan, TongHopThongKeService tongHop, ThongKeNgayStore kho)
        {
            if (tongQuan == null)
            {
                throw new ArgumentNullException(nameof(tongQuan));
            }

            if (tongHop == null)
            {
                throw new ArgumentNullException(nameof(tongHop));
            }

            if (kho == null)
            {
                throw new ArgumentNullException(nameof(kho));
            }

            _tongQuan = tongQuan;
            _tongHop = tongHop;
            _kho = kho;
        }

        /// <summary>
        /// GET /admin/stats/overview?from=2026-10-01&amp;to=2026-10-31 (ngay gio Viet Nam) — doc bang da tong hop, khong tinh
        /// hom nay. Mac dinh 30 ngay ket thuc o ngay da tong hop moi nhat.
        /// </summary>
        [HttpGet("overview")]
        public async Task<IActionResult> ThongKe([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct)
        {
            KiemCauHinh();
            try
            {
                return Ok(await _tongQuan.TongQuanAsync(from, to, ct));
            }
            catch (Exception ex) when (KhoLoi(ex))
            {
                throw KhoChuaSanSang();
            }
        }

        /// <summary>
        /// POST /admin/stats/aggregate — nut "Tong hop ngay": tong hop cac ngay da qua con thieu (cung viec voi job 00:00).
        /// 409 neu dang co lan tong hop khac chay.
        /// </summary>
        [HttpPost("aggregate")]
        public async Task<IActionResult> TongHopNgay(CancellationToken ct)
        {
            KiemCauHinh();
            KetQuaTongHop kq;
            try
            {
                kq = await _tongHop.TongHopAsync(CrowdClaims.GetUserId(User).ToString(), ct);
            }
            catch (Exception ex) when (KhoLoi(ex))
            {
                throw KhoChuaSanSang();
            }

            if (kq.DangChay)
            {
                throw new AdminException(409, "dang_tong_hop", kq.LyDo ?? "Đang có một lượt tổng hợp khác chạy, thử lại sau ít phút.");
            }

            return Ok(new StatsAggregateResponse
            {
                AggregatedThrough = kq.TongHopToi,
                LatestDay = kq.NgayMoiNhat,
                DaysAdded = kq.SoNgayMoi,
                Complete = kq.DaDu,
                Message = TongQuanService.LoiNhan(kq),
            });
        }

        private static bool KhoLoi(Exception ex)
        {
            return ex is System.Net.Http.HttpRequestException || ex is ClickHouse.Client.ClickHouseServerException;
        }

        private static AdminException KhoChuaSanSang()
        {
            return new AdminException(503, "kho_thong_ke_chua_san_sang", "Kho số liệu thống kê đang tạm thời không truy cập được, thử lại sau ít phút.");
        }

        private void KiemCauHinh()
        {
            if (!_kho.DaCauHinh)
            {
                throw new AdminException(503, "thong_ke_chua_bat", "Thống kê chưa được bật trên máy chủ này.");
            }
        }
    }
}
