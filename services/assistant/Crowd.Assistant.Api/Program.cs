using System;
using System.IO;
using System.Threading;
using Crowd.Assistant.Api.CongCu;
using Crowd.Assistant.Api.Exceptions;
using Crowd.Assistant.Api.KienThuc;
using Crowd.Assistant.Api.Persistence;
using Crowd.Assistant.Api.Services;
using Crowd.Assistant.Api.Workers;
using Crowd.BuildingBlocks.Auth.Jwt;
using Crowd.BuildingBlocks.Observability;
using Crowd.BuildingBlocks.Persistence.Locks;
using Crowd.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// assistant-svc: tro ly tro chuyen cho nguoi thue / labeler / admin (ke hoach chatbot). Chi can Postgres rieng (lich su, bang messages
// chia phan vung theo ngay) + cau hinh Llm. Khong dung RabbitMQ / Redis / ml-svc.
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Quan sat: so lieu Prometheus, trace OpenTelemetry, log JSON co trace_id. /metrics + /health/* o MapCrowdOps duoi.
builder.AddCrowdObservability("assistant-svc");
ConfigurationManager cfg = builder.Configuration;

string chuoiKetNoi = cfg.GetConnectionString("AssistantDb")
    ?? throw new InvalidOperationException("Thieu ConnectionStrings:AssistantDb trong appsettings.");

builder.Services.AddDbContext<AssistantDbContext>(options =>
{
    options.UseNpgsql(chuoiKetNoi);
});

// Setting dong (admin-svc quan ly): GOI TRUOC cac worker de nap xong truoc.
builder.Services.AddCrowdSettings(cfg, "assistant-svc");
builder.Services.AddSingleton(TimeProvider.System);

// /health/ready: DB bat buoc. Model (Ollama) sap chi lam cau hoi tra 503, khong keo pod ra khoi load balancer.
builder.Services.AddCrowdReadyCheck("db", async (sp, ct) =>
{
    AssistantDbContext db = sp.GetRequiredService<AssistantDbContext>();
    bool noiDuoc = await db.Database.CanConnectAsync(ct);
    return noiDuoc ? null : "khong_ket_noi_duoc_db";
});

// Goi model (Ollama luc phat trien; vLLM tren may chu GPU luc trien khai that): han TONG moi cau nam o Llm:TimeoutSeconds, HttpClient
// khong tu het han rieng (HanTong huy theo thoi gian con lai).
builder.Services.Configure<LlmOptions>(cfg.GetSection(LlmOptions.SectionName));
builder.Services.AddHttpClient(LlmClient.TenHttpClient, c => c.Timeout = Timeout.InfiniteTimeSpan);
builder.Services.AddSingleton<ILlmClient, LlmClient>();
builder.Services.AddHostedService<NapModelWorker>();

// Dich vu chu: dia chi qua InternalApi__<Ten>Url (goi thang, khong vong qua gateway); chi GET, chuyen nguyen Authorization cua nguoi hoi.
builder.Services.Configure<DichVuChuOptions>(cfg.GetSection(DichVuChuOptions.SectionName));
builder.Services.AddHttpClient(DichVuChu.TenHttpClient, c => c.Timeout = Timeout.InfiniteTimeSpan);
builder.Services.AddSingleton<IDichVuChu, DichVuChu>();

// Kien thuc theo vai + bo cong cu: nap MOT LAN luc khoi dong, file sai cau truc thi dung (xem duoi).
builder.Services.AddSingleton<DanhMucCongCu>();
builder.Services.AddSingleton<KienThucStore>(sp =>
    KienThucStore.Nap(Path.Combine(AppContext.BaseDirectory, "KienThuc"), sp.GetRequiredService<DanhMucCongCu>().TenTheoVai()));
builder.Services.AddSingleton<DungNguCanh>();

builder.Services.AddSingleton<QuanLyPhanVung>();
builder.Services.AddHostedService<PhanVungWorker>();

builder.Services.AddScoped<ITraLoi, TroLyService>();
builder.Services.AddScoped<HoiThoaiService>();

builder.Services.AddCrowdJwtAuthentication(cfg);
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

WebApplication app = builder.Build();

// File kien thuc sai cau truc → dung khoi dong va noi ro file + dong (khong chay voi kien thuc hong roi tra loi sai).
try
{
    app.Services.GetRequiredService<KienThucStore>();
}
catch (KienThucException ex)
{
    app.Logger.LogCritical("Khong nap duoc file kien thuc cua tro ly: {Loi}", ex.Message);
    throw;
}

using (IServiceScope scope = app.Services.CreateScope())
{
    AssistantDbContext db = scope.ServiceProvider.GetRequiredService<AssistantDbContext>();

    // Nhieu ban len cung luc (K8s >= 2 ban): migration + tao phan vung chay NOI TIEP duoi mot khoa tu van tren DB cua service
    // (kien truc 3.77) — khong "already exists" lam pod chet. Phan vung hom nay → +3 ngay PHAI co truoc khi mo cong HTTP:
    // tin ghi vao ngay chua co phan vung se loi (khong co phan vung DEFAULT).
    await KhoaKhoiDong.ChayAsync(db, app.Logger, async () =>
    {
        await db.Database.MigrateAsync();
        await app.Services.GetRequiredService<QuanLyPhanVung>().TaoTruocAsync(db, CancellationToken.None);
    }, CancellationToken.None);
}

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapCrowdOps();

await app.RunAsync();
