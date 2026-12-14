using System;
using System.Threading;
using Crowd.BuildingBlocks.Auth.Jwt;
using Crowd.BuildingBlocks.Persistence.Consumers;
using Crowd.BuildingBlocks.Observability;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Crowd.BuildingBlocks.Persistence.Locks;
using Crowd.Contracts.Admin;
using Crowd.Contracts.Quality;
using Crowd.Contracts.Tasking;
using Crowd.Contracts.Identity;
using Crowd.Contracts.Ledger;
using Crowd.Contracts.Payment;
using Crowd.Contracts.Project;
using Crowd.Contracts.Reco;
using Crowd.Notification.Api.Consumers;
using Crowd.Notification.Api.Exceptions;
using Crowd.Notification.Api.Persistence;
using Crowd.Notification.Api.Services;
using Crowd.Notification.Api.Workers;
using Crowd.Seeding;
using Crowd.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Crowd.BuildingBlocks.RequestLog;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

// notification-svc (FC-06): nghe event → thong bao trong ung dung + email (SMTP, dev: Mailpit).
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Quan sat (giam sat 1a): so lieu Prometheus, trace OpenTelemetry, log JSON co trace_id. Dong /metrics + /health/* o MapCrowdOps duoi.
builder.AddCrowdObservability("notification-svc");
ConfigurationManager cfg = builder.Configuration;

string chuoiKetNoi = cfg.GetConnectionString("NotificationDb")
    ?? throw new InvalidOperationException("Thieu ConnectionStrings:NotificationDb trong appsettings.");

builder.Services.AddDbContext<NotificationDbContext>(options =>
{
    options.UseNpgsql(chuoiKetNoi);
});

// Setting dong (admin-svc quan ly): GOI TRUOC AddOutbox de nap xong truoc moi worker.
builder.Services.AddCrowdSettings(cfg, "notification-svc");
builder.Services.AddOutbox<NotificationDbContext>(cfg);

// ---- Ban sao (khong tao thong bao) ----

// ---- Tai khoan ----
builder.Services.AddEventConsumer<NotificationDbContext, UserBlocked, UserBlockedProcessor>(cfg, "notification-svc.user-blocked");
builder.Services.AddEventConsumer<NotificationDbContext, UserUnblocked, UserUnblockedProcessor>(cfg, "notification-svc.user-unblocked");

// ---- Nguoi thue: tien, du an ----
builder.Services.AddEventConsumer<NotificationDbContext, DepositConfirmed, DepositConfirmedProcessor>(cfg, "notification-svc.deposit-confirmed");
builder.Services.AddEventConsumer<NotificationDbContext, ProjectPublished, ProjectPublishedProcessor>(cfg, "notification-svc.project-published");
builder.Services.AddEventConsumer<NotificationDbContext, EscrowRejected, EscrowRejectedProcessor>(cfg, "notification-svc.escrow-rejected");
builder.Services.AddEventConsumer<NotificationDbContext, ProjectCancelled, ProjectCancelledProcessor>(cfg, "notification-svc.project-cancelled");
// Du an ve Nhap (admin tu choi / qua han cho duyet): bao nguoi thue. Khong dung project.cancelled (dong han).
builder.Services.AddEventConsumer<NotificationDbContext, ProjectReturnedToDraft, ProjectReturnedToDraftProcessor>(cfg, "notification-svc.project-returned-to-draft");
builder.Services.AddEventConsumer<NotificationDbContext, EscrowReleased, EscrowReleasedProcessor>(cfg, "notification-svc.escrow-released");
builder.Services.AddEventConsumer<NotificationDbContext, RefundIssued, RefundIssuedProcessor>(cfg, "notification-svc.refund-issued");

// ---- Labeler: nhan, tien ----
builder.Services.AddEventConsumer<NotificationDbContext, ProjectGraded, ProjectGradedProcessor>(cfg, "notification-svc.project-graded");
builder.Services.AddEventConsumer<NotificationDbContext, LikedProjectDeadlineSoon, LikedProjectDeadlineSoonProcessor>(cfg, "notification-svc.liked-project-deadline-soon");
builder.Services.AddEventConsumer<NotificationDbContext, FundsEarned, FundsEarnedProcessor>(cfg, "notification-svc.funds-earned");
builder.Services.AddEventConsumer<NotificationDbContext, ReputationPenalized, ReputationPenalizedProcessor>(cfg, "notification-svc.reputation-penalized");
builder.Services.AddEventConsumer<NotificationDbContext, PayoutCompleted, PayoutCompletedProcessor>(cfg, "notification-svc.payout-completed");
builder.Services.AddEventConsumer<NotificationDbContext, PayoutFailed, PayoutFailedProcessor>(cfg, "notification-svc.payout-failed");
builder.Services.AddEventConsumer<NotificationDbContext, WithdrawalRejected, WithdrawalRejectedProcessor>(cfg, "notification-svc.withdrawal-rejected");
// Email giao dich, tranh chap, cap do / huy hieu, thong bao toan he thong.
builder.Services.AddEventConsumer<NotificationDbContext, EmailVerificationRequested, EmailVerificationRequestedProcessor>(cfg, "notification-svc.email-verification-requested");
builder.Services.AddEventConsumer<NotificationDbContext, PasswordResetRequested, PasswordResetRequestedProcessor>(cfg, "notification-svc.password-reset-requested");
builder.Services.AddEventConsumer<NotificationDbContext, LevelChanged, LevelChangedProcessor>(cfg, "notification-svc.level-changed");
builder.Services.AddEventConsumer<NotificationDbContext, BadgeAwarded, BadgeAwardedProcessor>(cfg, "notification-svc.badge-awarded");
builder.Services.AddEventConsumer<NotificationDbContext, SystemAnnouncement, SystemAnnouncementProcessor>(cfg, "notification-svc.system-announcement");
// Thanh vien du an: duoc moi, don xin tham gia.
builder.Services.AddEventConsumer<NotificationDbContext, MemberAdded, MemberAddedProcessor>(cfg, "notification-svc.member-added");
builder.Services.AddEventConsumer<NotificationDbContext, JoinRequestSubmitted, JoinRequestSubmittedProcessor>(cfg, "notification-svc.join-request-submitted");
builder.Services.AddEventConsumer<NotificationDbContext, JoinRequestDecided, JoinRequestDecidedProcessor>(cfg, "notification-svc.join-request-decided");
builder.Services.AddEventConsumer<NotificationDbContext, MemberBlocked, MemberBlockedProcessor>(cfg, "notification-svc.member-blocked");
// Bao mat tai khoan, xac minh danh tinh, loi moi du an, canh bao van hanh.
builder.Services.AddEventConsumer<NotificationDbContext, UserTwoFactorChanged, TwoFactorChangedProcessor>(cfg, "notification-svc.two-factor-changed");
builder.Services.AddEventConsumer<NotificationDbContext, IdentityVerificationSubmitted, IdentityVerificationSubmittedProcessor>(cfg, "notification-svc.identity-verification-submitted");
builder.Services.AddEventConsumer<NotificationDbContext, UserIdentityVerified, IdentityVerifiedProcessor>(cfg, "notification-svc.identity-verified");
builder.Services.AddEventConsumer<NotificationDbContext, UserIdentityRejected, IdentityRejectedProcessor>(cfg, "notification-svc.identity-rejected");
builder.Services.AddEventConsumer<NotificationDbContext, ProjectInvitationCreated, InvitationCreatedProcessor>(cfg, "notification-svc.invitation-created");
builder.Services.AddEventConsumer<NotificationDbContext, OwnerBlocklistChanged, OwnerBlocklistChangedProcessor>(cfg, "notification-svc.owner-blocklist-changed");
builder.Services.AddEventConsumer<NotificationDbContext, OpsDlqAlert, OpsDlqAlertProcessor>(cfg, "notification-svc.ops-dlq-alert");
builder.Services.AddEventConsumer<NotificationDbContext, OpsReconciliationAlert, OpsReconciliationAlertProcessor>(cfg, "notification-svc.ops-reconciliation-alert");
builder.Services.AddEventConsumer<NotificationDbContext, OpsTechnicalAlert, OpsTechnicalAlertProcessor>(cfg, "notification-svc.ops-technical-alert");
// Lenh rut da duyet qua lau chua chuyen (C17): mot thong bao cho vai tro admin.
builder.Services.AddEventConsumer<NotificationDbContext, WithdrawalPayoutOverdue, WithdrawalPayoutOverdueProcessor>(cfg, "notification-svc.withdrawal-payout-overdue");

// ---- Gui email ----
builder.Services.Configure<SmtpOptions>(cfg.GetSection(SmtpOptions.SectionName));
// Lich su request (kien truc 3.56): moi thu gui qua SMTP → ban ghi chieu "ra" (nguyen noi dung) vao Kafka.
builder.Services.AddRequestLog(builder.Configuration);
builder.Services.AddSingleton<IGuiEmail, SmtpGuiEmail>();
builder.Services.AddHostedService<EmailWorker>();

// Realtime (WebSocket + LISTEN/NOTIFY), han giu thong bao. Ve WebSocket ky HMAC, khong luu (3.55):
// thieu / sai khoa Realtime:TicketKey → dung khoi dong.
builder.Services.AddSingleton(VeRealtime.TuCauHinh(cfg));
builder.Services.AddSingleton<RealtimeHub>();
builder.Services.AddHostedService<RealtimeListener>();
builder.Services.AddHostedService<RetentionWorker>();

builder.Services.AddScoped<ThongBaoWriter>();
builder.Services.AddScoped<ThongBaoService>();
// Dia chi lien lac: doc thang view v_contacts cua identity bang role notification_reader (kien truc 3.32).
string docIdentity = cfg.GetConnectionString("IdentityRead")
    ?? throw new InvalidOperationException("Thieu ConnectionStrings:IdentityRead (role notification_reader doc view cua identity-svc).");
builder.Services.AddSingleton(new NguonLienHe(docIdentity));

builder.Services.AddCrowdJwtAuthentication(cfg);
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

WebApplication app = builder.Build();

using (IServiceScope scope = app.Services.CreateScope())
{
    NotificationDbContext db = scope.ServiceProvider.GetRequiredService<NotificationDbContext>();

    // Nhieu ban len cung luc (K8s >= 2 ban, cuon chieu): migration + role doc cheo + seed chay NOI TIEP duoi mot khoa tu van
    // tren DB cua service (kiem-nhieu-ban 5.5) — khong "already exists" / "tuple concurrently updated" / "duplicate key" lam pod chet;
    // ban den sau cho ban truoc xong roi thay du lieu da co (seed phai idempotent).
    await KhoaKhoiDong.ChayAsync(db, app.Logger, async () =>
    {
        await db.Database.MigrateAsync();
    }, CancellationToken.None);
}

app.UseExceptionHandler();
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(30) });
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapCrowdOps();

await app.RunAsync();
