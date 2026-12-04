using System;
using System.Collections.Generic;
using Crowd.Ledger.Domain.Accounts;
using Crowd.Ledger.Domain.Common;

namespace Crowd.Ledger.Domain.Transfers
{
    /// <summary>
    /// MOI dong tien cua he thong, viet thanh cac lan chuyen "tu tai khoan nay sang tai khoan kia" —
    /// docs 3.3 dich sang code. Ham thuan, khong database: test duoc tung dong tien bang tay.
    ///
    /// Moi ham tra ve mot Posting: cac lan chuyen cua CUNG mot su viec, so tien luon duong.
    /// </summary>
    public static class Postings
    {
        /// <summary>Nap tien (FB-03): cong → doanh nghiep kha dung.</summary>
        public static Posting NapTien(Guid intentId, Guid businessId, long amount, string provider, DateTimeOffset luc)
        {
            BatBuocDuong(amount);
            return new Posting(TransferType.Deposit, "deposit:" + intentId, luc)
                .Chuyen(AccountCodes.Gateway(provider), AccountCodes.BusinessAvailable(businessId), amount);
        }

        /// <summary>Publish (saga buoc 2): doanh nghiep kha dung → ky quy du an.</summary>
        public static Posting DatKyQuy(Guid projectId, Guid businessId, long amount, DateTimeOffset luc)
        {
            BatBuocDuong(amount);
            return new Posting(TransferType.EscrowReserve, "escrow:" + projectId, luc)
                .Chuyen(AccountCodes.BusinessAvailable(businessId), AccountCodes.ProjectEscrow(projectId), amount);
        }

        /// <summary>
        /// Bai dat cua du an (docs 3.18): ky quy → labeler TREO (thuong), ky quy → nen tang (phi).
        /// Phi = 0 thi khong co lan chuyen phi. Moi bai MOT posting (tham chieu attempt:{id}).
        /// </summary>
        public static Posting ChiThuongBaiDat(Guid attemptId, Guid projectId, Guid labelerId, long reward, long fee, DateTimeOffset luc)
        {
            BatBuocDuong(reward);
            if (fee < 0)
            {
                throw new InvalidValueException("phi_am", "Phí không được âm.");
            }

            string kyQuy = AccountCodes.ProjectEscrow(projectId);
            Posting p = new Posting(TransferType.RewardPayout, "attempt:" + attemptId, luc)
                .Chuyen(kyQuy, AccountCodes.LabelerPending(labelerId), reward);

            if (fee > 0)
            {
                p.Chuyen(kyQuy, AccountCodes.PlatformFee, fee);
            }

            return p;
        }

        /// <summary>
        /// Luot vuot link hop le (dac ta 2.4): ky quy → sharer TREO, ky quy → nen tang. Sharer dung
        /// chung vi voi labeler (mot tai khoan, mot vi).
        /// </summary>
        public static Posting ChiTraCongLink(Guid clickId, Guid projectId, Guid sharerId, long sharerAmount, long platformAmount, DateTimeOffset luc)
        {
            BatBuocDuong(sharerAmount);
            if (platformAmount < 0)
            {
                throw new InvalidValueException("phi_am", "Phần nền tảng không được âm.");
            }

            string kyQuy = AccountCodes.ProjectEscrow(projectId);
            Posting p = new Posting(TransferType.GateClickPayout, "click:" + clickId, luc)
                .Chuyen(kyQuy, AccountCodes.LabelerPending(sharerId), sharerAmount);

            if (platformAmount > 0)
            {
                p.Chuyen(kyQuy, AccountCodes.PlatformFee, platformAmount);
            }

            return p;
        }

        /// <summary>
        /// Chi theo LO (VD-M-08): MOT posting cho moi luot cong link cua mot du an trong lo — ky quy →
        /// moi sharer (da cong don), ky quy → nen tang (tong phan nen tang). n sharer = n + 1 hang.
        /// </summary>
        public static Posting ChiTraCongLinkLo(
            Guid batchId, Guid projectId, IReadOnlyDictionary<Guid, long> sharer, long platformAmount, DateTimeOffset luc)
        {
            if (sharer == null || sharer.Count == 0)
            {
                throw new InvalidValueException("lo_rong", "Lô chi trả rỗng.");
            }

            string kyQuy = AccountCodes.ProjectEscrow(projectId);
            Posting p = new Posting(TransferType.GateClickPayout, "clickbatch:" + batchId + ":" + projectId, luc);
            foreach (KeyValuePair<Guid, long> s in sharer)
            {
                BatBuocDuong(s.Value);
                p.Chuyen(kyQuy, AccountCodes.LabelerPending(s.Key), s.Value);
            }

            if (platformAmount > 0)
            {
                p.Chuyen(kyQuy, AccountCodes.PlatformFee, platformAmount);
            }

            return p;
        }

        /// <summary>Hoa hong gioi thieu (FS-08): lay tu phi nen tang, khong tru vao thu nhap nguoi duoc moi.</summary>
        public static Posting HoaHongGioiThieu(Guid clickId, Guid referrerId, long amount, DateTimeOffset luc)
        {
            BatBuocDuong(amount);
            return new Posting(TransferType.ReferralCommission, "referral:" + clickId, luc)
                .Chuyen(AccountCodes.PlatformFee, AccountCodes.LabelerPending(referrerId), amount);
        }

        /// <summary>Link vi pham: khoan dang treo cua sharer → platform:withheld (cho xu ly).</summary>
        public static Posting GiuDoanhThu(Guid holdId, Guid userId, long amount, DateTimeOffset luc)
        {
            BatBuocDuong(amount);
            return new Posting(TransferType.RevenueWithheld, "withhold:" + holdId, luc)
                .Chuyen(AccountCodes.LabelerPending(userId), AccountCodes.PlatformWithheld, amount);
        }

        /// <summary>Het thoi gian treo: labeler treo → labeler kha dung.</summary>
        public static Posting GiaiPhongTreo(Guid holdId, Guid labelerId, long amount, DateTimeOffset luc)
        {
            BatBuocDuong(amount);
            return new Posting(TransferType.HoldRelease, "hold:" + holdId, luc)
                .Chuyen(AccountCodes.LabelerPending(labelerId), AccountCodes.LabelerAvailable(labelerId), amount);
        }

        /// <summary>Huy hoac hoan thanh: toan bo so du ky quy con lai → doanh nghiep.</summary>
        public static Posting TraKyQuy(Guid projectId, Guid businessId, long amount, bool laHuy, DateTimeOffset luc)
        {
            BatBuocDuong(amount);
            return new Posting(
                    laHuy ? TransferType.Refund : TransferType.EscrowRelease,
                    (laHuy ? "refund:" : "release:") + projectId,
                    luc)
                .Chuyen(AccountCodes.ProjectEscrow(projectId), AccountCodes.BusinessAvailable(businessId), amount);
        }

        /// <summary>
        /// Xin rut (FL-11): labeler kha dung → dang chuyen (thuc nhan), labeler kha dung → thue giu
        /// lai (VD-M-11). Tien CHUA roi he thong — cho cong xac nhan.
        /// </summary>
        public static Posting YeuCauRut(Guid withdrawalId, Guid labelerId, long amount, long tax, DateTimeOffset luc)
        {
            BatBuocDuong(amount);
            long net = checked(amount - tax);
            string viLabeler = AccountCodes.LabelerAvailable(labelerId);

            Posting p = new Posting(TransferType.WithdrawalRequest, "withdrawal:" + withdrawalId, luc)
                .Chuyen(viLabeler, AccountCodes.PayoutInFlight, net);

            if (tax > 0)
            {
                p.Chuyen(viLabeler, AccountCodes.PlatformTaxWithheld, tax);
            }

            return p;
        }

        /// <summary>Cong xac nhan chuyen xong: dang chuyen → cong. Tien da ROI he thong.</summary>
        public static Posting HoanTatRut(Guid withdrawalId, long net, string provider, DateTimeOffset luc)
        {
            BatBuocDuong(net);
            return new Posting(TransferType.WithdrawalComplete, "withdrawal:" + withdrawalId, luc)
                .Chuyen(AccountCodes.PayoutInFlight, AccountCodes.Gateway(provider), net);
        }

        /// <summary>
        /// Cong that bai hoac admin tu choi: chuyen NGUOC cua YeuCauRut — tra labeler TOAN BO, ke ca
        /// thue da giu (khong chuyen thi khong phat sinh thu nhap chiu thue).
        /// </summary>
        public static Posting DaoRut(Guid withdrawalId, Guid labelerId, long net, long tax, DateTimeOffset luc)
        {
            BatBuocDuong(net);
            string viLabeler = AccountCodes.LabelerAvailable(labelerId);

            Posting p = new Posting(TransferType.WithdrawalReversal, "withdrawal:" + withdrawalId, luc)
                .Chuyen(AccountCodes.PayoutInFlight, viLabeler, net);

            if (tax > 0)
            {
                p.Chuyen(AccountCodes.PlatformTaxWithheld, viLabeler, tax);
            }

            return p;
        }

        /// <summary>
        /// VD-M-05, tang BIEN: so tien NGUOI DUNG xin (nap, rut) luon duong. Khong kiem o day thi
        /// "rut −100.000d" bien thanh nap.
        /// </summary>
        private static void BatBuocDuong(long amount)
        {
            if (amount <= 0)
            {
                throw new InvalidValueException("so_tien_khong_hop_le", "Số tiền phải lớn hơn 0.");
            }
        }
    }
}
