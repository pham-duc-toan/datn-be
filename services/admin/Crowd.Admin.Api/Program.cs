using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading;
using Crowd.Admin.Api.Exceptions;
using Crowd.Admin.Api.Persistence;
using Crowd.Admin.Api.Services;
using Crowd.Admin.Api.Workers;
using Crowd.BuildingBlocks.Auth.Internal;
using Crowd.BuildingBlocks.Auth.Jwt;
using Crowd.BuildingBlocks.Persistence.Consumers;
using Crowd.BuildingBlocks.Persistence.Locks;
using Crowd.BuildingBlocks.Observability;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Crowd.BuildingBlocks.Persistence.ReadAccess;
using Crowd.BuildingBlocks.Settings;
using Crowd.Contracts.Admin;
using Crowd.Contracts.Grpc.Stats;
using Crowd.Seeding;
using Crowd.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Quan sat (giam sat 1a): so lieu Prometheus, trace OpenTelemetry, log JSON co trace_id. Dong /metrics + /health/* o MapCrowdOps duoi.
builder.AddCrowdObservability("admin-svc");

string chuoiKetNoi = builder.Configuration.GetConnectionString("AdminDb")
    ?? throw new InvalidOperationException("Thieu ConnectionStrings:AdminDb trong appsettings.");

builder.Services.AddDbContext<AdminDbContext>(options =>
{
    options.UseNpgsql(chuoiKetNoi);
});

// admin-svc la CHU cua setting: doc thang bang settings — bo nho duoc nap luc khoi dong va cap nhat ngay
// khi admin doi. Service khac doc view v_settings bang role settings_reader (kien truc 3.32).
builder.Services.AddSingleton<SettingsStore>();
builder.Services.AddSingleton<ISettings>(sp => sp.GetRequiredService<SettingsStore>());

builder.Services.AddOutbox<AdminDbContext>(builder.Configuration);

builder.Services.AddScoped<SettingService>();

// Nhieu ban admin: moi ban nap lai bo nho setting tu bang moi settings.reload_interval (kiem-nhieu-ban 5.6) — khong thi chi ban
// nhan lenh PUT thay gia tri moi.
builder.Services.AddHostedService<SettingNapLaiWorker>();

// Thong bao toan he thong (FM-09).
builder.Services.AddScoped<AnnouncementService>();

// Database ClickHouse "admin" (kien truc 3.57): bang do ch-init tao, admin_ch chi SELECT + INSERT (chi them).
builder.Services.Configure<AdminClickHouseOptions>(builder.Configuration.GetSection(AdminClickHouseOptions.SectionName));

// Lich su request (kien truc 3.56, mot bang 3.57): service day ban ghi vao Kafka; admin doc topic theo lo, ghi vao
// admin.request_log (giu 30 ngay bang TTL cua bang), cho tra cuu.
builder.Services.Configure<RequestLogConsumerOptions>(builder.Configuration.GetSection(RequestLogConsumerOptions.SectionName));
builder.Services.AddSingleton<LichSuRequestStore>();
builder.Services.AddHostedService<LichSuRequestWorker>();

// Thong ke ngay (kien truc 3.57): job 00:00 (va nut "Tong hop ngay") hoi bon service chu du lieu qua gRPC StatsSource
// cac ngay DA QUA, ghi mot dong moi ngay vao admin.thong_ke_ngay; trang tong quan chi doc bang do.
builder.Services.AddCrowdInternalApi(builder.Configuration);
InternalApiOptions noiBo = new InternalApiOptions();
builder.Configuration.GetSection(InternalApiOptions.Section).Bind(noiBo);
ThemNguonThongKe(builder.Services, TongHopThongKeService.NguonTaiKhoan, noiBo.IdentityGrpcUrl);
ThemNguonThongKe(builder.Services, TongHopThongKeService.NguonDuAn, noiBo.ProjectGrpcUrl);
ThemNguonThongKe(builder.Services, TongHopThongKeService.NguonTien, noiBo.LedgerGrpcUrl);
ThemNguonThongKe(builder.Services, TongHopThongKeService.NguonGianLan, noiBo.QualityGrpcUrl);
builder.Services.AddSingleton<ThongKeNgayStore>();
builder.Services.AddScoped<TongHopThongKeService>();
builder.Services.AddScoped<TongQuanService>();
builder.Services.AddHostedService<TongHopThongKeWorker>();

// Mau bai toan (FM-03), the chu de. Khong con trang "Viec can xu ly tay" / the "Tinh trang he thong" (kien truc 3.74):
// loi ky thuat (message vao DLQ) do DlqMonitorWorker dem → email doi ky thuat (ops.alert_email); chi tiet o RabbitMQ / Kibana.
builder.Services.AddScoped<MauBaiToanService>();
builder.Services.AddScoped<TheChuDeService>();
builder.Services.AddHttpClient("rabbitmq-management", c => c.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddHostedService<DlqMonitorWorker>();

builder.Services.AddCrowdJwtAuthentication(builder.Configuration);
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

WebApplication app = builder.Build();

using (IServiceScope scope = app.Services.CreateScope())
{
    AdminDbContext db = scope.ServiceProvider.GetRequiredService<AdminDbContext>();

    // Nhieu ban admin len cung luc (K8s >= 2 ban, cuon chieu): migration + khoi tao setting + role doc cheo + seed chay
    // NOI TIEP duoi mot khoa tu van (kiem-nhieu-ban 5.5) — khong "duplicate key" / "tuple concurrently updated" lam pod chet.
    await KhoaKhoiDong.ChayAsync(db, app.Logger, async () =>
    {
        await db.Database.MigrateAsync();

        // Khoa moi trong danh muc → them voi gia tri khoi tao (chi khi THEM MOI, khong ghi de gia tri admin da dat).
        // Hien khong co gia tri rieng cho Development (truoc day: ledger.hold_duration ngan — da bo, kien truc 3.52).
        Dictionary<string, JsonNode> giaTriDev = new Dictionary<string, JsonNode>(StringComparer.Ordinal);

        SettingService service = scope.ServiceProvider.GetRequiredService<SettingService>();
        int moi = await service.KhoiTaoAsync(giaTriDev, CancellationToken.None);

        // Role chi doc view cho service khac (settings_reader — kien truc 3.32): bat dang nhap + mat khau tu cau hinh.
        await ReaderRoles.DamBaoDangNhapAsync(
            db, app.Configuration, app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ReadAccess"), CancellationToken.None);

        app.Logger.LogInformation("Setting: khoi tao {Moi} khoa moi, {Tong} khoa trong danh muc", moi, SettingCatalog.TatCa.Count);

        // Queue cua nhat ky audit da bo (3.56) gan routing key "#" — khong xoa thi gom mai moi event.
        await DonHangDoiCu.ChayAsync(
            app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<RabbitMqOptions>>().Value,
            app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("DonHangDoiCu"), CancellationToken.None);

        // Danh muc the chu de mac dinh (linh vuc / ngon ngu) — du lieu tham chieu, moi moi truong.
        int soThe = await scope.ServiceProvider.GetRequiredService<TheChuDeService>().SeedAsync(CancellationToken.None);
        app.Logger.LogInformation("Danh muc the: them {So}", soThe);

        // Mau bai toan co san (FM-03) cho moi truong dev.
        if (SeedSwitch.DuocChay(app.Environment, app.Configuration))
        {
            int soMau = await scope.ServiceProvider.GetRequiredService<MauBaiToanService>().SeedAsync(KichBanSeed.User("admin").Id, CancellationToken.None);
            app.Logger.LogInformation("Seed mau bai toan: them {So}", soMau);
        }
    }, CancellationToken.None);
}

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapCrowdOps();

await app.RunAsync();

// Mot client gRPC StatsSource dat ten theo nguon. Chua co dia chi (chay le ngoai compose) → khong dang ky: job tong hop
// bao nguon do "chua tra loi" va khong ghi ngay nao (mot ngay chi ghi khi du bon nguon).
static void ThemNguonThongKe(IServiceCollection services, string ten, string diaChi)
{
    if (string.IsNullOrWhiteSpace(diaChi))
    {
        return;
    }

    services.AddGrpcClient<StatsSource.StatsSourceClient>(ten, o =>
    {
        o.Address = new Uri(diaChi);
    });
}
