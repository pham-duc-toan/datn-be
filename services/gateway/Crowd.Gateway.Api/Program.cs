using System;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Auth.Internal;
using Crowd.BuildingBlocks.Auth.Jwt;
using Crowd.BuildingBlocks.Observability;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Crowd.BuildingBlocks.RequestLog;
using Crowd.Gateway.Api.Middlewares;
using Crowd.Gateway.Api.RateLimiting;
using Crowd.Gateway.Api.Sessions;
using Crowd.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Ocelot.DependencyInjection;
using Ocelot.Middleware;
using Ocelot.Request.Middleware;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Quan sat (giam sat 1a): so lieu Prometheus, trace OpenTelemetry, log JSON co trace_id. Gateway KHONG co DB: /health/ready = tien trinh + Redis
// gateway (xem AddGioiHanTanSuat); RabbitMQ chi bao "degraded" (thu hoi phien tu nghe lai khi broker song lai).
builder.AddCrowdObservability("gateway");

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

// IP that cua khach (kiem-nhieu-ban 5.2): sau ingress / load balancer cua K8s, Connection.RemoteIpAddress la IP cua ingress, khong
// phai khach → gioi han dang nhap 20/phut theo IP gom ca he thong, chong gian lan theo IP o gate / link / project coi moi nguoi la mot.
// UseForwardedHeaders (duoi) doc X-Forwarded-For va GHI DE RemoteIpAddress — CHI khi nguoi gui nam trong loopback hoac cac mang
// khai o ForwardedHeaders:TrustedNetworks (K8s: dai pod 10.244.0.0/16 cua ingress-nginx; compose: khong khai → hanh vi cu, header
// tu ben ngoai bi bo qua nen khach khong gia IP duoc). Ocelot {RemoteIpAddress} va GioiHanTanSuat deu doc gia tri da ghi de.
builder.Services.Configure<ForwardedHeadersOptions>(o => ProxyTinCay.CauHinh(o, builder.Configuration));

builder.Services.AddOcelot(builder.Configuration);

WebApplication app = builder.Build();

// DAU TIEN: moi middleware sau (lich su request, gioi han tan suat, Ocelot) thay IP khach that.
app.UseForwardedHeaders();

// Cong quan tri (Ops:Port, vd 9464): /health/*, /metrics cua gateway CHI tra loi tren cong nay — cong 8080 mo ra nguoi dung tra 404
// cho cac duong do (khong lo luu luong / duong API / phu thuoc). Compose va cum chi mo 8080 ra ngoai.
app.UseCrowdOpsPort(app.Configuration);

// Duong van hanh cua CHINH gateway (kubelet / Prometheus goi): /health/live, /health/ready, /metrics. Dat TRUOC lich su request, CORS, gioi
// han tan suat, chan token... de probe khong bi ghi lich su, khong ton luot dem, khong bi chan. Ocelot khong dinh tuyen /health, /metrics ra
// service nao (xem ocelot.json va test GatewayKhongChuyenTiepDuongVanHanhTests) — cac duong nay chi tra loi o day.
// UseEndpoints tuong minh (khong dung app.Map... cap cao nhat): Ocelot la khau CUOI va khong goi middleware ke tiep, nen endpoint
// cap cao nhat (chay o cuoi ong) khong bao gio toi duoc — phai chay endpoint NGAY TAI DAY.
app.UseRouting();
#pragma warning disable ASP0014
app.UseEndpoints(endpoints => endpoints.MapCrowdOps());
#pragma warning restore ASP0014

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
