using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.KafkaEvents;
using Crowd.BuildingBlocks.Persistence.Consumers;

namespace Crowd.BuildingBlocks.KafkaEvents.Tests
{
    /// <summary>
    /// Vong xu ly mot ban ghi Kafka (kien truc 3.75) — ngu nghia ba loai ket qua giu nhu EventConsumer RabbitMQ (3.29 + 3.74):
    /// bo qua / ca ky thuat / loi; CSDL sap thi cho (khong tinh lan, khong bo ban ghi), loi mai khi CSDL song thi .dlt.
    /// </summary>
    public sealed class BoXuLyBanGhiTests
    {
        /// <summary>Do dem cac lan goi de kiem chung.</summary>
        private sealed class Do
        {
            public int XuLy;
            public int BaoCa;
            public int KiemTraDb;
            public int ChoDb;
            public List<int> ChoThuLai = new List<int>();
            public CaKyThuat? CaDuocBao;
        }

        private static CaKyThuat Ca()
        {
            return new CaKyThuat { Loai = "tien_cong_link_khong_chi_duoc", TieuDe = "Khong tra duoc tien", MoTa = "mo ta" };
        }

        private static BoXuLyBanGhi Tao(
            Do d,
            Func<int, Task> xuLy,
            Func<int, bool>? dbSong = null,
            int soLanThuToiDa = 3,
            Func<Task>? baoCa = null)
        {
            return new BoXuLyBanGhi(
                async token =>
                {
                    d.XuLy++;
                    await xuLy(d.XuLy);
                },
                async (ca, token) =>
                {
                    d.BaoCa++;
                    d.CaDuocBao = ca;
                    if (baoCa != null)
                    {
                        await baoCa();
                    }
                },
                token =>
                {
                    d.KiemTraDb++;
                    return Task.FromResult(dbSong == null || dbSong(d.KiemTraDb));
                },
                token =>
                {
                    d.ChoDb++;
                    return Task.CompletedTask;
                },
                (lan, token) =>
                {
                    d.ChoThuLai.Add(lan);
                    return Task.CompletedTask;
                },
                soLanThuToiDa);
        }

        [Fact]
        public async Task Xu_ly_xong_thi_ket_cuc_xong_va_khong_cho_gi()
        {
            Do d = new Do();

            KetQuaBanGhi kq = await Tao(d, n => Task.CompletedTask).ChayAsync(CancellationToken.None);

            Assert.Equal(KetCucBanGhi.Xong, kq.KetCuc);
            Assert.Equal(1, d.XuLy);
            Assert.Equal(0, d.KiemTraDb);
            Assert.Empty(d.ChoThuLai);
        }

        [Fact]
        public async Task Loai_1_bo_qua_khong_thu_lai_khong_bao()
        {
            Do d = new Do();

            KetQuaBanGhi kq = await Tao(d, n => throw new BoQuaEventException("du an da xoa")).ChayAsync(CancellationToken.None);

            Assert.Equal(KetCucBanGhi.BoQua, kq.KetCuc);
            Assert.Equal("du an da xoa", kq.LyDo);
            Assert.Equal(1, d.XuLy);
            Assert.Equal(0, d.BaoCa);
        }

        [Fact]
        public async Task Loai_2_ca_ky_thuat_thi_bao_dung_mot_lan_roi_ket_thuc_khong_thu_lai()
        {
            Do d = new Do();

            KetQuaBanGhi kq = await Tao(d, n => throw new CaKyThuatException(Ca())).ChayAsync(CancellationToken.None);

            Assert.Equal(KetCucBanGhi.CaKyThuat, kq.KetCuc);
            Assert.Equal(1, d.XuLy);
            Assert.Equal(1, d.BaoCa);
            Assert.Equal("tien_cong_link_khong_chi_duoc", d.CaDuocBao!.Loai);
        }

        [Fact]
        public async Task Loai_2_bao_loi_thi_xu_ly_lai_ca_ban_ghi_khong_bo()
        {
            Do d = new Do();
            int lanBao = 0;

            KetQuaBanGhi kq = await Tao(
                d,
                n => throw new CaKyThuatException(Ca()),
                baoCa: () =>
                {
                    lanBao++;
                    return lanBao == 1 ? throw new InvalidOperationException("outbox loi") : Task.CompletedTask;
                }).ChayAsync(CancellationToken.None);

            Assert.Equal(KetCucBanGhi.CaKyThuat, kq.KetCuc);
            Assert.Equal(2, d.XuLy);
            Assert.Equal(2, d.BaoCa);
            Assert.Equal(new List<int> { 1 }, d.ChoThuLai);
        }

        [Fact]
        public async Task Loi_thoang_qua_thu_lai_gian_cach_roi_xong()
        {
            Do d = new Do();

            KetQuaBanGhi kq = await Tao(d, n => n < 3 ? throw new InvalidOperationException("loi tam") : Task.CompletedTask, soLanThuToiDa: 5)
                .ChayAsync(CancellationToken.None);

            Assert.Equal(KetCucBanGhi.Xong, kq.KetCuc);
            Assert.Equal(3, d.XuLy);
            Assert.Equal(new List<int> { 1, 2 }, d.ChoThuLai);
        }

        [Fact]
        public async Task Loi_mai_khi_csdl_song_het_lan_thu_thi_day_dlt_kem_ly_do()
        {
            Do d = new Do();

            KetQuaBanGhi kq = await Tao(d, n => throw new InvalidOperationException("du lieu hong"), soLanThuToiDa: 3).ChayAsync(CancellationToken.None);

            Assert.Equal(KetCucBanGhi.DayDlt, kq.KetCuc);
            Assert.Equal(3, d.XuLy);
            Assert.Equal(3, kq.SoLanThat);
            Assert.Contains("du lieu hong", kq.LyDo, StringComparison.Ordinal);
            Assert.IsType<InvalidOperationException>(kq.Loi);
            Assert.Equal(new List<int> { 1, 2 }, d.ChoThuLai);
            Assert.Equal(0, d.ChoDb);
        }

        [Fact]
        public async Task Csdl_sap_thi_cho_khong_tinh_lan_khong_day_dlt_roi_xu_ly_tiep_khi_song_lai()
        {
            Do d = new Do();

            // Moi lan hoi CSDL: 5 lan dau SAP, sau do song. Xu ly hong cho toi khi CSDL song lai.
            KetQuaBanGhi kq = await Tao(
                d,
                n => n <= 5 ? throw new InvalidOperationException("mat ket noi") : Task.CompletedTask,
                dbSong: lan => lan > 5,
                soLanThuToiDa: 2).ChayAsync(CancellationToken.None);

            Assert.Equal(KetCucBanGhi.Xong, kq.KetCuc);
            Assert.Equal(5, d.ChoDb);
            Assert.Equal(6, d.XuLy);
            Assert.Empty(d.ChoThuLai);
        }

        [Fact]
        public async Task Kiem_tra_csdl_nem_loi_cung_coi_la_csdl_sap()
        {
            Do d = new Do();
            int lan = 0;
            BoXuLyBanGhi bo = new BoXuLyBanGhi(
                token => ++lan < 3 ? throw new InvalidOperationException("loi") : Task.CompletedTask,
                (ca, token) => Task.CompletedTask,
                token => d.KiemTraDb++ < 2 ? throw new TimeoutException("khong toi duoc") : Task.FromResult(true),
                token =>
                {
                    d.ChoDb++;
                    return Task.CompletedTask;
                },
                (n, token) => Task.CompletedTask,
                3);

            KetQuaBanGhi kq = await bo.ChayAsync(CancellationToken.None);

            Assert.Equal(KetCucBanGhi.Xong, kq.KetCuc);
            Assert.Equal(2, d.ChoDb);
        }

        [Fact]
        public async Task Huy_giua_chung_thi_nem_huy_khong_phai_loi_xu_ly()
        {
            Do d = new Do();
            using (CancellationTokenSource cts = new CancellationTokenSource())
            {
                BoXuLyBanGhi bo = Tao(d, n =>
                {
                    cts.Cancel();
                    throw new OperationCanceledException(cts.Token);
                });

                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => bo.ChayAsync(cts.Token));
                Assert.Equal(1, d.XuLy);
                Assert.Equal(0, d.KiemTraDb);
            }
        }
    }
}
