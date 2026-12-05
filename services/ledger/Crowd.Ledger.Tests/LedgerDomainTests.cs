using System;
using System.Collections.Generic;
using System.Linq;
using Crowd.Ledger.Domain.Accounts;
using Crowd.Ledger.Domain.Common;
using Crowd.Ledger.Domain.Escrows;
using Crowd.Ledger.Domain.Holds;
using Crowd.Ledger.Domain.Transfers;
using Crowd.Ledger.Domain.Withdrawals;

namespace Crowd.Ledger.Tests
{
    public sealed class DoubleEntryTests
    {
        private static readonly DateTimeOffset Luc = new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);
        private static readonly Guid DoanhNghiep = Guid.NewGuid();
        private static readonly Guid Labeler = Guid.NewGuid();
        private static readonly Guid DuAn = Guid.NewGuid();

        /// <summary>Thay doi so du rong cua mot tai khoan do posting gay ra (vao − ra).</summary>
        private static long ThayDoi(Posting p, string code)
        {
            long v;
            return p.ThayDoiSoDu().TryGetValue(code, out v) ? v : 0;
        }

        [Fact]
        public void So_tien_chuyen_phai_duong_VD_M_05()
        {
            Posting p = new Posting(TransferType.Deposit, "x", Luc);
            Assert.Throws<InvalidValueException>(() => p.Chuyen("a", "b", 0));
            Assert.Throws<InvalidValueException>(() => p.Chuyen("a", "b", -100));
        }

        [Fact]
        public void Khong_chuyen_tu_tai_khoan_sang_chinh_no()
        {
            Posting p = new Posting(TransferType.Deposit, "x", Luc);
            InvalidValueException ex = Assert.Throws<InvalidValueException>(() => p.Chuyen("a", "a", 100));
            Assert.Equal("cung_tai_khoan", ex.Code);
        }

        [Fact]
        public void Mot_lan_ghi_khong_co_hai_lan_chuyen_cung_chieu()
        {
            Posting p = new Posting(TransferType.Deposit, "x", Luc).Chuyen("a", "b", 100);
            InvalidValueException ex = Assert.Throws<InvalidValueException>(() => p.Chuyen("a", "b", 50));
            Assert.Equal("chuyen_trung", ex.Code);
        }

        [Fact]
        public void Moi_dong_tien_deu_can_bang_0()
        {
            List<Posting> tatCa = new List<Posting>
            {
                Postings.NapTien(Guid.NewGuid(), DoanhNghiep, 1000000, "vnpay", Luc),
                Postings.DatKyQuy(DuAn, DoanhNghiep, 520000, Luc),
                Postings.ChiThuongBaiDat(Guid.NewGuid(), DuAn, Labeler, 200000, 60000, Luc),
                Postings.GiaiPhongTreo(Guid.NewGuid(), Labeler, 200000, Luc),
                Postings.TraKyQuy(DuAn, DoanhNghiep, 260000, true, Luc),
                Postings.YeuCauRut(Guid.NewGuid(), Labeler, 2000000, 200000, Luc),
                Postings.HoanTatRut(Guid.NewGuid(), 1800000, "manual_transfer", Luc),
                Postings.DaoRut(Guid.NewGuid(), Labeler, 1800000, 200000, Luc),
            };

            foreach (Posting p in tatCa)
            {
                // Hinh dang cua Transfer bao dam dieu nay: tong thay doi cua moi tai khoan luon = 0.
                Assert.Equal(0, p.ThayDoiSoDu().Values.Sum());
                Assert.All(p.Transfers, t => Assert.True(t.Amount > 0));
                Assert.All(p.Transfers, t => Assert.Equal(p.Reference, t.Reference));
            }
        }

        [Fact]
        public void Thuong_bai_dat_theo_VD_M_15_escrow_tru_260k_labeler_200k_platform_60k()
        {
            Guid bai = Guid.NewGuid();
            Posting p = Postings.ChiThuongBaiDat(bai, DuAn, Labeler, 200000, 60000, Luc);

            Assert.Equal(TransferType.RewardPayout, p.Type);
            Assert.Equal("attempt:" + bai, p.Reference);
            Assert.Equal(2, p.Transfers.Count);
            Assert.Equal(-260000, ThayDoi(p, AccountCodes.ProjectEscrow(DuAn)));
            Assert.Equal(200000, ThayDoi(p, AccountCodes.LabelerPending(Labeler)));
            Assert.Equal(60000, ThayDoi(p, AccountCodes.PlatformFee));
        }

        [Fact]
        public void Phi_bang_0_thi_chi_mot_lan_chuyen()
        {
            Posting p = Postings.ChiThuongBaiDat(Guid.NewGuid(), DuAn, Labeler, 200000, 0, Luc);

            Transfer t = Assert.Single(p.Transfers);
            Assert.Equal(AccountCodes.ProjectEscrow(DuAn), t.FromAccount);
            Assert.Equal(AccountCodes.LabelerPending(Labeler), t.ToAccount);
        }

        [Fact]
        public void So_tien_nguoi_dung_xin_phai_duong_VD_M_05()
        {
            Assert.Throws<InvalidValueException>(() => Postings.NapTien(Guid.NewGuid(), DoanhNghiep, -500, "vnpay", Luc));
            Assert.Throws<InvalidValueException>(() => Postings.YeuCauRut(Guid.NewGuid(), Labeler, 0, 0, Luc));
        }

        [Fact]
        public void Rut_tien_giu_thuc_nhan_va_thue_tu_vi_kha_dung()
        {
            Posting p = Postings.YeuCauRut(Guid.NewGuid(), Labeler, 2000000, 200000, Luc);

            Assert.Equal(-2000000, ThayDoi(p, AccountCodes.LabelerAvailable(Labeler)));
            Assert.Equal(1800000, ThayDoi(p, AccountCodes.PayoutInFlight));
            Assert.Equal(200000, ThayDoi(p, AccountCodes.PlatformTaxWithheld));
        }

        [Fact]
        public void Dao_rut_tra_labeler_ca_thue_da_giu()
        {
            Posting p = Postings.DaoRut(Guid.NewGuid(), Labeler, 1800000, 200000, Luc);

            Assert.Equal(2000000, ThayDoi(p, AccountCodes.LabelerAvailable(Labeler)));
            Assert.Equal(-200000, ThayDoi(p, AccountCodes.PlatformTaxWithheld));
            Assert.Equal(-1800000, ThayDoi(p, AccountCodes.PayoutInFlight));
        }

        [Fact]
        public void Thay_doi_so_du_sap_theo_ma_tai_khoan_de_khoa_dung_thu_tu()
        {
            Posting p = Postings.ChiThuongBaiDat(Guid.NewGuid(), DuAn, Labeler, 200000, 60000, Luc);

            List<string> ma = p.ThayDoiSoDu().Keys.ToList();
            List<string> daSap = ma.OrderBy(x => x, StringComparer.Ordinal).ToList();
            Assert.Equal(daSap, ma);
        }

        [Fact]
        public void Moi_loai_deu_co_mo_ta()
        {
            foreach (TransferType loai in Enum.GetValues<TransferType>())
            {
                Assert.NotEqual(loai.ToString(), Transfer.MoTa(loai));
            }
        }

        [Fact]
        public void Chi_tai_khoan_cong_duoc_am()
        {
            Assert.True(AccountCodes.ChoPhepAm(AccountCodes.Gateway("vnpay")));
            Assert.False(AccountCodes.ChoPhepAm(AccountCodes.BusinessAvailable(DoanhNghiep)));
            Assert.False(AccountCodes.ChoPhepAm(AccountCodes.PlatformFee));
        }
    }

    public sealed class WithdrawalTests
    {
        private static readonly DateTimeOffset Luc = new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);

        /// <summary>Gia tri mac dinh cua setting ledger.withdraw_*.</summary>
        private static readonly QuyDinhRut QuyDinh = new QuyDinhRut
        {
            ToiThieuVnd = 50000,
            NguongThueVnd = 2000000,
            ThueSuatPhanTram = 10,
        };

        [Fact]
        public void Thue_TNCN_10_phan_tram_tu_2_trieu_theo_tung_lan_VD_M_11()
        {
            Assert.Equal(0, Withdrawal.TinhThue(1999999, QuyDinh.NguongThueVnd, QuyDinh.ThueSuatPhanTram));
            Assert.Equal(200000, Withdrawal.TinhThue(2000000, QuyDinh.NguongThueVnd, QuyDinh.ThueSuatPhanTram));
            Assert.Equal(250000, Withdrawal.TinhThue(2500009 - 9, QuyDinh.NguongThueVnd, QuyDinh.ThueSuatPhanTram));
            Assert.Equal(200000, Withdrawal.TinhThue(2000009, QuyDinh.NguongThueVnd, QuyDinh.ThueSuatPhanTram)); // lam tron XUONG den dong
        }

        [Fact]
        public void Lenh_rut_tinh_so_thuc_nhan()
        {
            Withdrawal w = Withdrawal.Tao(Guid.NewGuid(), 3000000, "VCB 0123", "k1", QuyDinh, Luc);

            Assert.Equal(300000, w.TaxVnd);
            Assert.Equal(2700000, w.NetVnd);
        }

        [Fact]
        public void Tu_choi_duoi_toi_thieu_va_thieu_khoa_idempotency()
        {
            Assert.Throws<InvalidValueException>(() => Withdrawal.Tao(Guid.NewGuid(), 10000, "VCB", "k", QuyDinh, Luc));
            Assert.Throws<InvalidValueException>(() => Withdrawal.Tao(Guid.NewGuid(), 100000, "VCB", "", QuyDinh, Luc));
        }

        [Fact]
        public void Lenh_da_chot_khong_chot_lai()
        {
            Withdrawal w = Withdrawal.Tao(Guid.NewGuid(), 100000, "VCB", "k", QuyDinh, Luc);
            w.Duyet(null, Luc);
            w.HoanTat(Luc);

            Assert.Throws<RuleViolationException>(() => w.ThatBai("x", Luc));
        }

        [Fact]
        public void Lenh_moi_cho_duyet_chua_chot_duoc_qua_cong()
        {
            Withdrawal w = Withdrawal.Tao(Guid.NewGuid(), 100000, "VCB", "k", QuyDinh, Luc);

            Assert.Equal(WithdrawalState.PendingApproval, w.State);
            Assert.Throws<RuleViolationException>(() => w.HoanTat(Luc));
            Assert.Throws<RuleViolationException>(() => w.ThatBai("x", Luc));
        }

        [Fact]
        public void Admin_duyet_hoac_tu_choi_mot_lan()
        {
            Guid admin = Guid.NewGuid();

            Withdrawal duyet = Withdrawal.Tao(Guid.NewGuid(), 100000, "VCB", "k", QuyDinh, Luc);
            duyet.Duyet(admin, Luc.AddHours(1));
            Assert.Equal(WithdrawalState.Requested, duyet.State);
            Assert.Equal(admin, duyet.ReviewedBy);
            Assert.Throws<RuleViolationException>(() => duyet.TuChoi(admin, "muon", Luc.AddHours(2)));

            Withdrawal tuChoi = Withdrawal.Tao(Guid.NewGuid(), 100000, "VCB", "k2", QuyDinh, Luc);
            Assert.Throws<InvalidValueException>(() => tuChoi.TuChoi(admin, "  ", Luc));
            tuChoi.TuChoi(admin, "Sai so tai khoan", Luc.AddHours(1));
            Assert.Equal(WithdrawalState.Rejected, tuChoi.State);
            Assert.Equal("Sai so tai khoan", tuChoi.FailureReason);
            Assert.Throws<RuleViolationException>(() => tuChoi.Duyet(admin, Luc.AddHours(2)));
        }

        [Fact]
        public void Thue_theo_quy_dinh_dang_hieu_luc()
        {
            // Admin doi nguong 1 trieu, thue suat 5%.
            Assert.Equal(50000, Withdrawal.TinhThue(1000000, 1000000, 5));
            Assert.Equal(0, Withdrawal.TinhThue(999999, 1000000, 5));
        }
    }

    public sealed class GateBatchTests
    {
        private static readonly DateTimeOffset Luc = new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);

        [Fact]
        public void Lo_cong_link_n_sharer_la_n_cong_1_lan_chuyen_tu_escrow()
        {
            Guid duAn = Guid.NewGuid();
            Guid s1 = Guid.NewGuid();
            Guid s2 = Guid.NewGuid();
            Dictionary<Guid, long> sharer = new Dictionary<Guid, long> { [s1] = 2800, [s2] = 1400 };

            Posting p = Postings.ChiTraCongLinkLo(Guid.NewGuid(), duAn, sharer, 3600, Luc);

            Assert.Equal(3, p.Transfers.Count);
            Assert.All(p.Transfers, t => Assert.Equal(AccountCodes.ProjectEscrow(duAn), t.FromAccount));
            Assert.Equal(-7800, p.ThayDoiSoDu()[AccountCodes.ProjectEscrow(duAn)]);
            Assert.Equal(3600, p.ThayDoiSoDu()[AccountCodes.PlatformFee]);
        }

        [Fact]
        public void Ngan_sach_cong_link_la_ngan_sach_rieng_khong_an_vao_phan_labeler()
        {
            // 3 suat x (5000 + 1000) = 18000 cho labeler + 12200 cho cong link.
            ProjectEscrow e = ProjectEscrow.Tao(Guid.NewGuid(), Guid.NewGuid(), 30200, Luc);
            e.GhiDieuKhoan(3, 5000, 1000, true, 12200);
            Assert.Equal(18000, e.DanhChoLabelerVnd());
            Assert.Equal(12200, e.NganSachCongConLai());

            e.TieuChoCongLink(2600);
            Assert.Equal(9600, e.NganSachCongConLai());

            // Ngan sach cong khai cao hon ky quy thuc (khong nen xay ra): van khong an vao phan labeler.
            ProjectEscrow thieu = ProjectEscrow.Tao(Guid.NewGuid(), Guid.NewGuid(), 20000, Luc);
            thieu.GhiDieuKhoan(3, 5000, 1000, true, 12200);
            Assert.Equal(2000, thieu.NganSachCongConLai());

            ProjectEscrow khongBat = ProjectEscrow.Tao(Guid.NewGuid(), Guid.NewGuid(), 30200, Luc);
            khongBat.GhiDieuKhoan(3, 5000, 1000, false, 0);
            Assert.Equal(0, khongBat.NganSachCongConLai());
        }

        [Fact]
        public void Luot_cong_link_chi_mot_lan_khi_gop_lo()
        {
            GateClick c = GateClick.Tao(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1400, 1200, Luc, Luc);
            Assert.Equal(GateClickState.Queued, c.State);
            Assert.Equal(2600, c.TongVnd);
            c.DaChi(Guid.NewGuid(), Luc);
            Assert.Equal(GateClickState.Paid, c.State);
        }
    }

    public sealed class HoldAndEscrowTests
    {
        private static readonly DateTimeOffset Luc = new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);

        [Fact]
        public void Treo_3_ngay_moi_giai_phong()
        {
            Guid baiLam = Guid.NewGuid();
            FundsHold h = FundsHold.TaoChoBaiDat(baiLam, Guid.NewGuid(), Guid.NewGuid(), 200000, Luc, TimeSpan.FromDays(3));
            Assert.Equal(HoldKind.ProjectReward, h.Kind);
            Assert.Equal(baiLam, h.SourceId);

            Assert.False(h.DenHan(Luc.AddDays(2)));
            Assert.Throws<RuleViolationException>(() => h.GiaiPhong(Luc.AddDays(2)));

            h.GiaiPhong(Luc.AddDays(3));
            Assert.Equal(HoldState.Released, h.State);
            Assert.Throws<RuleViolationException>(() => h.GiaiPhong(Luc.AddDays(4)));
        }

        [Fact]
        public void Thuong_treo_0_thi_den_han_ngay()
        {
            FundsHold h = FundsHold.TaoChoBaiDat(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 50000, Luc, TimeSpan.Zero);

            Assert.True(h.DenHan(Luc));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                FundsHold.TaoChoBaiDat(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 50000, Luc, TimeSpan.FromSeconds(-1)));
        }

        [Fact]
        public void Chan_tra_vuot_so_suat_VD_M_03()
        {
            ProjectEscrow e = ProjectEscrow.Tao(Guid.NewGuid(), Guid.NewGuid(), 1000000, Luc);
            Assert.False(e.VuotSoSuat(99));
            Assert.False(e.DaCoDieuKhoan);

            e.GhiDieuKhoan(3, 50000, 5000, false, 0);
            Assert.True(e.DaCoDieuKhoan);
            Assert.False(e.VuotSoSuat(2));
            Assert.True(e.VuotSoSuat(3));
        }
    }

    /// <summary>
    /// NC-B-01: du an ket thuc khi project.graded / khieu nai chap nhan chua toi ledger — ky quy DANG
    /// DONG, tra du so bai dat cuoi cung moi hoan phan con lai.
    /// </summary>
    public sealed class EscrowClosingTests
    {
        private static readonly DateTimeOffset Luc = new DateTimeOffset(2026, 10, 10, 8, 0, 0, TimeSpan.Zero);

        [Fact]
        public void Bat_dau_dong_giu_so_bai_can_tra_va_ly_do()
        {
            ProjectEscrow e = ProjectEscrow.Tao(Guid.NewGuid(), Guid.NewGuid(), 1000, Luc);
            e.BatDauDong(2, false);

            Assert.Equal(EscrowState.Closing, e.State);
            Assert.Equal(2, e.ExpectedPaidAttempts);
            Assert.False(e.ClosingIsCancel);
        }

        [Fact]
        public void Tra_du_so_bai_moi_duoc_dong()
        {
            ProjectEscrow e = ProjectEscrow.Tao(Guid.NewGuid(), Guid.NewGuid(), 1000, Luc);
            e.BatDauDong(2, true);

            Assert.False(e.DaChiDuDeDong(1));
            Assert.True(e.DaChiDuDeDong(2));
        }

        [Fact]
        public void Ky_quy_active_khong_bao_gio_tu_dong()
        {
            ProjectEscrow e = ProjectEscrow.Tao(Guid.NewGuid(), Guid.NewGuid(), 1000, Luc);

            Assert.False(e.DaChiDuDeDong(100));
        }

        [Fact]
        public void Khong_bat_dau_dong_ky_quy_da_dong_hoac_so_bai_khong_duong()
        {
            ProjectEscrow e = ProjectEscrow.Tao(Guid.NewGuid(), Guid.NewGuid(), 1000, Luc);
            Assert.Throws<ArgumentOutOfRangeException>(() => e.BatDauDong(0, false));

            e.Dong(Luc);
            Assert.Throws<InvalidOperationException>(() => e.BatDauDong(1, false));
        }

        [Fact]
        public void Ky_quy_dang_dong_khong_con_ngan_sach_cong_link()
        {
            ProjectEscrow e = ProjectEscrow.Tao(Guid.NewGuid(), Guid.NewGuid(), 1_000_000, Luc);
            e.GhiDieuKhoan(1, 1000, 300, true, 100_000);
            Assert.True(e.NganSachCongConLai() > 0);

            e.BatDauDong(1, false);
            Assert.Equal(0, e.NganSachCongConLai());
        }
    }
}
