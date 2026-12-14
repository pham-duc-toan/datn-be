using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Reco.Api.Services;
using Crowd.Reco.Api.Workers;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Xunit;

namespace Crowd.Reco.Tests
{
    /// <summary>
    /// Danh muc RAM theo tung ban reco (kiem-nhieu-ban): moi ban tu nghe event doi danh muc qua queue rieng va chi DANH DAU
    /// nap lai. Test phan danh dau / gop / loc loai event, khong can RabbitMQ.
    /// </summary>
    public sealed class NapLaiCatalogTests
    {
        private sealed class DemNapLai : INapLaiCatalog
        {
            public int So;

            public void YeuCauNapLai()
            {
                So = So + 1;
            }
        }

        private static CatalogReloadListener TaoListener(DemNapLai dem)
        {
            return new CatalogReloadListener(dem, Options.Create(new RabbitMqOptions()), NullLogger<CatalogReloadListener>.Instance);
        }

        [Fact]
        public async Task Dat_roi_Cho_tra_ve_ngay_va_ha_co()
        {
            using (TinHieuNapLai t = new TinHieuNapLai())
            {
                t.Dat();
                Assert.True(await t.ChoAsync(TimeSpan.FromSeconds(5), CancellationToken.None));
                // Co da ha: lan cho tiep theo het gio.
                Assert.False(await t.ChoAsync(TimeSpan.FromMilliseconds(30), CancellationToken.None));
            }
        }

        [Fact]
        public async Task Nhieu_lan_Dat_lien_tiep_chi_tinh_mot_yeu_cau()
        {
            using (TinHieuNapLai t = new TinHieuNapLai())
            {
                t.Dat();
                t.Dat();
                t.Dat();
                Assert.True(await t.ChoAsync(TimeSpan.FromSeconds(5), CancellationToken.None));
                Assert.False(await t.ChoAsync(TimeSpan.FromMilliseconds(30), CancellationToken.None));
            }
        }

        [Fact]
        public async Task Dang_cho_thi_Dat_danh_thuc_ngay()
        {
            using (TinHieuNapLai t = new TinHieuNapLai())
            {
                Task<bool> cho = t.ChoAsync(TimeSpan.FromSeconds(10), CancellationToken.None);
                Assert.False(cho.IsCompleted);
                t.Dat();
                Assert.True(await cho);
            }
        }

        [Fact]
        public async Task Khong_co_yeu_cau_thi_het_gio_tra_false()
        {
            using (TinHieuNapLai t = new TinHieuNapLai())
            {
                Assert.False(await t.ChoAsync(TimeSpan.FromMilliseconds(30), CancellationToken.None));
            }
        }

        [Fact]
        public void Dat_sau_khi_dispose_khong_nem()
        {
            TinHieuNapLai t = new TinHieuNapLai();
            t.Dispose();
            Assert.Null(Record.Exception(() => t.Dat()));
        }

        [Theory]
        [InlineData("project.published")]
        [InlineData("project.paused")]
        [InlineData("project.resumed")]
        [InlineData("project.cancelled")]
        [InlineData("project.collection_finished")]
        public void Nam_loai_event_doi_danh_muc_deu_danh_dau_nap_lai(string routingKey)
        {
            DemNapLai dem = new DemNapLai();
            CatalogReloadListener l = TaoListener(dem);
            Assert.True(l.XuLyTin(routingKey));
            Assert.Equal(1, dem.So);
        }

        [Theory]
        [InlineData("project.completed")]
        [InlineData("attempt.submitted")]
        [InlineData("")]
        [InlineData(null)]
        public void Loai_event_khac_khong_danh_dau(string? routingKey)
        {
            DemNapLai dem = new DemNapLai();
            CatalogReloadListener l = TaoListener(dem);
            Assert.False(l.XuLyTin(routingKey));
            Assert.Equal(0, dem.So);
        }

        [Fact]
        public void Danh_sach_binding_la_dung_nam_loai()
        {
            Assert.Equal(5, CatalogReloadListener.LoaiSuKien.Length);
        }

        [Fact]
        public void Queue_rieng_moi_lan_chay_mot_ten_va_co_ten_may()
        {
            string a = CatalogReloadListener.TenQueueCuaBan("Reco-Pod-1", Guid.NewGuid());
            string b = CatalogReloadListener.TenQueueCuaBan("Reco-Pod-1", Guid.NewGuid());
            string c = CatalogReloadListener.TenQueueCuaBan("reco-pod-2", Guid.Parse("00000000-0000-0000-0000-000000000000"));
            Assert.NotEqual(a, b);
            Assert.StartsWith("reco-svc.catalog-refresh.reco-pod-1.", a);
            Assert.Equal("reco-svc.catalog-refresh.reco-pod-2.00000000", c);
        }
    }
}
