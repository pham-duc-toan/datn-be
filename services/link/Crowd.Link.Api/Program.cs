using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Auth.Internal;
using Crowd.BuildingBlocks.Auth.Jwt;
using Crowd.BuildingBlocks.Persistence.Consumers;
using Crowd.BuildingBlocks.Observability;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Crowd.BuildingBlocks.Persistence.ReadAccess;
using Crowd.BuildingBlocks.Persistence.Locks;
using Crowd.BuildingBlocks.Security;
using Crowd.Link.Api.Exceptions;
using Crowd.Link.Api.Helpers;
using Crowd.Link.Api.Persistence;
using Crowd.Link.Api.Services;
using Crowd.Link.Api.Workers;
using Crowd.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Crowd.BuildingBlocks.RequestLog;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Quan sat (giam sat 1a): so lieu Prometheus, trace OpenTelemetry, log JSON co trace_id. Dong /metrics + /health/* o MapCrowdOps duoi.
builder.AddCrowdObservability("link-svc");
ConfigurationManager cfg = builder.Configuration;

string chuoiKetNoi = cfg.GetConnectionString("LinkDb")
    ?? throw new InvalidOperationException("Thieu ConnectionStrings:LinkDb trong appsettings.");

builder.Services.AddDbContext<LinkDbContext>(options =>
{
    options.UseNpgsql(chuoiKetNoi);
});

// Setting dong (admin-svc quan ly): GOI TRUOC AddOutbox de nap xong truoc moi worker.
builder.Services.AddCrowdSettings(cfg, "link-svc");
builder.Services.AddOutbox<LinkDbContext>(cfg);

// Hoi identity luc nhap ma gioi thieu (thay ban sao known_users).
builder.Services.AddCrowdInternalApi(cfg);
builder.Services.AddHttpClient<IdentityClient>();

builder.Services.Configure<ShortLinkOptions>(cfg.GetSection(ShortLinkOptions.SectionName));
builder.Services.Configure<PrivacyOptions>(cfg.GetSection(PrivacyOptions.SectionName));
builder.Services.Configure<UrlSafetyOptions>(cfg.GetSection(UrlSafetyOptions.SectionName));

// Quet link dich: co khoa Google thi goi Safe Browsing that, khong thi bo kiem dev.
// Lich su request (kien truc 3.56): loi goi toi ben thu ba → ban ghi day du (header, body) vao Kafka.
builder.Services.AddRequestLog(builder.Configuration);
UrlSafetyOptions quet = new UrlSafetyOptions();
cfg.GetSection(UrlSafetyOptions.SectionName).Bind(quet);
if (string.IsNullOrWhiteSpace(quet.GoogleApiKey))
{
    builder.Services.AddSingleton<IUrlSafetyChecker, DevUrlSafetyChecker>();
}
else
{
    builder.Services.AddHttpClient<IUrlSafetyChecker, GoogleSafeBrowsingChecker>(c =>
    {
        c.Timeout = TimeSpan.FromSeconds(10);
    }).AddRequestLogHandler("link");
}

builder.Services.AddScoped<LinkEventPublisher>();
builder.Services.AddScoped<LinkService>();
builder.Services.AddScoped<ModerationService>();
builder.Services.AddScoped<ReferralService>();
builder.Services.AddHostedService<LinkScanWorker>();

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

string muoi = app.Services.GetRequiredService<IOptions<PrivacyOptions>>().Value.IpSalt;
if (string.IsNullOrWhiteSpace(muoi))
{
    throw new InvalidOperationException("Thieu Privacy:IpSalt — muoi bam IP (phai trung voi gate-svc).");
}

using (IServiceScope scope = app.Services.CreateScope())
{
    LinkDbContext db = scope.ServiceProvider.GetRequiredService<LinkDbContext>();

    // Nhieu ban len cung luc (K8s >= 2 ban, cuon chieu): migration + role doc cheo + seed chay NOI TIEP duoi mot khoa tu van
    // tren DB cua service (kiem-nhieu-ban 5.5) — khong "already exists" / "tuple concurrently updated" / "duplicate key" lam pod chet;
    // ban den sau cho ban truoc xong roi thay du lieu da co (seed phai idempotent).
    await KhoaKhoiDong.ChayAsync(db, app.Logger, async () =>
    {
        await db.Database.MigrateAsync();

        // Role chi doc view cho service khac (gate_reader — kien truc 3.32): bat dang nhap + mat khau tu cau hinh.
        await ReaderRoles.DamBaoDangNhapAsync(
            db, app.Configuration, app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ReadAccess"), CancellationToken.None);
    }, CancellationToken.None);
}

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapCrowdOps();

await app.RunAsync();
