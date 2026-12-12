using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.Contracts.Project;
using Crowd.Project.Api.Dtos;
using Crowd.Project.Api.Exceptions;
using Crowd.Project.Api.Helpers;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Members;
using Crowd.Project.Domain.Projects;
using Crowd.Project.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Crowd.Project.Api.Services
{
    /// <summary>
    /// Quan he nguoi thue — labeler (FB-23), rong hon "chan trong mot du an" da co:
    ///   - danh sach UU TIEN: moi nhanh vao du an moi (POST /projects/{id}/members/invite-preferred), don
    ///     xin tham gia du an che do approval duoc tu duyet;
    ///   - danh sach CHAN: khong vao duoc moi du an cua nguoi thue (MemberService kiem o moi cua); dang
    ///     la thanh vien du an nao cua nguoi thue thi bi chan o do (member.blocked) THEO CUNG LUAT voi chan rieng
    ///     trong du an (kien truc 3.68 / 3.74): Dang chay / Tam dung → huy moi bai ke ca bai da nop; Dang cham → van
    ///     chan, bai da nop van duoc tinh; Hoan thanh / Da huy → chi chan; bo khoi danh sach thi
    ///     chi mo nhung du an bi chan VI danh sach (BlockedByOwnerList), chan rieng du an thi giu;
    ///   - DANH GIA 1–5 sao theo du an (labeler phai da la thanh vien labeler cua du an do).
    /// </summary>
    public sealed class QuanHeLabelerService
    {
        private readonly ProjectDbContext _db;
        private readonly ProjectAccessService _access;
        private readonly ProjectEventPublisher _events;
        private readonly MemberService _members;
        private readonly IdentityClient _identity;
        private readonly TimeProvider _clock;
        private readonly BaiLamRevoker _revoker;

        /// <summary>
        /// So du an xu ly trong MOT transaction khi chan theo danh sach: moi du an khoa dot thu bai cua no toi het transaction,
        /// nen lo nho de lenh chan khong giu khoa nhieu du an lau (nop bai / bat dau bai cua nguoi khac xep hang sau).
        /// </summary>
        public const int LoDuAnToiDa = 50;

        public QuanHeLabelerService(
            ProjectDbContext db,
            ProjectAccessService access,
            ProjectEventPublisher events,
            MemberService members,
            IdentityClient identity,
            TimeProvider clock,
            BaiLamRevoker revoker)
        {
            if (revoker == null)
            {
                throw new ArgumentNullException(nameof(revoker));
            }

            _revoker = revoker;

            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (access == null)
            {
                throw new ArgumentNullException(nameof(access));
            }

            if (events == null)
            {
                throw new ArgumentNullException(nameof(events));
            }

            if (members == null)
            {
                throw new ArgumentNullException(nameof(members));
            }

            if (identity == null)
            {
                throw new ArgumentNullException(nameof(identity));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            _db = db;
            _access = access;
            _events = events;
            _members = members;
            _identity = identity;
            _clock = clock;
        }

        // =====================================================================
        // DANH SACH UU TIEN / CHAN
        // =====================================================================

        /// <summary>GET /projects/labeler-lists?kind=preferred|blocked</summary>
        public async Task<IReadOnlyList<OwnerListEntryResponse>> DanhSachAsync(OwnerListKind? kind, Caller caller, CancellationToken ct)
        {
            Guid ownerId = caller.LayUserId();
            IQueryable<OwnerLabelerEntry> q = _db.OwnerLabelerEntries.AsNoTracking().Where(e => e.OwnerId == ownerId);
            if (kind.HasValue)
            {
                OwnerListKind k = kind.Value;
                q = q.Where(e => e.Kind == k);
            }

            List<OwnerLabelerEntry> ds = await q.OrderByDescending(e => e.UpdatedAt).ToListAsync(ct);
            return ds.Select(e => TaoResponse(e, null)).ToList();
        }

        /// <summary>PUT /projects/labeler-lists/{labelerId} { kind, note } — them / doi loai.</summary>
        public async Task<OwnerListEntryResponse> DatAsync(Guid labelerId, OwnerListRequest body, Caller caller, CancellationToken ct)
        {
            if (body == null || body.Kind == null)
            {
                throw new InvalidValueException("thieu_thong_tin", "Cần kind: preferred | blocked.");
            }

            Guid ownerId = caller.LayUserId();
            DateTimeOffset luc = _clock.GetUtcNow();
            OwnerLabelerEntry? e = await _db.OwnerLabelerEntries.FirstOrDefaultAsync(x => x.OwnerId == ownerId && x.LabelerId == labelerId, ct);
            bool dangChan = e != null && e.Kind == OwnerListKind.Blocked;
            if (e == null)
            {
                e = OwnerLabelerEntry.Tao(ownerId, labelerId, body.Kind.Value, body.Note, luc);
                _db.OwnerLabelerEntries.Add(e);
            }
            else
            {
                e.DoiLoai(body.Kind.Value, body.Note, luc);
            }

            int anhHuong = 0;
            if (body.Kind.Value == OwnerListKind.Blocked)
            {
                // Luon chay (ke ca khi da trong danh sach chan): du an nao da chan roi thi bo qua, nen day cung la duong "chay
                // not" neu lan truoc dung giua chung (qua nhieu lo). Lenh luu danh sach nam trong lo dau tien.
                anhHuong = await ChanOMoiDuAnAsync(ownerId, labelerId, !dangChan, caller, luc, ct);
                return TaoResponse(e, anhHuong);
            }

            if (dangChan)
            {
                anhHuong = await MoOMoiDuAnAsync(ownerId, labelerId, caller, luc, ct);
            }

            await _db.SaveChangesAsync(ct);
            return TaoResponse(e, anhHuong);
        }

        /// <summary>
        /// PUT /projects/labeler-lists/by-username/{username} { kind, note } — nguoi thue chi biet username
        /// cua labeler (userId la ma noi bo), tra identity ra userId roi them nhu DatAsync.
        /// </summary>
        public async Task<OwnerListEntryResponse> DatTheoUsernameAsync(string username, OwnerListRequest body, Caller caller, CancellationToken ct)
        {
            string ten = (username ?? string.Empty).Trim().TrimStart('@').ToLowerInvariant();
            if (ten.Length == 0)
            {
                throw new InvalidValueException("thieu_thong_tin", "Cần username của labeler.");
            }

            IReadOnlyList<NguoiDungTraCuu> tim = await _identity.TraCuuAsync(new List<Guid>(), new List<string>(), new List<string> { ten }, ct);
            NguoiDungTraCuu? n = tim.FirstOrDefault(x => string.Equals(x.Username, ten, StringComparison.Ordinal));
            if (n == null)
            {
                throw new NotFoundException("Không có tài khoản @" + ten + ".");
            }

            if (n.UserId == caller.LayUserId())
            {
                throw new InvalidValueException("khong_hop_le", "Không thêm chính mình vào danh sách được.");
            }

            return await DatAsync(n.UserId, body, caller, ct);
        }

        /// <summary>DELETE /projects/labeler-lists/{labelerId} — bo khoi danh sach (dang chan thi mo lai).</summary>
        public async Task XoaAsync(Guid labelerId, Caller caller, CancellationToken ct)
        {
            Guid ownerId = caller.LayUserId();
            OwnerLabelerEntry? e = await _db.OwnerLabelerEntries.FirstOrDefaultAsync(x => x.OwnerId == ownerId && x.LabelerId == labelerId, ct);
            if (e == null)
            {
                throw new NotFoundException("Labeler không có trong danh sách.");
            }

            if (e.Kind == OwnerListKind.Blocked)
            {
                await MoOMoiDuAnAsync(ownerId, labelerId, caller, _clock.GetUtcNow(), ct);
            }

            _db.OwnerLabelerEntries.Remove(e);
            await _db.SaveChangesAsync(ct);
        }

        /// <summary>POST /projects/{id}/members/invite-preferred — moi moi labeler trong danh sach uu tien.</summary>
        public async Task<AddMembersBatchResponse> MoiUuTienAsync(Guid projectId, Caller caller, CancellationToken ct)
        {
            LabelingProject duAn = await _access.LayDeQuanLyAsync(projectId, caller, ct);
            List<Guid> ds = await _db.OwnerLabelerEntries.AsNoTracking()
                .Where(e => e.OwnerId == duAn.OwnerId && e.Kind == OwnerListKind.Preferred)
                .Select(e => e.LabelerId)
                .ToListAsync(ct);
            if (ds.Count == 0)
            {
                throw new RuleViolationException("danh_sach_uu_tien_rong", "Danh sách ưu tiên đang rỗng.");
            }

            return await _members.ThemNhieuAsync(projectId, new AddMembersBatchRequest { Role = MemberRole.Labeler, UserIds = ds }, caller, ct);
        }

        public Task<bool> LaUuTienAsync(Guid ownerId, Guid labelerId, CancellationToken ct)
        {
            return _db.OwnerLabelerEntries.AnyAsync(e => e.OwnerId == ownerId && e.LabelerId == labelerId && e.Kind == OwnerListKind.Preferred, ct);
        }

        /// <summary>
        /// Chan labeler o MOI du an cua nguoi thue ma nguoi do la thanh vien — cung luat voi <see cref="MemberService.ChanAsync"/>
        /// (kien truc 3.68 / 3.74), theo trang thai tung du an LUC CHAN: Dang chay / Tam dung → huy moi bai (dang lam + da nop);
        /// Dang cham → van chan nhung KHONG tu choi ca lenh, bai da nop van duoc tinh; Hoan thanh / Da huy → chi chan.
        ///
        /// Khoa dung thu tu cua ChanAsync cho TUNG du an: dot thu bai (FOR UPDATE) → doc LAI du an va thanh vien → chan →
        /// khoa + huy bai. Nhieu du an: xu ly theo id tang dan (hai lenh chan chay cung luc khoa theo cung thu tu, khong
        /// deadlock), moi <see cref="LoDuAnToiDa"/> du an mot transaction. Lo dau tien luu luon dong danh sach chan + event.
        /// Event owner_blocklist.changed phat o lo cuoi, kem tong so du an / bai da nop bi huy → notification gui MOT thong bao
        /// gop cho nguoi bi chan (khong mot thong bao moi du an). Tra so du an vua chan.
        /// </summary>
        private async Task<int> ChanOMoiDuAnAsync(Guid ownerId, Guid labelerId, bool laChanMoi, Caller caller, DateTimeOffset luc, CancellationToken ct)
        {
            // Dung ix_project_members_user (user_id, state) + ix_projects_owner; khong quet bang.
            List<Guid> ds = await (from m in _db.ProjectMembers
                                   join p in _db.Projects on m.ProjectId equals p.Id
                                   where p.OwnerId == ownerId && m.UserId == labelerId
                                         && m.State != MemberState.Blocked && m.Role != MemberRole.Owner
                                   orderby p.Id
                                   select p.Id).ToListAsync(ct);

            int soDuAn = 0;
            int soBaiHuy = 0;
            List<List<Guid>> cacLo = ChiaLo(ds, LoDuAnToiDa);
            for (int i = 0; i < cacLo.Count; i++)
            {
                bool loCuoi = i == cacLo.Count - 1;
                IDbContextTransaction tx = await _db.Database.BeginTransactionAsync(ct);
                try
                {
                    foreach (Guid projectId in cacLo[i])
                    {
                        KetQuaHuyDoChan? huy = await ChanMotDuAnAsync(projectId, ownerId, labelerId, caller, luc, ct);
                        if (huy != null)
                        {
                            soDuAn++;
                            soBaiHuy += huy.DaNop;
                        }
                    }

                    if (loCuoi && (laChanMoi || soDuAn > 0))
                    {
                        _events.Phat(caller, new OwnerBlocklistChanged
                        {
                            OwnerId = ownerId,
                            LabelerId = labelerId,
                            Blocked = true,
                            ProjectCount = soDuAn,
                            VoidedSubmittedCount = soBaiHuy,
                        });
                    }

                    await _db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                }
                finally
                {
                    await tx.DisposeAsync();
                }
            }

            return soDuAn;
        }

        /// <summary>
        /// Chia danh sach id du an (da sap theo id tang dan) thanh cac lo toi da <paramref name="coLo"/> phan tu, giu nguyen thu
        /// tu. Luon co it nhat MOT lo (rong khi khong co du an): lo dau tien luu dong danh sach chan + event.
        /// </summary>
        public static List<List<Guid>> ChiaLo(IReadOnlyList<Guid> ds, int coLo)
        {
            if (ds == null)
            {
                throw new ArgumentNullException(nameof(ds));
            }

            if (coLo < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(coLo));
            }

            List<List<Guid>> ra = new List<List<Guid>>();
            int viTri = 0;
            do
            {
                List<Guid> lo = new List<Guid>();
                for (int j = viTri; j < ds.Count && j < viTri + coLo; j++)
                {
                    lo.Add(ds[j]);
                }

                ra.Add(lo);
                viTri += coLo;
            }
            while (viTri < ds.Count);

            return ra;
        }

        /// <summary>
        /// Chan MOT du an (trong transaction cua lo). null = khong chan gi: du an / thanh vien khong con, hoac thanh vien da
        /// bi chan roi (chan rieng thi giu nguyen). Doc LAI du an sau khi khoa dot thu bai, nhu MemberService.ChanAsync.
        /// </summary>
        private async Task<KetQuaHuyDoChan?> ChanMotDuAnAsync(Guid projectId, Guid ownerId, Guid labelerId, Caller caller, DateTimeOffset luc, CancellationToken ct)
        {
            await LamBaiQueries.KhoaDotAsync(_db, projectId, ct);
            LabelingProject? duAn = await _db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId, ct);
            if (duAn == null || duAn.OwnerId != ownerId)
            {
                return null;
            }

            ProjectMember? m = await _db.ProjectMembers.FirstOrDefaultAsync(x => x.ProjectId == projectId && x.UserId == labelerId, ct);
            if (m == null || !m.ChanTheoDanhSach(luc))
            {
                return null;
            }

            KetQuaHuyDoChan huy = await _revoker.HuyDoChuChanAsync(duAn, labelerId, luc, ct);
            _events.Phat(caller, new MemberBlocked
            {
                ProjectId = projectId,
                UserId = labelerId,
                Via = MemberBlockedVia.OwnerList,
                ProjectName = duAn.Name,
                VoidedSubmittedCount = huy.DaNop,
            });
            return huy;
        }

        private async Task<int> MoOMoiDuAnAsync(Guid ownerId, Guid labelerId, Caller caller, DateTimeOffset luc, CancellationToken ct)
        {
            _events.Phat(caller, new OwnerBlocklistChanged { OwnerId = ownerId, LabelerId = labelerId, Blocked = false });
            List<ProjectMember> ds = await (from m in _db.ProjectMembers
                                            join p in _db.Projects on m.ProjectId equals p.Id
                                            where p.OwnerId == ownerId && m.UserId == labelerId && m.BlockedByOwnerList
                                            select m).ToListAsync(ct);
            int n = 0;
            foreach (ProjectMember m in ds)
            {
                if (m.BoChanTheoDanhSach(luc))
                {
                    _events.Phat(caller, new MemberUnblocked { ProjectId = m.ProjectId, UserId = labelerId });
                    n++;
                }
            }

            return n;
        }

        // =====================================================================
        // DANH GIA
        // =====================================================================

        /// <summary>PUT /projects/{id}/ratings/{labelerId} { stars, comment } — chu du an danh gia labeler cua du an.</summary>
        public async Task<RatingResponse> DanhGiaAsync(Guid projectId, Guid labelerId, RatingRequest body, Caller caller, CancellationToken ct)
        {
            if (body == null)
            {
                throw new ArgumentNullException(nameof(body));
            }

            LabelingProject duAn = await _access.LayDeQuanLyAsync(projectId, caller, ct);
            bool laLabeler = await _db.ProjectMembers.AnyAsync(m => m.ProjectId == projectId && m.UserId == labelerId && m.Role == MemberRole.Labeler, ct);
            if (!laLabeler)
            {
                throw new RuleViolationException("khong_phai_labeler_cua_du_an", "Chỉ đánh giá labeler đã tham gia dự án này.");
            }

            DateTimeOffset luc = _clock.GetUtcNow();
            LabelerRating? r = await _db.LabelerRatings.FirstOrDefaultAsync(x => x.ProjectId == projectId && x.LabelerId == labelerId, ct);
            if (r == null)
            {
                r = LabelerRating.Tao(projectId, labelerId, duAn.OwnerId, body.Stars, body.Comment, luc);
                _db.LabelerRatings.Add(r);
            }
            else
            {
                r.Sua(body.Stars, body.Comment, luc);
            }

            await _db.SaveChangesAsync(ct);
            return TaoResponse(r);
        }

        /// <summary>GET /projects/{id}/ratings — chu du an xem danh gia da cho.</summary>
        public async Task<IReadOnlyList<RatingResponse>> DanhGiaCuaDuAnAsync(Guid projectId, Caller caller, CancellationToken ct)
        {
            await _access.LayDeQuanLyAsync(projectId, caller, ct);
            List<LabelerRating> ds = await _db.LabelerRatings.AsNoTracking().Where(r => r.ProjectId == projectId).ToListAsync(ct);
            return ds.Select(TaoResponse).ToList();
        }

        /// <summary>
        /// GET /projects/labelers/{labelerId}/rating-summary — trung binh + phan bo (nguoi thue, admin,
        /// hoac chinh labeler). Khong tra nhan xet tung nguoi thue (rieng tu giua hai ben).
        /// </summary>
        public async Task<RatingSummaryResponse> TongHopAsync(Guid labelerId, bool laDoanhNghiep, Caller caller, CancellationToken ct)
        {
            bool duocXem = caller.IsAdmin || laDoanhNghiep || caller.LayUserId() == labelerId;
            if (!duocXem)
            {
                throw new ForbiddenException("Chỉ người thuê, admin hoặc chính labeler xem được đánh giá.");
            }

            List<int> sao = await _db.LabelerRatings.AsNoTracking().Where(r => r.LabelerId == labelerId).Select(r => r.Stars).ToListAsync(ct);
            int[] phanBo = new int[5];
            foreach (int s in sao)
            {
                phanBo[s - 1]++;
            }

            return new RatingSummaryResponse
            {
                LabelerId = labelerId,
                Average = sao.Count == 0 ? null : Math.Round(sao.Average(), 2),
                Count = sao.Count,
                Distribution = phanBo,
            };
        }

        private static OwnerListEntryResponse TaoResponse(OwnerLabelerEntry e, int? anhHuong)
        {
            return new OwnerListEntryResponse
            {
                LabelerId = e.LabelerId,
                Kind = e.Kind,
                Note = e.Note,
                CreatedAt = e.CreatedAt,
                UpdatedAt = e.UpdatedAt,
                AffectedProjects = anhHuong,
            };
        }

        private static RatingResponse TaoResponse(LabelerRating r)
        {
            return new RatingResponse
            {
                ProjectId = r.ProjectId,
                LabelerId = r.LabelerId,
                Stars = r.Stars,
                Comment = r.Comment,
                UpdatedAt = r.UpdatedAt,
            };
        }
    }
}
