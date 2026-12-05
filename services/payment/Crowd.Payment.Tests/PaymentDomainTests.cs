using System;
using Crowd.Payment.Domain.Common;
using Crowd.Payment.Domain.Deposits;
using Crowd.Payment.Domain.Payouts;

namespace Crowd.Payment.Tests
{
    public sealed class DepositTests
    {
        private static readonly DateTimeOffset Luc = new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);

        /// <summary>Gia tri mac dinh cua setting payment.deposit_min_vnd / deposit_max_vnd.</summary>
        private static readonly QuyDinhNap QuyDinh = new QuyDinhNap
        {
            ToiThieuVnd = 10000,
            ToiDaVnd = 500000000,
        };

        private static PaymentIntent LenhNap()
        {
            return PaymentIntent.Tao(Guid.NewGuid(), 1000000, "vnpay", "k1", QuyDinh, Luc);
        }

        [Fact]
        public void Webhook_lap_lai_cung_ma_giao_dich_khong_ghi_lan_hai()
        {
            PaymentIntent p = LenhNap();

            Assert.True(p.XacNhanThanhCong("TXN1", 1000000, Luc));
            Assert.False(p.XacNhanThanhCong("TXN1", 1000000, Luc));
            Assert.Equal(PaymentIntentStatus.Succeeded, p.Status);
        }

        [Fact]
        public void Cong_bao_sai_so_tien_thi_tu_choi()
        {
            RuleViolationException ex = Assert.Throws<RuleViolationException>(() => LenhNap().XacNhanThanhCong("TXN1", 10000, Luc));
            Assert.Equal("sai_so_tien", ex.Code);
        }

        [Fact]
        public void So_tien_nap_ngoai_khoang_bi_tu_choi()
        {
            Assert.Throws<InvalidValueException>(() => PaymentIntent.Tao(Guid.NewGuid(), -1, "vnpay", "k", QuyDinh, Luc));
            Assert.Throws<InvalidValueException>(() => PaymentIntent.Tao(Guid.NewGuid(), 5000, "vnpay", "k", QuyDinh, Luc));
        }

        [Fact]
        public void Chuyen_khoan_thu_cong_bao_da_chuyen_roi_admin_duyet()
        {
            PaymentIntent p = PaymentIntent.TaoChuyenKhoan(Guid.NewGuid(), 2000000, "k", QuyDinh, Luc);
            Assert.StartsWith("CROWD", p.TransferCode);
            Assert.Equal(PaymentIntent.ChuyenKhoanThuCong, p.Provider);

            p.BaoDaChuyen(Luc.AddMinutes(5));
            p.BaoDaChuyen(Luc.AddMinutes(6));   // bam lai: khong loi
            Assert.Equal(PaymentIntentStatus.AwaitingApproval, p.Status);

            Guid admin = Guid.NewGuid();
            p.DuyetChuyenKhoan(admin, "FT2610010001", Luc.AddHours(1));
            Assert.Equal(PaymentIntentStatus.Succeeded, p.Status);
            Assert.Equal("FT2610010001", p.ProviderTxnId);
            Assert.Equal(admin, p.ReviewedBy);

            Assert.Throws<RuleViolationException>(() => p.TuChoiChuyenKhoan(admin, "x", Luc.AddHours(2)));
        }

        [Fact]
        public void Chuyen_khoan_thu_cong_tu_choi_phai_co_ly_do()
        {
            PaymentIntent p = PaymentIntent.TaoChuyenKhoan(Guid.NewGuid(), 2000000, "k", QuyDinh, Luc);
            p.BaoDaChuyen(Luc);

            Assert.Throws<InvalidValueException>(() => p.TuChoiChuyenKhoan(Guid.NewGuid(), " ", Luc));
            p.TuChoiChuyenKhoan(Guid.NewGuid(), "Khong thay tien ve", Luc);
            Assert.Equal(PaymentIntentStatus.Rejected, p.Status);
            Assert.Throws<RuleViolationException>(() => p.DuyetChuyenKhoan(null, null, Luc));
        }

        [Fact]
        public void Lenh_qua_cong_khong_duyet_tay_duoc()
        {
            RuleViolationException ex = Assert.Throws<RuleViolationException>(() => LenhNap().DuyetChuyenKhoan(Guid.NewGuid(), null, Luc));
            Assert.Equal("khong_phai_chuyen_khoan", ex.Code);
        }
    }

    public sealed class PayoutTests
    {
        private static readonly DateTimeOffset Luc = new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);

        [Fact]
        public void Admin_xac_nhan_da_chuyen_kem_ma_giao_dich()
        {
            Payout p = Payout.Tao(Guid.NewGuid(), Guid.NewGuid(), 100000, "VCB", Luc);
            Guid admin = Guid.NewGuid();

            Assert.Throws<InvalidValueException>(() => p.DaChuyen(admin, "  ", Luc));

            p.DaChuyen(admin, " FT2612040001 ", Luc);
            Assert.Equal(PayoutStatus.Succeeded, p.Status);
            Assert.Equal("FT2612040001", p.ProviderTxnId);
            Assert.Equal(admin, p.ReviewedBy);
            Assert.Equal(Luc, p.CompletedAt);
        }

        [Fact]
        public void Khong_chuyen_duoc_phai_ghi_ly_do()
        {
            Payout p = Payout.Tao(Guid.NewGuid(), Guid.NewGuid(), 100000, "VCB", Luc);

            Assert.Throws<InvalidValueException>(() => p.KhongChuyenDuoc(Guid.NewGuid(), null, Luc));

            p.KhongChuyenDuoc(Guid.NewGuid(), "Số tài khoản không tồn tại", Luc);
            Assert.Equal(PayoutStatus.Failed, p.Status);
            Assert.Equal("Số tài khoản không tồn tại", p.FailureReason);
        }

        [Fact]
        public void Lenh_da_chot_khong_xu_ly_lai()
        {
            Payout p = Payout.Tao(Guid.NewGuid(), Guid.NewGuid(), 100000, "VCB", Luc);
            p.DaChuyen(Guid.NewGuid(), "FT1", Luc);

            RuleViolationException ex = Assert.Throws<RuleViolationException>(() => p.KhongChuyenDuoc(Guid.NewGuid(), "x", Luc));
            Assert.Equal("lenh_chi_da_chot", ex.Code);
            Assert.Throws<RuleViolationException>(() => p.DaChuyen(Guid.NewGuid(), "FT2", Luc));
        }
    }
}
