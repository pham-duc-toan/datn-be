using System;
using System.Collections.Generic;
using Crowd.Ledger.Domain.Common;

namespace Crowd.Ledger.Domain.Transfers
{
    /// <summary>Loai su viec nghiep vu sinh ra dong tien. Luu dang chuoi (cot transfers.type).</summary>
    public enum TransferType
    {
        /// <summary>Nap tien: cong → doanh nghiep.</summary>
        Deposit,

        /// <summary>Publish: doanh nghiep → ky quy du an.</summary>
        EscrowReserve,

        /// <summary>Het treo: labeler treo → labeler kha dung.</summary>
        HoldRelease,

        /// <summary>Huy du an: ky quy con lai → doanh nghiep.</summary>
        Refund,

        /// <summary>Hoan thanh du an: ky quy con lai → doanh nghiep.</summary>
        EscrowRelease,

        /// <summary>Xin rut: labeler kha dung → dang chuyen + thue giu lai.</summary>
        WithdrawalRequest,

        /// <summary>Cong bao chuyen xong: dang chuyen → cong (tien roi he thong).</summary>
        WithdrawalComplete,

        /// <summary>Cong bao that bai / admin tu choi: chuyen NGUOC lai — tra labeler toan bo.</summary>
        WithdrawalReversal,

        /// <summary>Luot vuot link hop le: ky quy → sharer (treo) + nen tang.</summary>
        GateClickPayout,

        /// <summary>Hoa hong gioi thieu: phi nen tang → nguoi gioi thieu (treo).</summary>
        ReferralCommission,

        /// <summary>Link vi pham: doanh thu dang treo → platform:withheld.</summary>
        RevenueWithheld,

        /// <summary>Bai dat cua du an (docs 3.18): ky quy → labeler (thuong) + phi nen tang.</summary>
        RewardPayout,
    }

    /// <summary>
    /// MOT HANG cua bang transfers — don vi ghi chep duy nhat cua so cai.
    ///
    /// Moi hang la mot lan chuyen tien tu from_account sang to_account, so tien LUON DUONG.
    /// Ghi kep nam ngay trong hinh dang cua hang: tai khoan nguon mat bao nhieu thi tai khoan
    /// dich nhan dung bay nhieu, nen khong the co "but toan lech" — khong can kiem tong = 0.
    ///
    /// So du mot tai khoan = SUM(amount chuyen VAO) − SUM(amount chuyen RA). Cot accounts.balance
    /// la bo nho dem cua con so do, cap nhat trong cung transaction.
    ///
    /// CHI THEM, KHONG SUA, KHONG XOA (VD-M-04): database co trigger tu choi UPDATE / DELETE /
    /// TRUNCATE. Ghi sai thi ghi them mot lan chuyen NGUOC chieu.
    /// </summary>
    public sealed class Transfer
    {
        private Transfer()
        {
            Reference = string.Empty;
            FromAccount = string.Empty;
            ToAccount = string.Empty;
        }

        /// <summary>Database tu tang — thu tu ghi so.</summary>
        public long Id { get; private set; }

        public TransferType Type { get; private set; }

        /// <summary>Su viec goc, vd "attempt:0199...". Cac hang cua cung mot su viec chung (Type, Reference).</summary>
        public string Reference { get; private set; }

        public string FromAccount { get; private set; }

        public string ToAccount { get; private set; }

        public long Amount { get; private set; }

        public DateTimeOffset CreatedAt { get; private set; }

        internal static Transfer Tao(TransferType type, string reference, string from, string to, long amount, DateTimeOffset luc)
        {
            if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to))
            {
                throw new InvalidValueException("tai_khoan_rong", "Lần chuyển tiền thiếu tài khoản.");
            }

            if (string.Equals(from, to, StringComparison.Ordinal))
            {
                throw new InvalidValueException("cung_tai_khoan", "Không chuyển tiền từ một tài khoản sang chính nó.");
            }

            // So tien luon duong: CHIEU chuyen nam o from / to, khong nam o dau cua so tien.
            if (amount <= 0)
            {
                throw new InvalidValueException("so_tien_khong_hop_le", "Số tiền chuyển phải lớn hơn 0.");
            }

            Transfer t = new Transfer();
            t.Type = type;
            t.Reference = reference;
            t.FromAccount = from;
            t.ToAccount = to;
            t.Amount = amount;
            t.CreatedAt = luc;
            return t;
        }

        /// <summary>Mo ta tieng Viet cho lich su vi — sinh tu loai, khong luu lap trong DB.</summary>
        public static string MoTa(TransferType type)
        {
            switch (type)
            {
                case TransferType.Deposit:
                    return "Nạp tiền";
                case TransferType.EscrowReserve:
                    return "Ký quỹ dự án";
                case TransferType.HoldRelease:
                    return "Hết thời gian treo";
                case TransferType.Refund:
                    return "Hoàn ký quỹ dự án bị huỷ";
                case TransferType.EscrowRelease:
                    return "Trả ký quỹ còn dư khi hoàn thành";
                case TransferType.WithdrawalRequest:
                    return "Yêu cầu rút tiền";
                case TransferType.WithdrawalComplete:
                    return "Cổng đã chuyển khoản";
                case TransferType.WithdrawalReversal:
                    return "Hoàn lệnh rút không thành công";
                case TransferType.GateClickPayout:
                    return "Chi trả lượt vượt link";
                case TransferType.ReferralCommission:
                    return "Hoa hồng giới thiệu";
                case TransferType.RevenueWithheld:
                    return "Giữ doanh thu của link vi phạm";
                case TransferType.RewardPayout:
                    return "Thưởng bài đạt của dự án";
                default:
                    return type.ToString();
            }
        }
    }

    /// <summary>
    /// MOT su viec nghiep vu = mot hoac nhieu lan chuyen cung (Type, Reference). KHONG luu thanh
    /// bang rieng — chi la goi de LedgerWriter ghi tat ca trong mot lan (hoac khong ghi gi).
    ///
    /// Vd thuong mot bai dat: ky quy → labeler 100.000 va ky quy → platform:fee 30.000.
    /// (Type, Reference) da co trong so → ca goi bi bo qua (event giao lai, VD-M-02).
    /// </summary>
    public sealed class Posting
    {
        private readonly List<Transfer> _transfers;

        public Posting(TransferType type, string reference, DateTimeOffset luc)
        {
            if (string.IsNullOrWhiteSpace(reference))
            {
                throw new InvalidValueException("thieu_tham_chieu", "Lần ghi sổ phải có tham chiếu sự việc gốc.");
            }

            Type = type;
            Reference = reference;
            CreatedAt = luc;
            _transfers = new List<Transfer>();
        }

        public TransferType Type { get; private set; }

        public string Reference { get; private set; }

        public DateTimeOffset CreatedAt { get; private set; }

        public IReadOnlyList<Transfer> Transfers
        {
            get { return _transfers; }
        }

        /// <summary>
        /// Them mot lan chuyen. Mot goi khong duoc co hai lan chuyen cung (from, to) — database
        /// co UNIQUE (type, reference, from_account, to_account); can gop so tien truoc khi them.
        /// </summary>
        public Posting Chuyen(string from, string to, long amount)
        {
            foreach (Transfer t in _transfers)
            {
                if (t.FromAccount == from && t.ToAccount == to)
                {
                    throw new InvalidValueException("chuyen_trung", "Một lần ghi sổ có hai lần chuyển " + from + " → " + to + ".");
                }
            }

            _transfers.Add(Transfer.Tao(Type, Reference, from, to, amount, CreatedAt));
            return this;
        }

        /// <summary>
        /// Thay doi so du rong cua tung tai khoan (vao − ra), sap theo ma tai khoan. Tai khoan vua vao
        /// vua ra bang nhau thi thay doi 0 — van co trong danh sach (de duoc khoa va tao neu chua co).
        /// </summary>
        public SortedDictionary<string, long> ThayDoiSoDu()
        {
            SortedDictionary<string, long> kq = new SortedDictionary<string, long>(StringComparer.Ordinal);
            foreach (Transfer t in _transfers)
            {
                long cu;
                kq[t.FromAccount] = checked((kq.TryGetValue(t.FromAccount, out cu) ? cu : 0) - t.Amount);
                kq[t.ToAccount] = checked((kq.TryGetValue(t.ToAccount, out cu) ? cu : 0) + t.Amount);
            }

            return kq;
        }
    }
}
