using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Project.Domain.Attempts;
using Crowd.Project.Domain.Projects;
using Crowd.Project.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Project.Api.Services
{
    /// <summary>
    /// Huy cac bai DANG LAM ma khong nop — goi khi labeler roi / bi go khoi du an (cung transaction voi
    /// thao tac cua chu du an), tai khoan bi khoa (user.blocked), hoac du an bi huy. Bai DA NOP giu nguyen (van
    /// duoc cham, van duoc tra thuong neu dat).
    ///
    /// Rieng CHU DU AN CHAN labeler luc du an chua ket thuc: HuyDoChuChanAsync huy ca bai da nop (trang thai
    /// VoidedByOwner — kien truc 3.68).
    ///
    /// KHONG SaveChanges va KHONG mo transaction: noi goi lo.
    /// </summary>
    public sealed class BaiLamRevoker
    {
        private readonly ProjectDbContext _db;

        public BaiLamRevoker(ProjectDbContext db)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            _db = db;
        }

        /// <summary>
        /// Huy moi bai dang lam theo du an va/hoac labeler. Tra ve so bai da huy. Trong transaction thi khoa dong
        /// (FOR UPDATE); ngoai transaction (SaveChanges la mot transaction) thi xmin chan ghi de neu labeler nop
        /// dung luc do — ben den sau nhan 409, khong mat bai nop.
        /// </summary>
        public async Task<int> ThuHoiAsync(Guid? projectId, Guid? labelerId, DateTimeOffset luc, CancellationToken ct)
        {
            List<Attempt> dangLam = _db.Database.CurrentTransaction != null
                ? await LamBaiQueries.KhoaBaiDangLamAsync(_db, projectId, labelerId, ct)
                : await _db.Attempts
                    .Where(a => a.State == AttemptState.InProgress
                                && (projectId == null || a.ProjectId == projectId)
                                && (labelerId == null || a.LabelerId == labelerId))
                    .ToListAsync(ct);
            int n = 0;
            foreach (Attempt a in dangLam)
            {
                if (a.Huy(luc))
                {
                    n++;
                }
            }

            return n;
        }

        /// <summary>
        /// Chu du an chan labeler: huy bai cua nguoi do trong du an theo trang thai du an (HuyKhiChan). Goi SAU khi da khoa dot
        /// thu bai va doc LAI du an (MemberService.ChanAsync). Trong transaction thi khoa dong (FOR UPDATE); labeler nop dung
        /// luc do thi mot ben nhan 409. Du an da ket thuc / dang cham → khong doc, khong huy bai nao.
        /// </summary>
        public async Task<KetQuaHuyDoChan> HuyDoChuChanAsync(LabelingProject duAn, Guid labelerId, DateTimeOffset luc, CancellationToken ct)
        {
            if (duAn == null)
            {
                throw new ArgumentNullException(nameof(duAn));
            }

            if (!duAn.ChanThiHuyBaiDaNop())
            {
                return new KetQuaHuyDoChan(0, 0);
            }

            Guid projectId = duAn.Id;
            List<Attempt> bai = _db.Database.CurrentTransaction != null
                ? await LamBaiQueries.KhoaBaiConHieuLucCuaNguoiAsync(_db, projectId, labelerId, ct)
                : await _db.Attempts
                    .Where(a => a.ProjectId == projectId && a.LabelerId == labelerId
                                && (a.State == AttemptState.InProgress || a.State == AttemptState.Submitted))
                    .ToListAsync(ct);
            return HuyKhiChan(duAn, bai, luc);
        }

        /// <summary>
        /// Luat thuan cua HuyDoChuChanAsync, theo trang thai du an LUC CHAN: Dang chay / Tam dung → huy moi bai (dang lam + da
        /// nop); Hoan thanh / Da huy / Dang cham → khong huy bai nao. Tra so bai dang lam / da nop vua bi huy.
        /// </summary>
        public static KetQuaHuyDoChan HuyKhiChan(LabelingProject duAn, IEnumerable<Attempt> bai, DateTimeOffset luc)
        {
            if (duAn == null)
            {
                throw new ArgumentNullException(nameof(duAn));
            }

            if (bai == null)
            {
                throw new ArgumentNullException(nameof(bai));
            }

            if (!duAn.ChanThiHuyBaiDaNop())
            {
                return new KetQuaHuyDoChan(0, 0);
            }

            return HuyDoChuChan(bai, true, luc);
        }

        /// <summary>Dem bai dang lam / da nop vua bi huy (huyBaiDaNop = false: chi bai dang lam).</summary>
        public static KetQuaHuyDoChan HuyDoChuChan(IEnumerable<Attempt> bai, bool huyBaiDaNop, DateTimeOffset luc)
        {
            if (bai == null)
            {
                throw new ArgumentNullException(nameof(bai));
            }

            int dangLam = 0;
            int daNop = 0;
            foreach (Attempt a in bai)
            {
                bool truocDoDaNop = a.State == AttemptState.Submitted;
                if (!a.HuyDoChuChan(huyBaiDaNop, luc))
                {
                    continue;
                }

                if (truocDoDaNop)
                {
                    daNop++;
                }
                else
                {
                    dangLam++;
                }
            }

            return new KetQuaHuyDoChan(dangLam, daNop);
        }
    }

    /// <summary>So bai vua bi huy khi chu du an chan labeler.</summary>
    public sealed class KetQuaHuyDoChan
    {
        public KetQuaHuyDoChan(int dangLam, int daNop)
        {
            DangLam = dangLam;
            DaNop = daNop;
        }

        public int DangLam { get; }

        public int DaNop { get; }
    }
}
