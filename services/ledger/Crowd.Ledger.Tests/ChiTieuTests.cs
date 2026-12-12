using System;
using System.Collections.Generic;
using System.Globalization;
using Crowd.Ledger.Api.Dtos;
using Crowd.Ledger.Api.Helpers;
using Crowd.Ledger.Api.Services;
using Crowd.Ledger.Domain.Accounts;
using Crowd.Ledger.Domain.ChiTieu;
using Crowd.Ledger.Domain.Common;
using Crowd.Ledger.Domain.Transfers;

namespace Crowd.Ledger.Tests
{
    /// <summary>Thống kê chi tiêu của người thuê (C30): cách cộng bảng tổng hợp, tổng theo khoảng / dự án / tháng, giới hạn 12 tháng, bản kê.</summary>
    public sealed class ChiTieuTests
    {
        private static readonly Guid Thue = Guid.Parse("11111111-1111-1111-1111-111111111111");
        private static readonly Guid Lam = Guid.Parse("22222222-2222-2222-2222-222222222222");
        private static readonly Guid DuAnA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        private static readonly Guid DuAnB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

        // 02/10/2026 23:30 giờ VN = 16:30 UTC cùng ngày; 02/10/2026 18:00 UTC = 03/10 01:00 giờ VN.
        private static readonly DateTimeOffset NgayHai = new DateTimeOffset(2026, 10, 2, 16, 30, 0, TimeSpan.Zero);
        private static readonly DateTimeOffset NgayBa = new DateTimeOffset(2026, 10, 2, 18, 0, 0, TimeSpan.Zero);

        // ---------------------------------------------------------------- phân loại từng lần ghi sổ

        [Fact]
        public void Nap_tien_vao_cot_da_nap_va_khong_thuoc_du_an_nao()
        {
            PhatSinhChiTieu? ps = PhanTichChiTieu.Tu(Postings.NapTien(Guid.NewGuid(), Thue, 500000, "vnpay", NgayHai));

            Assert.NotNull(ps);
            Assert.Equal(Thue, ps!.BusinessId);
            Assert.Equal(ChiTieuNgay.KhongDuAn, ps.ProjectId);
            Assert.Equal(500000, ps.DepositedVnd);
            Assert.Equal(0, ps.ReservedVnd + ps.RewardPaidVnd + ps.GatePaidVnd + ps.PlatformFeeVnd + ps.RefundedVnd);
        }

        [Fact]
        public void Ky_quy_theo_tung_lan_gui_cong_vao_da_ky_quy()
        {
            PhatSinhChiTieu? lan1 = PhanTichChiTieu.Tu(Postings.DatKyQuy(DuAnA, 1, Thue, 1300000, NgayHai));
            PhatSinhChiTieu? lan2 = PhanTichChiTieu.Tu(Postings.DatKyQuy(DuAnA, 2, Thue, 1300000, NgayHai));

            Assert.Equal(1300000, lan1!.ReservedVnd);
            Assert.Equal(DuAnA, lan1.ProjectId);
            Assert.Equal(Thue, lan1.BusinessId);
            Assert.Equal(1300000, lan2!.ReservedVnd);
        }

        [Fact]
        public void Thuong_bai_dat_chia_thanh_thuong_va_phi_nen_tang_va_chua_biet_nguoi_thue()
        {
            PhatSinhChiTieu? ps = PhanTichChiTieu.Tu(Postings.ChiThuongBaiDat(Guid.NewGuid(), DuAnA, Lam, 100000, 30000, NgayHai));

            Assert.Equal(100000, ps!.RewardPaidVnd);
            Assert.Equal(30000, ps.PlatformFeeVnd);
            Assert.Equal(0, ps.GatePaidVnd);
            Assert.Equal(DuAnA, ps.ProjectId);
            Assert.Null(ps.BusinessId); // owner của ký quỹ do nơi ghi sổ tra
        }

        [Fact]
        public void Cong_link_chia_thanh_tien_nguoi_chia_se_va_phi_nen_tang()
        {
            PhatSinhChiTieu? le = PhanTichChiTieu.Tu(Postings.ChiTraCongLink(Guid.NewGuid(), DuAnA, Lam, 800, 200, NgayHai));
            Dictionary<Guid, long> sharer = new Dictionary<Guid, long>
            {
                { Guid.NewGuid(), 500 },
                { Guid.NewGuid(), 700 },
            };
            PhatSinhChiTieu? lo = PhanTichChiTieu.Tu(Postings.ChiTraCongLinkLo(Guid.NewGuid(), DuAnB, sharer, 300, NgayHai));

            Assert.Equal(800, le!.GatePaidVnd);
            Assert.Equal(200, le.PlatformFeeVnd);
            Assert.Equal(0, le.RewardPaidVnd);
            Assert.Equal(1200, lo!.GatePaidVnd);
            Assert.Equal(300, lo.PlatformFeeVnd);
            Assert.Equal(DuAnB, lo.ProjectId);
        }

        [Fact]
        public void Hoan_ve_nhap_hoac_tra_con_du_vao_cot_da_hoan()
        {
            PhatSinhChiTieu? huy = PhanTichChiTieu.Tu(Postings.TraKyQuy(DuAnA, 1, Thue, 1300000, true, NgayHai));
            PhatSinhChiTieu? xong = PhanTichChiTieu.Tu(Postings.TraKyQuy(DuAnB, 1, Thue, 40000, false, NgayHai));

            Assert.Equal(1300000, huy!.RefundedVnd);
            Assert.Equal(Thue, huy.BusinessId);
            Assert.Equal(40000, xong!.RefundedVnd);
            Assert.Equal(DuAnB, xong.ProjectId);
        }

        [Fact]
        public void Rut_tien_va_hoa_hong_gioi_thieu_khong_tinh_vao_chi_tieu_nguoi_thue()
        {
            Assert.Null(PhanTichChiTieu.Tu(Postings.YeuCauRut(Guid.NewGuid(), Lam, 100000, NgayHai)));
            Assert.Null(PhanTichChiTieu.Tu(Postings.HoanTatRut(Guid.NewGuid(), 100000, "vnpay", NgayHai)));
            Assert.Null(PhanTichChiTieu.Tu(Postings.DaoRut(Guid.NewGuid(), Lam, 100000, NgayHai)));
            Assert.Null(PhanTichChiTieu.Tu(Postings.HoaHongGioiThieu(Guid.NewGuid(), Lam, 500, NgayHai)));
        }

        [Fact]
        public void Ngay_tinh_theo_gio_viet_nam()
        {
            Assert.Equal(new DateOnly(2026, 10, 2), PhanTichChiTieu.NgayVietNam(NgayHai));
            Assert.Equal(new DateOnly(2026, 10, 3), PhanTichChiTieu.NgayVietNam(NgayBa));
        }

        // ---------------------------------------------------------------- bảng tổng hợp = sổ cái, cộng đúng một lần

        /// <summary>
        /// Mô phỏng ĐÚNG thứ tự trong LedgerWriter.GhiAsync: (loại, tham chiếu) đã có thì dừng trước khi cộng; chưa có thì cộng.
        /// Khoá bảng tổng hợp là (người thuê, ngày VN, dự án). Phần SQL upsert chỉ chạy được trên Postgres — kiểm ở E2E.
        /// </summary>
        private sealed class BangMoPhong
        {
            private readonly HashSet<string> _daGhi = new HashSet<string>(StringComparer.Ordinal);
            private readonly Dictionary<Guid, Guid> _chuKyQuy;

            public BangMoPhong(Dictionary<Guid, Guid> chuKyQuy)
            {
                _chuKyQuy = chuKyQuy;
                Hang = new Dictionary<string, PhatSinhChiTieu>(StringComparer.Ordinal);
            }

            public Dictionary<string, PhatSinhChiTieu> Hang { get; }

            public bool Ghi(Posting p)
            {
                if (!_daGhi.Add(p.Type + "|" + p.Reference))
                {
                    return false;
                }

                PhatSinhChiTieu? ps = PhanTichChiTieu.Tu(p);
                if (ps == null)
                {
                    return true;
                }

                Guid chu = ps.BusinessId ?? _chuKyQuy[ps.ProjectId];
                string khoa = chu + "|" + PhanTichChiTieu.NgayVietNam(p.CreatedAt).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "|" + ps.ProjectId;
                PhatSinhChiTieu hang;
                if (!Hang.TryGetValue(khoa, out hang!))
                {
                    hang = new PhatSinhChiTieu { BusinessId = chu, ProjectId = ps.ProjectId };
                    Hang[khoa] = hang;
                }

                hang.DepositedVnd += ps.DepositedVnd;
                hang.ReservedVnd += ps.ReservedVnd;
                hang.RewardPaidVnd += ps.RewardPaidVnd;
                hang.GatePaidVnd += ps.GatePaidVnd;
                hang.PlatformFeeVnd += ps.PlatformFeeVnd;
                hang.RefundedVnd += ps.RefundedVnd;
                return true;
            }
        }

        private static List<Posting> KichBan(Guid bai1, Guid bai2)
        {
            Guid nap = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
            return new List<Posting>
            {
                Postings.NapTien(nap, Thue, 5000000, "vnpay", NgayHai),
                Postings.DatKyQuy(DuAnA, 1, Thue, 1300000, NgayHai),
                Postings.ChiThuongBaiDat(bai1, DuAnA, Lam, 100000, 30000, NgayBa),
                Postings.ChiThuongBaiDat(bai2, DuAnA, Lam, 100000, 30000, NgayBa),
                Postings.DatKyQuy(DuAnB, 1, Thue, 400000, NgayBa),
                Postings.ChiTraCongLink(Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd"), DuAnB, Lam, 800, 200, NgayBa),
                Postings.TraKyQuy(DuAnA, 1, Thue, 1040000, false, NgayBa),
            };
        }

        [Fact]
        public void Giao_dich_lap_khong_cong_hai_lan()
        {
            Guid bai1 = Guid.NewGuid();
            Guid bai2 = Guid.NewGuid();
            Dictionary<Guid, Guid> chu = new Dictionary<Guid, Guid> { { DuAnA, Thue }, { DuAnB, Thue } };

            BangMoPhong mot = new BangMoPhong(chu);
            foreach (Posting p in KichBan(bai1, bai2))
            {
                Assert.True(mot.Ghi(p));
            }

            // Giao lại toàn bộ event: mọi lần ghi bị bỏ qua, bảng không đổi.
            BangMoPhong lap = new BangMoPhong(chu);
            foreach (Posting p in KichBan(bai1, bai2))
            {
                Assert.True(lap.Ghi(p));
            }

            foreach (Posting p in KichBan(bai1, bai2))
            {
                Assert.False(lap.Ghi(p));
            }

            Assert.Equal(mot.Hang.Count, lap.Hang.Count);
            foreach (KeyValuePair<string, PhatSinhChiTieu> h in mot.Hang)
            {
                Assert.Equal(h.Value.RewardPaidVnd, lap.Hang[h.Key].RewardPaidVnd);
                Assert.Equal(h.Value.PlatformFeeVnd, lap.Hang[h.Key].PlatformFeeVnd);
                Assert.Equal(h.Value.ReservedVnd, lap.Hang[h.Key].ReservedVnd);
                Assert.Equal(h.Value.RefundedVnd, lap.Hang[h.Key].RefundedVnd);
            }
        }

        [Fact]
        public void Bang_tong_hop_khop_tong_so_cai_theo_khoang_theo_du_an_va_theo_ngay()
        {
            Dictionary<Guid, Guid> chu = new Dictionary<Guid, Guid> { { DuAnA, Thue }, { DuAnB, Thue } };
            BangMoPhong bang = new BangMoPhong(chu);
            List<Posting> ds = KichBan(Guid.NewGuid(), Guid.NewGuid());
            foreach (Posting p in ds)
            {
                bang.Ghi(p);
            }

            // Tổng theo bảng.
            long nap = 0;
            long kyQuy = 0;
            long thuong = 0;
            long cong = 0;
            long phi = 0;
            long hoan = 0;
            long thuongDuAnA = 0;
            long phiNgayBa = 0;
            foreach (PhatSinhChiTieu h in bang.Hang.Values)
            {
                nap += h.DepositedVnd;
                kyQuy += h.ReservedVnd;
                thuong += h.RewardPaidVnd;
                cong += h.GatePaidVnd;
                phi += h.PlatformFeeVnd;
                hoan += h.RefundedVnd;
                if (h.ProjectId == DuAnA)
                {
                    thuongDuAnA += h.RewardPaidVnd;
                }
            }

            foreach (KeyValuePair<string, PhatSinhChiTieu> h in bang.Hang)
            {
                if (h.Key.Contains("|2026-10-03|", StringComparison.Ordinal))
                {
                    phiNgayBa += h.Value.PlatformFeeVnd;
                }
            }

            // Tổng độc lập tính thẳng từ các lần chuyển của sổ cái (theo tên tài khoản + loại).
            long soCaiNap = 0;
            long soCaiKyQuy = 0;
            long soCaiThuong = 0;
            long soCaiCong = 0;
            long soCaiPhi = 0;
            long soCaiHoan = 0;
            foreach (Posting p in ds)
            {
                foreach (Transfer t in p.Transfers)
                {
                    if (p.Type == TransferType.Deposit)
                    {
                        soCaiNap += t.Amount;
                    }
                    else if (p.Type == TransferType.EscrowReserve)
                    {
                        soCaiKyQuy += t.Amount;
                    }
                    else if (t.ToAccount == AccountCodes.PlatformFee && (p.Type == TransferType.RewardPayout || p.Type == TransferType.GateClickPayout))
                    {
                        soCaiPhi += t.Amount;
                    }
                    else if (p.Type == TransferType.RewardPayout)
                    {
                        soCaiThuong += t.Amount;
                    }
                    else if (p.Type == TransferType.GateClickPayout)
                    {
                        soCaiCong += t.Amount;
                    }
                    else if ((p.Type == TransferType.Refund || p.Type == TransferType.EscrowRelease) && t.ToAccount.StartsWith("business:", StringComparison.Ordinal))
                    {
                        soCaiHoan += t.Amount;
                    }
                }
            }

            Assert.Equal(soCaiNap, nap);
            Assert.Equal(soCaiKyQuy, kyQuy);
            Assert.Equal(soCaiThuong, thuong);
            Assert.Equal(soCaiCong, cong);
            Assert.Equal(soCaiPhi, phi);
            Assert.Equal(soCaiHoan, hoan);

            Assert.Equal(5000000, nap);
            Assert.Equal(1700000, kyQuy);
            Assert.Equal(200000, thuong);
            Assert.Equal(800, cong);
            Assert.Equal(60200, phi);
            Assert.Equal(1040000, hoan);

            // Theo dự án: dự án A có 2 bài thưởng; theo ngày VN: phí rơi vào ngày 03/10 (18:00 UTC = 01:00 ngày hôm sau giờ VN).
            Assert.Equal(200000, thuongDuAnA);
            Assert.Equal(60200, phiNgayBa);
        }

        // ---------------------------------------------------------------- khoảng ngày, chuỗi theo tháng

        [Fact]
        public void Khoang_ngay_phai_tu_nho_hon_hoac_bang_den()
        {
            Assert.Equal("khoang_ngay_khong_hop_le", Assert.Throws<InvalidValueException>(
                () => KhoangChiTieu.Kiem(new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 4), 0)).Code);
            KhoangChiTieu.Kiem(new DateOnly(2026, 10, 5), new DateOnly(2026, 10, 5), 0);
        }

        [Theory]
        [InlineData("2026-10-01", "2027-09-30", true)]   // đúng 12 tháng lịch
        [InlineData("2026-10-01", "2027-10-01", false)]  // quá một ngày
        [InlineData("2026-01-31", "2027-01-30", true)]
        [InlineData("2026-01-01", "2027-12-31", false)]
        [InlineData("2026-10-01", "2026-10-31", true)]
        public void Xuat_toi_da_12_thang(string tu, string den, bool hopLe)
        {
            DateOnly a = DateOnly.Parse(tu, CultureInfo.InvariantCulture);
            DateOnly b = DateOnly.Parse(den, CultureInfo.InvariantCulture);
            if (hopLe)
            {
                KhoangChiTieu.Kiem(a, b, KhoangChiTieu.SoThangToiDaKhiXuat);
            }
            else
            {
                Assert.Equal("khoang_qua_dai", Assert.Throws<InvalidValueException>(
                    () => KhoangChiTieu.Kiem(a, b, KhoangChiTieu.SoThangToiDaKhiXuat)).Code);
            }
        }

        [Fact]
        public void Chuoi_thang_du_moi_thang_ke_ca_thang_trong_va_dung_tong()
        {
            List<ChiTieuService.DongThang> dong = new List<ChiTieuService.DongThang>
            {
                new ChiTieuService.DongThang { Thang = "2026-08", Thuong = 100, CongLink = 10, Phi = 30 },
                new ChiTieuService.DongThang { Thang = "2026-10", Thuong = 200, CongLink = 0, Phi = 60 },
            };

            List<ChiTieuThangDto> kq = ChiTieuService.DienDuThang(new DateOnly(2026, 8, 15), new DateOnly(2026, 10, 3), dong);

            Assert.Equal(3, kq.Count);
            Assert.Equal("2026-08", kq[0].Month);
            Assert.Equal("2026-09", kq[1].Month);
            Assert.Equal(0, kq[1].RewardPaidVnd + kq[1].GatePaidVnd + kq[1].PlatformFeeVnd);
            Assert.Equal("2026-10", kq[2].Month);
            Assert.Equal(300, kq[0].RewardPaidVnd + kq[2].RewardPaidVnd);
            Assert.Equal(90, kq[0].PlatformFeeVnd + kq[2].PlatformFeeVnd);
        }

        [Fact]
        public void Ten_rut_gon_khi_khong_hoi_duoc_project_svc()
        {
            Assert.Equal("Dự án aaaaaaaa", ChiTieuService.TenRutGon(DuAnA));
        }

        // ---------------------------------------------------------------- bản kê xuất file

        private static BangKeChiTieu MauBanKe(string tenDuAn, string? tenLoc = null)
        {
            return new BangKeChiTieu
            {
                TenNguoiThue = "Nguyen Van A",
                EmailNguoiThue = "a@b.c",
                TenDonViCungCap = "Nen tang",
                DiaChiDonViCungCap = "Ha Noi",
                From = new DateOnly(2026, 10, 1),
                To = new DateOnly(2026, 10, 31),
                TenDuAnLoc = tenLoc,
                NgayXuat = new DateOnly(2026, 11, 2),
                Tong = new ChiTieuTongResponse
                {
                    From = new DateOnly(2026, 10, 1),
                    To = new DateOnly(2026, 10, 31),
                    DepositedVnd = 5000000,
                    ReservedVnd = 1700000,
                    RewardPaidVnd = 200000,
                    GatePaidVnd = 800,
                    PlatformFeeVnd = 60200,
                    RefundedVnd = 1040000,
                },
                DuAn = new List<ChiTieuDuAnDto>
                {
                    new ChiTieuDuAnDto
                    {
                        ProjectId = DuAnA,
                        Name = tenDuAn,
                        RunFrom = new DateTimeOffset(2026, 10, 2, 5, 0, 0, TimeSpan.Zero),
                        RunTo = null,
                        Running = true,
                        ReservedVnd = 1300000,
                        RewardPaidVnd = 200000,
                        GatePaidVnd = 0,
                        PlatformFeeVnd = 60000,
                        RefundedVnd = 1040000,
                    },
                },
                Thang = new List<ChiTieuThangDto>
                {
                    new ChiTieuThangDto { Month = "2026-10", RewardPaidVnd = 200000, GatePaidVnd = 800, PlatformFeeVnd = 60200 },
                },
            };
        }

        [Fact]
        public void Ban_ke_ghi_ro_khong_phai_hoa_don_gia_tri_gia_tang()
        {
            VanBanBanKe v = HoaDonRenderer.DungVanBan(MauBanKe("Du an A"));

            Assert.Equal("Bảng kê phí dịch vụ — không phải hoá đơn giá trị gia tăng", HoaDonRenderer.CauMienTru);
            Assert.Equal(HoaDonRenderer.CauMienTru, v.CauMienTru);
            Assert.Contains("không phải hoá đơn giá trị gia tăng", v.CauMienTru, StringComparison.Ordinal);
        }

        [Fact]
        public void Van_ban_ban_ke_co_khoang_ngay_so_tong_va_dong_du_an()
        {
            VanBanBanKe v = HoaDonRenderer.DungVanBan(MauBanKe("Du an A"));

            Assert.Contains("01/10/2026", v.DongKhoang, StringComparison.Ordinal);
            Assert.Contains("31/10/2026", v.DongKhoang, StringComparison.Ordinal);
            Assert.Contains(v.ThongTin, kv => kv.Key == "Phạm vi" && kv.Value == "Tất cả dự án");
            Assert.Contains(v.ThongTin, kv => kv.Key == "Người thuê" && kv.Value == "Nguyen Van A");
            Assert.Contains(v.Tong, kv => kv.Key == "Phí nền tảng" && kv.Value == "60.200");
            Assert.Contains(v.Tong, kv => kv.Key == "Đã nạp");
            // Một dự án + dòng Cộng; dòng dự án có thời gian chạy "– nay".
            Assert.Equal(2, v.DongDuAn.Count);
            Assert.Equal("Du an A", v.DongDuAn[0][1]);
            Assert.Equal("02/10/2026 – nay", v.DongDuAn[0][2]);
            Assert.Equal("Cộng", v.DongDuAn[1][1]);
            Assert.Equal("60.000", v.DongDuAn[1][5]);
        }

        [Fact]
        public void Loc_mot_du_an_thi_bo_dong_da_nap_va_ghi_ten_du_an()
        {
            VanBanBanKe v = HoaDonRenderer.DungVanBan(MauBanKe("Du an A", "Du an A"));

            Assert.DoesNotContain(v.Tong, kv => kv.Key == "Đã nạp");
            Assert.Contains(v.ThongTin, kv => kv.Key == "Phạm vi" && kv.Value == "Dự án: Du an A");
        }

        [Fact]
        public void Ten_file_tai_ve_theo_khoang_ngay()
        {
            Assert.Equal("bang-ke-chi-tieu-2026-10-01-2026-10-31.pdf", HoaDonRenderer.TenFile(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)));
        }

        [Fact]
        public void Pdf_khong_rong_bat_dau_bang_pdf_voi_chu_tieng_viet_va_ten_dai()
        {
            byte[] pdf = HoaDonRenderer.Pdf(MauBanKe("Dự án gán nhãn ảnh đường phố — rất dài " + new string('x', 200), "Dự án ưu tiên"));

            Assert.True(pdf.Length > 1000);
            Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(pdf, 0, 5));
            // Dựng lần hai (phông chỉ đăng ký một lần) vẫn ra file hợp lệ.
            byte[] lai = HoaDonRenderer.Pdf(MauBanKe("Du an A"));
            Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(lai, 0, 5));
        }
    }
}
