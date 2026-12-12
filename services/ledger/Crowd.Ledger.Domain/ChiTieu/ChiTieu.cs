using System;
using System.Globalization;
using Crowd.Ledger.Domain.Accounts;
using Crowd.Ledger.Domain.Common;
using Crowd.Ledger.Domain.Transfers;

namespace Crowd.Ledger.Domain.ChiTieu
{
    /// <summary>
    /// MOT HANG cua bang tong hop chi tieu cua nguoi thue: (nguoi thue, ngay VN, du an) → cac khoan tien trong ngay do.
    /// Man "Thong ke chi tieu" doc bang nay (khoang ngay + chi muc (business_id, day)), KHONG quet so cai.
    ///
    /// Moi hang duoc cong DUNG MOT LAN, trong CUNG transaction voi lan ghi so cai sinh ra no (LedgerWriter.GhiAsync):
    /// ghi so da bo qua (cung loai + tham chieu) thi khong cong lai — giao dich lap khong cong hai lan.
    /// Hang khong gan du an (nap tien) dung ProjectId = Guid.Empty.
    /// </summary>
    public sealed class ChiTieuNgay
    {
        /// <summary>Ma du an cho khoan khong thuoc du an nao (nap tien).</summary>
        public static readonly Guid KhongDuAn = Guid.Empty;

        private ChiTieuNgay()
        {
        }

        public Guid BusinessId { get; private set; }

        /// <summary>Ngay theo gio Viet Nam (UTC+7) cua lan ghi so.</summary>
        public DateOnly Day { get; private set; }

        public Guid ProjectId { get; private set; }

        /// <summary>Tien nap vao vi (cong → vi kha dung).</summary>
        public long DepositedVnd { get; private set; }

        /// <summary>Tien dua vao ky quy du an (vi kha dung → ky quy), tinh theo moi lan gui duyet.</summary>
        public long ReservedVnd { get; private set; }

        /// <summary>Thuong da tra cho nguoi lam (bai dat).</summary>
        public long RewardPaidVnd { get; private set; }

        /// <summary>Da tra cong link (phan nguoi chia se nhan).</summary>
        public long GatePaidVnd { get; private set; }

        /// <summary>Phi nen tang nguoi thue tra: phan nen tang cua bai dat + phan nen tang cua luot cong link.</summary>
        public long PlatformFeeVnd { get; private set; }

        /// <summary>Tien hoan ve vi kha dung (du an ve Nhap, huy, hoan thanh con du ky quy).</summary>
        public long RefundedVnd { get; private set; }
    }

    /// <summary>Cac khoan phat sinh cua MOT lan ghi so doi voi mot (nguoi thue, du an) — cung dung de cong vao bang tong hop.</summary>
    public sealed class PhatSinhChiTieu
    {
        /// <summary>null = chua biet nguoi thue (lan ghi chi tu ky quy chi co ma du an): noi ghi so tra owner cua ky quy.</summary>
        public Guid? BusinessId { get; set; }

        public Guid ProjectId { get; set; }

        public long DepositedVnd { get; set; }

        public long ReservedVnd { get; set; }

        public long RewardPaidVnd { get; set; }

        public long GatePaidVnd { get; set; }

        public long PlatformFeeVnd { get; set; }

        public long RefundedVnd { get; set; }
    }

    /// <summary>
    /// Doc mot lan ghi so (Posting) thanh cac khoan chi tieu cua nguoi thue. Ham thuan — nguon duy nhat cua luat "khoan nao
    /// tinh vao cot nao", LedgerWriter goi truoc khi cong bang tong hop:
    ///   nap tien                       → DepositedVnd
    ///   ky quy (vi → ky quy du an)      → ReservedVnd
    ///   thuong bai dat (ky quy → nguoi lam)      → RewardPaidVnd;  phi di kem (ky quy → nen tang) → PlatformFeeVnd
    ///   cong link (ky quy → nguoi chia se)       → GatePaidVnd;    phan nen tang (ky quy → nen tang) → PlatformFeeVnd
    ///   hoan / tra ky quy (ky quy → vi)         → RefundedVnd
    /// Cac loai khac (rut tien, hoa hong gioi thieu — lay tu phi nen tang, khong lien quan nguoi thue) → null.
    /// </summary>
    public static class PhanTichChiTieu
    {
        public static PhatSinhChiTieu? Tu(Posting posting)
        {
            if (posting == null)
            {
                throw new ArgumentNullException(nameof(posting));
            }

            PhatSinhChiTieu ps = new PhatSinhChiTieu();
            bool coDuAn = false;

            foreach (Transfer t in posting.Transfers)
            {
                Guid nguoiThue;
                Guid duAn;

                switch (posting.Type)
                {
                    case TransferType.Deposit:
                        if (AccountCodes.TryDocNguoiThue(t.ToAccount, out nguoiThue))
                        {
                            ps.BusinessId = nguoiThue;
                            ps.ProjectId = ChiTieuNgay.KhongDuAn;
                            ps.DepositedVnd = checked(ps.DepositedVnd + t.Amount);
                            coDuAn = true;
                        }

                        break;

                    case TransferType.EscrowReserve:
                        if (AccountCodes.TryDocNguoiThue(t.FromAccount, out nguoiThue) && AccountCodes.TryDocKyQuyDuAn(t.ToAccount, out duAn))
                        {
                            ps.BusinessId = nguoiThue;
                            ps.ProjectId = duAn;
                            ps.ReservedVnd = checked(ps.ReservedVnd + t.Amount);
                            coDuAn = true;
                        }

                        break;

                    case TransferType.Refund:
                    case TransferType.EscrowRelease:
                        if (AccountCodes.TryDocKyQuyDuAn(t.FromAccount, out duAn) && AccountCodes.TryDocNguoiThue(t.ToAccount, out nguoiThue))
                        {
                            ps.BusinessId = nguoiThue;
                            ps.ProjectId = duAn;
                            ps.RefundedVnd = checked(ps.RefundedVnd + t.Amount);
                            coDuAn = true;
                        }

                        break;

                    case TransferType.RewardPayout:
                    case TransferType.GateClickPayout:
                        if (AccountCodes.TryDocKyQuyDuAn(t.FromAccount, out duAn))
                        {
                            ps.ProjectId = duAn;
                            coDuAn = true;
                            if (t.ToAccount == AccountCodes.PlatformFee)
                            {
                                ps.PlatformFeeVnd = checked(ps.PlatformFeeVnd + t.Amount);
                            }
                            else if (posting.Type == TransferType.RewardPayout)
                            {
                                ps.RewardPaidVnd = checked(ps.RewardPaidVnd + t.Amount);
                            }
                            else
                            {
                                ps.GatePaidVnd = checked(ps.GatePaidVnd + t.Amount);
                            }
                        }

                        break;

                    default:
                        break;
                }
            }

            return coDuAn ? ps : null;
        }

        /// <summary>Ngay theo gio Viet Nam (UTC+7) cua mot thoi diem — khoa "ngay" cua bang tong hop va moi khoang xem.</summary>
        public static DateOnly NgayVietNam(DateTimeOffset luc)
        {
            return DateOnly.FromDateTime(luc.ToOffset(TimeSpan.FromHours(7)).DateTime);
        }
    }

    /// <summary>Khoang ngay (gio Viet Nam, ca hai dau) cua man thong ke chi tieu va ban ke xuat file.</summary>
    public static class KhoangChiTieu
    {
        /// <summary>Ban ke xuat file: toi da bay nhieu thang mot lan.</summary>
        public const int SoThangToiDaKhiXuat = 12;

        /// <summary>
        /// Kiem from &lt;= to. toiDaThang &gt; 0 thi them: khoang khong qua bay nhieu thang lich (from = 01/10/2026 thi to toi da
        /// 30/09/2027). Sai → InvalidValueException (400).
        /// </summary>
        public static void Kiem(DateOnly from, DateOnly to, int toiDaThang)
        {
            if (from > to)
            {
                throw new InvalidValueException("khoang_ngay_khong_hop_le", "Từ ngày phải nhỏ hơn hoặc bằng đến ngày.");
            }

            if (toiDaThang > 0 && to > from.AddMonths(toiDaThang).AddDays(-1))
            {
                throw new InvalidValueException(
                    "khoang_qua_dai",
                    "Mỗi lần xuất chỉ được tối đa " + toiDaThang.ToString(CultureInfo.InvariantCulture) + " tháng. Hãy chọn khoảng ngắn hơn.");
            }
        }
    }
}
