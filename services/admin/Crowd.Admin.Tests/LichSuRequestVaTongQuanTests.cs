using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Confluent.Kafka;
using Crowd.Admin.Api.Dtos;
using Crowd.Admin.Api.Services;
using Crowd.Admin.Api.Workers;
using Crowd.Contracts.Grpc.Stats;

namespace Crowd.Admin.Tests
{
    /// <summary>Tong hop thong ke ngay (kien truc 3.57): ke hoach khoang ngay, gop bon nguon, lich chay job.</summary>
    public sealed class TongHopThongKeTests
    {
        private static readonly DateOnly HomQua = new DateOnly(2026, 12, 8);

        private static CoverageResponse PhamVi(string dau, string chot)
        {
            return new CoverageResponse { FirstDate = dau, ReadyThrough = chot };
        }

        private static Dictionary<string, CoverageResponse> BonNguon(CoverageResponse tien)
        {
            Dictionary<string, CoverageResponse> d = new Dictionary<string, CoverageResponse>();
            d[TongHopThongKeService.NguonTaiKhoan] = PhamVi("2026-11-20", "2026-12-08");
            d[TongHopThongKeService.NguonDuAn] = PhamVi("2026-11-25", "2026-12-08");
            d[TongHopThongKeService.NguonTien] = tien;
            d[TongHopThongKeService.NguonGianLan] = PhamVi(string.Empty, "2026-12-08");
            return d;
        }

        private static DailyStatsResponse Nguon(params string[] dong)
        {
            DailyStatsResponse r = new DailyStatsResponse();
            foreach (string d in dong)
            {
                string[] p = d.Split('|');
                r.Metrics.Add(new DailyMetric { Metric = p[0], Date = p[1], Value = long.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture) });
            }

            return r;
        }

        [Fact]
        public void Bang_da_toi_thu_hai_thi_tong_hop_thu_ba_va_thu_tu()
        {
            // 00:00 thu Nam 10/12/2026: hom qua = thu Tu 09/12; bang da toi het thu Hai 07/12.
            DateOnly thuTu = new DateOnly(2026, 12, 9);
            Dictionary<string, CoverageResponse> d = new Dictionary<string, CoverageResponse>();
            foreach (string n in TongHopThongKeService.CacNguon)
            {
                d[n] = PhamVi("2026-01-01", "2026-12-09");
            }

            KeHoachTongHop kh = TongHopThongKeService.LapKeHoach(new DateOnly(2026, 12, 7), thuTu, d);

            Assert.False(kh.ChuaCoDuLieu);
            Assert.Equal(new DateOnly(2026, 12, 8), kh.Tu);
            Assert.Equal(thuTu, kh.Den);
            Assert.Null(kh.NguonCham);
        }

        [Fact]
        public void Lan_dau_bat_dau_tu_ngay_som_nhat_co_du_lieu_o_bat_ky_nguon_nao()
        {
            KeHoachTongHop kh = TongHopThongKeService.LapKeHoach(null, HomQua, BonNguon(PhamVi("2026-11-28", "2026-12-08")));

            Assert.Equal(new DateOnly(2026, 11, 20), kh.Tu);
            Assert.Equal(HomQua, kh.Den);
        }

        [Fact]
        public void Tien_chua_khep_doi_soat_thi_chi_toi_ngay_da_khep()
        {
            KeHoachTongHop kh = TongHopThongKeService.LapKeHoach(new DateOnly(2026, 12, 5), HomQua, BonNguon(PhamVi("2026-11-28", "2026-12-06")));

            Assert.Equal(new DateOnly(2026, 12, 6), kh.Tu);
            Assert.Equal(new DateOnly(2026, 12, 6), kh.Den);
            Assert.Equal(TongHopThongKeService.NguonTien, kh.NguonCham);
        }

        [Fact]
        public void Chua_nguon_nao_co_du_lieu_thi_khong_tong_hop()
        {
            Dictionary<string, CoverageResponse> d = new Dictionary<string, CoverageResponse>();
            foreach (string n in TongHopThongKeService.CacNguon)
            {
                d[n] = PhamVi(string.Empty, "2026-12-08");
            }

            Assert.True(TongHopThongKeService.LapKeHoach(null, HomQua, d).ChuaCoDuLieu);
        }

        [Fact]
        public void Gop_moi_ngay_mot_dong_ngay_khong_co_so_la_0()
        {
            List<DailyStatsResponse> nguon = new List<DailyStatsResponse>
            {
                Nguon("new_users|2026-12-01|3", "new_users|2026-12-03|2", "accounts_blocked|2026-12-02|1"),
                Nguon("attempts_submitted|2026-12-02|40", "projects_graded|2026-12-03|1"),
                Nguon("deposits_vnd|2026-12-01|2000000", "labeler_payouts_vnd|2026-12-03|90000", "deposits_vnd|2026-11-30|7"),
                Nguon(),
            };
            Guid lan = Guid.CreateVersion7();

            List<DongThongKeNgay> ds = TongHopThongKeService.GopNgay(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 3), nguon,
                DateTimeOffset.UnixEpoch, "job", lan);

            Assert.Equal(3, ds.Count);
            Assert.Equal(3, ds[0].Lay(ChiSo.NguoiDungMoi));
            Assert.Equal(2000000, ds[0].Lay(ChiSo.TienNap));
            Assert.Equal(0, ds[1].Lay(ChiSo.NguoiDungMoi));
            Assert.Equal(1, ds[1].Lay(ChiSo.BiKhoa));
            Assert.Equal(40, ds[1].Lay(ChiSo.BaiNop));
            Assert.Equal(1, ds[2].Lay(ChiSo.DuAnDaCham));
            Assert.Equal(90000, ds[2].Lay(ChiSo.TienTraNguoiLam));
            Assert.Equal(0, ds[2].Lay(ChiSo.GianLan));
            Assert.All(ds, d => Assert.Equal(lan, d.LanTongHop));
            Assert.All(ds, d => Assert.Equal("job", d.TongHopBoi));
        }

        [Fact]
        public void Da_du_thi_cho_toi_nua_dem_gio_viet_nam()
        {
            // 23:30 UTC 09/12 = 06:30 gio VN ngay 10/12 → 00:00 VN 11/12 = 17:00 UTC 10/12.
            DateTimeOffset bayGio = new DateTimeOffset(2026, 12, 9, 23, 30, 0, TimeSpan.Zero);
            Assert.Equal(TimeSpan.FromHours(17.5), TongHopThongKeWorker.ChoLanSau(bayGio, true, TimeSpan.FromMinutes(10)));
        }

        [Fact]
        public void Chua_du_thi_thu_lai_sau_khoang_cai_dat_nhung_khong_qua_nua_dem()
        {
            DateTimeOffset bayGio = new DateTimeOffset(2026, 12, 9, 23, 30, 0, TimeSpan.Zero);
            Assert.Equal(TimeSpan.FromMinutes(10), TongHopThongKeWorker.ChoLanSau(bayGio, false, TimeSpan.FromMinutes(10)));

            DateTimeOffset satNuaDem = new DateTimeOffset(2026, 12, 9, 16, 55, 0, TimeSpan.Zero);
            Assert.Equal(TimeSpan.FromMinutes(5), TongHopThongKeWorker.ChoLanSau(satNuaDem, false, TimeSpan.FromMinutes(10)));
        }

        [Fact]
        public void Loi_nhan_cho_admin_khong_co_thuat_ngu_ky_thuat()
        {
            KetQuaTongHop du = new KetQuaTongHop { DaDu = true, TongHopToi = new DateOnly(2026, 12, 8), SoNgayMoi = 2 };
            Assert.Equal("Đã tổng hợp thêm 2 ngày. Dữ liệu đã đủ tới hết ngày 08/12/2026.", TongQuanService.LoiNhan(du));

            KetQuaTongHop thieu = new KetQuaTongHop { DaDu = false, SoNgayMoi = 0, LyDo = "Số liệu tiền mới chốt tới hết ngày 06/12/2026." };
            Assert.Equal("Số liệu tiền mới chốt tới hết ngày 06/12/2026.", TongQuanService.LoiNhan(thieu));
        }
    }

    /// <summary>Trang tong quan (kien truc 3.57): chi cong cac dong da tong hop.</summary>
    public sealed class TongQuanGopTests
    {
        private static DongThongKeNgay Dong(int ngay, long nguoiMoi, long tienNap)
        {
            Dictionary<string, long> gt = new Dictionary<string, long>();
            gt[ChiSo.NguoiDungMoi] = nguoiMoi;
            gt[ChiSo.TienNap] = tienNap;
            return new DongThongKeNgay(new DateOnly(2026, 12, ngay), gt, DateTimeOffset.UnixEpoch, "job", Guid.Empty);
        }

        [Fact]
        public void Cong_tong_va_bao_so_ngay_con_thieu()
        {
            List<DongThongKeNgay> dong = new List<DongThongKeNgay> { Dong(1, 3, 2000000), Dong(2, 0, 0), Dong(3, 2, 50000) };

            StatsOverviewResponse kq = TongQuanService.Gop(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 7), new DateOnly(2026, 12, 3),
                new DateOnly(2026, 12, 8), dong);

            Assert.Equal(5, kq.NewUsers);
            Assert.Equal(2050000, kq.DepositsVnd);
            Assert.Equal(0, kq.FraudCasesConfirmed);
            Assert.Equal(3, kq.DaysWithData);
            Assert.Equal(new DateOnly(2026, 12, 3), kq.AggregatedThrough);
            Assert.Equal(5, kq.MissingDays);
            Assert.Equal(3, kq.Daily.Count);
            Assert.Equal(0, kq.Daily[1].NewUsers);
            Assert.Equal("job", kq.Daily[0].AggregatedBy);
        }

        [Fact]
        public void Chua_tong_hop_ngay_nao_thi_so_ngay_thieu_null()
        {
            StatsOverviewResponse kq = TongQuanService.Gop(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 7), null,
                new DateOnly(2026, 12, 8), new List<DongThongKeNgay>());
            Assert.Null(kq.AggregatedThrough);
            Assert.Null(kq.MissingDays);
            Assert.Equal(0, kq.DaysWithData);
        }
    }

    /// <summary>Lich su request (kien truc 3.57): doc message Kafka, ghi theo lo, bo loc chi tren cot loc.</summary>
    public sealed class LichSuRequestStoreTests
    {
        private const string MauMessage =
            "{\"id\":\"0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b\",\"time_ms\":1765249445678,\"direction\":\"in\",\"user_id\":\"u1\","
            + "\"correlation_id\":\"c1\",\"request\":{\"method\":\"POST\",\"headers\":[[\"B\",\"2\"],[\"A\",\"1\"],[\"A\",\"3\"]],"
            + "\"body\":{\"kind\":\"text\",\"size\":9,\"sha256\":\"x\",\"text\":\"{ \\\"a\\\":1 }\"}},"
            + "\"response\":{\"status\":201,\"duration_ms\":12,\"error\":\"\",\"headers\":[],\"body\":{\"kind\":\"file\",\"size\":5,\"sha256\":\"y\"}}}";

        [Fact]
        public void Doc_message_tach_cot_loc_va_giu_nguyen_tung_byte_hai_doan_json()
        {
            DongRequestLog d = DocBanGhiKafka.Doc(Encoding.UTF8.GetBytes(MauMessage));

            Assert.Equal(Guid.Parse("0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b"), d.Id);
            Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1765249445678).UtcDateTime, d.TimeUtc);
            Assert.Equal("in", d.Direction);
            Assert.Equal("u1", d.UserId);
            Assert.Equal("c1", d.CorrelationId);
            Assert.Equal(201, d.Status);
            // Nguyen van: thu tu header (B truoc A), header lap lai, khoang trang trong body chu.
            Assert.Equal("{\"method\":\"POST\",\"headers\":[[\"B\",\"2\"],[\"A\",\"1\"],[\"A\",\"3\"]],"
                + "\"body\":{\"kind\":\"text\",\"size\":9,\"sha256\":\"x\",\"text\":\"{ \\\"a\\\":1 }\"}}", d.Request);
            Assert.StartsWith("{\"status\":201,", d.Response, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("khong phai json")]
        [InlineData("[1,2]")]
        [InlineData("{\"id\":\"x\",\"time_ms\":1,\"direction\":\"in\",\"request\":{},\"response\":{}}")]
        [InlineData("{\"id\":\"0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b\",\"time_ms\":1,\"direction\":\"len\",\"request\":{},\"response\":{}}")]
        [InlineData("{\"id\":\"0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b\",\"time_ms\":1,\"direction\":\"in\",\"request\":\"x\",\"response\":{}}")]
        [InlineData("{\"id\":\"0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b\",\"direction\":\"in\",\"request\":{},\"response\":{}}")]
        public void Message_hong_thi_FormatException(string message)
        {
            Assert.Throws<FormatException>(() => DocBanGhiKafka.Doc(Encoding.UTF8.GetBytes(message)));
        }

        [Fact]
        public void Message_goc_khong_phai_utf8_ghi_log_dang_base64()
        {
            Assert.Equal("abc", DocBanGhiKafka.ChoLog(Encoding.UTF8.GetBytes("abc")));
            Assert.Equal("base64:wyg=", DocBanGhiKafka.ChoLog(new byte[] { 0xC3, 0x28 }));
        }

        private static ConsumeResult<string, byte[]> Tin(int partition, long offset)
        {
            return new ConsumeResult<string, byte[]>
            {
                TopicPartitionOffset = new TopicPartitionOffset("request-log", new Partition(partition), new Offset(offset)),
                Message = new Message<string, byte[]> { Key = "k", Value = new byte[] { 1 } },
            };
        }

        [Fact]
        public void Commit_offset_tiep_theo_cua_message_cuoi_moi_partition()
        {
            List<ConsumeResult<string, byte[]>> tin = new List<ConsumeResult<string, byte[]>> { Tin(0, 5), Tin(1, 9), Tin(0, 7), Tin(0, 6) };

            List<TopicPartitionOffset> ds = LichSuRequestWorker.OffsetCommit(tin).OrderBy(x => x.Partition.Value).ToList();

            Assert.Equal(2, ds.Count);
            Assert.Equal(8, ds[0].Offset.Value);
            Assert.Equal(10, ds[1].Offset.Value);
        }

        [Fact]
        public void Ma_chong_trung_cung_lo_thi_giong_nhau()
        {
            List<ConsumeResult<string, byte[]>> tin = new List<ConsumeResult<string, byte[]>> { Tin(1, 9), Tin(0, 5), Tin(0, 7) };
            Assert.Equal("request-log|0:5-7|1:9-9", LichSuRequestWorker.MaChongTrung(tin));
        }

        [Fact]
        public void Bo_loc_tham_so_hoa_khong_ghep_chuoi_nguoi_dung()
        {
            Dictionary<string, object> ts = new Dictionary<string, object>();
            LocRequest loc = new LocRequest
            {
                Direction = "OUT",
                Status = "5xx",
                UserId = "'; DROP TABLE request_log; --",
                Before = "1765000000000_0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b",
            };

            string dk = LichSuRequestStore.DieuKien(loc, ts);

            Assert.DoesNotContain("DROP", dk, StringComparison.Ordinal);
            Assert.Contains("direction = {dir:String}", dk, StringComparison.Ordinal);
            Assert.Equal("out", ts["dir"]);
            Assert.Equal(500, ts["st_tu"]);
            Assert.Equal(600, ts["st_den"]);
            Assert.Equal("'; DROP TABLE request_log; --", ts["uid"]);
            Assert.Equal(1765000000000L, ts["ct_ms"]);
            Assert.Equal(Guid.Parse("0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b"), ts["ct_id"]);
        }

        [Fact]
        public void Khong_loc_thi_khong_co_where()
        {
            Assert.Equal(string.Empty, LichSuRequestStore.DieuKien(new LocRequest(), new Dictionary<string, object>()));
        }

        [Theory]
        [InlineData("sideways", null, null)]
        [InlineData(null, "abc", null)]
        [InlineData(null, null, "khong-co-gach")]
        [InlineData(null, null, "1765000000000_khong-phai-uuid")]
        public void Bo_loc_sai_thi_400(string? chieu, string? status, string? conTro)
        {
            LocRequest loc = new LocRequest { Direction = chieu, Status = status, Before = conTro };
            AdminException ex = Assert.Throws<AdminException>(() => LichSuRequestStore.DieuKien(loc, new Dictionary<string, object>()));
            Assert.Equal(400, ex.Status);
        }

        [Fact]
        public void Doc_moc_thoi_gian_trong_uuid_v7()
        {
            DateTimeOffset luc = new DateTimeOffset(2026, 12, 9, 3, 4, 5, 678, TimeSpan.Zero);
            Guid g = Guid.CreateVersion7(luc);
            Assert.Equal(luc.ToUnixTimeMilliseconds(), LichSuRequestStore.ThoiDiemUuidV7(g));
        }
    }
}
