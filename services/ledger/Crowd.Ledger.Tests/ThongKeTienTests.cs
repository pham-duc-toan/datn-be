using System;
using Crowd.BuildingBlocks.Auth.Internal;
using Crowd.Ledger.Api.Grpc;
using Grpc.Core;

namespace Crowd.Ledger.Tests
{
    /// <summary>
    /// So tien cho thong ke ngay cua admin (kien truc 3.57): ledger chi tra ngay DA KHEP doi soat — admin ghi mot dong moi
    /// ngay va khong sua, nen khong duoc nhan so chua chot.
    /// </summary>
    public sealed class ThongKeTienTests
    {
        private static readonly DateOnly HomQua = new DateOnly(2026, 12, 8);

        [Fact]
        public void Chua_co_lan_chuyen_nao_thi_moi_ngay_da_qua_deu_chot_bang_0()
        {
            Assert.Equal(HomQua, StatsSourceService.ChotToi(null, null, HomQua));
        }

        [Fact]
        public void Chua_khep_ngay_nao_thi_chi_chot_toi_truoc_lan_chuyen_dau()
        {
            Assert.Equal(new DateOnly(2026, 11, 30), StatsSourceService.ChotToi(new DateOnly(2026, 12, 1), null, HomQua));
        }

        [Fact]
        public void Chot_toi_ngay_da_khep_doi_soat()
        {
            Assert.Equal(new DateOnly(2026, 12, 6), StatsSourceService.ChotToi(new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 6), HomQua));
        }

        [Fact]
        public void Khong_bao_gio_qua_hom_qua()
        {
            Assert.Equal(HomQua, StatsSourceService.ChotToi(new DateOnly(2026, 12, 20), null, HomQua));
            Assert.Equal(HomQua, StatsSourceService.ChotToi(new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 9), HomQua));
        }

        [Fact]
        public void Hoi_ngay_chua_chot_thi_FailedPrecondition()
        {
            KhoangThongKe k = ThongKeNoiBo.DocKhoang("2026-12-05", "2026-12-07");
            ThongKeNoiBo.KiemDaChot(k, new DateOnly(2026, 12, 7));
            RpcException ex = Assert.Throws<RpcException>(() => ThongKeNoiBo.KiemDaChot(k, new DateOnly(2026, 12, 6)));
            Assert.Equal(StatusCode.FailedPrecondition, ex.StatusCode);
        }

        [Fact]
        public void Hom_qua_theo_gio_viet_nam()
        {
            // 17:30 UTC 08/12 = 00:30 gio VN 09/12 → hom qua la 08/12.
            Assert.Equal(new DateOnly(2026, 12, 8), ThongKeNoiBo.HomQua(new DateTimeOffset(2026, 12, 8, 17, 30, 0, TimeSpan.Zero)));
            Assert.Equal(new DateOnly(2026, 12, 7), ThongKeNoiBo.HomQua(new DateTimeOffset(2026, 12, 8, 16, 59, 0, TimeSpan.Zero)));
        }
    }
}
