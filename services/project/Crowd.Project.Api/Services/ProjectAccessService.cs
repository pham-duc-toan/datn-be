using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.Project.Api.Exceptions;
using Crowd.Project.Domain.Members;
using Crowd.Project.Domain.Projects;
using Crowd.Project.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Project.Api.Services
{
    /// <summary>
    /// PHAN QUYEN CHIEU NGANG (VD-S-14, docs 3.8): "nguoi nay co duoc dung vao
    /// DU AN NAY khong".
    ///
    /// LUAT QUAN TRONG NHAT: MOT predicate duy nhat — XemDuoc() — dung cho CA
    /// lay mot du an LAN loc danh sach. Viet hai ban luat rieng thi som muon
    /// chung lech nhau: danh sach hien du an ma bam vao bao 404, hoac te hon,
    /// bam vao xem duoc du an khong nam trong danh sach.
    ///
    /// Xem duoc khi:
    ///   - la admin, HOAC
    ///   - la thanh vien dang hoat dong (owner / labeler / reviewer), HOAC
    ///   - du an dang chay VA cong khai.
    /// TRU du an chu du an da "xoa" (an, kien truc 3.36): chu du an khong con thay — ca danh sach lan mo theo id
    /// (404). Labeler / reviewer cua du an van thay (lich su bai lam cua ho), admin thay het.
    ///
    /// TRU du an da CHAN nguoi goi (project_members.state = Blocked, kien truc 3.68): khong hien trong danh sach, mo theo
    /// id cung 404 — du an dang chay cong khai khong con "lo" cho nguoi bi chan.
    /// </summary>
    public sealed class ProjectAccessService
    {
        private readonly ProjectDbContext _db;

        public ProjectAccessService(ProjectDbContext db)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            _db = db;
        }

        /// <summary>
        /// Tap du an nguoi goi duoc thay: du an minh la thanh vien, va du an dang chay khong rieng
        /// tu (public + approval). EF dich thanh MOT cau SQL co EXISTS.
        /// </summary>
        public IQueryable<LabelingProject> XemDuoc(Caller caller)
        {
            if (caller == null)
            {
                throw new ArgumentNullException(nameof(caller));
            }

            if (caller.IsAdmin)
            {
                return _db.Projects;
            }

            Guid userId = caller.LayUserId();

            return _db.Projects.Where(p =>
                !(p.HiddenByOwnerAt != null && p.OwnerId == userId)
                && !_db.ProjectMembers.Any(m => m.ProjectId == p.Id && m.UserId == userId && m.State == MemberState.Blocked)
                && (_db.ProjectMembers.Any(m =>
                        m.ProjectId == p.Id && m.UserId == userId && m.State == MemberState.Active)
                    || (p.Status == ProjectStatus.Running && p.Visibility != ProjectVisibility.Private)));
        }

        /// <summary>Lay mot du an de XEM. Khong xem duoc thi 404 — khong tiet lo no ton tai.</summary>
        public async Task<LabelingProject> LayDeXemAsync(Guid projectId, Caller caller, CancellationToken ct)
        {
            LabelingProject? duAn = await XemDuoc(caller).FirstOrDefaultAsync(p => p.Id == projectId, ct);

            if (duAn == null)
            {
                throw new NotFoundException("Không tìm thấy dự án.");
            }

            return duAn;
        }

        /// <summary>
        /// Lay mot du an de SUA: phai la chu du an (hoac admin). Xem duoc ma
        /// khong phai chu thi 403; khong xem duoc thi 404 (qua LayDeXemAsync).
        /// </summary>
        public async Task<LabelingProject> LayDeQuanLyAsync(Guid projectId, Caller caller, CancellationToken ct)
        {
            LabelingProject duAn = await LayDeXemAsync(projectId, caller, ct);

            if (!LaChu(duAn, caller))
            {
                throw new ForbiddenException("Chỉ chủ dự án mới được thực hiện thao tác này.");
            }

            return duAn;
        }

        /// <summary>
        /// Lay mot du an cho thao tac CHI CHU DU AN (hoac admin) cua phan lam bai / nhan (/tasks, /annotations):
        /// khong phai chu thi 404, KHONG phai 403 — labeler trong du an cung khong biet tien do, bao loi, nhan cua
        /// nguoi khac co ton tai hay khong (giu dung hop dong cua task-svc / annotation-svc truoc khi gop).
        /// </summary>
        public async Task<LabelingProject> LayChoChuAsync(Guid projectId, Caller caller, CancellationToken ct)
        {
            LabelingProject? duAn = await XemDuoc(caller).FirstOrDefaultAsync(p => p.Id == projectId, ct);

            if (duAn == null || !LaChu(duAn, caller))
            {
                throw new NotFoundException("Không tìm thấy dự án.");
            }

            return duAn;
        }

        public static bool LaChu(LabelingProject duAn, Caller caller)
        {
            if (duAn == null)
            {
                throw new ArgumentNullException(nameof(duAn));
            }

            if (caller == null)
            {
                throw new ArgumentNullException(nameof(caller));
            }

            return caller.IsAdmin || (caller.UserId != null && duAn.OwnerId == caller.UserId.Value);
        }
    }
}
