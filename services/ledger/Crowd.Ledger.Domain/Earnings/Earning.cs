using System;
using Crowd.Ledger.Domain.Common;

namespace Crowd.Ledger.Domain.Earnings
{
    /// <summary>Khoan thu sinh ra tu dau.</summary>
    public enum EarningKind
    {
        /// <summary>Luot vuot link hop le (sharer). SourceId = ClickId (che do batched: khoa rieng cua (sharer, link) trong lo).</summary>
        GateClick,

        /// <summary>Hoa hong gioi thieu (FS-08). SourceId = ClickId goc.</summary>
        Referral,

        /// <summary>Thuong cho MOT bai dat cua du an (docs 3.18). SourceId = id bai lam.</summary>
        ProjectReward,
    }

    /// <summary>
    /// Mot khoan thu cua nguoi lam / nguoi chia se link (kien truc 3.52). Tien VAO THANG so du kha dung cung luc
    /// ghi dong nay — khong con treo, khong co trang thai. Bang chi them, dung de:
    ///   - chong tra trung: moi su viec sinh DUNG MOT khoan thu (UNIQUE source_id + kind, VD-M-02);
    ///   - dem so bai cua du an da duoc tra thuong (so suat, VD-M-03);
    ///   - tong da kiem qua cong link (dieu kien hoa hong gioi thieu, VD-L-05);
    ///   - thong ke thu nhap theo ngay / du an (FL-11).
    /// So tien that nam o so cai (transfers); dong nay chi la chi muc nghiep vu cua lan chuyen do.
    /// </summary>
    public sealed class Earning
    {
        private Earning()
        {
        }

        public Guid Id { get; private set; }

        public Guid SourceId { get; private set; }

        public EarningKind Kind { get; private set; }

        /// <summary>Link sinh ra khoan thu (GateClick, Referral).</summary>
        public Guid? LinkId { get; private set; }

        public Guid LabelerId { get; private set; }

        public Guid ProjectId { get; private set; }

        public long AmountVnd { get; private set; }

        public DateTimeOffset EarnedAt { get; private set; }

        /// <summary>Thuong mot bai dat.</summary>
        public static Earning ChoBaiDat(Guid attemptId, Guid projectId, Guid labelerId, long amount, DateTimeOffset luc)
        {
            Earning e = TaoCoBan(attemptId, projectId, labelerId, amount, luc);
            e.Kind = EarningKind.ProjectReward;
            return e;
        }

        /// <summary>Doanh thu cong link cua sharer, hoac hoa hong gioi thieu.</summary>
        public static Earning ChoCongLink(EarningKind kind, Guid nguon, Guid projectId, Guid linkId, Guid userId, long amount, DateTimeOffset luc)
        {
            if (kind != EarningKind.GateClick && kind != EarningKind.Referral)
            {
                throw new ArgumentOutOfRangeException(nameof(kind), "Cong link chi co GateClick / Referral.");
            }

            Earning e = TaoCoBan(nguon, projectId, userId, amount, luc);
            e.Kind = kind;
            e.LinkId = linkId;
            return e;
        }

        private static Earning TaoCoBan(Guid nguon, Guid projectId, Guid userId, long amount, DateTimeOffset luc)
        {
            if (amount <= 0)
            {
                throw new InvalidValueException("so_tien_khong_hop_le", "Khoản thu phải lớn hơn 0.");
            }

            Earning e = new Earning();
            e.Id = Guid.CreateVersion7();
            e.SourceId = nguon;
            e.LabelerId = userId;
            e.ProjectId = projectId;
            e.AmountVnd = amount;
            e.EarnedAt = luc;
            return e;
        }
    }
}
