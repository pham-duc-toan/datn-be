using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Contracts.Project;
using Crowd.Notification.Api.Persistence;
using Crowd.Notification.Api.Services;

namespace Crowd.Notification.Api.Consumers
{
    /// <summary>
    /// member.blocked (project) → bao labeler "Ban da bi chu du an chan khoi du an …; bai da nop khong duoc tinh" (kien truc
    /// 3.68). Chi khi chu du an chan RIENG trong du an (via = project): chan lan theo danh sach chan cua nguoi thue
    /// (via = owner_list) di theo event OwnerBlocklistChanged (mot thong bao gop), khong bao tung du an. Ban tin cu khong co via → khong bao.
    /// Giao lai cung event khong tao thong bao thu hai (bang processed_events cua bo nhan event chan truoc khi toi day).
    /// </summary>
    public sealed class MemberBlockedProcessor : ThongBaoProcessor<MemberBlocked>
    {
        public MemberBlockedProcessor(ThongBaoWriter writer, NotificationDbContext db)
            : base(writer, db)
        {
        }

        protected override Task XuLyPayloadAsync(MemberBlocked p, CancellationToken ct)
        {
            if (p == null)
            {
                throw new ArgumentNullException(nameof(p));
            }

            if (!CanBao(p))
            {
                return Task.CompletedTask;
            }

            return Writer.GhiAsync(p.UserId, LoaiThongBao.ThanhVien, NoiDungThongBao.BiChanKhoiDuAn(p.ProjectName, p.VoidedSubmittedCount), ct);
        }

        /// <summary>Co bao labeler khong: chi lan chu du an chan rieng trong du an.</summary>
        public static bool CanBao(MemberBlocked p)
        {
            if (p == null)
            {
                throw new ArgumentNullException(nameof(p));
            }

            return string.Equals(p.Via, MemberBlockedVia.Project, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// owner_blocklist.changed (blocked) → MOT thong bao gop cho labeler bi nguoi thue dua vao danh sach chan (kien truc 3.74):
    /// "ban khong con vao duoc N du an cua ho; bai da nop o du an chua ket thuc khong duoc tinh". Chi khi vua chan va co it nhat
    /// mot du an bi chan (projectCount &gt; 0); bo chan va ban tin cu (khong co projectCount) khong bao. Moi lan chan phat dung
    /// mot event, giao lai khong tao thong bao thu hai (processed_events cua bo nhan event).
    /// </summary>
    public sealed class OwnerBlocklistChangedProcessor : ThongBaoProcessor<OwnerBlocklistChanged>
    {
        public OwnerBlocklistChangedProcessor(ThongBaoWriter writer, NotificationDbContext db)
            : base(writer, db)
        {
        }

        protected override Task XuLyPayloadAsync(OwnerBlocklistChanged p, CancellationToken ct)
        {
            if (p == null)
            {
                throw new ArgumentNullException(nameof(p));
            }

            if (!CanBao(p))
            {
                return Task.CompletedTask;
            }

            return Writer.GhiAsync(p.LabelerId, LoaiThongBao.ThanhVien, NoiDungThongBao.BiNguoiThueChan(p.ProjectCount!.Value, p.VoidedSubmittedCount), ct);
        }

        /// <summary>Co bao labeler khong: vua chan va chan duoc it nhat mot du an.</summary>
        public static bool CanBao(OwnerBlocklistChanged p)
        {
            if (p == null)
            {
                throw new ArgumentNullException(nameof(p));
            }

            return p.Blocked && p.ProjectCount.HasValue && p.ProjectCount.Value > 0;
        }
    }
}
