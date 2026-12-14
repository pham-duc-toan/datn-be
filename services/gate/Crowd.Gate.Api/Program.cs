using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Auth.Internal;
using Crowd.BuildingBlocks.Auth.Jwt;
using Crowd.BuildingBlocks.KafkaEvents;
using Crowd.BuildingBlocks.Observability;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Crowd.BuildingBlocks.Persistence.Locks;
using Crowd.BuildingBlocks.Security;
using Crowd.BuildingBlocks.Storage;
using Crowd.Gate.Api.Helpers;
using Crowd.Gate.Api.Services;
using Crowd.Gate.Api.Workers;
using Crowd.Gate.Infrastructure.ClickHouse;
using Crowd.Gate.Infrastructure.Persistence;
using Crowd.Gate.Infrastructure.Redis;
using Crowd.Gate.Infrastructure.Source;
using Crowd.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Crowd.BuildingBlocks.RequestLog;
using StackExchange.Redis;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Quan sat (giam sat 1a): so lieu Prometheus, trace OpenTelemetry, log JSON co trace_id. Dong /metrics + /health/* o MapCrowdOps duoi.
builder.AddCrowdObservability("gate-svc");
ConfigurationManager cfg = builder.Configuration;

string chuoiKetNoi = cfg.GetConnectionString("GateDb")
    ?? throw new InvalidOperationException("Thieu ConnectionStrings:GateDb trong appsettings.");

GateOptions gate = new GateOptions();
cfg.GetSection(GateOptions.SectionName).Bind(gate);
if (string.IsNullOrWhiteSpace(gate.Redis) || string.IsNullOrWhiteSpace(gate.ClickHouse))
{
    throw new InvalidOperationException("Thieu Gate:Redis / Gate:ClickHouse trong appsettings.");
}

builder.Services.AddDbContext<GateDbContext>(options =>
{
    options.UseNpgsql(chuoiKetNoi);
});

// Setting dong (admin-svc quan ly): GOI TRUOC AddOutbox de nap xong truoc moi worker.
builder.Services.AddCrowdSettings(cfg, "gate-svc");
// Postgres cua gate chi con outbox cho ops.technical_alert (kien truc 3.75); gate.solved / click.validated gui THANG Kafka.
builder.Services.AddOutbox<GateDbContext>(cfg);
builder.Services.AddKafkaEvents(cfg);
builder.Services.AddSingleton<GateKafkaPublisher>();

builder.Services.Configure<GateOptions>(cfg.GetSection(GateOptions.SectionName));

// ---- Du lieu cong link: doc THANG view v_gate_* cua chu du lieu (kien truc 3.32) — khong ban sao, khong gRPC ----
// Role gate_reader chi SELECT duoc cac view do. Nap vao bo nho luc khoi dong (CatalogWarmup) va dinh ky.
string docProject = cfg.GetConnectionString("ProjectRead")
    ?? throw new InvalidOperationException("Thieu ConnectionStrings:ProjectRead (role gate_reader doc view cua project-svc).");
string docLedger = cfg.GetConnectionString("LedgerRead")
    ?? throw new InvalidOperationException("Thieu ConnectionStrings:LedgerRead (role gate_reader doc view cua ledger-svc).");
string docLink = cfg.GetConnectionString("LinkRead")
    ?? throw new InvalidOperationException("Thieu ConnectionStrings:LinkRead (role gate_reader doc view cua link-svc).");
builder.Services.AddSingleton(new NguonCongLink(docProject, docLedger, docLink));

// /internal/catalog (doi ky thuat, e2e) dung khoa noi bo.
builder.Services.AddCrowdInternalApi(cfg);

builder.Services.Configure<PrivacyOptions>(cfg.GetSection(PrivacyOptions.SectionName));

// ---- Duong nong: Redis rieng cua gate + ClickHouse cho thong ke ----
ConfigurationOptions redisCfg = ConfigurationOptions.Parse(gate.Redis);
redisCfg.AbortOnConnectFail = false;
builder.Services.AddSingleton<IConnectionMultiplexer>(ConnectionMultiplexer.Connect(redisCfg));
builder.Services.AddSingleton<RedisGateStore>();
builder.Services.AddSingleton<IKhoGate>(sp => sp.GetRequiredService<RedisGateStore>());
builder.Services.AddSingleton(new ClickStore(gate.ClickHouse));

// ---- Anh cua cau hoi: link xem co han tu MinIO ----
builder.Services.Configure<ObjectStorageOptions>(cfg.GetSection(ObjectStorageOptions.SectionName));
builder.Services.AddSingleton<IObjectStorage, S3ObjectStorage>();
// Link xem mau qua media-svc (FP-02/03/04).
builder.Services.AddMediaLinks(cfg);

builder.Services.AddSingleton<GateCatalog>();
builder.Services.AddSingleton<ICatalogCong>(sp => sp.GetRequiredService<GateCatalog>());
builder.Services.AddSingleton<GateTokenService>();
// Lich su request (kien truc 3.56): loi goi toi ben thu ba → ban ghi day du (header, body) vao Kafka.
builder.Services.AddRequestLog(builder.Configuration);
builder.Services.AddHttpClient<TurnstileVerifier>(c =>
{
    c.Timeout = TimeSpan.FromSeconds(5);
}).AddRequestLogHandler("gate");
builder.Services.AddScoped<GateService>();
builder.Services.AddScoped<GateEventPublisher>();
// Warm-up: hosted service chay truoc khi Kestrel mo cong — nap xong bo nho moi nhan request (xem them chot 503 duoi).
builder.Services.AddHostedService<CatalogWarmup>();
builder.Services.AddHostedService<CatalogRefreshWorker>();

// /health/ready (giam sat 1a): bo nho cong link da nap xong (warm-up) va chua cu qua gate.catalog_max_age (3.54) — khong thi 503,
// load balancer khong gui khach toi. Cung Redis cua gate (duong nong). DB va Kafka / RabbitMQ do AddOutbox / AddKafkaEvents them.
builder.Services.AddCrowdReadyCheck("warm_up", (sp, ct) =>
{
    GateCatalog catalog = sp.GetRequiredService<GateCatalog>();
    if (!catalog.DaNap)
    {
        return Task.FromResult<string?>("warming_up");
    }

    if (catalog.QuaCu(sp.GetRequiredService<TimeProvider>().GetUtcNow()))
    {
        return Task.FromResult<string?>("stale");
    }

    return Task.FromResult<string?>(null);
}, true, TimeSpan.Zero);
builder.Services.AddCrowdReadyCheck("redis", async (sp, ct) =>
{
    await sp.GetRequiredService<IConnectionMultiplexer>().GetDatabase().PingAsync();
    return null;
});
// Relay stream gate:events (kien truc 3.54, 3.75): HAI nhom doc doc lap — nhan + tien (gui Kafka) khong bi thong ke (ClickHouse) keo theo.
builder.Services.AddHostedService<OutboxRelayWorker>();
builder.Services.AddHostedService<ThongKeRelayWorker>();
builder.Services.AddHostedService<DonStreamWorker>();

// Token dang nhap la TUY CHON o trang vuot link: co thi dung de bat chu link tu vuot.
builder.Services.AddCrowdJwtAuthentication(cfg);
builder.Services
    .AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    });
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

// IP that cua khach nam o X-Forwarded-For do gateway ghi. Tin proxy loopback (mac dinh) va
// cac mang trong ForwardedHeaders:TrustedNetworks (docker compose: mang noi bo).
builder.Services.Configure<ForwardedHeadersOptions>(o => ProxyTinCay.CauHinh(o, builder.Configuration));

WebApplication app = builder.Build();

if (string.IsNullOrWhiteSpace(app.Services.GetRequiredService<IOptions<PrivacyOptions>>().Value.IpSalt))
{
    throw new InvalidOperationException("Thieu Privacy:IpSalt — muoi bam IP (phai trung voi link-svc).");
}

// Kiem khoa ky token ngay luc khoi dong (thieu thi chet som, khong doi toi request dau).
app.Services.GetRequiredService<GateTokenService>();

// Turnstile (kien truc 3.53): bat ma thieu khoa thi chet som; con dung khoa TEST cua Cloudflare (luon dat) thi canh bao —
// dung cho dev / E2E, len that phai dien TURNSTILE_SITE_KEY / TURNSTILE_SECRET_KEY.
TurnstileOptions turnstile = app.Services.GetRequiredService<IOptions<GateOptions>>().Value.Turnstile;
if (turnstile.Enabled && (string.IsNullOrWhiteSpace(turnstile.SiteKey) || string.IsNullOrWhiteSpace(turnstile.SecretKey)))
{
    throw new InvalidOperationException("Gate:Turnstile:Enabled = true nhung thieu SiteKey / SecretKey.");
}

if (turnstile.Enabled && turnstile.LaKhoaTest)
{
    app.Logger.LogWarning("Turnstile dang dung khoa TEST cua Cloudflare (moi token deu dat) — chi danh cho dev / E2E");
}

using (IServiceScope scope = app.Services.CreateScope())
{
    GateDbContext db = scope.ServiceProvider.GetRequiredService<GateDbContext>();

    // Nhieu ban len cung luc (K8s >= 2 ban, cuon chieu): migration + role doc cheo + seed chay NOI TIEP duoi mot khoa tu van
    // tren DB cua service (kiem-nhieu-ban 5.5) — khong "already exists" / "tuple concurrently updated" / "duplicate key" lam pod chet;
    // ban den sau cho ban truoc xong roi thay du lieu da co (seed phai idempotent).
    await KhoaKhoiDong.ChayAsync(db, app.Logger, async () =>
    {
        await db.Database.MigrateAsync();
    }, CancellationToken.None);
}

// Chot thu hai cua warm-up: neu vi ly do nao do request toi khi bo nho chua nap xong thi tra 503 (Retry-After),
// khong bao gio phuc vu tu bo nho rong. /health va /metrics van tra loi de probe biet trang thai.
GateCatalog catalogKhoiDong = app.Services.GetRequiredService<GateCatalog>();
app.Use(async (context, next) =>
{
    if (!catalogKhoiDong.DaNap && !CrowdHealth.LaDuongVanHanh(context.Request.Path))
    {
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        context.Response.Headers.RetryAfter = "2";
        return;
    }

    await next(context);
});

app.UseForwardedHeaders();
app.UseExceptionHandler();

// Fail-closed (kien truc 3.54): du lieu cong trong bo nho cu hon gate.catalog_max_age (DB nguon khong doc duoc lien tiep)
// thi /g va /go TAM NGUNG — khong phat cau da bi loai, khong mo link da bi khoa, khong tinh tien theo du lieu cu.
TimeProvider dongHo = app.Services.GetRequiredService<TimeProvider>();
app.Use(async (context, next) =>
{
    bool duongCong = context.Request.Path.StartsWithSegments("/g") || context.Request.Path.StartsWithSegments("/go");
    if (duongCong && catalogKhoiDong.QuaCu(dongHo.GetUtcNow()))
    {
        context.Response.Headers.RetryAfter = "30";
        throw new GateException(503, "cong_tam_ngung", "Cổng link đang tạm ngừng, vui lòng thử lại sau ít phút.")
            .Voi("retryAfterSeconds", 30);
    }

    await next(context);
});
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapCrowdOps();

await app.RunAsync();
