using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Settings;

namespace Crowd.BuildingBlocks.Tests.Settings
{
    public sealed class ChoTheoSettingTests
    {
        private const string Khoa = "worker.interval";

        /// <summary>Setting gia: chu ky co dinh.</summary>
        private sealed class SettingGia : ISettings
        {
            private long _ticks;

            public SettingGia(TimeSpan chuKy)
            {
                _ticks = chuKy.Ticks;
            }

            public TimeSpan ThoiGian(string key)
            {
                return TimeSpan.FromTicks(Interlocked.Read(ref _ticks));
            }

            public bool DungSai(string key)
            {
                throw new NotSupportedException();
            }

            public int SoNguyen(string key)
            {
                throw new NotSupportedException();
            }

            public long SoLon(string key)
            {
                throw new NotSupportedException();
            }

            public double SoThuc(string key)
            {
                throw new NotSupportedException();
            }

            public string Chuoi(string key)
            {
                throw new NotSupportedException();
            }
        }

        /// <summary>
        /// Setting doi theo SO LAN DOC (khong theo gio): lan doc dau tra chu ky dau, tu lan hai tra chu ky moi. Mo phong
        /// admin doi setting ngay sau nhip dau ma khong phu thuoc may ban hay ranh (chay song song van tat dinh).
        /// </summary>
        private sealed class SettingDoiSauLanDau : ISettings
        {
            private readonly TimeSpan _dau;
            private readonly TimeSpan _sau;
            private int _soLanDoc;

            public SettingDoiSauLanDau(TimeSpan dau, TimeSpan sau)
            {
                _dau = dau;
                _sau = sau;
            }

            public int SoLanDoc
            {
                get { return Volatile.Read(ref _soLanDoc); }
            }

            public TimeSpan ThoiGian(string key)
            {
                return Interlocked.Increment(ref _soLanDoc) == 1 ? _dau : _sau;
            }

            public bool DungSai(string key)
            {
                throw new NotSupportedException();
            }

            public int SoNguyen(string key)
            {
                throw new NotSupportedException();
            }

            public long SoLon(string key)
            {
                throw new NotSupportedException();
            }

            public double SoThuc(string key)
            {
                throw new NotSupportedException();
            }

            public string Chuoi(string key)
            {
                throw new NotSupportedException();
            }
        }

        [Fact]
        public async Task Cho_du_chu_ky_khi_setting_khong_doi()
        {
            SettingGia s = new SettingGia(TimeSpan.FromMilliseconds(300));
            Stopwatch dh = Stopwatch.StartNew();

            await ChoTheoSetting.ChoAsync(s, Khoa, TimeSpan.FromMilliseconds(50), CancellationToken.None);

            Assert.True(dh.Elapsed >= TimeSpan.FromMilliseconds(290), dh.Elapsed.ToString());
        }

        [Fact]
        public async Task Rut_ngan_chu_ky_giua_chung_thi_ket_thuc_som()
        {
            // Lan doc dau: 30 giay; tu nhip sau admin da rut xuong 100 ms → xong o nhip ke, khong ngu not 30 giay.
            SettingDoiSauLanDau s = new SettingDoiSauLanDau(TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(100));
            Stopwatch dh = Stopwatch.StartNew();

            await ChoTheoSetting.ChoAsync(s, Khoa, TimeSpan.FromMilliseconds(50), CancellationToken.None);

            Assert.True(s.SoLanDoc >= 2, "phai doc lai setting moi nhip");
            Assert.True(dh.Elapsed < TimeSpan.FromSeconds(10), dh.Elapsed.ToString());
        }

        [Fact]
        public async Task Keo_dai_chu_ky_giua_chung_thi_cho_them()
        {
            // Lan doc dau: 200 ms; tu nhip sau admin da keo len 600 ms → phai cho du 600 ms tinh tu luc bat dau.
            // Doi theo so lan doc nen khong con dua voi Task.Delay cua test (may ban, nhip dau dai hon 200 ms).
            SettingDoiSauLanDau s = new SettingDoiSauLanDau(TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(600));
            Stopwatch dh = Stopwatch.StartNew();

            await ChoTheoSetting.ChoAsync(s, Khoa, TimeSpan.FromMilliseconds(50), CancellationToken.None);

            Assert.True(dh.Elapsed >= TimeSpan.FromMilliseconds(600), dh.Elapsed.ToString());
        }

        [Fact]
        public async Task Huy_thi_nem_OperationCanceled()
        {
            SettingGia s = new SettingGia(TimeSpan.FromSeconds(30));
            CancellationTokenSource huy = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => ChoTheoSetting.ChoAsync(s, Khoa, TimeSpan.FromMilliseconds(50), huy.Token));
        }
    }
}
