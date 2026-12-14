using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Messaging;
using Crowd.BuildingBlocks.Persistence.Consumers;
using Crowd.Contracts.Gate;
using Crowd.Contracts.Identity;
using Crowd.Contracts.Link;
using Crowd.Contracts.Payment;
using Crowd.Contracts.Project;
using Crowd.Contracts.Quality;
using Crowd.Contracts.Tasking;
using Crowd.Ledger.Api.Services;
using Crowd.Ledger.Domain.Common;
using Crowd.Ledger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Ledger.Api.Consumers
{
    // Moi processor chi chuyen tiep sang MoneyFlowService — logic tien nam MOT cho.
    // Chay ben trong transaction cua IdempotencyGuard: lan chuyen tien, khoan thu va
    // event phat sinh commit CUNG processed_events (VD-D-02). Event phat sinh mang
    // causationId = eventId goc: tra loi duoc "vi sao labeler nay nhan tien".

    internal static class Nguon
    {
        public static Caller Tu<T>(EventEnvelope<T> e)
            where T : class, IEventPayload
        {
            return Caller.HeThong(e.CorrelationId, e.EventId);
        }
    }

    /// <summary>
    /// Kien truc 3.29 / 3.74: tien KHONG chi duoc vi trang thai ky quy / lenh rut khong khop — chi xay ra khi code loi /
    /// du lieu hong (luong binh thuong khong dan toi) → LOAI 2: quay lui, log Error, email doi ky thuat (ops.technical_alert),
    /// khong con trang cho admin. Ma con lai (vd chua_co_dieu_khoan = project.published chua toi) van nem tiep de thu
    /// lai (loai 3).
    /// </summary>
    internal static class ViecTien
    {
        public static async Task BocAsync(Func<Task> lam, Func<RuleViolationException, CaKyThuat?> chuyen)
        {
            try
            {
                await lam();
            }
            catch (RuleViolationException ex)
            {
                CaKyThuat? ca = chuyen(ex);
                if (ca == null)
                {
                    throw;
                }

                throw new CaKyThuatException(ca);
            }
        }

        /// <summary>Ly do khong tra duoc thuong bang loi thuong; null = khong phai ca can xu ly tay.</summary>
        public static string? LyDoKhongTraThuong(string code)
        {
            switch (code)
            {
                case "chua_ky_quy":
                    return "dự án không có tiền ký quỹ trong sổ";
                case "ky_quy_da_dong":
                    return "tiền ký quỹ của dự án đã được hoàn về người thuê";
                case "vuot_so_suat":
                    return "dự án đã trả đủ số suất thưởng";
                default:
                    return null;
            }
        }
    }

    public sealed class ProjectPublishRequestedProcessor : IEventProcessor<ProjectPublishRequested>
    {
        private readonly MoneyFlowService _flow;

        public ProjectPublishRequestedProcessor(MoneyFlowService flow)
        {
            if (flow == null)
            {
                throw new ArgumentNullException(nameof(flow));
            }

            _flow = flow;
        }

        public Task XuLyAsync(EventEnvelope<ProjectPublishRequested> envelope, CancellationToken ct)
        {
            if (envelope == null)
            {
                throw new ArgumentNullException(nameof(envelope));
            }

            return _flow.DatKyQuyAsync(envelope.Payload, Nguon.Tu(envelope), ct);
        }
    }

    public sealed class ProjectPublishedProcessor : IEventProcessor<ProjectPublished>
    {
        private readonly MoneyFlowService _flow;

        public ProjectPublishedProcessor(MoneyFlowService flow)
        {
            if (flow == null)
            {
                throw new ArgumentNullException(nameof(flow));
            }

            _flow = flow;
        }

        public Task XuLyAsync(EventEnvelope<ProjectPublished> envelope, CancellationToken ct)
        {
            if (envelope == null)
            {
                throw new ArgumentNullException(nameof(envelope));
            }

            return _flow.GhiDieuKhoanAsync(envelope.Payload, Nguon.Tu(envelope), ct);
        }
    }

    /// <summary>project.graded (quality-svc): tra thuong cho moi bai dat.</summary>
    public sealed class ProjectGradedProcessor : IEventProcessor<ProjectGraded>
    {
        private readonly MoneyFlowService _flow;

        public ProjectGradedProcessor(MoneyFlowService flow)
        {
            if (flow == null)
            {
                throw new ArgumentNullException(nameof(flow));
            }

            _flow = flow;
        }

        /// <summary>Tra thuong; that bai (loi nghiep vu hay ky thuat) thi dem crowd_payouts_total{result=error} roi nem tiep.</summary>
        private async Task DemLoiTraThuongAsync(ProjectGraded p, Caller nguon, CancellationToken ct)
        {
            try
            {
                await _flow.ChiThuongDuAnAsync(p, nguon, ct);
            }
            catch (Exception)
            {
                LedgerMetrics.GhiTraThuong(LedgerMetrics.KetQuaError, 1);
                throw;
            }
        }

        public Task XuLyAsync(EventEnvelope<ProjectGraded> envelope, CancellationToken ct)
        {
            if (envelope == null)
            {
                throw new ArgumentNullException(nameof(envelope));
            }

            ProjectGraded p = envelope.Payload;
            return ViecTien.BocAsync(
                () => DemLoiTraThuongAsync(p, Nguon.Tu(envelope), ct),
                ex =>
                {
                    string? lyDo = ViecTien.LyDoKhongTraThuong(ex.Code);
                    if (lyDo == null)
                    {
                        return null;
                    }

                    int soBai = p.Attempts.Count(a => a.Rewarded);
                    return new CaKyThuat
                    {
                        Loai = "thuong_khong_chi_duoc",
                        TieuDe = "Không trả được thưởng cho bài đạt",
                        MoTa = "Dự án đã chấm xong với " + soBai + " bài đạt được thưởng nhưng " + lyDo
                            + " (mã lỗi " + ex.Code + "), nên chưa bài nào được trả (đã quay lui, không ghi sổ dở). Đối chiếu sổ ký quỹ của dự án "
                            + "trong CSDL ledger (accounts / transfers), sửa dữ liệu rồi phát lại project.graded.",
                        ProjectId = p.ProjectId,
                        UserId = p.OwnerId,
                    };
                });
        }
    }

    public sealed class ProjectCancelledProcessor : IEventProcessor<ProjectCancelled>
    {
        private readonly MoneyFlowService _flow;

        public ProjectCancelledProcessor(MoneyFlowService flow)
        {
            if (flow == null)
            {
                throw new ArgumentNullException(nameof(flow));
            }

            _flow = flow;
        }

        public Task XuLyAsync(EventEnvelope<ProjectCancelled> envelope, CancellationToken ct)
        {
            if (envelope == null)
            {
                throw new ArgumentNullException(nameof(envelope));
            }

            // Chi huy duoc khi chua co bai nop nao (project-svc kiem) → khong con bai nao cho tra.
            return _flow.TraKyQuyAsync(envelope.Payload.ProjectId, true, 0, Nguon.Tu(envelope), ct);
        }
    }

    /// <summary>
    /// project.returned_to_draft: du an ve Nhap (admin tu choi / nguoi thue huy gui duyet / qua han cho duyet) → tra ky quy cua
    /// dung lan gui ve vi. Khac project.cancelled (dong han). Dung o moi thu tu toi so voi yeu cau ky quy (kien truc 3.71).
    /// </summary>
    public sealed class ProjectReturnedToDraftProcessor : IEventProcessor<ProjectReturnedToDraft>
    {
        private readonly MoneyFlowService _flow;

        public ProjectReturnedToDraftProcessor(MoneyFlowService flow)
        {
            if (flow == null)
            {
                throw new ArgumentNullException(nameof(flow));
            }

            _flow = flow;
        }

        public Task XuLyAsync(EventEnvelope<ProjectReturnedToDraft> envelope, CancellationToken ct)
        {
            if (envelope == null)
            {
                throw new ArgumentNullException(nameof(envelope));
            }

            return _flow.TraVeNhapAsync(envelope.Payload, Nguon.Tu(envelope), ct);
        }
    }

    public sealed class ProjectCompletedProcessor : IEventProcessor<ProjectCompleted>
    {
        private readonly MoneyFlowService _flow;

        public ProjectCompletedProcessor(MoneyFlowService flow)
        {
            if (flow == null)
            {
                throw new ArgumentNullException(nameof(flow));
            }

            _flow = flow;
        }

        public Task XuLyAsync(EventEnvelope<ProjectCompleted> envelope, CancellationToken ct)
        {
            if (envelope == null)
            {
                throw new ArgumentNullException(nameof(envelope));
            }

            return _flow.TraKyQuyAsync(envelope.Payload.ProjectId, false, envelope.Payload.PassedAttemptCount, Nguon.Tu(envelope), ct);
        }
    }

    public sealed class DepositConfirmedProcessor : IEventProcessor<DepositConfirmed>
    {
        private readonly MoneyFlowService _flow;

        public DepositConfirmedProcessor(MoneyFlowService flow)
        {
            if (flow == null)
            {
                throw new ArgumentNullException(nameof(flow));
            }

            _flow = flow;
        }

        public Task XuLyAsync(EventEnvelope<DepositConfirmed> envelope, CancellationToken ct)
        {
            if (envelope == null)
            {
                throw new ArgumentNullException(nameof(envelope));
            }

            return _flow.NapTienAsync(envelope.Payload, ct);
        }
    }

    public sealed class PayoutCompletedProcessor : IEventProcessor<PayoutCompleted>
    {
        private readonly MoneyFlowService _flow;

        public PayoutCompletedProcessor(MoneyFlowService flow)
        {
            if (flow == null)
            {
                throw new ArgumentNullException(nameof(flow));
            }

            _flow = flow;
        }

        public Task XuLyAsync(EventEnvelope<PayoutCompleted> envelope, CancellationToken ct)
        {
            if (envelope == null)
            {
                throw new ArgumentNullException(nameof(envelope));
            }

            PayoutCompleted p = envelope.Payload;
            return ViecTien.BocAsync(
                () => _flow.HoanTatRutAsync(p, ct),
                ex => ex.Code != "khong_co_lenh_rut" ? null : new CaKyThuat
                {
                    Loai = "doi_soat_rut_tien",
                    TieuDe = "Đã xác nhận chuyển tiền cho lệnh rút không có trong hệ thống",
                    MoTa = "Có xác nhận đã chuyển " + CaKyThuat.Tien(p.AmountVnd) + " (mã giao dịch "
                        + p.ProviderTxnId + ") cho lệnh rút " + p.WithdrawalId.ToString("D") + " mà ledger không tìm thấy. Đối chiếu sao kê ngân hàng và ví của người nhận, rồi tìm vì sao lệnh rút không có.",
                    UserId = p.LabelerId,
                    AmountVnd = p.AmountVnd,
                });
        }
    }

    public sealed class PayoutFailedProcessor : IEventProcessor<PayoutFailed>
    {
        private readonly MoneyFlowService _flow;

        public PayoutFailedProcessor(MoneyFlowService flow)
        {
            if (flow == null)
            {
                throw new ArgumentNullException(nameof(flow));
            }

            _flow = flow;
        }

        public Task XuLyAsync(EventEnvelope<PayoutFailed> envelope, CancellationToken ct)
        {
            if (envelope == null)
            {
                throw new ArgumentNullException(nameof(envelope));
            }

            PayoutFailed p = envelope.Payload;
            return ViecTien.BocAsync(
                () => _flow.ThatBaiRutAsync(p, ct),
                ex => ex.Code != "khong_co_lenh_rut" ? null : new CaKyThuat
                {
                    Loai = "doi_soat_rut_tien",
                    TieuDe = "Báo không chuyển được tiền cho lệnh rút không có trong hệ thống",
                    MoTa = "Có báo không chuyển được " + CaKyThuat.Tien(p.AmountVnd) + " (" + p.Reason
                        + ") cho lệnh rút " + p.WithdrawalId.ToString("D") + " mà ledger không tìm thấy. Đối chiếu sao kê ngân hàng và ví của người nhận, rồi tìm vì sao lệnh rút không có.",
                    UserId = p.LabelerId,
                    AmountVnd = p.AmountVnd,
                });
        }
    }

    /// <summary>click.validated (gate-svc): tra nguoi chia se link theo luot vuot hop le.</summary>
    public sealed class ClickValidatedProcessor : IEventProcessor<ClickValidated>
    {
        private readonly MoneyFlowService _flow;

        public ClickValidatedProcessor(MoneyFlowService flow)
        {
            if (flow == null)
            {
                throw new ArgumentNullException(nameof(flow));
            }

            _flow = flow;
        }

        public Task XuLyAsync(EventEnvelope<ClickValidated> envelope, CancellationToken ct)
        {
            if (envelope == null)
            {
                throw new ArgumentNullException(nameof(envelope));
            }

            ClickValidated p = envelope.Payload;
            return ViecTien.BocAsync(
                () => _flow.ChiTraCongLinkAsync(p, Nguon.Tu(envelope), ct),
                ex => ex.Code != "chua_ky_quy" ? null : new CaKyThuat
                {
                    Loai = "tien_cong_link_khong_chi_duoc",
                    TieuDe = "Không trả được tiền lượt vượt link",
                    MoTa = "Lượt vượt link " + p.ClickId.ToString("D") + " hợp lệ (người chia sẻ được " + CaKyThuat.Tien(p.SharerAmountVnd)
                        + ") thuộc dự án không có tiền ký quỹ trong sổ, nên chưa trả. Kiểm tra sổ ký quỹ của dự án; sửa xong thì phát lại click.validated (trả không bao giờ trùng).",
                    ProjectId = p.ProjectId,
                    UserId = p.SharerId,
                    AmountVnd = p.SharerAmountVnd,
                });
        }
    }
}
