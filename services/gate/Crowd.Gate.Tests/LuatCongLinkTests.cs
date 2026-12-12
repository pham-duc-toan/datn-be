using System;
using System.Collections.Generic;
using Crowd.Gate.Domain;
using Crowd.Labeling;

namespace Crowd.Gate.Tests
{
    public sealed class LuatCongLinkTests
    {
        private static readonly LabelSchema PhanLoaiAnh = LabelSchema.Doc(
            "{\"modality\":\"image\",\"tools\":[{\"name\":\"loai\",\"kind\":\"classification\",\"classes\":[\"cho\",\"meo\"]}]}");

        private static readonly Guid Vang = Guid.NewGuid();

        [Fact]
        public void Du_an_len_cong_khi_moi_cong_cu_nam_trong_gate_allowed_tools()
        {
            // Mac dinh cua setting gate.allowed_tools — cung danh sach project-svc kiem luc publish (kien truc 3.53).
            HashSet<string> macDinh = LuatCongLink.DocCongCuChoPhep("classification,pairwise,number,bbox,keypoint,span");

            Assert.Null(LuatCongLink.LyDoKhongHoTro(PhanLoaiAnh, macDinh));

            LabelSchema cap = LabelSchema.Doc("{\"modality\":\"pair\",\"tools\":[{\"name\":\"tot\",\"kind\":\"pairwise\"}]}");
            Assert.Null(LuatCongLink.LyDoKhongHoTro(cap, macDinh));

            // Truoc 3.53 gate tu cam nhieu lop / khung / am thanh du project-svc cho publish → du an nam im, ngan sach khong tieu.
            LabelSchema nhieuLop = LabelSchema.Doc(
                "{\"modality\":\"image\",\"tools\":[{\"name\":\"loai\",\"kind\":\"classification\",\"allowMultiple\":true,\"classes\":[\"a\",\"b\"]}]}");
            Assert.Null(LuatCongLink.LyDoKhongHoTro(nhieuLop, macDinh));

            LabelSchema khung = LabelSchema.Doc("{\"modality\":\"image\",\"tools\":[{\"name\":\"vat\",\"kind\":\"bbox\",\"classes\":[\"xe\"]}]}");
            Assert.Null(LuatCongLink.LyDoKhongHoTro(khung, macDinh));

            LabelSchema amThanh = LabelSchema.Doc(
                "{\"modality\":\"audio\",\"tools\":[{\"name\":\"loai\",\"kind\":\"classification\",\"classes\":[\"a\",\"b\"]}]}");
            Assert.Null(LuatCongLink.LyDoKhongHoTro(amThanh, macDinh));

            LabelSchema chep = LabelSchema.Doc(
                "{\"modality\":\"text\",\"tools\":[{\"name\":\"loai\",\"kind\":\"classification\",\"classes\":[\"a\",\"b\"]},{\"name\":\"chep\",\"kind\":\"freeText\"}]}");
            Assert.Contains("chep", LuatCongLink.LyDoKhongHoTro(chep, macDinh));

            // Admin thu hep setting → khung roi khoi cong.
            HashSet<string> hep = LuatCongLink.DocCongCuChoPhep(" classification , pairwise ");
            Assert.Null(LuatCongLink.LyDoKhongHoTro(PhanLoaiAnh, hep));
            Assert.NotNull(LuatCongLink.LyDoKhongHoTro(khung, hep));
            Assert.NotNull(LuatCongLink.LyDoKhongHoTro(PhanLoaiAnh, LuatCongLink.DocCongCuChoPhep("")));
        }

        [Fact]
        public void Cham_chi_cau_vang_thieu_hoac_sai_la_truot()
        {
            Dictionary<Guid, LabelPayload> dapAn = new Dictionary<Guid, LabelPayload>
            {
                [Vang] = Nhan("cho"),
            };
            List<Guid> cauVang = new List<Guid> { Vang };

            Dictionary<Guid, LabelPayload> dung = new Dictionary<Guid, LabelPayload> { [Vang] = Nhan("cho"), [Guid.NewGuid()] = Nhan("meo") };
            Assert.True(LuatCongLink.DatCauVang(cauVang, dung, dapAn, PhanLoaiAnh, NguongKhop.CuaThuVien));

            Dictionary<Guid, LabelPayload> sai = new Dictionary<Guid, LabelPayload> { [Vang] = Nhan("meo") };
            Assert.False(LuatCongLink.DatCauVang(cauVang, sai, dapAn, PhanLoaiAnh, NguongKhop.CuaThuVien));

            Assert.False(LuatCongLink.DatCauVang(cauVang, new Dictionary<Guid, LabelPayload>(), dapAn, PhanLoaiAnh, NguongKhop.CuaThuVien));
        }

        [Fact]
        public void Tu_vuot_xet_truoc_trung_ip_het_ngan_sach_xet_cuoi()
        {
            Assert.Equal(KetQuaLuot.KhongCoCauHoi, LuatCongLink.PhanLoai(false, true, true, true, false));
            Assert.Equal(KetQuaLuot.TuVuot, LuatCongLink.PhanLoai(true, true, false, true, false));
            Assert.Equal(KetQuaLuot.TuVuot, LuatCongLink.PhanLoai(true, false, true, false, true));
            Assert.Equal(KetQuaLuot.TrungIp, LuatCongLink.PhanLoai(true, false, false, true, false));
            Assert.Equal(KetQuaLuot.HetNganSach, LuatCongLink.PhanLoai(true, false, false, false, false));
            Assert.Equal(KetQuaLuot.TinhTien, LuatCongLink.PhanLoai(true, false, false, false, true));
        }

        [Fact]
        public void Truot_chua_du_gioi_han_thi_bao_con_bao_nhieu_lan_thu_du_gioi_han_thi_chan()
        {
            // Gioi han 3: truot lan 1, 2 con 2, 1 lan thu; lan 3 chan.
            Assert.False(LuatCongLink.DanhGiaTruot(1, 3).BiChan);
            Assert.Equal(2, LuatCongLink.DanhGiaTruot(1, 3).ConLanThu);
            Assert.Equal(1, LuatCongLink.DanhGiaTruot(2, 3).ConLanThu);

            KetQuaTruot chan = LuatCongLink.DanhGiaTruot(3, 3);
            Assert.True(chan.BiChan);
            Assert.Equal(0, chan.ConLanThu);

            // Dem vuot gioi han (hai request cung luc) van la chan, khong am.
            Assert.True(LuatCongLink.DanhGiaTruot(5, 3).BiChan);
            Assert.Equal(0, LuatCongLink.DanhGiaTruot(5, 3).ConLanThu);

            // Gioi han 1: truot lan dau da chan.
            Assert.True(LuatCongLink.DanhGiaTruot(1, 1).BiChan);

            Assert.Throws<ArgumentOutOfRangeException>(() => LuatCongLink.DanhGiaTruot(1, 0));
        }

        [Fact]
        public void Cau_cua_phien_truot_xuong_cuoi_khong_mat_cau_nao_va_giu_thu_tu_con_lai()
        {
            Guid a = Guid.NewGuid();
            Guid b = Guid.NewGuid();
            Guid c = Guid.NewGuid();
            Guid d = Guid.NewGuid();

            List<Guid> kq = LuatCongLink.UuTienCauMoi(new List<Guid> { a, b, c, d }, new HashSet<Guid> { a, c });
            Assert.Equal(new List<Guid> { b, d, a, c }, kq);

            // Khong co cau cu: giu nguyen. Cau cu khong nam trong danh sach: bo qua.
            Assert.Equal(new List<Guid> { a, b }, LuatCongLink.UuTienCauMoi(new List<Guid> { a, b }, new HashSet<Guid>()));
            Assert.Equal(new List<Guid> { a, b }, LuatCongLink.UuTienCauMoi(new List<Guid> { a, b }, new HashSet<Guid> { Guid.NewGuid() }));

            // Toan bo la cau cu (bo cau hoi nho): van tra du, khach khong ket.
            Assert.Equal(new List<Guid> { a, b }, LuatCongLink.UuTienCauMoi(new List<Guid> { a, b }, new HashSet<Guid> { a, b }));
        }

        [Fact]
        public void Tien_mot_luot_phi_mot_dau()
        {
            // Kien truc 3.51: don gia 1.000, phi 30% = 300/nhan → sharer nhan tron 1.000/nhan, nen tang 300/nhan
            // (chi phi nguoi thue tra), ky quy tru 1.300/nhan.
            TienLuot t = LuatCongLink.TinhTien(2, 1000, 300);
            Assert.Equal(2000, t.SharerVnd);
            Assert.Equal(600, t.NenTangVnd);
            Assert.Equal(2600, t.TongVnd);
            Assert.Equal(2600, LuatCongLink.ChiPhiMotLuot(2, 1000, 300));

            // Phi 0: nen tang khong lay gi, ky quy = tien sharer.
            TienLuot k = LuatCongLink.TinhTien(3, 500, 0);
            Assert.Equal(1500, k.SharerVnd);
            Assert.Equal(0, k.NenTangVnd);
        }

        [Fact]
        public void Link_het_han_khong_phuc_vu()
        {
            DateTimeOffset luc = new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero);
            LinkCong l = new LinkCong(Guid.NewGuid(), "abc", Guid.NewGuid(), "https://example.com", null, luc.AddHours(1), null, null);
            Assert.True(l.PhucVuDuoc(luc));
            Assert.False(l.PhucVuDuoc(luc.AddHours(1)));

            LinkCong khongHan = new LinkCong(Guid.NewGuid(), "xyz", Guid.NewGuid(), "https://example.com", null, null, null, null);
            Assert.True(khongHan.PhucVuDuoc(luc.AddYears(5)));
        }

        private static LabelPayload Nhan(string lop)
        {
            return LabelPayload.Tao(PhanLoaiAnh, "{\"loai\":{\"labelIds\":[\"" + lop + "\"]}}", null);
        }
    }
}
