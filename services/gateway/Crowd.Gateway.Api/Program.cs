using System;
using Crowd.BuildingBlocks.Auth.Internal;
using Crowd.BuildingBlocks.Auth.Jwt;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Crowd.BuildingBlocks.RequestLog;
using Crowd.Gateway.Api.Middlewares;
using Crowd.Gateway.Api.RateLimiting;
using Crowd.Gateway.Api.Sessions;
using Crowd.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Ocelot.DependencyInjection;
using Ocelot.Middleware;
using Ocelot.Request.Middleware;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Bang dinh tuyen nam o file rieng ocelot.json (quy uoc cua Ocelot),
// tach khoi appsettings de doc mot cho la thay het route.
// reloadOnChange: sua route luc dang chay khong phai khoi dong lai.
builder.Configuration.AddJsonFile("ocelot.json", optional: false, reloadOnChange: true);

// Docker: DownstreamHosts__8101=identity ... ghi de "localhost" trong ocelot.json (xem DownstreamHosts).
DownstreamHosts.GhiDe(builder.Configuration);

// CORS cho frontend: chi cac nguon khai trong Cors:AllowedOrigins (dev: localhost:3000, :5173).
// Dat O GATEWAY vi day la cua duy nhat frontend goi toi; service phia sau khong can biet.
string[]? nguonFe = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>();
string[] nguonChoPhep = nguonFe == null ? Array.Empty<string>() : nguonFe;
builder.Services.AddCors(options =>
{
    options.AddPolicy("frontend", policy =>
    {
        policy.WithOrigins(nguonChoPhep)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .WithExposedHeaders("X-Correlation-Id");
    });
});

// Kiem token o gateway bang CUNG bo cau hinh voi moi service (shared/auth).
// Route nao trong ocelot.json co AuthenticationOptions "Bearer" thi Ocelot goi
// scheme nay truoc khi chuyen tiep; token sai → 401 ngay tai gateway.
builder.Services.AddCrowdJwtAuthentication(builder.Configuration);

// Setting dong (admin-svc quan ly — kien truc 3.32): doc view v_settings cua admin_db vao bo nho (vd tran upload
// dataset.zip_max_bytes). Warm-up: chua doc duoc thi gateway chua mo cong.
builder.Services.AddCrowdSettings(builder.Configuration, "gateway");

// RabbitMQ cho listener thu hoi phien (truoc day AddCrowdSettingsInMemory cau hinh ho).
builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection(RabbitMqOptions.SectionName));

// Thu hoi phien tuc thi (VD-S-11): moc thu hoi trong bo nho, nap tu identity + nghe user.sessions_revoked.
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.Configure<ThuHoiPhienOptions>(builder.Configuration.GetSection(ThuHoiPhienOptions.SectionName));
builder.Services.AddCrowdInternalApi(builder.Configuration);
builder.Services.AddHttpClient();
builder.Services.AddSingleton<ThuHoiPhienStore>();
builder.Services.AddHostedService<ThuHoiPhienListener>();

// Gioi han tan suat (VD-S-12), han muc la setting he thong. Co ConnectionStrings:GatewayRedis thi dem
// chung trong Redis (nhieu instance gateway), khong thi dem trong bo nho.
builder.Services.AddGioiHanTanSuat(builder.Configuration);

// Lich su request (kien truc 3.56): moi request client goi vao → MOT ban ghi (header, body day du) day vao Kafka,
// ClickHouse doc thang topic. Body dang file chi giu SHA-256 + kich thuoc.
builder.Services.AddRequestLog(builder.Configuration);

builder.Services.AddOcelot(builder.Configuration);

WebApplication app = builder.Build();

// Ghi lich su request DAU TIEN: ca request bi CORS / gioi han tan suat / thu hoi phien chan cung co ban ghi.
// Ben nhan = host service Ocelot da chuyen toi (compose: identity, project...).
app.UseRequestLog("gateway", DichOcelot);

// CORS truoc moi thu: tra loi preflight OPTIONS ngay, khong chuyen tiep vao service.
app.UseCors("frontend");

// Chay TRUOC Ocelot: gan correlationId roi moi chuyen tiep.
app.UseMiddleware<CorrelationIdMiddleware>();

// Gioi han tan suat roi chan token da thu hoi — ca hai truoc khi request toi bat ky service nao.
app.UseGioiHanTanSuat();
app.UseMiddleware<ThuHoiPhienMiddleware>();

// Khong con endpoint nao nhan body lon: file (ke ca ZIP anh, kien truc 3.41) PUT thang len MinIO bang link ky san,
// nen moi request giu tran mac dinh 30 MB cua Kestrel.

// WebSocket thong bao realtime (/notifications/realtime): Ocelot chi chuyen tiep ws khi bat middleware nay.
app.UseWebSockets();

// Ocelot la khau CUOI cua ong xu ly: request khop route thi chuyen
// tiep, khong khop thi tra 404. Middleware nao can chay truoc
// (vd correlationId) phai dang ky TRUOC dong nay.
await app.UseOcelot();

await app.RunAsync();

// Service dich cua request: host trong DownstreamRequest Ocelot de lai (chua khop route / bi chan truoc Ocelot → null).
static string? DichOcelot(HttpContext context)
{
    DownstreamRequest? d = context.Items.DownstreamRequest();
    if (d == null)
    {
        return null;
    }

    return d.Host + ":" + d.Port;
}
