using System;
using System.Collections.Generic;
using System.Text.Json;
using Crowd.BuildingBlocks.Messaging;
using Crowd.Contracts.Gate;
using Crowd.Gate.Api.Services;
using Crowd.Gate.Domain;
using Crowd.Gate.Infrastructure.ClickHouse;
using Crowd.Gate.Infrastructure.Redis;
using Crowd.Labeling;

namespace Crowd.Gate.Tests
{
    /// <summary>
    /// Muc stream cua luot nop (kien truc 3.54): request ghi muc NHAP, script Redis quyet dinh ket cuc + cau duoc ghi nhan,
    /// relay hoan tat thanh su kien cuoi. Sai o day = tra tien sai / luu nhan vuot tran.
    /// </summary>
    public sealed class SuKienCongTests
    {
        private static readonly LabelSchema PhanLoaiAnh = LabelSchema.Doc(
            "{\"modality\":\"image\",\"tools\":[{\"name\":\"loai\",\"kind\":\"classification\",\"classes\":[\"cho\",\"meo\"]}]}");

        private static readonly Guid MauA = Guid.NewGuid();
        private static readonly Guid MauB = Guid.NewGuid();
        private static readonly Guid MauC = Guid.NewGuid();
        private static readonly Guid DuAn = Guid.NewGuid();
        private static readonly Guid ChuLink = Guid.NewGuid();

        private static MucSuKien Nhap()
        {
            List<GateLabel> nhan = new List<GateLabel>();
            foreach (Guid id in new Guid[] { MauA, MauB, MauC })
            {
                nhan.Add(new GateLabel
                {
                    SampleId = id,
                    SampleMetadata = RawJson.Tu("{}"),
                    LabelPayload = LabelPayload.Tao(PhanLoaiAnh, "{\"loai\":{\"labelIds\":[\"cho\"]}}", null),
                });
            }

            DateTimeOffset luc = new DateTimeOffset(2026, 12, 8, 3, 0, 0, TimeSpan.Zero);
            return new MucSuKien
            {
                Row = new DongClick
                {
                    ClickId = Guid.NewGuid(),
                    At = luc,
                    Kind = "submit",
                    Outcome = string.Empty,
                    LinkId = Guid.NewGuid(),
                    OwnerId = ChuLink,
                    ProjectId = DuAn,
                },
                Solved = new GateSolved { SessionId = Guid.NewGuid(), LinkId = Guid.NewGuid(), ProjectId = DuAn, Labels = nhan, SolvedAt = luc },
                DonGiaVnd = 50,
                PhiMoiNhanVnd = 10,
            };
        }

        private static string Ds(params Guid[] ids)
        {
            List<string> s = new List<string>();
            foreach (Guid id in ids)
            {
                s.Add(id.ToString("D"));
            }

            return string.Join(",", s);
        }

        [Fact]
        public void Tinh_tien_chi_cho_cau_script_ghi_nhan_va_dung_click_id_cua_dong_thong_ke()
        {
            MucSuKien m = Nhap();
            Guid clickId = m.Row.ClickId;

            // MauC da du tran nhan moi mau → script khong ghi nhan.
            MucSuKien kq = SuKienCong.HoanTat(m, "tinhTien", Ds(MauA, MauB));

            Assert.Equal("tinhTien", kq.Row.Outcome);
            Assert.Equal(2, kq.Row.LabelCount);
            Assert.NotNull(kq.Solved);
            Assert.Equal(2, kq.Solved!.Labels.Count);
            Assert.DoesNotContain(kq.Solved.Labels, l => l.SampleId == MauC);
            Assert.NotNull(kq.Click);
            Assert.Equal(clickId, kq.Click!.ClickId);
            Assert.Equal(ChuLink, kq.Click.SharerId);
            Assert.Equal(100, kq.Click.SharerAmountVnd);
            Assert.Equal(20, kq.Click.PlatformAmountVnd);
            Assert.Equal(2, kq.Click.LabelCount);
            Assert.Equal(100, kq.Row.RevenueVnd);
        }

        [Theory]
        [InlineData("trungIp")]
        [InlineData("hetNganSach")]
        [InlineData("tuVuot")]
        public void Ket_cuc_khong_tinh_tien_van_luu_nhan_nhung_khong_co_click(string ketCuc)
        {
            MucSuKien kq = SuKienCong.HoanTat(Nhap(), ketCuc, Ds(MauA, MauB, MauC));

            Assert.Null(kq.Click);
            Assert.Equal(0, kq.Row.RevenueVnd);
            Assert.Equal(ketCuc, kq.Row.Outcome);
            Assert.Equal(3, kq.Solved!.Labels.Count);
        }

        [Fact]
        public void Moi_mau_deu_du_tran_thi_khong_co_nhan_khong_co_tien()
        {
            MucSuKien kq = SuKienCong.HoanTat(Nhap(), "khongCoCauHoi", string.Empty);

            Assert.Null(kq.Solved);
            Assert.Null(kq.Click);
            Assert.Equal(0, kq.Row.LabelCount);
        }

        [Fact]
        public void Doc_muc_qua_json_roi_hoan_tat_va_json_hong_tra_null()
        {
            string json = JsonSerializer.Serialize(Nhap(), CrowdJson.Options);

            MucSuKien? kq = SuKienCong.Doc(json, "tinhTien", Ds(MauB));
            Assert.NotNull(kq);
            Assert.Equal(50, kq!.Click!.SharerAmountVnd);
            Assert.Equal(MauB, kq.Solved!.Labels[0].SampleId);

            // Luot xem / luot truot: khong co "kq" → giu nguyen muc.
            MucSuKien? xem = SuKienCong.Doc(json, null, null);
            Assert.Equal(3, xem!.Solved!.Labels.Count);
            Assert.Null(xem.Click);

            Assert.Null(SuKienCong.Doc("{hong", "tinhTien", string.Empty));
            Assert.Null(SuKienCong.Doc(null, null, null));
        }

        [Fact]
        public void Ten_ket_cuc_khop_ten_trong_script()
        {
            Assert.Equal("tinhTien", SuKienCong.TenKetCuc(KetQuaLuot.TinhTien));
            Assert.Equal("trungIp", SuKienCong.TenKetCuc(KetQuaLuot.TrungIp));
            Assert.Equal("hetNganSach", SuKienCong.TenKetCuc(KetQuaLuot.HetNganSach));
            Assert.Equal("tuVuot", SuKienCong.TenKetCuc(KetQuaLuot.TuVuot));
            Assert.Equal("khongCoCauHoi", SuKienCong.TenKetCuc(KetQuaLuot.KhongCoCauHoi));
        }

        [Fact]
        public void Ma_muc_stream_so_sanh_theo_so_khong_theo_chu()
        {
            // "9-0" < "10-0" theo so (theo chu thi nguoc lai) — sai la XTRIM MINID xoa muc nhom outbox chua xong.
            Assert.True(MaMuc.SoSanh("9-0", "10-0") < 0);
            Assert.True(MaMuc.SoSanh("10-2", "10-11") < 0);
            Assert.Equal(0, MaMuc.SoSanh("5-1", "5-1"));
            Assert.Equal("1700000000000-4", MaMuc.KeTiep("1700000000000-3"));
            Assert.Equal("0-1", MaMuc.KeTiep("0-0"));
        }
    }
}
