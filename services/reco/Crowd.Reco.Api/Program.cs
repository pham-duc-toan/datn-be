using System;
using Crowd.BuildingBlocks.Auth.Internal;
using Crowd.BuildingBlocks.Auth.Jwt;
using Crowd.BuildingBlocks.Persistence.Consumers;
using Crowd.BuildingBlocks.Observability;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Crowd.BuildingBlocks.Persistence.Locks;
using Crowd.BuildingBlocks.Storage;
using Crowd.Contracts.Admin;
using Crowd.Contracts.Identity;
using Crowd.Contracts.Project;
using Crowd.Contracts.Quality;
using Crowd.Contracts.Tasking;
using Crowd.Reco.Api.Consumers;
using Crowd.Reco.Api.Helpers;
using Crowd.Reco.Api.Services;
using Crowd.Reco.Api.Workers;
using Crowd.Reco.Infrastructure.ClickHouse;
using Crowd.Reco.Infrastructure.Persistence;
using Crowd.Reco.Infrastructure.Redis;
using Crowd.Reco.Infrastructure.Search;
using Crowd.Reco.Infrastructure.Source;
using Crowd.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

// reco-svc (kien truc 3.39): feed cho du an ca nhan hoa theo kha nang kiem tien. Doc du an qua view cua project-svc
// (role reco_reader, nap RAM moi 30 giay), so thich / tap loai tru o Redis rieng, hanh vi o ClickHouse database reco.
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Quan sat (giam sat 1a): so lieu Prometheus, trace OpenTelemetry, log JSON co trace_id. Dong /metrics + /health/* o MapCrowdOps duoi.
builder.AddCrowdObservability("reco-svc");
ConfigurationManager cfg = builder.Configuration;

string chuoiKetNoi = cfg.GetConnectionString("RecoDb")
    ?? throw new InvalidOperationException("Thieu ConnectionStrings:RecoDb trong appsettings.");
string docProject = cfg.GetConnectionString("ProjectRead")
    ?? throw new InvalidOperationException("Thieu ConnectionStrings:ProjectRead (role reco_reader doc view cua project-svc).");

RecoOptions reco = new RecoOptions();
cfg.GetSection(RecoOptions.SectionName).Bind(reco);
if (string.IsNullOrWhiteSpace(reco.Redis) || string.IsNullOrWhiteSpace(reco.ClickHouse))
{
    throw new InvalidOperationException("Thieu Reco:Redis / Reco:ClickHouse trong appsettings.");
}

builder.Services.AddDbContext<RecoDbContext>(options =>
{
    options.UseNpgsql(chuoiKetNoi);
});

// Setting dong (admin-svc): GOI TRUOC AddOutbox de nap xong truoc moi worker.
builder.Services.AddCrowdSettings(cfg, "reco-svc");
builder.Services.AddOutbox<RecoDbContext>(cfg);
builder.Services.Configure<RecoOptions>(cfg.GetSection(RecoOptions.SectionName));

// ---- Nguon du lieu ----
builder.Services.AddSingleton(new NguonDuAn(docProject));
ConfigurationOptions redisCfg = ConfigurationOptions.Parse(reco.Redis);
redisCfg.AbortOnConnectFail = false;
builder.Services.AddSingleton<IConnectionMultiplexer>(ConnectionMultiplexer.Connect(redisCfg));
builder.Services.AddSingleton<RecoRedis>();
builder.Services.AddSingleton(new RecoClickStore(reco.ClickHouse));

// File mo hinh do ml-svc ghi (bucket ml-models). Link xem mau xem truoc qua media-svc (FP-02/03).
builder.Services.Configure<ObjectStorageOptions>(cfg.GetSection(ObjectStorageOptions.SectionName));
builder.Services.AddSingleton<IObjectStorage, S3ObjectStorage>();
builder.Services.AddMediaLinks(cfg);

// API noi bo (/internal/*) dung khoa noi bo.
builder.Services.AddCrowdInternalApi(cfg);

// ---- Bo nho + mo hinh (singleton: moi instance mot ban) ----
builder.Services.AddSingleton<CatalogGoiY>();
builder.Services.AddSingleton<MoHinhDangChay>();
builder.Services.AddScoped<HanhViService>();
builder.Services.AddScoped<FeedService>();
builder.Services.AddScoped<NhacDaThichService>();
builder.Services.AddSingleton<LinkXemTruoc>();
builder.Services.AddSingleton<TuDienThe>();

// ---- Tim kiem du an (kien truc 3.62): cum Elasticsearch rieng ----
SearchOptions timKiem = new SearchOptions();
cfg.GetSection(SearchOptions.SectionName).Bind(timKiem);
builder.Services.AddHttpClient<EsTimKiem>(http => EsTimKiem.CauHinh(http, timKiem));
builder.Services.AddScoped<TimKiemService>();

builder.Services.AddHostedService<CatalogWarmup>();
builder.Services.AddHostedService<CatalogRefreshWorker>();

// /health/ready (giam sat 1a): bo nho du an da nap (warm-up) + Redis cua reco. DB va RabbitMQ do AddOutbox them.
builder.Services.AddCrowdReadyCheck("warm_up", (sp, ct) =>
{
    return Task.FromResult<string?>(sp.GetRequiredService<CatalogGoiY>().DaNap ? null : "warming_up");
}, true, TimeSpan.Zero);
builder.Services.AddCrowdReadyCheck("redis", async (sp, ct) =>
{
    await sp.GetRequiredService<IConnectionMultiplexer>().GetDatabase().PingAsync();
    return null;
});
builder.Services.AddHostedService<EventRelayWorker>();
builder.Services.AddHostedService<ModelReloadWorker>();
builder.Services.AddHostedService<NhacDaThichWorker>();
builder.Services.AddHostedService<RedisRamWorker>();
builder.Services.AddHostedService<DongBoTimKiemWorker>();

// ---- Hanh vi (bo dem so thich) + tap loai tru ----
builder.Services.AddEventConsumer<RecoDbContext, UserRegistered, UserRegisteredProcessor>(cfg, "reco-svc.user-registered");
builder.Services.AddEventConsumer<RecoDbContext, TagMerged, TagMergedProcessor>(cfg, "reco-svc.tag-merged");
builder.Services.AddEventConsumer<RecoDbContext, AttemptStarted, AttemptStartedProcessor>(cfg, "reco-svc.attempt-started");
builder.Services.AddEventConsumer<RecoDbContext, AttemptSubmitted, AttemptSubmittedProcessor>(cfg, "reco-svc.attempt-submitted");
builder.Services.AddEventConsumer<RecoDbContext, AttemptAbandoned, AttemptAbandonedProcessor>(cfg, "reco-svc.attempt-abandoned");
builder.Services.AddEventConsumer<RecoDbContext, ProjectGraded, ProjectGradedProcessor>(cfg, "reco-svc.project-graded");
builder.Services.AddEventConsumer<RecoDbContext, MemberAdded, MemberAddedProcessor>(cfg, "reco-svc.member-added");
builder.Services.AddEventConsumer<RecoDbContext, MemberRemoved, MemberRemovedProcessor>(cfg, "reco-svc.member-removed");
builder.Services.AddEventConsumer<RecoDbContext, MemberBlocked, MemberBlockedProcessor>(cfg, "reco-svc.member-blocked");
builder.Services.AddEventConsumer<RecoDbContext, MemberUnblocked, MemberUnblockedProcessor>(cfg, "reco-svc.member-unblocked");
builder.Services.AddEventConsumer<RecoDbContext, OwnerBlocklistChanged, OwnerBlocklistChangedProcessor>(cfg, "reco-svc.owner-blocklist-changed");

// ---- Du an mo / dong → nap lai bo nho ngay ----
// MOI ban reco tu nghe event doi danh muc qua queue RIENG (khong canh tranh): event chi vao mot ban thi cac ban con lai
// giu danh muc cu toi het chu ky nap. Chi danh dau nap lai, khong xu ly nghiep vu / ghi DB nen khong can consumer ben vung.
builder.Services.AddSingleton<INapLaiCatalog>(sp => sp.GetRequiredService<CatalogGoiY>());
builder.Services.AddHostedService<CatalogReloadListener>();

builder.Services.AddCrowdJwtAuthentication(cfg);
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

WebApplication app = builder.Build();

using (IServiceScope scope = app.Services.CreateScope())
{
    RecoDbContext db = scope.ServiceProvider.GetRequiredService<RecoDbContext>();

    // Nhieu ban len cung luc (K8s >= 2 ban, cuon chieu): migration + role doc cheo + seed chay NOI TIEP duoi mot khoa tu van
    // tren DB cua service (kiem-nhieu-ban 5.5) — khong "already exists" / "tuple concurrently updated" / "duplicate key" lam pod chet;
    // ban den sau cho ban truoc xong roi thay du lieu da co (seed phai idempotent).
    await KhoaKhoiDong.ChayAsync(db, app.Logger, async () =>
    {
        await db.Database.MigrateAsync();
    }, CancellationToken.None);
}

// Chot thu hai cua warm-up: bo nho chua nap thi tra 503 (Retry-After) — khong bao gio xep feed tu bo nho rong.
CatalogGoiY catalogKhoiDong = app.Services.GetRequiredService<CatalogGoiY>();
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

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapCrowdOps();

await app.RunAsync();
