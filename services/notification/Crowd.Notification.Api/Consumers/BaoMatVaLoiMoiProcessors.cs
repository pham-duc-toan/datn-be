using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Settings;
using Crowd.Contracts.Admin;
using Crowd.Contracts.Identity;
using Crowd.Contracts.Ledger;
using Crowd.Contracts.Project;
using Crowd.Contracts.Reco;
using Crowd.Notification.Api.Entities;
using Crowd.Notification.Api.Persistence;
using Crowd.Notification.Api.Services;

namespace Crowd.Notification.Api.Consumers
{
    // Bao mat tai khoan (2FA, xac minh danh tinh), loi moi vao du an, canh bao van hanh.
    // Processor KHONG SaveChanges.

    /// <summary>user.two_factor_changed → thong bao + email BAT BUOC (loai BaoMat).</summary>
    public sealed class TwoFactorChangedProcessor : ThongBaoProcessor<UserTwoFactorChanged>
    {
        public TwoFactorChangedProcessor(ThongBaoWriter writer, NotificationDbContext db)
            : base(writer, db)
        {
        }

        protected override Task XuLyPayloadAsync(UserTwoFactorChanged p, CancellationToken ct)
        {
            return Writer.GhiAsync(p.UserId, LoaiThongBao.BaoMat, NoiDungThongBao.HaiLopThayDoi(p.Enabled, p.Reason), ct);
        }
    }

    /// <summary>user.identity_verification_submitted → xac nhan da nhan ho so (nguoi nop).</summary>
    public sealed class IdentityVerificationSubmittedProcessor : ThongBaoProcessor<IdentityVerificationSubmitted>
    {
        public IdentityVerificationSubmittedProcessor(ThongBaoWriter writer, NotificationDbContext db)
            : base(writer, db)
        {
        }

        protected override Task XuLyPayloadAsync(IdentityVerificationSubmitted p, CancellationToken ct)
        {
            return Writer.GhiAsync(p.UserId, LoaiThongBao.XacMinhDanhTinh, NoiDungThongBao.XacMinhDanhTinhDaNop(), ct);
        }
    }

    public sealed class IdentityVerifiedProcessor : ThongBaoProcessor<UserIdentityVerified>
    {
        public IdentityVerifiedProcessor(ThongBaoWriter writer, NotificationDbContext db)
            : base(writer, db)
        {
        }

        protected override Task XuLyPayloadAsync(UserIdentityVerified p, CancellationToken ct)
        {
            return Writer.GhiAsync(p.UserId, LoaiThongBao.XacMinhDanhTinh, NoiDungThongBao.XacMinhDanhTinhDuyet(), ct);
        }
    }

    public sealed class IdentityRejectedProcessor : ThongBaoProcessor<UserIdentityRejected>
    {
        public IdentityRejectedProcessor(ThongBaoWriter writer, NotificationDbContext db)
            : base(writer, db)
        {
        }

        protected override Task XuLyPayloadAsync(UserIdentityRejected p, CancellationToken ct)
        {
            return Writer.GhiAsync(p.UserId, LoaiThongBao.XacMinhDanhTinh, NoiDungThongBao.XacMinhDanhTinhTuChoi(p.Reason), ct);
        }
    }

    /// <summary>
    /// project.invitation_created → nguoi da co tai khoan: thong bao (+ email theo tuy chon). Email chua co tai
    /// khoan: email giao dich kem link dang ky — dang ky dung email do thi project-svc tu gan loi moi
    /// (user.email_verified).
    /// </summary>
    public sealed class InvitationCreatedProcessor : ThongBaoProcessor<ProjectInvitationCreated>
    {
        private readonly ISettings _settings;

        public InvitationCreatedProcessor(ThongBaoWriter writer, NotificationDbContext db, ISettings settings)
            : base(writer, db)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            _settings = settings;
        }

        protected override Task XuLyPayloadAsync(ProjectInvitationCreated p, CancellationToken ct)
        {
            if (p.UserId.HasValue)
            {
                return Writer.GhiAsync(p.UserId.Value, LoaiThongBao.LoiMoi,
                    NoiDungThongBao.LoiMoiDuAn(p.ProjectId, p.ProjectName, p.RequiresConsent, p.ExpiresAt), ct);
            }

            string link = _settings.Chuoi(SettingKeys.IdentityFrontendUrl).TrimEnd('/')
                + "/dang-ky?email=" + Uri.EscapeDataString(p.Email) + "&invitation=" + p.InvitationId.ToString("D");
            // Nguoi chua co tai khoan: chua co ten dang ky → de trong ten nguoi nhan (truoc day lay ca dia chi email,
            // email > 100 ky tu thi tran cot display_name, thu khong di — Q10).
            return Writer.GhiEmailGiaoDichAsync(null, p.Email, string.Empty, NoiDungThongBao.EmailLoiMoiNguoiMoi(p.ProjectName, link, p.ExpiresAt), ct);
        }
    }

    /// <summary>
    /// ops.dlq_alert (admin-svc, kien truc 3.29 — loai 3: loi ky thuat, message vao DLQ) → email toi ops.alert_email
    /// (doi ky thuat). Trong = khong gui; admin van thay the "Tinh trang he thong".
    /// </summary>
    public sealed class OpsDlqAlertProcessor : ThongBaoProcessor<OpsDlqAlert>
    {
        private readonly ISettings _settings;

        public OpsDlqAlertProcessor(ThongBaoWriter writer, NotificationDbContext db, ISettings settings)
            : base(writer, db)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            _settings = settings;
        }

        protected override Task XuLyPayloadAsync(OpsDlqAlert p, CancellationToken ct)
        {
            string toi = _settings.Chuoi(SettingKeys.OpsAlertEmail).Trim();
            if (toi.Length == 0)
            {
                return Task.CompletedTask;
            }

            return Writer.GhiEmailGiaoDichAsync(null, toi, "Đội kỹ thuật", NoiDungThongBao.EmailCanhBaoDlq(p.Queue, p.Depth, p.Threshold), ct);
        }
    }

    /// <summary>ops.reconciliation_alert (ledger-svc / payment-svc, kien truc 3.48) → email toi ops.alert_email.</summary>
    public sealed class OpsReconciliationAlertProcessor : ThongBaoProcessor<OpsReconciliationAlert>
    {
        private readonly ISettings _settings;

        public OpsReconciliationAlertProcessor(ThongBaoWriter writer, NotificationDbContext db, ISettings settings)
            : base(writer, db)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            _settings = settings;
        }

        protected override Task XuLyPayloadAsync(OpsReconciliationAlert p, CancellationToken ct)
        {
            string toi = _settings.Chuoi(SettingKeys.OpsAlertEmail).Trim();
            if (toi.Length == 0)
            {
                return Task.CompletedTask;
            }

            return Writer.GhiEmailGiaoDichAsync(null, toi, "Đội kỹ thuật",
                NoiDungThongBao.EmailCanhBaoDoiSoat(p.Area, p.Day, p.Kind, p.Count, p.Summary), ct);
        }
    }

    /// <summary>
    /// ops.technical_alert (kien truc 3.74) → email toi ops.alert_email, MOT lan cho moi ca: id email = ma tat dinh tu CaseKey,
    /// nen event phat lai (restart, nhieu ban, quet lai) khong tao email thu hai. Trong ops.alert_email = khong gui (log Error o
    /// service phat hien van con).
    /// </summary>
    public sealed class OpsTechnicalAlertProcessor : ThongBaoProcessor<OpsTechnicalAlert>
    {
        private readonly ISettings _settings;

        public OpsTechnicalAlertProcessor(ThongBaoWriter writer, NotificationDbContext db, ISettings settings)
            : base(writer, db)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            _settings = settings;
        }

        /// <summary>Ma tat dinh (UUID v5 tu SHA-256) cua mot ca — cung CaseKey thi cung ma.</summary>
        public static Guid MaCa(string caseKey)
        {
            if (string.IsNullOrEmpty(caseKey))
            {
                throw new ArgumentException("Thieu khoa ca.", nameof(caseKey));
            }

            byte[] bam = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(caseKey));
            byte[] b = new byte[16];
            Array.Copy(bam, b, 16);
            b[6] = (byte)((b[6] & 0x0F) | 0x50);
            b[8] = (byte)((b[8] & 0x3F) | 0x80);
            return new Guid(b, bigEndian: true);
        }

        protected override async Task XuLyPayloadAsync(OpsTechnicalAlert p, CancellationToken ct)
        {
            string toi = _settings.Chuoi(SettingKeys.OpsAlertEmail).Trim();
            if (toi.Length == 0)
            {
                return;
            }

            await Writer.GhiEmailVanHanhMotLanAsync(MaCa(p.CaseKey), toi, "Đội kỹ thuật",
                NoiDungThongBao.EmailCanhBaoKyThuat(p.Source, p.Kind, p.Title, p.Description, p.CaseKey, p.ProjectId, p.UserId, p.AmountVnd), ct);
        }
    }

    /// <summary>
    /// withdrawal.payout_overdue (ledger-svc, C17) → MOT thong bao cho vai tro admin (dong phat chung, moi admin doc chung,
    /// con tro da doc theo tung nguoi — kien truc 3.55). Idempotent theo id lenh rut: id thong bao = id lenh, event den lai
    /// thi khong tao dong thu hai. Chi hien trong ung dung (khong email — email la cua doi ky thuat).
    /// </summary>
    public sealed class WithdrawalPayoutOverdueProcessor : ThongBaoProcessor<WithdrawalPayoutOverdue>
    {
        public WithdrawalPayoutOverdueProcessor(ThongBaoWriter writer, NotificationDbContext db)
            : base(writer, db)
        {
        }

        protected override Task XuLyPayloadAsync(WithdrawalPayoutOverdue p, CancellationToken ct)
        {
            return Writer.GhiPhatChungMotLanAsync(
                p.WithdrawalId, PhatChung.Admin, LoaiThongBao.HeThong,
                NoiDungThongBao.LenhRutQuaHanChuaChuyen(p.WithdrawalId, p.AmountVnd, p.ApprovedAt), ct);
        }
    }

    /// <summary>liked_project.deadline_soon (reco-svc, 3.40) → nhac labeler du an da thich sap het han.</summary>
    public sealed class LikedProjectDeadlineSoonProcessor : ThongBaoProcessor<LikedProjectDeadlineSoon>
    {
        public LikedProjectDeadlineSoonProcessor(ThongBaoWriter writer, NotificationDbContext db)
            : base(writer, db)
        {
        }

        protected override Task XuLyPayloadAsync(LikedProjectDeadlineSoon p, CancellationToken ct)
        {
            return Writer.GhiAsync(p.UserId, LoaiThongBao.DuAnDaThich, NoiDungThongBao.DuAnDaThichSapHetHan(p.ProjectId, p.ProjectName, p.Deadline), ct);
        }
    }
}
