using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Auth.Jwt;
using Crowd.BuildingBlocks.Persistence.Consumers;
using Crowd.BuildingBlocks.Observability;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Crowd.BuildingBlocks.Persistence.Locks;
using Crowd.BuildingBlocks.Settings;
using Crowd.Contracts.Ledger;
using Crowd.Payment.Api.Consumers;
using Crowd.Payment.Api.Controllers;
using Crowd.Payment.Api.Exceptions;
using Crowd.Payment.Api.Seeding;
using Crowd.Payment.Api.Services;
using Crowd.Payment.Api.Workers;
using Crowd.Payment.Infrastructure.Persistence;
using Crowd.Payment.Infrastructure.Providers;
using Crowd.Seeding;
using Crowd.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Crowd.BuildingBlocks.RequestLog;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Quan sat (giam sat 1a): so lieu Prometheus, trace OpenTelemetry, log JSON co trace_id. Dong /metrics + /health/* o MapCrowdOps duoi.
builder.AddCrowdObservability("payment-svc");
ConfigurationManager cfg = builder.Configuration;

string chuoiKetNoi = cfg.GetConnectionString("PaymentDb")
    ?? throw new InvalidOperationException("Thieu ConnectionStrings:PaymentDb trong appsettings.");

builder.Services.AddDbContext<PaymentDbContext>(options =>
{
    options.UseNpgsql(chuoiKetNoi);
});

// Setting dong (admin-svc quan ly): GOI TRUOC AddOutbox de nap xong truoc moi worker.
builder.Services.AddCrowdSettings(cfg, "payment-svc");
builder.Services.AddOutbox<PaymentDbContext>(cfg);
// Giam sat 1a: crowd_reconciliation_mismatch_days{kind=payment}.
PaymentMetrics.ThemGaugeDoiSoat(builder.Services);
builder.Services.AddEventConsumer<PaymentDbContext, PayoutRequested, PayoutRequestedProcessor>(cfg, "payment-svc.payout-requested");

// ---- Cong thanh toan (chieu NAP) ----
// VNPay / MoMo / ZaloPay (FB-03): chi dang ky khi CO DU khoa (bien moi truong / appsettings). Thieu khoa thi
// cong do khong xuat hien trong GET /payments/deposits/providers. Chieu CHI (tien rut) la chi tay qua admin
// (PayoutService) — chua co hop dong chi ho voi cong.
builder.Services.Configure<VnPayOptions>(cfg.GetSection(VnPayOptions.SectionName));
builder.Services.Configure<MoMoOptions>(cfg.GetSection(MoMoOptions.SectionName));
// Lich su request (kien truc 3.56): loi goi toi ben thu ba → ban ghi day du (header, body) vao Kafka.
builder.Services.AddRequestLog(builder.Configuration);
VnPayOptions vnpay = new VnPayOptions();
cfg.GetSection(VnPayOptions.SectionName).Bind(vnpay);
if (vnpay.DuCauHinh)
{
    builder.Services.AddHttpClient<VnPayProvider>(c => c.Timeout = TimeSpan.FromSeconds(15)).AddRequestLogHandler("payment");
    builder.Services.AddTransient<ICongNap>(sp => sp.GetRequiredService<VnPayProvider>());
}

MoMoOptions momo = new MoMoOptions();
cfg.GetSection(MoMoOptions.SectionName).Bind(momo);
if (momo.DuCauHinh)
{
    builder.Services.AddHttpClient<MoMoProvider>(c => c.Timeout = TimeSpan.FromSeconds(15)).AddRequestLogHandler("payment");
    builder.Services.AddTransient<ICongNap>(sp => sp.GetRequiredService<MoMoProvider>());
}

builder.Services.Configure<ZaloPayOptions>(cfg.GetSection(ZaloPayOptions.SectionName));
ZaloPayOptions zalopay = new ZaloPayOptions();
cfg.GetSection(ZaloPayOptions.SectionName).Bind(zalopay);
if (zalopay.DuCauHinh)
{
    builder.Services.AddHttpClient<ZaloPayProvider>(c =>
    {
        c.Timeout = TimeSpan.FromSeconds(15);
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Crowd.Payment/1.0");
    }).AddRequestLogHandler("payment");
    builder.Services.AddTransient<ICongNap>(sp => sp.GetRequiredService<ZaloPayProvider>());
}

builder.Services.AddScoped<DanhBaCongNap>();

builder.Services.AddScoped<PaymentEventPublisher>();
builder.Services.AddScoped<DepositService>();
builder.Services.AddScoped<PayoutService>();

// Trang thai khoa tai khoan nguoi rut cho man chi tien cua admin: doc view v_user_status cua identity bang role chi doc
// payment_reader (kien truc 3.32). Khong co chuoi ket noi / identity tat → cot trang thai de trong, man chi tien van chay.
builder.Services.AddSingleton<INguonTrangThaiNguoiDung>(sp => new NguonTrangThaiNguoiDung(
    cfg.GetConnectionString("IdentityRead"),
    sp.GetRequiredService<ILogger<NguonTrangThaiNguoiDung>>()));

// Doi soat lenh nap qua cong con treo — IPN bi lac / den tre (VD-M-09).
builder.Services.AddHostedService<DepositReconcileWorker>();

// Doi soat payment ↔ so cai theo ngay (kien truc 3.48): lenh thanh cong cua payment ↔ view v_chuyen_cong cua ledger
// (role chi doc payment_reader).
string docSoCai = cfg.GetConnectionString("LedgerRead")
    ?? throw new InvalidOperationException("Thieu ConnectionStrings:LedgerRead (role payment_reader doc view so cai).");
builder.Services.AddSingleton(sp => new DoiSoatCongService(
    chuoiKetNoi,
    docSoCai,
    sp.GetRequiredService<ISettings>(),
    sp.GetRequiredService<TimeProvider>(),
    sp.GetRequiredService<IServiceScopeFactory>(),
    sp.GetRequiredService<ILogger<DoiSoatCongService>>()));
builder.Services.AddSingleton<DoiSoatCongTrigger>();
builder.Services.AddSingleton<DoiSoatCongChoSeed>();
builder.Services.AddHostedService<DoiSoatCongWorker>();
builder.Services.AddScoped<PaymentSeeder>();

builder.Services.AddCrowdJwtAuthentication(cfg);

// IP that cua nguoi thue tu X-Forwarded-For cua gateway (VNPay bat buoc vnp_IpAddr).
builder.Services.Configure<ForwardedHeadersOptions>(o => ProxyTinCay.CauHinh(o, cfg));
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
    PaymentDbContext db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();

    // Nhieu ban len cung luc (K8s >= 2 ban, cuon chieu): migration + role doc cheo + seed chay NOI TIEP duoi mot khoa tu van
    // tren DB cua service (kiem-nhieu-ban 5.5) — khong "already exists" / "tuple concurrently updated" / "duplicate key" lam pod chet;
    // ban den sau cho ban truoc xong roi thay du lieu da co (seed phai idempotent).
    await KhoaKhoiDong.ChayAsync(db, app.Logger, async () =>
    {
        await db.Database.MigrateAsync();

        // Du lieu mau (chi Development + Seed:Enabled), truoc khi worker/consumer chay.
        if (SeedSwitch.DuocChay(app.Environment, app.Configuration))
        {
            PaymentSeeder seeder = scope.ServiceProvider.GetRequiredService<PaymentSeeder>();
            await seeder.ChayAsync(CancellationToken.None);

            // Ledger seed song song: vong doi soat dau cho so cai co du lenh nap mau, tranh bao lech gia.
            List<string> napMau = new List<string>();
            foreach (SeedDeposit d in KichBanSeed.Deposits)
            {
                if (d.DaThanhToan)
                {
                    napMau.Add("deposit:" + d.IntentId);
                }
            }

            app.Services.GetRequiredService<DoiSoatCongChoSeed>().Cho(napMau);
        }
    }, CancellationToken.None);
}

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapCrowdOps();

await app.RunAsync();
