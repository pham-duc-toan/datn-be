using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using Crowd.BuildingBlocks.Auth.Jwt;
using Crowd.BuildingBlocks.Auth.Internal;
using Crowd.Contracts.Grpc.Project;
using Crowd.BuildingBlocks.KafkaEvents;
using Crowd.BuildingBlocks.Persistence.Consumers;
using Crowd.BuildingBlocks.Observability;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Crowd.BuildingBlocks.Persistence.ReadAccess;
using Crowd.BuildingBlocks.Persistence.Locks;
using Crowd.Contracts.Gate;
using Crowd.Contracts.Identity;
using Crowd.Contracts.Link;
using Crowd.Contracts.Payment;
using Crowd.Contracts.Project;
using Crowd.Contracts.Quality;
using Crowd.Contracts.Tasking;
using Crowd.Ledger.Api.Consumers;
using Crowd.Ledger.Api.Exceptions;
using Crowd.Ledger.Api.Seeding;
using Crowd.Ledger.Api.Helpers;
using Crowd.Ledger.Api.Services;
using Crowd.Ledger.Api.Workers;
using Crowd.Ledger.Infrastructure.ClickHouse;
using Crowd.Ledger.Infrastructure.Persistence;
using Crowd.Seeding;
using Crowd.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Quan sat (giam sat 1a): so lieu Prometheus, trace OpenTelemetry, log JSON co trace_id. Dong /metrics + /health/* o MapCrowdOps duoi.
builder.AddCrowdObservability("ledger-svc");
ConfigurationManager cfg = builder.Configuration;

string chuoiKetNoi = cfg.GetConnectionString("LedgerDb")
    ?? throw new InvalidOperationException("Thieu ConnectionStrings:LedgerDb trong appsettings.");

builder.Services.AddDbContext<LedgerDbContext>(options =>
{
    options.UseNpgsql(chuoiKetNoi);
});

// ---- Outbox + consumer. Ten queue giu nguyen mai mai. ----
// Setting dong (admin-svc quan ly): GOI TRUOC AddOutbox de nap xong truoc moi worker.
builder.Services.AddCrowdSettings(cfg, "ledger-svc");
builder.Services.AddOutbox<LedgerDbContext>(cfg);
// Giam sat 1a: crowd_reconciliation_mismatch_days{kind=ledger} (doc ket qua job doi soat theo chu ky, khong tinh lai luc scrape).
LedgerMetrics.ThemGaugeDoiSoat(builder.Services);
builder.Services.AddEventConsumer<LedgerDbContext, ProjectPublishRequested, ProjectPublishRequestedProcessor>(cfg, "ledger-svc.project-publish-requested");
builder.Services.AddEventConsumer<LedgerDbContext, ProjectPublished, ProjectPublishedProcessor>(cfg, "ledger-svc.project-published");
// Du an lam trung tam (docs 3.18): tra thuong theo BAI DAT, sau khi du an cham xong (project.graded).
builder.Services.AddEventConsumer<LedgerDbContext, ProjectGraded, ProjectGradedProcessor>(cfg, "ledger-svc.project-graded");
builder.Services.AddEventConsumer<LedgerDbContext, ProjectCancelled, ProjectCancelledProcessor>(cfg, "ledger-svc.project-cancelled");
// Du an ve Nhap (tu choi / huy gui duyet / qua han): tra ky quy cua dung lan gui. KHONG dung project.cancelled (dong han).
builder.Services.AddEventConsumer<LedgerDbContext, ProjectReturnedToDraft, ProjectReturnedToDraftProcessor>(cfg, "ledger-svc.project-returned-to-draft");
builder.Services.AddEventConsumer<LedgerDbContext, ProjectCompleted, ProjectCompletedProcessor>(cfg, "ledger-svc.project-completed");
builder.Services.AddEventConsumer<LedgerDbContext, DepositConfirmed, DepositConfirmedProcessor>(cfg, "ledger-svc.deposit-confirmed");
builder.Services.AddEventConsumer<LedgerDbContext, PayoutCompleted, PayoutCompletedProcessor>(cfg, "ledger-svc.payout-completed");
builder.Services.AddEventConsumer<LedgerDbContext, PayoutFailed, PayoutFailedProcessor>(cfg, "ledger-svc.payout-failed");
// Xac thuc email (FC-01): chua xac thuc thi chua rut tien duoc.

// Cong link (P2): tra nguoi chia se, hoa hong gioi thieu, giu doanh thu link vi pham.
// click.validated di bang Kafka (kien truc 3.75), khong con qua RabbitMQ: topic gate.click-validated, khoa phan vung = nguoi chia se.
// Cung ten handler "ledger-svc.click-validated" nen dau vet processed_events lien mach; ghi so cai xong moi commit offset.
builder.Services.AddKafkaEventConsumer<LedgerDbContext, ClickValidated, ClickValidatedProcessor>(
    cfg, GateKafka.TopicClickValidated, GateKafka.NhomLedgerClick);

// Quan he gioi thieu: doc thang view v_referrals cua link bang role ledger_reader (kien truc 3.32).
string docLink = cfg.GetConnectionString("LinkRead")
    ?? throw new InvalidOperationException("Thieu ConnectionStrings:LinkRead (role ledger_reader doc view cua link-svc).");
builder.Services.AddSingleton(new NguonGioiThieu(docLink));

// ---- Nghiep vu ----
builder.Services.AddScoped<LedgerWriter>();
builder.Services.AddScoped<LedgerEventPublisher>();
builder.Services.AddScoped<MoneyFlowService>();
builder.Services.AddScoped<WalletService>();
builder.Services.AddScoped<WithdrawalApprovalService>();
builder.Services.AddScoped<ThongKeService>();

// Ban ke chi tieu (C30): hoi identity ho ten nguoi thue luc xuat (API noi bo).
builder.Services.AddCrowdInternalApi(cfg);
builder.Services.AddHttpClient<IdentityClient>();

// Ten du an tren man thong ke chi tieu / ban ke: hoi project-svc qua gRPC LedgerData (3.24) — khong chep vao escrow.
InternalApiOptions noiBo = new InternalApiOptions();
cfg.GetSection(InternalApiOptions.Section).Bind(noiBo);
if (string.IsNullOrWhiteSpace(noiBo.Key) || string.IsNullOrWhiteSpace(noiBo.ProjectGrpcUrl))
{
    throw new InvalidOperationException("Thieu InternalApi:Key / InternalApi:ProjectGrpcUrl trong appsettings.");
}

builder.Services.AddGrpcClient<LedgerData.LedgerDataClient>(o =>
{
    o.Address = new Uri(noiBo.ProjectGrpcUrl);
});

// Phuc vu gRPC (cong 9105, HTTP/2 — Kestrel:Endpoints:Grpc): so lieu tien cho trang tong quan admin (kien truc 3.56).
builder.Services.AddSingleton<InternalKeyInterceptor>();
builder.Services.AddGrpc(options =>
{
    options.Interceptors.Add<InternalKeyInterceptor>();
});
builder.Services.AddScoped<TenDuAnClient>();
// Thong ke chi tieu cua nguoi thue (C30): doc bang tong hop business_spending_daily; xuat ban ke khi bam (khong worker, khong luu).
builder.Services.AddScoped<ChiTieuService>();
builder.Services.AddHostedService<GateBatchWorker>();
// Doi soat bang job (kien truc 3.48): ban sao lich su tren ClickHouse (database "ledger" tren ch-gate), khep ngay,
// doi chieu toan bo dinh ky, quet tien treo. Trang admin chi doc ket qua. ClickHouse chet thi chi job dung lai.
string khoDoiSoat = cfg["Ledger:ClickHouse"]
    ?? throw new InvalidOperationException("Thieu Ledger:ClickHouse (kho doi soat) trong appsettings.");
builder.Services.AddSingleton(new SoCaiClickStore(khoDoiSoat));
builder.Services.AddSingleton(sp => new DoiSoatSoCaiService(
    chuoiKetNoi,
    sp.GetRequiredService<SoCaiClickStore>(),
    sp.GetRequiredService<Crowd.BuildingBlocks.Settings.ISettings>(),
    sp.GetRequiredService<TimeProvider>(),
    sp.GetRequiredService<IServiceScopeFactory>(),
    sp.GetRequiredService<ILogger<DoiSoatSoCaiService>>()));
builder.Services.AddSingleton<DoiSoatTrigger>();
builder.Services.AddHostedService<ChepSoCaiWorker>();
builder.Services.AddHostedService<DoiSoatSoCaiWorker>();
builder.Services.AddScoped<ReconciliationService>();
builder.Services.AddScoped<LedgerSeeder>();

// ---- HTTP ----
builder.Services.AddCrowdJwtAuthentication(cfg);
builder.Services
    .AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    });
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

WebApplication app = builder.Build();

using (IServiceScope scope = app.Services.CreateScope())
{
    LedgerDbContext db = scope.ServiceProvider.GetRequiredService<LedgerDbContext>();

    // Nhieu ban len cung luc (K8s >= 2 ban, cuon chieu): migration + role doc cheo + seed chay NOI TIEP duoi mot khoa tu van
    // tren DB cua service (kiem-nhieu-ban 5.5) — khong "already exists" / "tuple concurrently updated" / "duplicate key" lam pod chet;
    // ban den sau cho ban truoc xong roi thay du lieu da co (seed phai idempotent).
    await KhoaKhoiDong.ChayAsync(db, app.Logger, async () =>
    {
        await db.Database.MigrateAsync();

        // Role chi doc view cho service khac (gate_reader — kien truc 3.32): bat dang nhap + mat khau tu cau hinh.
        await ReaderRoles.DamBaoDangNhapAsync(
            db, app.Configuration, app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ReadAccess"), CancellationToken.None);

        // Du lieu mau (chi Development + Seed:Enabled), truoc khi worker/consumer chay.
        if (SeedSwitch.DuocChay(app.Environment, app.Configuration))
        {
            LedgerSeeder seeder = scope.ServiceProvider.GetRequiredService<LedgerSeeder>();
            await seeder.ChayAsync(CancellationToken.None);
        }
    }, CancellationToken.None);
}

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapCrowdOps();
app.MapGrpcService<Crowd.Ledger.Api.Grpc.StatsSourceService>();

await app.RunAsync();
