using System;
using System.Collections.Generic;
using System.Linq;
using Crowd.Reco.Api.Workers;
using Crowd.Reco.Domain;
using Xunit;

namespace Crowd.Reco.Tests
{
    /// <summary>
    /// Ho so so thich MOT dong (G9): ma hoa / giai ma 10 byte moi the, va phep cong (quen dan ca ho so mot moc) cho
    /// ket qua y het bang cu moi the mot dong (BoDem.Cong tung the, moi the mot moc).
    /// </summary>
    public sealed class HoSoNhiPhanTests
    {
        private static readonly int[] ChiSoKyVong = new int[] { 1, 3, 65535 };

        private static readonly DateTimeOffset Goc = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

        [Fact]
        public void MaHoa_roi_giai_ma_giu_nguyen_va_xep_theo_chi_so()
        {
            Dictionary<int, DemThe> ds = new Dictionary<int, DemThe>
            {
                [65535] = new DemThe(0.25, 7),
                [3] = new DemThe(2, 0),
                [1] = new DemThe(1.5, 0.5),
            };

            byte[] bytes = HoSoNhiPhan.MaHoa(ds);
            Assert.Equal(3 * HoSoNhiPhan.MoiThe, bytes.Length);
            Assert.Equal(1, bytes[0]);
            Assert.Equal(0, bytes[1]);

            Dictionary<int, DemThe> lai = HoSoNhiPhan.GiaiMa(bytes);
            Assert.Equal(ChiSoKyVong, lai.Keys.OrderBy(x => x).ToArray());
            Assert.Equal(0.25, lai[65535].A, 6);
            Assert.Equal(7, lai[65535].B, 6);
            Assert.Equal(1.5, lai[1].A, 6);
        }

        [Fact]
        public void Ho_so_rong_hoac_null_la_khong_co_the_nao()
        {
            Assert.Empty(HoSoNhiPhan.GiaiMa(null));
            Assert.Empty(HoSoNhiPhan.GiaiMa(Array.Empty<byte>()));
            Assert.Empty(HoSoNhiPhan.MaHoa(new Dictionary<int, DemThe>()));
        }

        [Fact]
        public void Bytes_hong_thi_bao_loi_khong_doc_sai()
        {
            Assert.Throws<ArgumentException>(() => HoSoNhiPhan.GiaiMa(new byte[11]));
        }

        [Fact]
        public void Chi_so_ngoai_uint16_bi_tu_choi()
        {
            Dictionary<int, DemThe> ds = new Dictionary<int, DemThe> { [70000] = new DemThe(1, 0) };
            Assert.Throws<ArgumentOutOfRangeException>(() => HoSoNhiPhan.MaHoa(ds));
        }

        [Fact]
        public void Cong_mot_moc_chung_bang_cong_tung_the_moi_the_mot_moc()
        {
            const double chuKy = 30;
            Random r = new Random(42);
            Dictionary<int, BoDem> cu = new Dictionary<int, BoDem>();
            byte[] moi = Array.Empty<byte>();
            DateTimeOffset moc = DateTimeOffset.UnixEpoch;
            DateTimeOffset luc = Goc;

            for (int buoc = 0; buoc < 300; buoc++)
            {
                luc = luc.AddHours(r.Next(0, 72));
                List<CongThe> lo = new List<CongThe>();
                int soThe = r.Next(1, 5);
                for (int j = 0; j < soThe; j++)
                {
                    int the = r.Next(1, 40);
                    double wa = Math.Round(r.NextDouble(), 2);
                    double wb = r.Next(0, 3) == 0 ? 0.5 : 0;
                    lo.Add(new CongThe { ChiSo = the, WA = wa, WB = wb });

                    BoDem? d;
                    cu[the] = cu.TryGetValue(the, out d) ? d.Cong(wa, wb, luc, chuKy) : new BoDem(wa, wb, luc);
                }

                Dictionary<int, DemThe> ds = HoSoNhiPhan.GiaiMa(moi);
                moc = HoSoNhiPhan.Cong(ds, moc, lo, luc, chuKy);
                moi = HoSoNhiPhan.MaHoa(ds);
            }

            DateTimeOffset doc = luc.AddDays(5);
            Dictionary<int, DemThe> cuoi = HoSoNhiPhan.GiaiMa(moi);
            Assert.Equal(cu.Count, cuoi.Count);
            foreach (KeyValuePair<int, BoDem> x in cu)
            {
                BoDem kyVong = x.Value.QuenToi(doc, chuKy);
                BoDem thuc = new BoDem(cuoi[x.Key].A, cuoi[x.Key].B, moc).QuenToi(doc, chuKy);
                Assert.Equal(kyVong.A, thuc.A, 3);
                Assert.Equal(kyVong.B, thuc.B, 3);
                Assert.Equal(x.Value.MucHop(doc, chuKy), new BoDem(cuoi[x.Key].A, cuoi[x.Key].B, moc).MucHop(doc, chuKy), 4);
            }
        }

        [Fact]
        public void Cong_quen_ca_ho_so_va_doi_moc()
        {
            Dictionary<int, DemThe> ds = new Dictionary<int, DemThe> { [1] = new DemThe(4, 2) };
            DateTimeOffset moc = HoSoNhiPhan.Cong(ds, Goc, new[] { new CongThe { ChiSo = 2, WA = 1, WB = 0 } }, Goc.AddDays(30), 30);

            Assert.Equal(Goc.AddDays(30), moc);
            Assert.Equal(2, ds[1].A, 9);
            Assert.Equal(1, ds[1].B, 9);
            Assert.Equal(1, ds[2].A, 9);
        }

        [Fact]
        public void Su_kien_den_tre_khong_quen_va_khong_lui_moc()
        {
            Dictionary<int, DemThe> ds = new Dictionary<int, DemThe> { [1] = new DemThe(4, 0) };
            DateTimeOffset moc = HoSoNhiPhan.Cong(ds, Goc, new[] { new CongThe { ChiSo = 1, WA = 1, WB = 0 } }, Goc.AddDays(-3), 30);

            Assert.Equal(Goc, moc);
            Assert.Equal(5, ds[1].A, 9);
        }

        [Fact]
        public void Canh_bao_ram_redis_doc_dung_truong_info()
        {
            string info = "# Memory\r\nused_memory:220000000\r\nused_memory_human:209.81M\r\nmaxmemory:268435456\r\nmaxmemory_human:256.00M\r\n";
            Assert.Equal(220000000, RedisRamWorker.DocSo(info, "used_memory"));
            Assert.Equal(268435456, RedisRamWorker.DocSo(info, "maxmemory"));
            Assert.True(RedisRamWorker.TiLe(220000000, 268435456) > RedisRamWorker.NguongCanhBao);
            Assert.Equal(0, RedisRamWorker.TiLe(5, 0));
        }
    }
}
