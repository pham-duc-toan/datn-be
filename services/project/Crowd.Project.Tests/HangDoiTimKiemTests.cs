using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Labeling;
using Crowd.Project.Api.Services;
using Crowd.Project.Domain.Collections;
using Crowd.Project.Domain.Projects;
using Crowd.Project.Domain.Search;
using Crowd.Project.Infrastructure.Persistence;
using Crowd.Project.Infrastructure.Search;
using Crowd.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace Crowd.Project.Tests
{
    /// <summary>
    /// Hang doi dong bo index tim kiem (search_sync_queue, kien truc 3.62) tren Postgres THAT (can DATN_TEST_PG, khong co thi bo qua):
    /// SaveChanges chen dong cung transaction (tao / sua / xoa du an, doi dot), sua lien tiep chi mot dong tang version, rollback thi
    /// khong con dong, duong SQL tho gop the cung chen hang doi; worker: ghi / xoa dung, xoa dong theo version (du an doi giua chung
    /// thi dong o lai), ES loi thi lui dan khong bo cuoc, loi rieng mot dong thi chi dong do lui, hai instance khong lay trung.
    /// </summary>
    public sealed class HangDoiTimKiemTests
    {
        private sealed class GhiGia : IGhiTimKiem
        {
            public List<Guid> DaGhi { get; } = new List<Guid>();

            public List<Guid> DaXoa { get; } = new List<Guid>();

            public List<TaiLieuTimKiem> TaiLieu { get; } = new List<TaiLieuTimKiem>();

            public int SoLanGoi { get; set; }

            public bool Sap { get; set; }

            public HashSet<Guid> LoiRieng { get; } = new HashSet<Guid>();

            /// <summary>Chay GIUA luc "dang ghi" (sau khi worker da doc du an, truoc khi ghi xong) — gia lap du an doi / ban khac vao.</summary>
            public Func<Task>? TrongLuc { get; set; }

            public bool CoCauHinh
            {
                get { return true; }
            }

            public Task DamBaoChiMucAsync(CancellationToken ct)
            {
                return Task.CompletedTask;
            }

            public async Task<IReadOnlySet<Guid>> GhiLoAsync(IReadOnlyCollection<TaiLieuTimKiem> ghi, IReadOnlyCollection<Guid> xoa, CancellationToken ct)
            {
                SoLanGoi++;
                if (TrongLuc != null)
                {
                    await TrongLuc();
                }

                if (Sap)
                {
                    throw new TimKiemKhongSanSangException("es sap");
                }

                foreach (TaiLieuTimKiem t in ghi)
                {
                    if (!LoiRieng.Contains(t.Id))
                    {
                        DaGhi.Add(t.Id);
                        TaiLieu.Add(t);
                    }
                }

                foreach (Guid id in xoa)
                {
                    if (!LoiRieng.Contains(id))
                    {
                        DaXoa.Add(id);
                    }
                }

                return new HashSet<Guid>(LoiRieng.Where(id => ghi.Any(t => t.Id == id) || xoa.Contains(id)));
            }

            public Task XoaSachAsync(CancellationToken ct)
            {
                return Task.CompletedTask;
            }
        }

        private static ProjectDbContext TaoDb(string chuoi)
        {
            return new ProjectDbContext(new DbContextOptionsBuilder<ProjectDbContext>().UseNpgsql(chuoi).Options);
        }

        // Migrate mot lan (project-svc co ~40 migration + bang mau chia 64 phan vung: moi lan hang chuc giay), cac test sau
        // nhan ban sao bang CREATE DATABASE ... TEMPLATE (vai tram mili giay).
        private static readonly SemaphoreSlim KhoaMau = new SemaphoreSlim(1, 1);
        private static string? _tenMau;

        private static async Task<DbTam> NhanBanAsync()
        {
            string may = PostgresTest.MayChu!;
            await KhoaMau.WaitAsync();
            try
            {
                if (_tenMau == null)
                {
                    await using (DbTam mau = await PostgresTest.TaoDbAsync())
                    {
                        using (ProjectDbContext db = TaoDb(mau.ChuoiKetNoi))
                        {
                            await db.Database.MigrateAsync();
                        }

                        // Mau KHONG bi xoa khi het test nay (DbTam.Dispose): doi ten sang ten rieng roi giu lai den het tien trinh.
                        NpgsqlConnection.ClearAllPools();
                        string ten = "t_mau_" + Guid.NewGuid().ToString("N");
                        await ChayAsync(may, "ALTER DATABASE " + new NpgsqlConnectionStringBuilder(mau.ChuoiKetNoi).Database + " RENAME TO " + ten);
                        _tenMau = ten;
                        AppDomain.CurrentDomain.ProcessExit += delegate
                        {
                            NpgsqlConnection.ClearAllPools();
                            using (NpgsqlConnection c = new NpgsqlConnection(may))
                            {
                                c.Open();
                                using (NpgsqlCommand cmd = new NpgsqlCommand("DROP DATABASE IF EXISTS " + ten + " WITH (FORCE)", c))
                                {
                                    cmd.ExecuteNonQuery();
                                }
                            }
                        };
                    }
                }

                string ban = "t_" + Guid.NewGuid().ToString("N");
                await ChayAsync(may, "CREATE DATABASE " + ban + " TEMPLATE " + _tenMau);
                NpgsqlConnectionStringBuilder b = new NpgsqlConnectionStringBuilder(may);
                b.Database = ban;
                return new DbTam(may, ban, b.ConnectionString);
            }
            finally
            {
                KhoaMau.Release();
            }
        }

        private static async Task ChayAsync(string may, string sql)
        {
            await using (NpgsqlConnection c = new NpgsqlConnection(may))
            {
                await c.OpenAsync();
                await using (NpgsqlCommand cmd = new NpgsqlCommand(sql, c))
                {
                    await cmd.ExecuteNonQueryAsync();
                }
            }
        }

        private static DongBoTimKiemService TaoService(ProjectDbContext db, GhiGia es)
        {
            return new DongBoTimKiemService(db, es, TimeProvider.System, NullLogger<DongBoTimKiemService>.Instance);
        }

        /// <summary>Du an DANG CHAY (+ dot thu bai) luu qua SaveChanges. Han chot theo gio that + 30 ngay de worker (TimeProvider.System) thay con han.</summary>
        private static async Task<Guid> TaoDangChayAsync(string chuoi, string linhVuc = "y-te")
        {
            using (ProjectDbContext db = TaoDb(chuoi))
            {
                DateTimeOffset bayGio = DateTimeOffset.UtcNow;
                LabelingProject p = LabelingProject.Tao(
                    Guid.NewGuid(), "Gán nhãn " + Guid.NewGuid().ToString("N"), "mo ta", Modalities.Image,
                    ProjectVisibility.Public, bayGio, QuyDinhMau.DuAn);
                p.DatLabelSchema(LabelingProjectTests.PhanLoaiAnh("a", "b"), bayGio);
                p.DatCauHinhGia(100000, 5, bayGio.AddDays(30), bayGio, QuyDinhMau.DuAn);
                p.DatNhan(new List<string> { linhVuc }, new List<string>(), bayGio);
                p.YeuCauPublish(100, 0, 30, false, QuyDinhMau.DuAn, null, bayGio);
                p.XacNhanDaKyQuy(bayGio);
                p.Duyet(bayGio);
                db.Projects.Add(p);
                db.CollectionRounds.Add(CollectionRound.Mo(p.Id, bayGio));
                await db.SaveChangesAsync();
                return p.Id;
            }
        }

        private static async Task<List<MucDongBoTimKiem>> HangDoiAsync(string chuoi)
        {
            using (ProjectDbContext db = TaoDb(chuoi))
            {
                return await db.SearchSyncQueue.AsNoTracking().OrderBy(x => x.ProjectId).ToListAsync();
            }
        }

        private static async Task<MucDongBoTimKiem?> DongAsync(string chuoi, Guid id)
        {
            return (await HangDoiAsync(chuoi)).FirstOrDefault(x => x.ProjectId == id);
        }

        private static async Task SuaAsync(string chuoi, Guid id, Action<LabelingProject> sua)
        {
            using (ProjectDbContext db = TaoDb(chuoi))
            {
                LabelingProject p = await db.Projects.FirstAsync(x => x.Id == id);
                sua(p);
                await db.SaveChangesAsync();
            }
        }

        // ------------------------------------------------------------------ ghi hang doi trong SaveChanges

        [PostgresFact]
        public async Task Tao_du_an_chen_mot_dong_version_1_va_sua_lien_tiep_van_mot_dong_tang_version()
        {
            await using (DbTam tam = await NhanBanAsync())
            {
                string cs = tam.ChuoiKetNoi;
                Guid id = await TaoDangChayAsync(cs);

                List<MucDongBoTimKiem> dong = await HangDoiAsync(cs);
                Assert.Single(dong);
                Assert.Equal(id, dong[0].ProjectId);
                Assert.Equal(1, dong[0].Version);
                Assert.Equal(0, dong[0].Attempts);
                Assert.Null(dong[0].NextAttemptAt);

                await SuaAsync(cs, id, p => p.TamDung(DateTimeOffset.UtcNow));
                dong = await HangDoiAsync(cs);
                Assert.Single(dong);
                Assert.Equal(2, dong[0].Version);

                await SuaAsync(cs, id, p => p.TiepTuc(DateTimeOffset.UtcNow));
                dong = await HangDoiAsync(cs);
                Assert.Single(dong);
                Assert.Equal(3, dong[0].Version);
            }
        }

        [PostgresFact]
        public async Task Doi_dot_thu_bai_cung_tang_version_cua_du_an()
        {
            await using (DbTam tam = await NhanBanAsync())
            {
                string cs = tam.ChuoiKetNoi;
                Guid id = await TaoDangChayAsync(cs);

                using (ProjectDbContext db = TaoDb(cs))
                {
                    CollectionRound dot = await db.CollectionRounds.FirstAsync(c => c.ProjectId == id);
                    dot.DongThuBai("ket_thuc_som");
                    await db.SaveChangesAsync();
                }

                MucDongBoTimKiem? dong = await DongAsync(cs, id);
                Assert.NotNull(dong);
                Assert.Equal(2, dong!.Version);
            }
        }

        [PostgresFact]
        public async Task Xoa_du_an_van_con_dong_hang_doi_de_xoa_khoi_index()
        {
            await using (DbTam tam = await NhanBanAsync())
            {
                string cs = tam.ChuoiKetNoi;
                Guid id = await TaoDangChayAsync(cs);

                using (ProjectDbContext db = TaoDb(cs))
                {
                    LabelingProject p = await db.Projects.FirstAsync(x => x.Id == id);
                    db.Projects.Remove(p);
                    await db.SaveChangesAsync();
                    Assert.False(await db.Projects.AnyAsync(x => x.Id == id));
                }

                MucDongBoTimKiem? dong = await DongAsync(cs, id);
                Assert.NotNull(dong);
                Assert.Equal(2, dong!.Version);
            }
        }

        [PostgresFact]
        public async Task Luu_thu_khac_khong_dung_den_du_an_thi_khong_chen_hang_doi()
        {
            await using (DbTam tam = await NhanBanAsync())
            {
                string cs = tam.ChuoiKetNoi;
                using (ProjectDbContext db = TaoDb(cs))
                {
                    db.ProcessedEvents.Add(Crowd.BuildingBlocks.Persistence.Idempotency.ProcessedEvent.Tao(Guid.NewGuid(), "x", DateTimeOffset.UtcNow));
                    await db.SaveChangesAsync();
                }

                Assert.Empty(await HangDoiAsync(cs));
            }
        }

        [PostgresFact]
        public async Task Rollback_transaction_ngoai_thi_khong_con_dong_hang_doi_commit_thi_co()
        {
            await using (DbTam tam = await NhanBanAsync())
            {
                string cs = tam.ChuoiKetNoi;

                using (ProjectDbContext db = TaoDb(cs))
                using (IDbContextTransaction tx = await db.Database.BeginTransactionAsync())
                {
                    LabelingProject p = LabelingProject.Tao(
                        Guid.NewGuid(), "Se rollback", null, Modalities.Image, ProjectVisibility.Public,
                        DateTimeOffset.UtcNow, QuyDinhMau.DuAn);
                    db.Projects.Add(p);
                    await db.SaveChangesAsync();
                    await tx.RollbackAsync();
                }

                Assert.Empty(await HangDoiAsync(cs));

                Guid giu;
                using (ProjectDbContext db = TaoDb(cs))
                using (IDbContextTransaction tx = await db.Database.BeginTransactionAsync())
                {
                    LabelingProject p = LabelingProject.Tao(
                        Guid.NewGuid(), "Se commit", null, Modalities.Image, ProjectVisibility.Public,
                        DateTimeOffset.UtcNow, QuyDinhMau.DuAn);
                    db.Projects.Add(p);
                    await db.SaveChangesAsync();
                    await tx.CommitAsync();
                    giu = p.Id;
                }

                MucDongBoTimKiem? dong = await DongAsync(cs, giu);
                Assert.NotNull(dong);
                Assert.Equal(1, dong!.Version);
            }
        }

        [PostgresFact]
        public async Task Luu_dong_bo_cung_chay_duoc_va_chen_hang_doi()
        {
            await using (DbTam tam = await NhanBanAsync())
            {
                string cs = tam.ChuoiKetNoi;
                Guid id;
                using (ProjectDbContext db = TaoDb(cs))
                {
                    LabelingProject p = LabelingProject.Tao(
                        Guid.NewGuid(), "Dong bo", null, Modalities.Image, ProjectVisibility.Public,
                        DateTimeOffset.UtcNow, QuyDinhMau.DuAn);
                    db.Projects.Add(p);
                    id = p.Id;
                    db.SaveChanges();
                }

                Assert.Equal(1, (await DongAsync(cs, id))!.Version);
            }
        }

        [PostgresFact]
        public async Task Gop_the_bang_sql_tho_chen_dung_cac_du_an_bi_doi_vao_hang_doi()
        {
            await using (DbTam tam = await NhanBanAsync())
            {
                string cs = tam.ChuoiKetNoi;
                Guid a = await TaoDangChayAsync(cs, "y-te");
                Guid b = await TaoDangChayAsync(cs, "y-te");
                Guid c = await TaoDangChayAsync(cs, "xe-co");

                using (ProjectDbContext db = TaoDb(cs))
                {
                    int so = await db.Database.ExecuteSqlRawAsync(ProjectService.GopLinhVucSql, new object[] { "y-te", "suc-khoe" });
                    Assert.Equal(2, so);
                }

                Assert.Equal(2, (await DongAsync(cs, a))!.Version);
                Assert.Equal(2, (await DongAsync(cs, b))!.Version);
                Assert.Equal(1, (await DongAsync(cs, c))!.Version);

                // Khong du an nao chua the nay nua → khong chen gi them.
                using (ProjectDbContext db = TaoDb(cs))
                {
                    Assert.Equal(0, await db.Database.ExecuteSqlRawAsync(ProjectService.GopLinhVucSql, new object[] { "y-te", "suc-khoe" }));
                    // Ngon ngu: khong du an nao co ma "ko" → 0.
                    Assert.Equal(0, await db.Database.ExecuteSqlRawAsync(ProjectService.GopNgonNguSql, new object[] { "ko", "vi" }));
                }

                Assert.Equal(2, (await DongAsync(cs, a))!.Version);
            }
        }

        // ------------------------------------------------------------------ xoa theo version, lui dan

        [PostgresFact]
        public async Task Xoa_dong_chi_khi_version_van_la_ban_da_doc()
        {
            await using (DbTam tam = await NhanBanAsync())
            {
                string cs = tam.ChuoiKetNoi;
                Guid id = await TaoDangChayAsync(cs);

                using (ProjectDbContext db = TaoDb(cs))
                {
                    List<DongCanDongBo> nhan = await HangDoiTimKiem.NhanAsync(db, 500, TimeSpan.FromMinutes(2), CancellationToken.None);
                    Assert.Single(nhan);
                    Assert.Equal(1, nhan[0].Version);

                    // Du an doi trong luc "dang ghi" → version 2.
                    await HangDoiTimKiem.GhiAsync(db, new List<Guid> { id }, CancellationToken.None);

                    Assert.Equal(0, await HangDoiTimKiem.XongAsync(db, nhan, CancellationToken.None));
                    MucDongBoTimKiem? con = await DongAsync(cs, id);
                    Assert.NotNull(con);
                    Assert.Equal(2, con!.Version);
                    // Du an doi dat lai "den han ngay" (khong bi han nhan tam cua lan nhan truoc giu lai).
                    Assert.Null(con.NextAttemptAt);

                    List<DongCanDongBo> nhanLai = await HangDoiTimKiem.NhanAsync(db, 500, TimeSpan.FromMinutes(2), CancellationToken.None);
                    Assert.Single(nhanLai);
                    Assert.Equal(2, nhanLai[0].Version);
                    Assert.Equal(1, await HangDoiTimKiem.XongAsync(db, nhanLai, CancellationToken.None));
                }

                Assert.Null(await DongAsync(cs, id));
            }
        }

        [PostgresFact]
        public async Task Lui_dan_5_giay_nhan_doi_toi_da_5_phut_va_khong_ghi_de_du_an_vua_doi()
        {
            await using (DbTam tam = await NhanBanAsync())
            {
                string cs = tam.ChuoiKetNoi;
                Guid id = await TaoDangChayAsync(cs);
                using (ProjectDbContext db = TaoDb(cs))
                {
                    List<DongCanDongBo> nhan = await HangDoiTimKiem.NhanAsync(db, 500, TimeSpan.FromMinutes(2), CancellationToken.None);
                    Assert.Equal(1, await HangDoiTimKiem.LoiAsync(db, nhan, CancellationToken.None));
                    MucDongBoTimKiem? d = await DongAsync(cs, id);
                    Assert.Equal(1, d!.Attempts);
                    double giay = await db.Database.SqlQuery<double>($"SELECT EXTRACT(EPOCH FROM (next_attempt_at - now()))::float8 AS \"Value\" FROM search_sync_queue").SingleAsync();
                    Assert.InRange(giay, 3, 5.5);

                    // Da loi rat nhieu lan: tran 300 giay, khong bao gio bo cuoc (dong van o do).
                    await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE search_sync_queue SET attempts = 50");
                    Assert.Equal(1, await HangDoiTimKiem.LoiAsync(db, nhan, CancellationToken.None));
                    giay = await db.Database.SqlQuery<double>($"SELECT EXTRACT(EPOCH FROM (next_attempt_at - now()))::float8 AS \"Value\" FROM search_sync_queue").SingleAsync();
                    Assert.InRange(giay, 295, 300.5);
                    Assert.Equal(51, (await DongAsync(cs, id))!.Attempts);

                    // Du an doi (version 2) → ghi loi cua ban cu bi bo qua, dong ve "den han ngay".
                    await HangDoiTimKiem.GhiAsync(db, new List<Guid> { id }, CancellationToken.None);
                    Assert.Equal(0, await HangDoiTimKiem.LoiAsync(db, nhan, CancellationToken.None));
                    MucDongBoTimKiem? sau = await DongAsync(cs, id);
                    Assert.Equal(0, sau!.Attempts);
                    Assert.Null(sau.NextAttemptAt);
                }
            }
        }

        // ------------------------------------------------------------------ mot vong dong bo

        [PostgresFact]
        public async Task Vong_dong_bo_ghi_du_an_dang_nhan_bai_xoa_du_an_het_nhan_va_du_an_da_bi_xoa_roi_don_hang_doi()
        {
            await using (DbTam tam = await NhanBanAsync())
            {
                string cs = tam.ChuoiKetNoi;
                Guid dangChay = await TaoDangChayAsync(cs);
                Guid tamDung = await TaoDangChayAsync(cs);
                Guid daXoa = await TaoDangChayAsync(cs);
                await SuaAsync(cs, tamDung, p => p.TamDung(DateTimeOffset.UtcNow));
                using (ProjectDbContext db = TaoDb(cs))
                {
                    db.Projects.Remove(await db.Projects.FirstAsync(x => x.Id == daXoa));
                    await db.SaveChangesAsync();
                }

                GhiGia es = new GhiGia();
                KetQuaVongDongBo kq;
                using (ProjectDbContext db = TaoDb(cs))
                {
                    kq = await TaoService(db, es).MotVongAsync(CancellationToken.None);
                }

                Assert.Equal(3, kq.DaNhan);
                Assert.Equal(1, kq.DaGhi);
                Assert.Equal(2, kq.DaXoa);
                Assert.Equal(0, kq.GhiLoi);
                Assert.Equal(new[] { dangChay }, es.DaGhi.ToArray());
                Assert.Equal(new HashSet<Guid> { tamDung, daXoa }, new HashSet<Guid>(es.DaXoa));
                Assert.Empty(await HangDoiAsync(cs));

                // Tai lieu ghi: dung truong, khong est_minutes.
                Assert.False(es.TaiLieu[0].Nguon.ContainsKey("est_minutes"));
                Assert.Equal(dangChay.ToString(), es.TaiLieu[0].Nguon["id"]!.GetValue<string>());

                // Het viec: vong sau khong nhan gi, khong goi ES.
                int goi = es.SoLanGoi;
                using (ProjectDbContext db = TaoDb(cs))
                {
                    Assert.Equal(0, (await TaoService(db, es).MotVongAsync(CancellationToken.None)).DaNhan);
                }

                Assert.Equal(goi, es.SoLanGoi);
            }
        }

        [PostgresFact]
        public async Task Du_an_doi_trong_luc_dang_ghi_thi_dong_o_lai_va_vong_sau_ghi_lai_ban_moi()
        {
            await using (DbTam tam = await NhanBanAsync())
            {
                string cs = tam.ChuoiKetNoi;
                Guid id = await TaoDangChayAsync(cs);

                GhiGia es = new GhiGia();
                // Giua luc worker dang ghi ban "dang chay", nguoi thue tam dung du an.
                es.TrongLuc = async delegate
                {
                    es.TrongLuc = null;
                    await SuaAsync(cs, id, p => p.TamDung(DateTimeOffset.UtcNow));
                };

                using (ProjectDbContext db = TaoDb(cs))
                {
                    KetQuaVongDongBo kq = await TaoService(db, es).MotVongAsync(CancellationToken.None);
                    Assert.Equal(1, kq.DaGhi);
                }

                // Khong mat thay doi: dong con, version 2.
                MucDongBoTimKiem? dong = await DongAsync(cs, id);
                Assert.NotNull(dong);
                Assert.Equal(2, dong!.Version);

                using (ProjectDbContext db = TaoDb(cs))
                {
                    KetQuaVongDongBo kq = await TaoService(db, es).MotVongAsync(CancellationToken.None);
                    Assert.Equal(1, kq.DaNhan);
                    Assert.Equal(1, kq.DaXoa);
                }

                Assert.Contains(id, es.DaXoa);
                Assert.Empty(await HangDoiAsync(cs));
            }
        }

        [PostgresFact]
        public async Task Cum_tim_kiem_loi_thi_moi_dong_lui_dan_khong_nhan_lai_ngay_het_han_lui_thi_ghi_duoc()
        {
            await using (DbTam tam = await NhanBanAsync())
            {
                string cs = tam.ChuoiKetNoi;
                Guid id = await TaoDangChayAsync(cs);

                GhiGia es = new GhiGia { Sap = true };
                using (ProjectDbContext db = TaoDb(cs))
                {
                    await Assert.ThrowsAsync<TimKiemKhongSanSangException>(() => TaoService(db, es).MotVongAsync(CancellationToken.None));
                }

                MucDongBoTimKiem? dong = await DongAsync(cs, id);
                Assert.NotNull(dong);
                Assert.Equal(1, dong!.Attempts);
                Assert.NotNull(dong.NextAttemptAt);
                Assert.True(dong.NextAttemptAt > DateTimeOffset.UtcNow);

                // Chua den han lui: vong sau khong dung toi dong nay.
                es.Sap = false;
                using (ProjectDbContext db = TaoDb(cs))
                {
                    Assert.Equal(0, (await TaoService(db, es).MotVongAsync(CancellationToken.None)).DaNhan);
                }

                using (ProjectDbContext db = TaoDb(cs))
                {
                    await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE search_sync_queue SET next_attempt_at = now() - interval '1 second'");
                    KetQuaVongDongBo kq = await TaoService(db, es).MotVongAsync(CancellationToken.None);
                    Assert.Equal(1, kq.DaGhi);
                }

                Assert.Empty(await HangDoiAsync(cs));
            }
        }

        [PostgresFact]
        public async Task Bulk_loi_rieng_mot_dong_thi_chi_dong_do_lui()
        {
            await using (DbTam tam = await NhanBanAsync())
            {
                string cs = tam.ChuoiKetNoi;
                Guid tot = await TaoDangChayAsync(cs);
                Guid hong = await TaoDangChayAsync(cs);

                GhiGia es = new GhiGia();
                es.LoiRieng.Add(hong);
                using (ProjectDbContext db = TaoDb(cs))
                {
                    KetQuaVongDongBo kq = await TaoService(db, es).MotVongAsync(CancellationToken.None);
                    Assert.Equal(2, kq.DaNhan);
                    Assert.Equal(1, kq.DaGhi);
                    Assert.Equal(1, kq.GhiLoi);
                }

                List<MucDongBoTimKiem> con = await HangDoiAsync(cs);
                Assert.Single(con);
                Assert.Equal(hong, con[0].ProjectId);
                Assert.Equal(1, con[0].Attempts);
                Assert.True(con[0].NextAttemptAt > DateTimeOffset.UtcNow);
                Assert.Equal(new[] { tot }, es.DaGhi.ToArray());
            }
        }

        [PostgresFact]
        public async Task Hai_instance_khong_lay_trung_dong_dang_duoc_ban_kia_xu_ly()
        {
            await using (DbTam tam = await NhanBanAsync())
            {
                string cs = tam.ChuoiKetNoi;
                Guid id = await TaoDangChayAsync(cs);

                GhiGia esA = new GhiGia();
                GhiGia esB = new GhiGia();
                TaskCompletionSource<bool> daVao = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                TaskCompletionSource<bool> cho = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                esA.TrongLuc = async delegate
                {
                    daVao.TrySetResult(true);
                    await cho.Task;
                };

                using (ProjectDbContext dbA = TaoDb(cs))
                using (ProjectDbContext dbB = TaoDb(cs))
                {
                    Task<KetQuaVongDongBo> ban1 = TaoService(dbA, esA).MotVongAsync(CancellationToken.None);
                    await daVao.Task;

                    // Ban 1 dang ghi (dong dang giu han nhan tam): ban 2 khong lay.
                    KetQuaVongDongBo kqB = await TaoService(dbB, esB).MotVongAsync(CancellationToken.None);
                    Assert.Equal(0, kqB.DaNhan);
                    Assert.Equal(0, esB.SoLanGoi);

                    cho.SetResult(true);
                    Assert.Equal(1, (await ban1).DaGhi);
                }

                Assert.Equal(new[] { id }, esA.DaGhi.ToArray());
                Assert.Empty(await HangDoiAsync(cs));
            }
        }

        [PostgresFact]
        public async Task Nhan_toi_da_500_dong_moi_vong_theo_thu_tu_den_han()
        {
            await using (DbTam tam = await NhanBanAsync())
            {
                string cs = tam.ChuoiKetNoi;
                using (ProjectDbContext db = TaoDb(cs))
                {
                    List<Guid> ids = new List<Guid>();
                    for (int i = 0; i < 620; i++)
                    {
                        ids.Add(Guid.NewGuid());
                    }

                    await HangDoiTimKiem.GhiAsync(db, ids, CancellationToken.None);
                    List<DongCanDongBo> lo1 = await HangDoiTimKiem.NhanAsync(db, DongBoTimKiemService.SoDongMoiVong, TimeSpan.FromMinutes(2), CancellationToken.None);
                    Assert.Equal(500, lo1.Count);
                    List<DongCanDongBo> lo2 = await HangDoiTimKiem.NhanAsync(db, DongBoTimKiemService.SoDongMoiVong, TimeSpan.FromMinutes(2), CancellationToken.None);
                    Assert.Equal(120, lo2.Count);
                    Assert.Empty(lo1.Select(x => x.ProjectId).Intersect(lo2.Select(x => x.ProjectId)));
                    Assert.Empty(await HangDoiTimKiem.NhanAsync(db, DongBoTimKiemService.SoDongMoiVong, TimeSpan.FromMinutes(2), CancellationToken.None));
                }
            }
        }
    }
}
