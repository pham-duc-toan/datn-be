using System;
using Crowd.Ledger.Domain.Common;

namespace Crowd.Ledger.Domain.Withdrawals
{
    public enum WithdrawalState
    {
        /// <summary>Da duyet, da gui payment-svc — cho admin chuyen khoan cho nguoi nhan.</summary>
        Requested,
        Completed,

        /// <summary>Khong chuyen duoc (admin bao, kem ly do) — da chuyen nguoc, tien ve lai labeler.</summary>
        Failed,

        /// <summary>
        /// Cho admin duyet. Tien DA giu (tru kha dung, nam o "dang chuyen") nen
        /// labeler khong rut trung duoc, nhung CHUA gui payment-svc.
        /// </summary>
        PendingApproval,

        /// <summary>Admin tu choi — da chuyen nguoc, tien ve lai labeler.</summary>
        Rejected,
    }

    /// <summary>Luat rut tien DANG HIEU LUC — tang Api doc tu setting ledger.withdraw_*.</summary>
    public sealed class QuyDinhRut
    {
        /// <summary>ledger.withdraw_min_vnd — tranh phi chuyen khoan an het tien nho.</summary>
        public required long ToiThieuVnd { get; init; }
    }

    /// <summary>Mot lenh rut tien cua labeler (FL-11).</summary>
    public sealed class Withdrawal
    {
        /// <summary>Do rong cot idempotency_key.</summary>
        public const int DoDaiKhoaToiDa = 100;

        /// <summary>Do rong cot failure_reason (ly do that bai / tu choi).</summary>
        public const int DoDaiLyDoToiDa = 500;

        private Withdrawal()
        {
            IdempotencyKey = string.Empty;
            BankAccount = string.Empty;
        }

        public Guid Id { get; private set; }

        public Guid LabelerId { get; private set; }

        /// <summary>
        /// So tien tru khoi so du = so tien admin chuyen cho nguoi nhan (chua khau tru thue — thue de o huong phat trien,
        /// kien truc 3.50).
        /// </summary>
        public long AmountVnd { get; private set; }

        public string BankAccount { get; private set; }

        /// <summary>
        /// Header Idempotency-Key cua client. UNIQUE (labeler, key): bam "rut" hai
        /// lan vi mang cham chi tao MOT lenh (docs 3.3).
        /// </summary>
        public string IdempotencyKey { get; private set; }

        public WithdrawalState State { get; private set; }

        public DateTimeOffset CreatedAt { get; private set; }

        public DateTimeOffset? CompletedAt { get; private set; }

        public string? FailureReason { get; private set; }

        /// <summary>Admin duyet / tu choi. null khi he thong tu duyet (setting ledger.withdraw_auto_approve).</summary>
        public Guid? ReviewedBy { get; private set; }

        public DateTimeOffset? ReviewedAt { get; private set; }

        /// <summary>
        /// Luc ledger phat withdrawal.payout_overdue (lenh da duyet qua lau chua chuyen — kien truc 3.66, C17). Co gia tri = da
        /// bao admin mot lan, quet lai khong bao lan hai. null = chua bao.
        /// </summary>
        public DateTimeOffset? PayoutOverdueNotifiedAt { get; private set; }

        /// <summary>Luc lenh duoc duyet (he thong tu duyet cung tinh la luc duyet); lenh cu chua ghi luc duyet thi lay luc tao.</summary>
        public DateTimeOffset DuyetLuc
        {
            get { return ReviewedAt ?? CreatedAt; }
        }

        /// <summary>
        /// Da duyet (tien o "dang chuyen"), qua <paramref name="nguong"/> ke tu luc duyet ma chua co ket qua, va chua bao admin.
        /// </summary>
        public bool CanBaoQuaHanChi(DateTimeOffset bayGio, TimeSpan nguong)
        {
            return State == WithdrawalState.Requested
                   && !PayoutOverdueNotifiedAt.HasValue
                   && DuyetLuc + nguong <= bayGio;
        }

        /// <summary>
        /// Danh dau da bao admin lenh nay qua han chua chuyen. Tra true neu LAN NAY moi danh dau (service phat event);
        /// false neu chua toi han, lenh da chot hoac da bao roi — nen moi lenh chi phat mot event.
        /// </summary>
        public bool DanhDauDaBaoQuaHanChi(DateTimeOffset bayGio, TimeSpan nguong)
        {
            if (!CanBaoQuaHanChi(bayGio, nguong))
            {
                return false;
            }

            PayoutOverdueNotifiedAt = bayGio;
            return true;
        }

        /// <summary>Lenh moi o trang thai CHO DUYET. Service goi Duyet ngay neu duoc tu duyet.</summary>
        public static Withdrawal Tao(
            Guid labelerId, long amount, string bankAccount, string idempotencyKey, QuyDinhRut quyDinh, DateTimeOffset luc)
        {
            if (quyDinh == null)
            {
                throw new ArgumentNullException(nameof(quyDinh));
            }

            long toiThieuVnd = quyDinh.ToiThieuVnd;
            if (amount <= 0)
            {
                throw new InvalidValueException("so_tien_khong_hop_le", "Số tiền rút phải lớn hơn 0.");
            }

            if (amount < toiThieuVnd)
            {
                throw new InvalidValueException("duoi_muc_toi_thieu", "Số tiền rút tối thiểu là " + toiThieuVnd + "đ.");
            }

            string tk = bankAccount == null ? string.Empty : bankAccount.Trim();
            if (tk.Length == 0 || tk.Length > 100)
            {
                throw new InvalidValueException("thieu_tai_khoan", "Cần số tài khoản ngân hàng nhận tiền.");
            }

            if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > DoDaiKhoaToiDa)
            {
                throw new InvalidValueException("thieu_idempotency_key", "Cần header Idempotency-Key (1–100 ký tự).");
            }

            Withdrawal w = new Withdrawal();
            w.Id = Guid.CreateVersion7();
            w.LabelerId = labelerId;
            w.AmountVnd = amount;
            w.BankAccount = tk;
            w.IdempotencyKey = idempotencyKey;
            w.State = WithdrawalState.PendingApproval;
            w.CreatedAt = luc;
            return w;
        }

        /// <summary>Duyet lenh: chuyen sang Requested (service phat payout.requested). nguoiDuyet null = he thong tu duyet.</summary>
        public void Duyet(Guid? nguoiDuyet, DateTimeOffset luc)
        {
            ChiKhiChoDuyet();
            State = WithdrawalState.Requested;
            ReviewedBy = nguoiDuyet;
            ReviewedAt = luc;
        }

        /// <summary>Admin tu choi: service ghi lan chuyen nguoc, tien ve lai labeler.</summary>
        public void TuChoi(Guid nguoiDuyet, string lyDo, DateTimeOffset luc)
        {
            ChiKhiChoDuyet();
            string ly = lyDo == null ? string.Empty : lyDo.Trim();
            if (ly.Length == 0 || ly.Length > DoDaiLyDoToiDa)
            {
                throw new InvalidValueException("thieu_ly_do", "Từ chối lệnh rút phải ghi lý do (1–" + DoDaiLyDoToiDa + " ký tự).");
            }

            State = WithdrawalState.Rejected;
            ReviewedBy = nguoiDuyet;
            ReviewedAt = luc;
            CompletedAt = luc;
            FailureReason = ly;
        }

        private void ChiKhiChoDuyet()
        {
            if (State != WithdrawalState.PendingApproval)
            {
                throw new RuleViolationException("lenh_rut_khong_cho_duyet", "Lệnh rút không ở trạng thái chờ duyệt (" + State + ").");
            }
        }

        public void HoanTat(DateTimeOffset luc)
        {
            ChiKhiDangCho();
            State = WithdrawalState.Completed;
            CompletedAt = luc;
        }

        public void ThatBai(string lyDo, DateTimeOffset luc)
        {
            ChiKhiDangCho();
            State = WithdrawalState.Failed;
            CompletedAt = luc;
            FailureReason = lyDo;
        }

        private void ChiKhiDangCho()
        {
            if (State != WithdrawalState.Requested)
            {
                throw new RuleViolationException("lenh_rut_da_chot", "Lệnh rút đã chốt (" + State + ").");
            }
        }
    }
}
