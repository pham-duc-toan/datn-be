using System;
using System.Collections.Generic;
using Crowd.Gate.Domain;
using Crowd.Gate.Infrastructure.Source;
using Crowd.Labeling;

namespace Crowd.Gate.Tests
{
    /// <summary>
    /// Cong link cham cau vang cua khach vang lai theo thong so cham DA CHOT trong du an luc dang (kien truc 3.70 / 3.74), doc
    /// qua view v_gate_projects cung cac truong khac — khong doc setting luc cham, nen admin doi setting khong doi luat cua du an
    /// dang chay va duong nong khong them truy van.
    /// </summary>
    public sealed class NguongKhopDaChotTests
    {
        private static readonly LabelSchema Diem = LabelSchema.Doc(
            "{\"modality\":\"text\",\"tools\":[{\"name\":\"diem\",\"kind\":\"number\",\"integer\":true,\"min\":1,\"max\":5}]}");

        private static readonly Guid CauVang = Guid.NewGuid();

        private static bool DatVoi(NguongKhop nguong, string traLoi)
        {
            Dictionary<Guid, LabelPayload> dapAn = new Dictionary<Guid, LabelPayload>();
            dapAn[CauVang] = LabelPayload.Tao(Diem, "{\"diem\":{\"value\":3}}", null);
            Dictionary<Guid, LabelPayload> tl = new Dictionary<Guid, LabelPayload>();
            tl[CauVang] = LabelPayload.Tao(Diem, traLoi, null);
            return LuatCongLink.DatCauVang(new List<Guid> { CauVang }, tl, dapAn, Diem, nguong);
        }

        [Fact]
        public void Lech_cong_cu_so_da_chot_trong_du_an_quyet_dinh_dat_hay_truot()
        {
            // Thang 1-5: 25% cua khoang 4 = lech toi da 1 diem. Dap an 3, khach tra 4.
            DuAnCong nghiemNgat = new DuAnCong(Guid.NewGuid(), Guid.NewGuid(), "text", "{}", 1000, 300, TrangThaiDuAnCong.Running,
                NguonCongLink.DocNguongKhop("{}", 0));
            DuAnCong noi = new DuAnCong(Guid.NewGuid(), Guid.NewGuid(), "text", "{}", 1000, 300, TrangThaiDuAnCong.Running,
                NguonCongLink.DocNguongKhop("{}", 25));

            Assert.False(DatVoi(nghiemNgat.NguongKhop, "{\"diem\":{\"value\":4}}"));
            Assert.True(DatVoi(noi.NguongKhop, "{\"diem\":{\"value\":4}}"));
            Assert.True(DatVoi(nghiemNgat.NguongKhop, "{\"diem\":{\"value\":3}}"));
        }

        [Fact]
        public void Doc_nguong_theo_loai_va_lech_so_tu_cot_cua_view()
        {
            NguongKhop n = NguonCongLink.DocNguongKhop("{\"bbox\":0.6,\"span\":1.0}", 2.5);

            Assert.Equal(0.6, n.Lay("bbox"));
            Assert.Equal(1.0, n.Lay("span"));
            Assert.Null(n.Lay("polygon"));
            Assert.Equal(2.5, n.SaiLechSoPhanTram);
        }

        [Fact]
        public void Du_an_chua_co_so_da_chot_thi_dung_mac_dinh_cua_thu_vien()
        {
            foreach (string? json in new string?[] { null, string.Empty, "  ", "{}", "null" })
            {
                NguongKhop n = NguonCongLink.DocNguongKhop(json, 0);

                Assert.Empty(n.TheoLoai);
                Assert.Equal(0, n.SaiLechSoPhanTram);
            }

            DuAnCong khongTruyen = new DuAnCong(Guid.NewGuid(), Guid.NewGuid(), "text", "{}", 1000, 300, TrangThaiDuAnCong.Running);
            Assert.Same(NguongKhop.CuaThuVien, khongTruyen.NguongKhop);
        }

        [Fact]
        public void Lech_am_trong_cot_bi_dua_ve_khong_khong_lam_hong_viec_nap_du_an()
        {
            Assert.Equal(0, NguonCongLink.DocNguongKhop("{}", -1).SaiLechSoPhanTram);
        }
    }
}
