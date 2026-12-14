using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Project.Domain.Collections;
using Crowd.Project.Domain.Projects;
using Crowd.Project.Infrastructure.Persistence;
using Crowd.Project.Infrastructure.Search;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Crowd.Project.Api.Services
{
    /// <summary>Ket qua mot vong dong bo.</summary>
    public sealed class KetQuaVongDongBo
    {
        /// <summary>So dong da nhan tu hang doi (= du an can ghi lai).</summary>
        public int DaNhan { get; init; }

        /// <summary>So tai lieu da ghi (du an dang nhan bai).</summary>
        public int DaGhi { get; init; }

        /// <summary>So tai lieu da xoa (du an het nhan bai hoac khong con ton tai).</summary>
        public int DaXoa { get; init; }

        /// <summary>So dong ghi loi rieng le — se thu lai sau (lui dan).</summary>
        public int GhiLoi { get; init; }
    }

    /// <summary>
    /// MOT vong dong bo index tim kiem (kien truc 3.62): nhan toi da 500 dong den han tu search_sync_queue → doc du an + dot thu
    /// bai theo lo (WHERE id = ANY(...), khong quet bang) → dung tai lieu: du an DANG NHAN BAI thi index, khong thi (hoac khong con
    /// ton tai) thi xoa → MOT lenh _bulk → xoa dong khoi hang doi CHI khi Version khong doi.
    ///
    /// Du an doi trong luc dang ghi → Version lech → dong o lai → vong sau ghi lai: khong bao gio mat thay doi.
    /// Cum tim kiem loi → moi dong tang Attempts va lui NextAttemptAt; bulk loi rieng mot dong thi chi dong do lui. Khong bao gio bo cuoc.
    /// Nhieu instance chay song song an toan (FOR UPDATE SKIP LOCKED + han nhan tam).
    /// </summary>
    public sealed class DongBoTimKiemService
    {
        /// <summary>So dong nhan moi vong = so tai lieu toi da cua mot lenh _bulk.</summary>
        public const int SoDongMoiVong = 500;

        /// <summary>Dong da nhan duoc "muon" cho instance nay khoang nay; qua han ma chua xong (instance chet) thi ban khac nhan lai.</summary>
        public static readonly TimeSpan HanNhanTam = TimeSpan.FromMinutes(2);

        private readonly ProjectDbContext _db;
        private readonly IGhiTimKiem _es;
        private readonly TimeProvider _clock;
        private readonly ILogger<DongBoTimKiemService> _logger;

        public DongBoTimKiemService(ProjectDbContext db, IGhiTimKiem es, TimeProvider clock, ILogger<DongBoTimKiemService> logger)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (es == null)
            {
                throw new ArgumentNullException(nameof(es));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _db = db;
            _es = es;
            _clock = clock;
            _logger = logger;
        }

        public async Task<KetQuaVongDongBo> MotVongAsync(CancellationToken ct)
        {
            await _es.DamBaoChiMucAsync(ct);

            List<DongCanDongBo> dong = await HangDoiTimKiem.NhanAsync(_db, SoDongMoiVong, HanNhanTam, ct);
            if (dong.Count == 0)
            {
                return new KetQuaVongDongBo();
            }

            try
            {
                return await XuLyAsync(dong, ct);
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                // Cum tim kiem sap, doc CSDL loi...: moi dong tang Attempts + lui (khong de quay vong nong). Huy do tat ung dung thi
                // khong dong nao bi dem la loi — han nhan tam het la dong tu den han lai.
                await GhiLoiTatCaAsync(dong);
                throw;
            }
        }

        private async Task<KetQuaVongDongBo> XuLyAsync(List<DongCanDongBo> dong, CancellationToken ct)
        {
            List<Guid> ids = dong.Select(d => d.ProjectId).ToList();
            Dictionary<Guid, LabelingProject> duAn = (await _db.Projects.AsNoTracking().Where(p => ids.Contains(p.Id)).ToListAsync(ct))
                .ToDictionary(p => p.Id);
            Dictionary<Guid, CollectionRound> dot = (await _db.CollectionRounds.AsNoTracking().Where(c => ids.Contains(c.ProjectId)).ToListAsync(ct))
                .ToDictionary(c => c.ProjectId);

            DateTimeOffset bayGio = _clock.GetUtcNow();
            List<TaiLieuTimKiem> ghi = new List<TaiLieuTimKiem>();
            List<Guid> xoa = new List<Guid>();
            foreach (Guid id in ids)
            {
                LabelingProject? p;
                CollectionRound? d;
                duAn.TryGetValue(id, out p);
                dot.TryGetValue(id, out d);
                TaiLieuTimKiem? tl = p == null ? null : TaiLieuTimKiem.Dung(p, d, bayGio);
                if (tl == null)
                {
                    xoa.Add(id);
                }
                else
                {
                    ghi.Add(tl);
                }
            }

            IReadOnlySet<Guid> loi = await _es.GhiLoAsync(ghi, xoa, ct);

            List<DongCanDongBo> xong = dong.Where(d => !loi.Contains(d.ProjectId)).ToList();
            List<DongCanDongBo> thuLai = dong.Where(d => loi.Contains(d.ProjectId)).ToList();
            await HangDoiTimKiem.XongAsync(_db, xong, ct);
            await HangDoiTimKiem.LoiAsync(_db, thuLai, ct);

            int ghiLoi = thuLai.Count;
            KetQuaVongDongBo kq = new KetQuaVongDongBo
            {
                DaNhan = dong.Count,
                DaGhi = ghi.Count(t => !loi.Contains(t.Id)),
                DaXoa = xoa.Count(x => !loi.Contains(x)),
                GhiLoi = ghiLoi,
            };

            _logger.LogInformation(
                "Dong bo tim kiem: nhan {Nhan} du an, ghi {Ghi}, xoa {Xoa}, loi rieng le {Loi}", kq.DaNhan, kq.DaGhi, kq.DaXoa, kq.GhiLoi);
            return kq;
        }

        private async Task GhiLoiTatCaAsync(List<DongCanDongBo> dong)
        {
            try
            {
                // Khong dung token cua vong: ung dung dang tat thi vong da bi huy va nhanh nay khong chay.
                await HangDoiTimKiem.LoiAsync(_db, dong, CancellationToken.None);
            }
            catch (Exception ex)
            {
                // CSDL cung loi: dong van mang han nhan tam, het han la den han lai.
                _logger.LogWarning(ex, "Khong ghi duoc lan loi cua {SoDong} dong hang doi tim kiem", dong.Count);
            }
        }
    }
}
