using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Storage;
using Crowd.Project.Api.Dtos;
using Crowd.Project.Api.Exceptions;
using Crowd.Project.Domain.Attempts;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Datasets;
using Crowd.Project.Domain.Reports;
using Crowd.Project.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Project.Api.Services
{
    /// <summary>
    /// Bao loi CAU HOI (FL-07) trong bai lam:
    ///   - Labeler bao mot cau trong bai DANG LAM bi loi (file hong, khong phu hop, mo ta khong ro) — van lam
    ///     tiep bai. KHONG co tu loai: chi chu du an (nguoi thue) quyet dinh loai cau.
    ///   - Chu du an xem cac CAU bi bao (moi cau mot dong, gop luot bao + ly do, KHONG lo ai bao) roi xu ly theo cau:
    ///     "khong sao" (dong moi bao cua cau) hoac "loai cau".
    /// Loai cau = samples.excluded_at: khong vao bai MOI, bi bo khoi phan cham (project.collection_finished
    /// mang ExcludedSampleIds) va bi bo khoi file ket qua.
    /// </summary>
    public sealed class BaoLoiService
    {
        public const string LoaiDoChuDuAn = "report_accepted";

        public const string HanhDongBoQua = "dismiss";
        public const string HanhDongLoai = "exclude";

        public const string TrangThaiMo = "open";
        public const string TrangThaiDaBoQua = "dismissed";
        public const string TrangThaiDaLoai = "excluded";

        private const int TrangToiDa = 100;
        private const int CoTrangMacDinh = 20;

        private readonly ProjectDbContext _db;
        private readonly ProjectAccessService _access;
        private readonly IMediaLinks _media;
        private readonly TimeProvider _clock;

        public BaoLoiService(ProjectDbContext db, ProjectAccessService access, IMediaLinks media, TimeProvider clock)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (access == null)
            {
                throw new ArgumentNullException(nameof(access));
            }

            if (media == null)
            {
                throw new ArgumentNullException(nameof(media));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            _db = db;
            _access = access;
            _media = media;
            _clock = clock;
        }

        public async Task<SampleReportResponse> BaoLoiAsync(Guid attemptId, ReportSampleRequest body, Caller caller, CancellationToken ct)
        {
            if (body == null)
            {
                throw new ArgumentNullException(nameof(body));
            }

            if (!body.SampleId.HasValue)
            {
                throw new InvalidValueException("thieu_mau", "Cần trường sampleId của câu bị lỗi.");
            }

            Guid labelerId = caller.LayUserId();
            Guid sampleId = body.SampleId.Value;

            var tx = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                Attempt? a = await LamBaiQueries.KhoaBaiAsync(_db, attemptId, ct);
                if (a == null || a.LabelerId != labelerId)
                {
                    throw new NotFoundException("Không tìm thấy bài làm.");
                }

                DateTimeOffset bayGio = _clock.GetUtcNow();
                a.KiemConLamDuoc(bayGio);

                if (!a.CoCauHoi(sampleId))
                {
                    throw new NotFoundException("Câu hỏi không thuộc bài làm này.");
                }

                if (await _db.SampleReports.AnyAsync(r => r.AttemptId == a.Id && r.SampleId == sampleId, ct))
                {
                    throw new RuleViolationException("da_bao_loi", "Bạn đã báo lỗi câu này.");
                }

                SampleReport r = SampleReport.Tao(a.Id, a.ProjectId, sampleId, labelerId, body.Reason, body.Note, bayGio);
                _db.SampleReports.Add(r);

                // Cau da bi nguoi thue loai (labeler nay dang lam do bai tu truoc): luot bao khong con gi de xu ly.
                // Giu bat bien "cau da loai thi moi luot bao cua no deu o trang thai excluded" — danh sach gop theo cau dua vao do.
                Sample? mau = await LamBaiQueries.KhoaMauAsync(_db, a.ProjectId, sampleId, ct);
                if (mau != null && mau.ExcludedAt.HasValue)
                {
                    r.XuLy(ReportState.Excluded, null, bayGio);
                }
                else if (await _db.SampleReports.AnyAsync(
                    x => x.ProjectId == a.ProjectId && x.SampleId == sampleId && x.State == ReportState.Dismissed, ct))
                {
                    // Chu du an da xem cau nay va chon "khong sao": luot bao sau cung dong theo quyet dinh do,
                    // cau khong quay lai danh sach can xu ly (van cong vao so luot bao cua cau).
                    r.XuLy(ReportState.Dismissed, null, bayGio);
                }

                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return TaoResponse(r);
            }
            finally
            {
                await tx.DisposeAsync();
            }
        }

        /// <summary>
        /// Cac CAU bi bao loi cua du an — chu du an hoac admin. Moi cau MOT dong (GROUP BY sample_id), khong co
        /// ma / ten nguoi bao. Cau con bao chua xu ly truoc, nhieu luot bao truoc, bao gan nhat truoc.
        /// status: open (mac dinh) | dismissed | excluded | all — tinh theo CAU.
        /// </summary>
        public async Task<ReportedSamplesResponse> DanhSachAsync(
            Guid projectId, string? status, int page, int pageSize, Caller caller, CancellationToken ct)
        {
            await _access.LayChoChuAsync(projectId, caller, ct);

            string loc = string.IsNullOrWhiteSpace(status) ? TrangThaiMo : status.Trim().ToLowerInvariant();
            if (loc != TrangThaiMo && loc != TrangThaiDaBoQua && loc != TrangThaiDaLoai && loc != "all")
            {
                throw new InvalidValueException("trang_thai_khong_hop_le", "status: open | dismissed | excluded | all.");
            }

            if (page < 1)
            {
                page = 1;
            }

            if (pageSize < 1 || pageSize > TrangToiDa)
            {
                pageSize = CoTrangMacDinh;
            }

            IQueryable<NhomCauBaoLoi> nhom = NhomTheoCau(_db.SampleReports.AsNoTracking().Where(r => r.ProjectId == projectId));
            if (loc == TrangThaiMo)
            {
                nhom = nhom.Where(x => x.SoLoai == 0 && x.SoMo > 0);
            }
            else if (loc == TrangThaiDaBoQua)
            {
                nhom = nhom.Where(x => x.SoLoai == 0 && x.SoMo == 0);
            }
            else if (loc == TrangThaiDaLoai)
            {
                nhom = nhom.Where(x => x.SoLoai > 0);
            }

            int tongCau = await nhom.CountAsync(ct);
            int tongLuot = tongCau == 0 ? 0 : await nhom.SumAsync(x => x.SoLuot, ct);

            List<NhomCauBaoLoi> trang = await nhom
                .OrderBy(x => x.SoLoai == 0 && x.SoMo > 0 ? 0 : 1)
                .ThenByDescending(x => x.SoLuot)
                .ThenByDescending(x => x.MoiNhat)
                .ThenBy(x => x.SampleId)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(ct);

            List<Guid> mauIds = trang.Select(x => x.SampleId).ToList();

            Dictionary<Guid, Sample> mau = new Dictionary<Guid, Sample>();
            Dictionary<Guid, List<ReportReasonCount>> lyDo = new Dictionary<Guid, List<ReportReasonCount>>();
            if (mauIds.Count > 0)
            {
                mau = await _db.Samples.IgnoreQueryFilters().AsNoTracking()
                    .Where(s => s.ProjectId == projectId && mauIds.Contains(s.Id))
                    .ToDictionaryAsync(s => s.Id, ct);

                var theoLyDo = await _db.SampleReports.AsNoTracking()
                    .Where(r => r.ProjectId == projectId && mauIds.Contains(r.SampleId))
                    .GroupBy(r => new { r.SampleId, r.Reason })
                    .Select(g => new { g.Key.SampleId, g.Key.Reason, So = g.Count() })
                    .ToListAsync(ct);
                foreach (var d in theoLyDo.OrderByDescending(d => d.So).ThenBy(d => d.Reason, StringComparer.Ordinal))
                {
                    List<ReportReasonCount>? ds;
                    if (!lyDo.TryGetValue(d.SampleId, out ds))
                    {
                        ds = new List<ReportReasonCount>();
                        lyDo[d.SampleId] = ds;
                    }

                    ds.Add(new ReportReasonCount { Reason = d.Reason, Count = d.So });
                }
            }

            // Chu du an / admin xem file goc — cung cach cap link voi GET /projects/{id}/samples.
            Guid uid = caller.LayUserId();
            NguoiXem nguoi = caller.IsAdmin ? NguoiXem.Admin(uid) : NguoiXem.ChuDuAn(uid);

            List<ReportedSampleResponse> items = new List<ReportedSampleResponse>();
            foreach (NhomCauBaoLoi n in trang)
            {
                Sample? s;
                if (!mau.TryGetValue(n.SampleId, out s))
                {
                    continue;
                }

                List<ReportReasonCount>? cacLyDo;
                if (!lyDo.TryGetValue(n.SampleId, out cacLyDo))
                {
                    cacLyDo = new List<ReportReasonCount>();
                }

                items.Add(new ReportedSampleResponse
                {
                    SampleId = s.Id,
                    SampleName = s.OriginalName,
                    Modality = s.Modality,
                    FileUrl = s.StorageKey != null && s.IngestState == TrangThaiNap.SanSang
                        ? _media.TaoLink(MauService.MauXem(s), nguoi)
                        : null,
                    Content = s.Content,
                    Question = s.Question,
                    Metadata = s.Metadata,
                    ReportCount = n.SoLuot,
                    Reasons = cacLyDo,
                    LastReportedAt = n.MoiNhat,
                    Status = TrangThaiCuaCau(n.SoLoai, n.SoMo),
                });
            }

            return new ReportedSamplesResponse
            {
                Items = items,
                Page = page,
                PageSize = pageSize,
                Total = tongCau,
                TotalReports = tongLuot,
            };
        }

        /// <summary>
        /// Chu du an xu ly CA CAU: dismiss = "khong sao" (dong moi luot bao dang mo cua cau, cau van o lai);
        /// exclude = loai cau (samples.excluded_at) + dong moi luot bao. Goi lai khi da xu ly xong thi khong doi gi.
        /// </summary>
        public async Task<ResolveReportedSampleResponse> XuLyTheoCauAsync(
            Guid projectId, Guid sampleId, ResolveReportRequest body, Caller caller, CancellationToken ct)
        {
            if (body == null)
            {
                throw new ArgumentNullException(nameof(body));
            }

            bool loai;
            if (string.Equals(body.Action, HanhDongBoQua, StringComparison.OrdinalIgnoreCase))
            {
                loai = false;
            }
            else if (string.Equals(body.Action, HanhDongLoai, StringComparison.OrdinalIgnoreCase))
            {
                loai = true;
            }
            else
            {
                throw new InvalidValueException("hanh_dong_khong_hop_le", "action: dismiss | exclude.");
            }

            await _access.LayChoChuAsync(projectId, caller, ct);
            DateTimeOffset bayGio = _clock.GetUtcNow();
            Guid nguoiXuLy = caller.LayUserId();

            var tx = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                Sample? mau = await LamBaiQueries.KhoaMauAsync(_db, projectId, sampleId, ct);
                if (mau == null || !await _db.SampleReports.AnyAsync(r => r.ProjectId == projectId && r.SampleId == sampleId, ct))
                {
                    throw new NotFoundException("Câu này chưa có lượt báo lỗi nào.");
                }

                if (loai)
                {
                    mau.LoaiBo(LoaiDoChuDuAn, bayGio);
                }

                List<SampleReport> mo = await _db.SampleReports
                    .Where(r => r.ProjectId == projectId && r.SampleId == sampleId && r.State == ReportState.Open)
                    .ToListAsync(ct);
                ReportState ketQua = loai ? ReportState.Excluded : ReportState.Dismissed;
                foreach (SampleReport r in mo)
                {
                    r.XuLy(ketQua, nguoiXuLy, bayGio);
                }

                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);

                return new ResolveReportedSampleResponse
                {
                    SampleId = sampleId,
                    Status = mau.ExcludedAt.HasValue ? TrangThaiDaLoai : TrangThaiDaBoQua,
                    ClosedReports = mo.Count,
                };
            }
            finally
            {
                await tx.DisposeAsync();
            }
        }

        /// <summary>
        /// Gop luot bao theo cau: so luot, so luot con mo, so luot da o trang thai "loai", luot bao moi nhat.
        /// Trang thai cua cau suy tu day (xem TrangThaiCuaCau). Chi muc (project_id, sample_id) INCLUDE (state, created_at).
        /// </summary>
        public static IQueryable<NhomCauBaoLoi> NhomTheoCau(IQueryable<SampleReport> luotBao)
        {
            if (luotBao == null)
            {
                throw new ArgumentNullException(nameof(luotBao));
            }

            return luotBao
                .GroupBy(r => r.SampleId)
                .Select(g => new NhomCauBaoLoi
                {
                    SampleId = g.Key,
                    SoLuot = g.Count(),
                    SoMo = g.Count(r => r.State == ReportState.Open),
                    SoLoai = g.Count(r => r.State == ReportState.Excluded),
                    MoiNhat = g.Max(r => r.CreatedAt),
                });
        }

        /// <summary>excluded neu cau da loai; open neu con luot bao chua xu ly; con lai (moi luot deu da bo qua) la dismissed.</summary>
        public static string TrangThaiCuaCau(int soLoai, int soMo)
        {
            if (soLoai > 0)
            {
                return TrangThaiDaLoai;
            }

            return soMo > 0 ? TrangThaiMo : TrangThaiDaBoQua;
        }

        private static SampleReportResponse TaoResponse(SampleReport r)
        {
            string trangThai = r.State.ToString();
            return new SampleReportResponse
            {
                Id = r.Id,
                SampleId = r.SampleId,
                Reason = r.Reason,
                Note = r.Note,
                State = char.ToLowerInvariant(trangThai[0]) + trangThai.Substring(1),
                CreatedAt = r.CreatedAt,
                ResolvedAt = r.ResolvedAt,
            };
        }
    }

    /// <summary>Mot cau bi bao: so luot gop theo trang thai luot bao (ket qua GROUP BY sample_id).</summary>
    public sealed class NhomCauBaoLoi
    {
        public Guid SampleId { get; init; }

        public int SoLuot { get; init; }

        public int SoMo { get; init; }

        public int SoLoai { get; init; }

        public DateTimeOffset MoiNhat { get; init; }
    }
}
