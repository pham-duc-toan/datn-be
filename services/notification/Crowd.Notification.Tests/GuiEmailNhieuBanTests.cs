using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Notification.Api.Entities;
using Crowd.Notification.Api.Persistence;
using Crowd.Notification.Api.Services;
using Crowd.Notification.Api.Workers;
using Crowd.Settings;
using Crowd.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace Crowd.Notification.Tests
{
    /// <summary>
    /// Gui email khi chay NHIEU BAN / pod bi thay giua lo (kiem-nhieu-ban 5.8) tren Postgres THAT (can DATN_TEST_PG, khong co thi
    /// bo qua): email da gui khong gui lai, email chua gui duoc ban khac gui tiep, hai ban khong gui trung.
    /// </summary>
    public sealed class GuiEmailNhieuBanTests
    {
        private sealed class DongHoGia : TimeProvider
        {
            public DateTimeOffset BayGio { get; set; } = new DateTimeOffset(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);

            public override DateTimeOffset GetUtcNow()
            {
                return BayGio;
            }
        }

        /// <summary>Hom thu gia: ghi lai moi lan gui; co the dat "treo" hoac "huy" o email thu N de gia lap pod bi thay giua lo.</summary>
        private sealed class HomThuGia : IGuiEmail
        {
            private readonly object _khoa = new object();

            public List<string> DaGui { get; } = new List<string>();

            /// <summary>Email thu N (tinh tu 1) cua LAN GOI nay: nem OperationCanceledException (SIGTERM).</summary>
            public int HuyTaiThu { get; set; }

            /// <summary>Nguon huy cua worker: den email thu <see cref="HuyTaiThu"/> thi huy (nhu SIGTERM) roi nem OperationCanceledException.</summary>
            public CancellationTokenSource Huy { get; } = new CancellationTokenSource();

            /// <summary>Email thu N: treo vo han (pod chet dot ngot dung luc dang gui) — khong bao gio hoan tat.</summary>
            public int TreoTaiThu { get; set; }

            public int DaVaoThu { get; private set; }

            public TaskCompletionSource<bool> DaTreo { get; } = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            public async Task GuiAsync(string tu, string den, string tenNguoiNhan, string tieuDe, string noiDung, CancellationToken ct)
            {
                int thu;
                lock (_khoa)
                {
                    DaVaoThu++;
                    thu = DaVaoThu;
                }

                if (HuyTaiThu == thu)
                {
                    Huy.Cancel();
                    throw new OperationCanceledException(Huy.Token);
                }

                if (TreoTaiThu == thu)
                {
                    DaTreo.TrySetResult(true);
                    await Task.Delay(Timeout.Infinite, CancellationToken.None);
                }

                lock (_khoa)
                {
                    DaGui.Add(den);
                }
            }
        }

        private sealed class Moi : IAsyncDisposable
        {
            public DbTam Notification { get; set; } = null!;

            public DbTam Identity { get; set; } = null!;

            public ServiceProvider Sp { get; set; } = null!;

            public DongHoGia DongHo { get; } = new DongHoGia();

            public async ValueTask DisposeAsync()
            {
                await Sp.DisposeAsync();
                await Notification.DisposeAsync();
                await Identity.DisposeAsync();
            }
        }

        private static async Task<Moi> DungAsync(int soNguoi)
        {
            Moi m = new Moi();
            m.Notification = await PostgresTest.TaoDbAsync();
            m.Identity = await PostgresTest.TaoDbAsync();

            ServiceCollection dv = new ServiceCollection();
            dv.AddDbContext<NotificationDbContext>(o => o.UseNpgsql(m.Notification.ChuoiKetNoi));
            m.Sp = dv.BuildServiceProvider();

            using (IServiceScope scope = m.Sp.CreateScope())
            {
                await scope.ServiceProvider.GetRequiredService<NotificationDbContext>().Database.MigrateAsync();
            }

            // identity gia: view lien lac v_contacts (bang cung ten la du cho cau SELECT).
            await using (NpgsqlConnection c = new NpgsqlConnection(m.Identity.ChuoiKetNoi))
            {
                await c.OpenAsync();
                await using (NpgsqlCommand cmd = new NpgsqlCommand(
                    "CREATE TABLE v_contacts (user_id uuid PRIMARY KEY, email text NOT NULL, display_name text NOT NULL, roles text[] NOT NULL)", c))
                {
                    await cmd.ExecuteNonQueryAsync();
                }
            }

            return m;
        }

        private static List<Guid> NguoiNhan(int so)
        {
            // Tang dan de con tro phat chung (user_id > cursor) di dung thu tu.
            List<Guid> ds = new List<Guid>();
            for (int i = 1; i <= so; i++)
            {
                ds.Add(new Guid("10000000-0000-0000-0000-" + i.ToString("D12", System.Globalization.CultureInfo.InvariantCulture)));
            }

            return ds;
        }

        private static async Task ThemLienHeAsync(string chuoi, IEnumerable<Guid> ids)
        {
            await using (NpgsqlConnection c = new NpgsqlConnection(chuoi))
            {
                await c.OpenAsync();
                foreach (Guid id in ids)
                {
                    await using (NpgsqlCommand cmd = new NpgsqlCommand(
                        "INSERT INTO v_contacts (user_id, email, display_name, roles) VALUES (@u, @e, @n, ARRAY['labeler'])", c))
                    {
                        cmd.Parameters.AddWithValue("u", id);
                        cmd.Parameters.AddWithValue("e", id.ToString("N") + "@test.local");
                        cmd.Parameters.AddWithValue("n", "Nguoi " + id.ToString("N"));
                        await cmd.ExecuteNonQueryAsync();
                    }
                }
            }
        }

        private static EmailWorker TaoWorker(Moi m, HomThuGia thu, SettingsStore settings)
        {
            return new EmailWorker(
                m.Sp.GetRequiredService<IServiceScopeFactory>(),
                settings,
                thu,
                m.DongHo,
                new NguonLienHe(m.Identity.ChuoiKetNoi),
                NullLogger<EmailWorker>.Instance);
        }

        private static async Task ThemThongBaoAsync(Moi m, IEnumerable<Guid> nguoi)
        {
            using (IServiceScope scope = m.Sp.CreateScope())
            {
                NotificationDbContext db = scope.ServiceProvider.GetRequiredService<NotificationDbContext>();
                foreach (Guid u in nguoi)
                {
                    db.ThongBaos.Add(ThongBao.Tao(u, LoaiThongBao.HeThong, new NoiDung("Tieu de", "Noi dung", null), true, m.DongHo.BayGio));
                }

                await db.SaveChangesAsync();
            }
        }

        [PostgresFact]
        public async Task Pod_bi_thay_giua_lo_email_da_gui_khong_gui_lai_phan_con_lai_ban_khac_gui_tiep()
        {
            await using (Moi m = await DungAsync(5))
            {
                List<Guid> nguoi = NguoiNhan(5);
                await ThemLienHeAsync(m.Identity.ChuoiKetNoi, nguoi);
                await ThemThongBaoAsync(m, nguoi);
                SettingsStore settings = new SettingsStore();

                // Pod A: gui duoc 2 email roi bi SIGTERM o email thu 3.
                HomThuGia thuA = new HomThuGia { HuyTaiThu = 3 };
                await Assert.ThrowsAsync<OperationCanceledException>(() => TaoWorker(m, thuA, settings).MotLoAsync(thuA.Huy.Token));
                Assert.Equal(2, thuA.DaGui.Count);

                // Pod B (thay the) chay NGAY: chi con 3 email chua gui — 2 email da gui KHONG gui lai.
                HomThuGia thuB = new HomThuGia();
                Assert.Equal(3, await TaoWorker(m, thuB, settings).MotLoAsync(CancellationToken.None));
                Assert.Equal(3, thuB.DaGui.Count);
                Assert.Empty(thuA.DaGui.Intersect(thuB.DaGui));
                Assert.Equal(5, thuA.DaGui.Concat(thuB.DaGui).Distinct().Count());

                // Khong con gi de gui.
                Assert.Equal(0, await TaoWorker(m, new HomThuGia(), settings).MotLoAsync(CancellationToken.None));
            }
        }

        [PostgresFact]
        public async Task Pod_chet_dot_ngot_giua_lo_ban_khac_chi_gui_tiep_sau_khi_het_han_thue()
        {
            await using (Moi m = await DungAsync(4))
            {
                List<Guid> nguoi = NguoiNhan(4);
                await ThemLienHeAsync(m.Identity.ChuoiKetNoi, nguoi);
                await ThemThongBaoAsync(m, nguoi);
                SettingsStore settings = new SettingsStore();

                // Pod A: gui 1 email roi treo o email thu 2 (chet dot ngot — khong chay doan don dep nao).
                HomThuGia thuA = new HomThuGia { TreoTaiThu = 2 };
                Task<int> banA = TaoWorker(m, thuA, settings).MotLoAsync(CancellationToken.None);
                await thuA.DaTreo.Task;
                Assert.Single(thuA.DaGui);

                // Pod B chay ngay: ca lo con lai dang duoc A giu (han thue) → khong gui trung.
                HomThuGia thuB = new HomThuGia();
                Assert.Equal(0, await TaoWorker(m, thuB, settings).MotLoAsync(CancellationToken.None));
                Assert.Empty(thuB.DaGui);

                // Het han thue (mac dinh 120 giay): B gui tiep 3 email chua duoc danh dau — email da gui cua A khong gui lai.
                m.DongHo.BayGio = m.DongHo.BayGio.AddSeconds(121);
                Assert.Equal(3, await TaoWorker(m, thuB, settings).MotLoAsync(CancellationToken.None));
                Assert.Equal(3, thuB.DaGui.Count);
                Assert.Empty(thuA.DaGui.Intersect(thuB.DaGui));
                GC.KeepAlive(banA);
            }
        }

        [PostgresFact]
        public async Task Hai_ban_cung_gui_cung_luc_khong_nguoi_nao_nhan_hai_email()
        {
            await using (Moi m = await DungAsync(20))
            {
                List<Guid> nguoi = NguoiNhan(20);
                await ThemLienHeAsync(m.Identity.ChuoiKetNoi, nguoi);
                await ThemThongBaoAsync(m, nguoi);
                SettingsStore settings = new SettingsStore();
                HomThuGia thu = new HomThuGia();

                // Hai worker (hai pod) cung chay nhieu vong song song tren cung hom thu.
                Func<Task> mot = async () =>
                {
                    EmailWorker w = TaoWorker(m, thu, settings);
                    for (int i = 0; i < 4; i++)
                    {
                        await w.MotLoAsync(CancellationToken.None);
                    }
                };
                await Task.WhenAll(mot(), mot());

                Assert.Equal(20, thu.DaGui.Count);
                Assert.Equal(20, thu.DaGui.Distinct().Count());
            }
        }

        [PostgresFact]
        public async Task Email_giao_dich_xac_thuc_dat_lai_mat_khau_cung_khong_gui_lai_khi_pod_bi_thay()
        {
            await using (Moi m = await DungAsync(0))
            {
                using (IServiceScope scope = m.Sp.CreateScope())
                {
                    NotificationDbContext db = scope.ServiceProvider.GetRequiredService<NotificationDbContext>();
                    for (int i = 1; i <= 4; i++)
                    {
                        db.EmailGiaoDichs.Add(EmailGiaoDich.Tao(Guid.NewGuid(), "u" + i + "@test.local", "U" + i, "Xac thuc email", "Link...", m.DongHo.BayGio));
                    }

                    await db.SaveChangesAsync();
                }

                SettingsStore settings = new SettingsStore();
                HomThuGia thuA = new HomThuGia { HuyTaiThu = 3 };
                await Assert.ThrowsAsync<OperationCanceledException>(() => TaoWorker(m, thuA, settings).MotLoGiaoDichAsync(thuA.Huy.Token));
                Assert.Equal(2, thuA.DaGui.Count);

                HomThuGia thuB = new HomThuGia();
                Assert.Equal(2, await TaoWorker(m, thuB, settings).MotLoGiaoDichAsync(CancellationToken.None));
                Assert.Empty(thuA.DaGui.Intersect(thuB.DaGui));
                Assert.Equal(4, thuA.DaGui.Concat(thuB.DaGui).Distinct().Count());
            }
        }

        [PostgresFact]
        public async Task Email_phat_chung_pod_bi_thay_giua_trang_tiep_tuc_tu_nguoi_ke_tiep()
        {
            await using (Moi m = await DungAsync(6))
            {
                List<Guid> nguoi = NguoiNhan(6);
                await ThemLienHeAsync(m.Identity.ChuoiKetNoi, nguoi);
                using (IServiceScope scope = m.Sp.CreateScope())
                {
                    NotificationDbContext db = scope.ServiceProvider.GetRequiredService<NotificationDbContext>();
                    db.ThongBaos.Add(ThongBao.TaoPhatChung(PhatChung.TatCa, LoaiThongBao.HeThong, new NoiDung("Bao tri", "Toi nay bao tri.", null), true, m.DongHo.BayGio));
                    await db.SaveChangesAsync();
                }

                SettingsStore settings = new SettingsStore();

                // Pod A: gui 3 nguoi dau roi bi SIGTERM o nguoi thu 4.
                HomThuGia thuA = new HomThuGia { HuyTaiThu = 4 };
                await Assert.ThrowsAsync<OperationCanceledException>(() => TaoWorker(m, thuA, settings).MotLoPhatChungAsync(thuA.Huy.Token));
                Assert.Equal(3, thuA.DaGui.Count);

                // Pod B: tiep tuc tu nguoi thu 4 (con tro da luu theo tung nguoi) — khong gui lai 3 nguoi dau.
                HomThuGia thuB = new HomThuGia();
                await TaoWorker(m, thuB, settings).MotLoPhatChungAsync(CancellationToken.None);
                Assert.Equal(3, thuB.DaGui.Count);
                Assert.Empty(thuA.DaGui.Intersect(thuB.DaGui));
                Assert.Equal(6, thuA.DaGui.Concat(thuB.DaGui).Distinct().Count());
            }
        }
    }
}
