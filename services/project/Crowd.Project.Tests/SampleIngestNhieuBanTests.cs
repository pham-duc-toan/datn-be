using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.RequestLog;
using Crowd.BuildingBlocks.Storage;
using Crowd.Labeling;
using Crowd.Project.Api.Services;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Datasets;
using Crowd.Project.Domain.Projects;
using Crowd.Project.Infrastructure.Import;
using Crowd.Project.Infrastructure.Media;
using Crowd.Project.Infrastructure.Persistence;
using Crowd.Settings;
using Crowd.Testing;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Crowd.Project.Tests
{
    /// <summary>
    /// Nap mau khi chay NHIEU BAN worker (kiem-nhieu-ban 5.3) tren Postgres THAT (can DATN_TEST_PG, khong co thi bo qua):
    /// hai ban khong xu ly trung mot mau, ban moi khoi dong khong cuop mau ban khac dang lam, mau qua han thue duoc nhan lai,
    /// ban CU chot sau khi bi nhan lai thi bo ket qua (khong xoa nham mau goc).
    /// </summary>
    public sealed class SampleIngestNhieuBanTests
    {
        // Anh PNG 1x1 hop le.
        private static readonly byte[] Png = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

        private sealed class KhoGia : IObjectStorage
        {
            /// <summary>Neu khac null: MoDocAsync cho toi khi duoc mo — gia lap ban xu ly cham.</summary>
            public TaskCompletionSource<bool>? Cho { get; set; }

            public TaskCompletionSource<bool> DaVao { get; } = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task LuuAsync(string key, byte[] noiDung, string contentType, CancellationToken ct) { return Task.CompletedTask; }

            public Task LuuTepAsync(string key, string duongDanTep, string contentType, CancellationToken ct) { return Task.CompletedTask; }

            public Task XoaAsync(string key, CancellationToken ct) { return Task.CompletedTask; }

            public Task<int> XoaTheoTienToAsync(string tienTo, CancellationToken ct) { return Task.FromResult(0); }

            public Task<string> TaoLinkXemAsync(string key) { return Task.FromResult("http://x/" + key); }

            public Task<string> TaoLinkTaiLenAsync(string key) { return Task.FromResult("http://x/" + key); }

            public Task<string> TaoLinkNoiBoAsync(string key) { return Task.FromResult("http://x/" + key); }

            public Task<ThongTinFile?> ThongTinAsync(string key, CancellationToken ct)
            {
                return Task.FromResult<ThongTinFile?>(new ThongTinFile { SizeBytes = Png.Length, ContentType = "image/png" });
            }

            public async Task<Stream> MoDocAsync(string key, CancellationToken ct)
            {
                DaVao.TrySetResult(true);
                if (Cho != null)
                {
                    await Cho.Task;
                }

                return new MemoryStream(Png);
            }
        }

        private sealed class ProbeGia : IMediaProbe
        {
            public Task<ThongTinMedia?> DocAsync(string url, TimeSpan thoiGianToiDa, CancellationToken ct)
            {
                return Task.FromResult<ThongTinMedia?>(null);
            }
        }

        private sealed class GhiRequestGia : IGhiRequest
        {
            public void Ghi(BanGhiRequest banGhi)
            {
            }
        }

        private static ProjectDbContext TaoDb(string chuoi)
        {
            DbContextOptions<ProjectDbContext> options = new DbContextOptionsBuilder<ProjectDbContext>().UseNpgsql(chuoi).Options;
            return new ProjectDbContext(options);
        }

        private static SampleIngestor TaoIngestor(ProjectDbContext db, KhoGia kho)
        {
            SettingsStore settings = new SettingsStore();
            NhapNguonNgoaiService nhap = new NhapNguonNgoaiService(
                kho,
                new HttpClientFactoryGia(),
                Options.Create(new NhapNgoaiOptions()),
                settings,
                NullLogger<NhapNguonNgoaiService>.Instance,
                new GhiRequestGia(),
                new HttpContextAccessor());
            return new SampleIngestor(db, kho, new ProbeGia(), TimeProvider.System, NullLogger<SampleIngestor>.Instance, settings, nhap);
        }

        private sealed class HttpClientFactoryGia : IHttpClientFactory
        {
            public HttpClient CreateClient(string name)
            {
                return new HttpClient();
            }
        }

        /// <summary>Du an anh + mot mau "cho xu ly"; tra ma mau.</summary>
        private static async Task<(Guid ProjectId, Guid SampleId)> DungAsync(string chuoi)
        {
            using (ProjectDbContext db = TaoDb(chuoi))
            {
                await db.Database.MigrateAsync();
                LabelingProject duAn = LabelingProject.Tao(
                    Guid.NewGuid(), "Nap nhieu ban", null, Modalities.Image, ProjectVisibility.Public, DateTimeOffset.UtcNow, QuyDinhMau.DuAn);
                db.Projects.Add(duAn);
                Sample mau = Sample.TaoChoNap(
                    duAn.Id, Modalities.Image, duAn.Id + "/a.png", "a.png", new SampleMetadata(), DateTimeOffset.UtcNow, QuyDinhMau.DuLieu);
                db.Samples.Add(mau);
                await db.SaveChangesAsync();
                return (duAn.Id, mau.Id);
            }
        }

        private static async Task<(string State, DateTimeOffset? Started, int Attempts)> DocAsync(string chuoi, Guid projectId, Guid sampleId)
        {
            using (ProjectDbContext db = TaoDb(chuoi))
            {
                Sample s = await db.Samples.IgnoreQueryFilters().AsNoTracking().FirstAsync(x => x.ProjectId == projectId && x.Id == sampleId);
                return (s.IngestState, s.IngestStartedAt, s.IngestAttempts);
            }
        }

        private static async Task DatMocNhanAsync(string chuoi, Guid sampleId, TimeSpan cachDay)
        {
            using (ProjectDbContext db = TaoDb(chuoi))
            {
                DateTimeOffset moc = DateTimeOffset.UtcNow - cachDay;
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE samples SET ingest_started_at = {moc} WHERE id = {sampleId}");
            }
        }

        [PostgresFact]
        public async Task Hai_ban_cung_xu_ly_chi_mot_ban_nhan_mau_va_ban_kia_khong_cuop_giua_chung()
        {
            await using (DbTam tam = await PostgresTest.TaoDbAsync())
            {
                (Guid projectId, Guid sampleId) = await DungAsync(tam.ChuoiKetNoi);

                KhoGia khoA = new KhoGia { Cho = new TaskCompletionSource<bool>() };
                KhoGia khoB = new KhoGia();
                using (ProjectDbContext dbA = TaoDb(tam.ChuoiKetNoi))
                using (ProjectDbContext dbB = TaoDb(tam.ChuoiKetNoi))
                {
                    Task<bool> ban1 = TaoIngestor(dbA, khoA).XuLyMotMauAsync(CancellationToken.None);
                    await khoA.DaVao.Task;

                    // Ban 1 dang doc file (mau processing, con han thue). Ban 2 (vd pod moi khoi dong) khong duoc nhan lai / cuop.
                    bool ban2 = await TaoIngestor(dbB, khoB).XuLyMotMauAsync(CancellationToken.None);
                    Assert.False(ban2);
                    Assert.False(khoB.DaVao.Task.IsCompleted);
                    Assert.Equal("processing", (await DocAsync(tam.ChuoiKetNoi, projectId, sampleId)).State);

                    khoA.Cho!.SetResult(true);
                    Assert.True(await ban1);
                }

                (string state, DateTimeOffset? started, int attempts) = await DocAsync(tam.ChuoiKetNoi, projectId, sampleId);
                Assert.Equal("ready", state);
                Assert.Null(started);
                Assert.Equal(0, attempts);
            }
        }

        [PostgresFact]
        public async Task Mau_processing_qua_han_thue_duoc_nhan_lai_va_tinh_mot_luot()
        {
            await using (DbTam tam = await PostgresTest.TaoDbAsync())
            {
                (Guid projectId, Guid sampleId) = await DungAsync(tam.ChuoiKetNoi);
                using (ProjectDbContext db = TaoDb(tam.ChuoiKetNoi))
                {
                    await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE samples SET ingest_state = 'processing' WHERE id = {sampleId}");
                }

                // Ban truoc chet cach day 31 phut (han thue mac dinh 30 phut) → nhan lai.
                await DatMocNhanAsync(tam.ChuoiKetNoi, sampleId, TimeSpan.FromMinutes(31));
                using (ProjectDbContext db = TaoDb(tam.ChuoiKetNoi))
                {
                    Assert.True(await TaoIngestor(db, new KhoGia()).XuLyMotMauAsync(CancellationToken.None));
                }

                (string state, DateTimeOffset? _, int attempts) = await DocAsync(tam.ChuoiKetNoi, projectId, sampleId);
                Assert.Equal("ready", state);
                Assert.Equal(1, attempts);
            }
        }

        [PostgresFact]
        public async Task Ban_cu_chot_sau_khi_mau_bi_nhan_lai_thi_bo_ket_qua_va_khong_xoa_mau_goc()
        {
            await using (DbTam tam = await PostgresTest.TaoDbAsync())
            {
                (Guid projectId, Guid sampleId) = await DungAsync(tam.ChuoiKetNoi);

                KhoGia khoA = new KhoGia { Cho = new TaskCompletionSource<bool>() };
                using (ProjectDbContext dbA = TaoDb(tam.ChuoiKetNoi))
                using (ProjectDbContext dbB = TaoDb(tam.ChuoiKetNoi))
                {
                    // Ban A nhan mau roi cham (treo). Qua han thue, ban B nhan lai va chot xong.
                    Task<bool> banA = TaoIngestor(dbA, khoA).XuLyMotMauAsync(CancellationToken.None);
                    await khoA.DaVao.Task;
                    await DatMocNhanAsync(tam.ChuoiKetNoi, sampleId, TimeSpan.FromMinutes(31));
                    Assert.True(await TaoIngestor(dbB, new KhoGia()).XuLyMotMauAsync(CancellationToken.None));
                    Assert.Equal("ready", (await DocAsync(tam.ChuoiKetNoi, projectId, sampleId)).State);

                    // Ban A tinh day, chot — phai bo ket qua, mau van la ket qua cua ban B (ready, con nguyen).
                    khoA.Cho!.SetResult(true);
                    Assert.True(await banA);
                }

                using (ProjectDbContext db = TaoDb(tam.ChuoiKetNoi))
                {
                    Assert.Equal(1, await db.Samples.IgnoreQueryFilters().CountAsync(x => x.ProjectId == projectId));
                    long boDem = await db.Database.SqlQuery<long>($"SELECT count(*) AS \"Value\" FROM ingest_duplicate_counters WHERE project_id = {projectId}").SingleAsync();
                    Assert.Equal(0, boDem);
                }

                Assert.Equal("ready", (await DocAsync(tam.ChuoiKetNoi, projectId, sampleId)).State);
            }
        }

        [PostgresFact]
        public async Task Mau_treo_qua_han_nhieu_lan_thanh_loi_khong_nhan_mai()
        {
            await using (DbTam tam = await PostgresTest.TaoDbAsync())
            {
                (Guid projectId, Guid sampleId) = await DungAsync(tam.ChuoiKetNoi);
                using (ProjectDbContext db = TaoDb(tam.ChuoiKetNoi))
                {
                    // Da tung nhan lai (soLanToiDa - 1) lan: lan nua thi thanh loi, khong xu ly.
                    await db.Database.ExecuteSqlInterpolatedAsync(
                        $"UPDATE samples SET ingest_state = 'processing', ingest_attempts = 4 WHERE id = {sampleId}");
                }

                await DatMocNhanAsync(tam.ChuoiKetNoi, sampleId, TimeSpan.FromHours(2));
                KhoGia kho = new KhoGia();
                using (ProjectDbContext db = TaoDb(tam.ChuoiKetNoi))
                {
                    Assert.False(await TaoIngestor(db, kho).XuLyMotMauAsync(CancellationToken.None));
                }

                Assert.False(kho.DaVao.Task.IsCompleted);
                Assert.Equal("failed", (await DocAsync(tam.ChuoiKetNoi, projectId, sampleId)).State);
            }
        }
    }
}
