using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Assistant.Api.Helpers;
using Crowd.Assistant.Api.Persistence;
using Crowd.Assistant.Api.Services;
using Crowd.Assistant.Api.Workers;
using Crowd.BuildingBlocks.Settings;
using Crowd.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Crowd.Assistant.Tests
{
    /// <summary>Ten / ngay phan vung — thuan, khong can Postgres.</summary>
    public sealed class TenPhanVungTests
    {
        [Fact]
        public void Ten_phan_vung_theo_ngay_utc()
        {
            Assert.Equal("messages_p20261215", PhanVungTinNhan.Ten(new DateOnly(2026, 12, 15)));
            Assert.Equal("messages_p20260102", PhanVungTinNhan.Ten(new DateOnly(2026, 1, 2)));
        }

        [Fact]
        public void Doc_ngay_chi_nhan_dung_mau_messages_p_va_tam_chu_so_hop_le()
        {
            DateOnly ngay;
            Assert.True(PhanVungTinNhan.TryDocNgay("messages_p20261215", out ngay));
            Assert.Equal(new DateOnly(2026, 12, 15), ngay);

            foreach (string? la in new string?[]
            {
                null, "", "messages", "messages_p", "messages_p2026121", "messages_p202612155", "messages_p2026-12-1",
                "messages_pabcdefgh", "messages_p20261399", "messages_p20260230", "Messages_p20261215", "xmessages_p20261215",
                "messages_archive", "messages_p20261215_old", "messages_p２０２６１２１５",
            })
            {
                Assert.False(PhanVungTinNhan.TryDocNgay(la, out ngay), "Khong duoc nhan ten: " + la);
            }
        }

        [Fact]
        public void Tao_san_tu_hom_nay_den_hom_nay_cong_ba_ngay_qua_thang_va_nam()
        {
            IReadOnlyList<DateOnly> ds = PhanVungTinNhan.NgayCanCo(new DateOnly(2026, 12, 30));
            Assert.Equal(
                new DateOnly[] { new DateOnly(2026, 12, 30), new DateOnly(2026, 12, 31), new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 2) },
                ds.ToArray());
        }

        [Fact]
        public void Moc_giu_la_hom_nay_tru_so_ngay_giu()
        {
            Assert.Equal(new DateOnly(2026, 11, 15), PhanVungTinNhan.MocGiu(new DateOnly(2026, 12, 15), 30));
            Assert.Equal(new DateTimeOffset(2026, 11, 15, 0, 0, 0, TimeSpan.Zero), PhanVungTinNhan.MocGiuGio(new DateOnly(2026, 12, 15), 30));
        }

        [Fact]
        public void Hom_nay_utc_khong_theo_mui_gio_cua_gio_dua_vao()
        {
            // 23:30 gio Viet Nam ngay 15 = 16:30 UTC ngay 15; 02:00 gio Viet Nam ngay 16 = 19:00 UTC ngay 15.
            Assert.Equal(new DateOnly(2026, 12, 15), PhanVungTinNhan.HomNayUtc(new DateTimeOffset(2026, 12, 16, 2, 0, 0, TimeSpan.FromHours(7))));
        }

        [Fact]
        public void Con_tro_phan_trang_ma_hoa_roi_giai_ra_dung_va_tu_choi_chuoi_xau()
        {
            DateTimeOffset t = new DateTimeOffset(2026, 12, 15, 8, 30, 15, TimeSpan.Zero).AddTicks(1230);
            Guid id = Guid.NewGuid();
            string ma = ConTroPhanTrang.Ma(t, id);

            DateTimeOffset t2;
            Guid id2;
            Assert.True(ConTroPhanTrang.TryGiai(ma, out t2, out id2));
            Assert.Equal(t, t2);
            Assert.Equal(id, id2);

            foreach (string? xau in new string?[] { null, "", "***", "YWJj", ConTroPhanTrang.Ma(t, id).Substring(0, 5) })
            {
                Assert.False(ConTroPhanTrang.TryGiai(xau, out t2, out id2), "Khong duoc nhan con tro: " + xau);
            }
        }

        [Fact]
        public void Tieu_de_gop_khoang_trang_cat_60_ky_tu_khong_dut_doi_thay_the()
        {
            Assert.Equal("a b c", TieuDeCuoc.Tao("  a\n b\t\tc  "));
            Assert.Equal(60, TieuDeCuoc.Tao(new string('x', 200)).Length);

            // Ky tu ngoai BMP (2 don vi): khong cat doi o vi tri 60.
            string emoji = new string('x', 59) + "😀😀";
            string tieuDe = TieuDeCuoc.Tao(emoji);
            Assert.Equal(new string('x', 59), tieuDe);
        }
    }

    /// <summary>PhanVungWorker / QuanLyPhanVung tren Postgres THAT (can DATN_TEST_PG, khong co thi bo qua).</summary>
    public sealed class PhanVungTests
    {
        private static async Task<List<string>> PhanVungHienCoAsync(MoiTruongTest m)
        {
            return await m.DanhSachAsync(
                "SELECT c.relname FROM pg_inherits i JOIN pg_class c ON c.oid = i.inhrelid WHERE i.inhparent = 'messages'::regclass ORDER BY 1");
        }

        private static PhanVungWorker TaoWorker(MoiTruongTest m)
        {
            return new PhanVungWorker(
                m.Sp.GetRequiredService<IServiceScopeFactory>(),
                m.Sp.GetRequiredService<QuanLyPhanVung>(),
                m.Settings,
                NullLogger<PhanVungWorker>.Instance);
        }

        private static async Task ChoGiaTriAsync(MoiTruongTest m, string key, string json)
        {
            m.Settings.ApDung(key, json, DateTimeOffset.UtcNow.Ticks);
            await Task.CompletedTask;
        }

        [PostgresFact]
        public async Task Khoi_dong_tao_du_phan_vung_hom_nay_den_hom_nay_cong_ba_chay_hai_lan_khong_loi()
        {
            await using (MoiTruongTest m = await MoiTruongTest.TaoAsync())
            {
                string[] mong = new string[] { "messages_p20261215", "messages_p20261216", "messages_p20261217", "messages_p20261218" };
                Assert.Equal(mong, (await PhanVungHienCoAsync(m)).ToArray());

                int taoThem;
                using (IServiceScope scope = m.Sp.CreateScope())
                {
                    AssistantDbContext db = scope.ServiceProvider.GetRequiredService<AssistantDbContext>();
                    taoThem = await m.Sp.GetRequiredService<QuanLyPhanVung>().TaoTruocAsync(db, CancellationToken.None);
                }

                Assert.Equal(0, taoThem);
                Assert.Equal(mong, (await PhanVungHienCoAsync(m)).ToArray());
            }
        }

        [PostgresFact]
        public async Task Moi_luot_don_them_phan_vung_cho_ngay_moi_khi_sang_ngay()
        {
            await using (MoiTruongTest m = await MoiTruongTest.TaoAsync())
            {
                PhanVungWorker w = TaoWorker(m);
                KetQuaDonPhanVung? kq = await w.ChayMotLuotAsync(CancellationToken.None);
                Assert.NotNull(kq);
                Assert.Equal(0, kq!.PhanVungTao);

                m.DongHo.Tang(TimeSpan.FromDays(2));
                kq = await w.ChayMotLuotAsync(CancellationToken.None);
                Assert.Equal(2, kq!.PhanVungTao);
                Assert.Contains("messages_p20261220", await PhanVungHienCoAsync(m));

                // Chay lai khong tao them, khong loi.
                kq = await w.ChayMotLuotAsync(CancellationToken.None);
                Assert.Equal(0, kq!.PhanVungTao);
            }
        }

        [PostgresFact]
        public async Task Bo_dung_phan_vung_qua_han_theo_retention_days_va_khong_dung_toi_bang_ten_la()
        {
            await using (MoiTruongTest m = await MoiTruongTest.TaoAsync())
            {
                // Hom nay 15/12, giu 30 ngay → moc 15/11: p20261114 bi bo, p20261115 con.
                foreach (string ngay in new string[] { "20261001", "20261113", "20261114", "20261115", "20261120" })
                {
                    string tu = ngay.Substring(0, 4) + "-" + ngay.Substring(4, 2) + "-" + ngay.Substring(6, 2);
                    await m.LenhAsync("CREATE TABLE messages_p" + ngay + " PARTITION OF messages FOR VALUES FROM ('" + tu
                        + " 00:00:00+00') TO ('" + tu + " 23:59:59+00')");
                }

                // Ten la: phan vung gan tay khong dung mau, bang rieng le trung mau ten nhung khong phai phan vung, bang khac han.
                await m.LenhAsync("CREATE TABLE messages_archive PARTITION OF messages FOR VALUES FROM ('2020-01-01 00:00:00+00') TO ('2020-01-02 00:00:00+00')");
                await m.LenhAsync("CREATE TABLE messages_p20200101 (id int)");
                await m.LenhAsync("CREATE TABLE messages_pabcdefgh (id int)");
                await m.LenhAsync("CREATE TABLE ghi_chu_cu (id int)");
                await m.LenhAsync("INSERT INTO messages_p20200101 VALUES (1)");

                KetQuaDonPhanVung? kq = await TaoWorker(m).ChayMotLuotAsync(CancellationToken.None);
                Assert.NotNull(kq);
                Assert.Equal(3, kq!.PhanVungBo);

                List<string> con = await PhanVungHienCoAsync(m);
                Assert.DoesNotContain("messages_p20261001", con);
                Assert.DoesNotContain("messages_p20261113", con);
                Assert.DoesNotContain("messages_p20261114", con);
                Assert.Contains("messages_p20261115", con);
                Assert.Contains("messages_p20261120", con);
                Assert.Contains("messages_p20261215", con);
                Assert.Contains("messages_archive", con);

                // Bang la con nguyen, ke ca du lieu.
                Assert.Equal(1, await m.DemAsync("SELECT count(*) FROM messages_p20200101"));
                Assert.Equal(0, await m.DemAsync("SELECT count(*) FROM messages_pabcdefgh"));
                Assert.Equal(0, await m.DemAsync("SELECT count(*) FROM ghi_chu_cu"));
            }
        }

        [PostgresFact]
        public async Task Doi_retention_days_thi_luot_don_sau_theo_so_ngay_moi()
        {
            await using (MoiTruongTest m = await MoiTruongTest.TaoAsync())
            {
                await m.LenhAsync("CREATE TABLE messages_p20261201 PARTITION OF messages FOR VALUES FROM ('2026-12-01 00:00:00+00') TO ('2026-12-02 00:00:00+00')");
                PhanVungWorker w = TaoWorker(m);

                // Mac dinh 30 ngay: p20261201 con (moc 15/11).
                KetQuaDonPhanVung? kq = await w.ChayMotLuotAsync(CancellationToken.None);
                Assert.Equal(0, kq!.PhanVungBo);

                // Giu 7 ngay: moc 8/12 → bo p20261201.
                await ChoGiaTriAsync(m, SettingKeys.AssistantRetentionDays, "7");
                kq = await w.ChayMotLuotAsync(CancellationToken.None);
                Assert.Equal(1, kq!.PhanVungBo);
                Assert.DoesNotContain("messages_p20261201", await PhanVungHienCoAsync(m));
            }
        }

        [PostgresFact]
        public async Task Don_cuoc_tro_chuyen_het_han_theo_lo_va_giu_cuoc_con_han()
        {
            await using (MoiTruongTest m = await MoiTruongTest.TaoAsync())
            {
                // 2.500 cuoc cu (qua 1 lo xoa 1.000) + 3 cuoc con han: dung sat moc 15/11 00:00 UTC.
                await m.LenhAsync(@"
                    INSERT INTO conversations (id, user_id, role, created_at, last_message_at)
                    SELECT gen_random_uuid(), 'a0000000-0000-0000-0000-000000000001', 'labeler',
                           timestamptz '2026-10-01 00:00:00+00', timestamptz '2026-10-01 00:00:00+00' + (g || ' seconds')::interval
                    FROM generate_series(1, 2500) AS g");
                await m.LenhAsync(@"
                    INSERT INTO conversations (id, user_id, role, created_at, last_message_at) VALUES
                    ('c0000000-0000-0000-0000-000000000001', 'a0000000-0000-0000-0000-000000000001', 'labeler', '2026-11-14 12:00:00+00', '2026-11-14 23:59:59+00'),
                    ('c0000000-0000-0000-0000-000000000002', 'a0000000-0000-0000-0000-000000000001', 'labeler', '2026-11-15 00:00:00+00', '2026-11-15 00:00:00+00'),
                    ('c0000000-0000-0000-0000-000000000003', 'a0000000-0000-0000-0000-000000000001', 'labeler', '2026-12-14 00:00:00+00', '2026-12-14 00:00:00+00')");

                KetQuaDonPhanVung? kq = await TaoWorker(m).ChayMotLuotAsync(CancellationToken.None);

                Assert.Equal(2501, kq!.CuocXoa);
                Assert.Equal(2, await m.DemAsync("SELECT count(*) FROM conversations"));
                Assert.Equal(0, await m.DemAsync("SELECT count(*) FROM conversations WHERE id = 'c0000000-0000-0000-0000-000000000001'"));
            }
        }

        [PostgresFact]
        public async Task Ban_khac_dang_don_thi_bo_luot_khong_lam_gi()
        {
            await using (MoiTruongTest m = await MoiTruongTest.TaoAsync())
            {
                await m.LenhAsync("CREATE TABLE messages_p20260101 PARTITION OF messages FOR VALUES FROM ('2026-01-01 00:00:00+00') TO ('2026-01-02 00:00:00+00')");

                // Mot ket noi khac giu khoa tu van (nhu ban kia dang don).
                await using (NpgsqlConnection giu = new NpgsqlConnection(m.Db.ChuoiKetNoi))
                {
                    await giu.OpenAsync();
                    await using (NpgsqlCommand cmd = new NpgsqlCommand("SELECT pg_advisory_lock(@k)", giu))
                    {
                        cmd.Parameters.AddWithValue("k", QuanLyPhanVung.KhoaTuVanPhanVung);
                        await cmd.ExecuteScalarAsync();
                    }

                    KetQuaDonPhanVung? bo = await TaoWorker(m).ChayMotLuotAsync(CancellationToken.None);
                    Assert.Null(bo);
                    Assert.Contains("messages_p20260101", await PhanVungHienCoAsync(m));

                    // Tra khoa ro rang: ket noi tra ve pool khong dong phien that, khoa session se con.
                    await using (NpgsqlCommand tha = new NpgsqlCommand("SELECT pg_advisory_unlock(@k)", giu))
                    {
                        tha.Parameters.AddWithValue("k", QuanLyPhanVung.KhoaTuVanPhanVung);
                        await tha.ExecuteScalarAsync();
                    }
                }

                // Ban kia xong (da nha khoa): luot sau lam binh thuong.
                KetQuaDonPhanVung? kq = await TaoWorker(m).ChayMotLuotAsync(CancellationToken.None);
                Assert.NotNull(kq);
                Assert.Equal(1, kq!.PhanVungBo);
            }
        }

        [PostgresFact]
        public async Task Ghi_tin_vao_ngay_chua_co_phan_vung_thi_loi_nen_khong_co_phan_vung_default()
        {
            await using (MoiTruongTest m = await MoiTruongTest.TaoAsync())
            {
                Guid cuoc = await m.TaoCuocAsync(m.NguoiA, "labeler");

                // Het 3 ngay tao truoc ma worker khong chay: tin ghi vao ngay moi phai loi, khong am tham roi vao phan vung nao khac.
                m.DongHo.Tang(TimeSpan.FromDays(5));
                await Assert.ThrowsAnyAsync<Exception>(() => m.GuiAsync(m.NguoiA, cuoc, Guid.NewGuid(), "cau"));
                Assert.Equal(0, await m.DemAsync("SELECT count(*) FROM messages"));
                Assert.Equal(0, await m.DemAsync("SELECT count(*) FROM pg_inherits i WHERE i.inhparent = 'messages'::regclass AND i.inhrelid::regclass::text LIKE '%default%'"));
            }
        }
    }
}
