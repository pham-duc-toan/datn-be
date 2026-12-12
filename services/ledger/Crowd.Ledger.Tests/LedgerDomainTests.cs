using System;
using System.Collections.Generic;
using System.Linq;
using Crowd.Ledger.Domain.Accounts;
using Crowd.Ledger.Domain.Common;
using Crowd.Ledger.Domain.Earnings;
using Crowd.Ledger.Domain.Escrows;
using Crowd.Ledger.Domain.GateClicks;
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
                Postings.DatKyQuy(DuAn, 1, DoanhNghiep, 520000, Luc),
                Postings.ChiThuongBaiDat(Guid.NewGuid(), DuAn, Labeler, 200000, 60000, Luc),
                Postings.ChiTraCongLink(Guid.NewGuid(), DuAn, Labeler, 2000, 600, Luc),
                Postings.HoaHongGioiThieu(Guid.NewGuid(), Labeler, 200, Luc),
                Postings.TraKyQuy(DuAn, 1, DoanhNghiep, 260000, true, Luc),
                Postings.YeuCauRut(Guid.NewGuid(), Labeler, 2000000, Luc),
                Postings.HoanTatRut(Guid.NewGuid(), 2000000, "manual_transfer", Luc),
                Postings.DaoRut(Guid.NewGuid(), Labeler, 2000000, Luc),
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
            Assert.Equal(200000, ThayDoi(p, AccountCodes.LabelerAvailable(Labeler)));
            Assert.Equal(60000, ThayDoi(p, AccountCodes.PlatformFee));
        }

        [Fact]
        public void Phi_bang_0_thi_chi_mot_lan_chuyen()
        {
            Posting p = Postings.ChiThuongBaiDat(Guid.NewGuid(), DuAn, Labeler, 200000, 0, Luc);

            Transfer t = Assert.Single(p.Transfers);
            Assert.Equal(AccountCodes.ProjectEscrow(DuAn), t.FromAccount);
            Assert.Equal(AccountCodes.LabelerAvailable(Labeler), t.ToAccount);
        }

        [Fact]
        public void Tien_cong_link_va_hoa_hong_vao_thang_vi_kha_dung_kien_truc_3_52()
        {
            Posting click = Postings.ChiTraCongLink(Guid.NewGuid(), DuAn, Labeler, 2000, 600, Luc);
            Assert.Equal(-2600, ThayDoi(click, AccountCodes.ProjectEscrow(DuAn)));
            Assert.Equal(2000, ThayDoi(click, AccountCodes.LabelerAvailable(Labeler)));
            Assert.Equal(600, ThayDoi(click, AccountCodes.PlatformFee));

            Posting hoaHong = Postings.HoaHongGioiThieu(Guid.NewGuid(), Labeler, 200, Luc);
            Assert.Equal(-200, ThayDoi(hoaHong, AccountCodes.PlatformFee));
            Assert.Equal(200, ThayDoi(hoaHong, AccountCodes.LabelerAvailable(Labeler)));

            // Khong con tai khoan "dang treo": moi lan chuyen chi cham vi kha dung, ky quy, phi nen tang.
            Assert.All(click.Transfers.Concat(hoaHong.Transfers), t => Assert.DoesNotContain(":pending", t.ToAccount, StringComparison.Ordinal));
        }

        [Fact]
        public void So_tien_nguoi_dung_xin_phai_duong_VD_M_05()
        {
            Assert.Throws<InvalidValueException>(() => Postings.NapTien(Guid.NewGuid(), DoanhNghiep, -500, "vnpay", Luc));
            Assert.Throws<InvalidValueException>(() => Postings.YeuCauRut(Guid.NewGuid(), Labeler, 0, Luc));
        }

        [Fact]
        public void Rut_tien_giu_du_so_tien_tu_vi_kha_dung()
        {
            Posting p = Postings.YeuCauRut(Guid.NewGuid(), Labeler, 2000000, Luc);

            Assert.Equal(-2000000, ThayDoi(p, AccountCodes.LabelerAvailable(Labeler)));
            Assert.Equal(2000000, ThayDoi(p, AccountCodes.PayoutInFlight));
            Assert.Equal(2, p.ThayDoiSoDu().Count);
        }

        [Fact]
        public void Dao_rut_tra_labeler_toan_bo()
        {
            Posting p = Postings.DaoRut(Guid.NewGuid(), Labeler, 2000000, Luc);

            Assert.Equal(2000000, ThayDoi(p, AccountCodes.LabelerAvailable(Labeler)));
            Assert.Equal(-2000000, ThayDoi(p, AccountCodes.PayoutInFlight));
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
        };

        [Fact]
        public void Lenh_rut_moi_cho_duyet_giu_nguyen_so_tien()
        {
            Withdrawal w = Withdrawal.Tao(Guid.NewGuid(), 3000000, " VCB 0123 ", "k1", QuyDinh, Luc);

            Assert.Equal(3000000, w.AmountVnd);
            Assert.Equal("VCB 0123", w.BankAccount);
            Assert.Equal(WithdrawalState.PendingApproval, w.State);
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
            ProjectEscrow e = ProjectEscrow.Tao(Guid.NewGuid(), 1, Guid.NewGuid(), 30200, Luc);
            e.GhiDieuKhoan(3, 5000, 1000, true, 12200);
            Assert.Equal(18000, e.DanhChoLabelerVnd());
            Assert.Equal(12200, e.NganSachCongConLai());

            e.TieuChoCongLink(2600);
            Assert.Equal(9600, e.NganSachCongConLai());

            // Tran (gate so voi tong da phat cua no — kien truc 3.54) KHONG doi khi ledger chi them.
            Assert.Equal(12200, e.TranNganSachCong());

            // Ngan sach cong khai cao hon ky quy thuc (khong nen xay ra): van khong an vao phan labeler.
            ProjectEscrow thieu = ProjectEscrow.Tao(Guid.NewGuid(), 1, Guid.NewGuid(), 20000, Luc);
            thieu.GhiDieuKhoan(3, 5000, 1000, true, 12200);
            Assert.Equal(2000, thieu.NganSachCongConLai());
            Assert.Equal(2000, thieu.TranNganSachCong());

            ProjectEscrow khongBat = ProjectEscrow.Tao(Guid.NewGuid(), 1, Guid.NewGuid(), 30200, Luc);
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

    public sealed class EarningAndEscrowTests
    {
        private static readonly DateTimeOffset Luc = new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);

        [Fact]
        public void Khoan_thu_ghi_dung_nguon_va_so_tien()
        {
            Guid baiLam = Guid.NewGuid();
            Earning e = Earning.ChoBaiDat(baiLam, Guid.NewGuid(), Guid.NewGuid(), 200000, Luc);
            Assert.Equal(EarningKind.ProjectReward, e.Kind);
            Assert.Equal(baiLam, e.SourceId);
            Assert.Equal(Luc, e.EarnedAt);
            Assert.Null(e.LinkId);

            Guid link = Guid.NewGuid();
            Earning c = Earning.ChoCongLink(EarningKind.GateClick, Guid.NewGuid(), Guid.NewGuid(), link, Guid.NewGuid(), 2000, Luc);
            Assert.Equal(link, c.LinkId);
        }

        [Fact]
        public void Khoan_thu_phai_duong_va_cong_link_chi_GateClick_Referral()
        {
            Assert.Throws<InvalidValueException>(() => Earning.ChoBaiDat(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 0, Luc));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                Earning.ChoCongLink(EarningKind.ProjectReward, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1000, Luc));
        }

        [Fact]
        public void Chan_tra_vuot_so_suat_VD_M_03()
        {
            ProjectEscrow e = ProjectEscrow.Tao(Guid.NewGuid(), 1, Guid.NewGuid(), 1000000, Luc);
            Assert.False(e.VuotSoSuat(99));
            Assert.False(e.DaCoDieuKhoan);

            e.GhiDieuKhoan(3, 50000, 5000, false, 0);
            Assert.True(e.DaCoDieuKhoan);
            Assert.False(e.VuotSoSuat(2));
            Assert.True(e.VuotSoSuat(3));
        }
    }

    /// <summary>
    /// NC-B-01: du an ket thuc khi project.graded chua toi ledger — ky quy DANG
    /// DONG, tra du so bai dat cuoi cung moi hoan phan con lai.
    /// </summary>
    public sealed class EscrowClosingTests
    {
        private static readonly DateTimeOffset Luc = new DateTimeOffset(2026, 10, 10, 8, 0, 0, TimeSpan.Zero);

        [Fact]
        public void Bat_dau_dong_giu_so_bai_can_tra_va_ly_do()
        {
            ProjectEscrow e = ProjectEscrow.Tao(Guid.NewGuid(), 1, Guid.NewGuid(), 1000, Luc);
            e.BatDauDong(2, false);

            Assert.Equal(EscrowState.Closing, e.State);
            Assert.Equal(2, e.ExpectedPaidAttempts);
            Assert.False(e.ClosingIsCancel);
        }

        [Fact]
        public void Tra_du_so_bai_moi_duoc_dong()
        {
            ProjectEscrow e = ProjectEscrow.Tao(Guid.NewGuid(), 1, Guid.NewGuid(), 1000, Luc);
            e.BatDauDong(2, true);

            Assert.False(e.DaChiDuDeDong(1));
            Assert.True(e.DaChiDuDeDong(2));
        }

        [Fact]
        public void Ky_quy_active_khong_bao_gio_tu_dong()
        {
            ProjectEscrow e = ProjectEscrow.Tao(Guid.NewGuid(), 1, Guid.NewGuid(), 1000, Luc);

            Assert.False(e.DaChiDuDeDong(100));
        }

        [Fact]
        public void Khong_bat_dau_dong_ky_quy_da_dong_hoac_so_bai_khong_duong()
        {
            ProjectEscrow e = ProjectEscrow.Tao(Guid.NewGuid(), 1, Guid.NewGuid(), 1000, Luc);
            Assert.Throws<ArgumentOutOfRangeException>(() => e.BatDauDong(0, false));

            e.Dong(Luc);
            Assert.Throws<InvalidOperationException>(() => e.BatDauDong(1, false));
        }

        [Fact]
        public void Ky_quy_dang_dong_khong_con_ngan_sach_cong_link()
        {
            ProjectEscrow e = ProjectEscrow.Tao(Guid.NewGuid(), 1, Guid.NewGuid(), 1_000_000, Luc);
            e.GhiDieuKhoan(1, 1000, 300, true, 100_000);
            Assert.True(e.NganSachCongConLai() > 0);

            e.BatDauDong(1, false);
            Assert.Equal(0, e.NganSachCongConLai());
        }
    }
}
