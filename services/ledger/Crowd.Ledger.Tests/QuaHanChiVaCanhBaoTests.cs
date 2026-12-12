using System;
using System.Collections.Generic;
using Crowd.Contracts.Ledger;
using Crowd.Ledger.Api.Services;
using Crowd.Ledger.Domain.DoiSoat;
using Crowd.Ledger.Domain.Withdrawals;
using Xunit;

namespace Crowd.Ledger.Tests
{
    /// <summary>
    /// C17: lenh rut da duyet qua ledger.stuck_payout_after chua chuyen → event withdrawal.payout_overdue MOT LAN moi lenh.
    /// C12: canh bao doi soat ky thuat — cung mot ngay lech chi nhac toi da mot lan moi 24 gio.
    /// </summary>
    public sealed class QuaHanChiVaCanhBaoTests
    {
        private static readonly DateTimeOffset Duyet = new DateTimeOffset(2026, 12, 10, 2, 0, 0, TimeSpan.Zero);
        private static readonly TimeSpan Nguong = TimeSpan.FromHours(24);
        private static readonly QuyDinhRut Quy = new QuyDinhRut { ToiThieuVnd = 50000 };

        private static Withdrawal LenhDaDuyet(long soTien, DateTimeOffset luc)
        {
            Withdrawal w = Withdrawal.Tao(Guid.CreateVersion7(), soTien, "0123456789", Guid.NewGuid().ToString("N"), Quy, luc.AddMinutes(-5));
            w.Duyet(null, luc);
            return w;
        }

        [Fact]
        public void Lenh_chua_qua_han_thi_khong_bao()
        {
            Withdrawal w = LenhDaDuyet(5000000, Duyet);

            Assert.False(w.CanBaoQuaHanChi(Duyet.AddHours(23).AddMinutes(59), Nguong));
            Assert.False(w.DanhDauDaBaoQuaHanChi(Duyet.AddHours(23).AddMinutes(59), Nguong));
            Assert.Null(w.PayoutOverdueNotifiedAt);
        }

        [Fact]
        public void Lenh_toi_han_chi_duoc_bao_mot_lan()
        {
            Withdrawal w = LenhDaDuyet(5000000, Duyet);
            DateTimeOffset toiHan = Duyet.AddHours(24);

            Assert.True(w.DanhDauDaBaoQuaHanChi(toiHan, Nguong));
            Assert.Equal(toiHan, w.PayoutOverdueNotifiedAt);

            // Quet lai o cac vong sau: khong phat lan hai.
            Assert.False(w.DanhDauDaBaoQuaHanChi(toiHan.AddMinutes(5), Nguong));
            Assert.False(w.DanhDauDaBaoQuaHanChi(toiHan.AddDays(3), Nguong));
            Assert.Equal(toiHan, w.PayoutOverdueNotifiedAt);
        }

        [Fact]
        public void Tinh_tu_luc_duyet_chu_khong_phai_luc_tao()
        {
            // Tao luc 02:00 hom truoc nhung admin duyet luc 02:00 hom nay: hom nay 10:00 chua tinh la treo 24 gio.
            Withdrawal w = Withdrawal.Tao(Guid.CreateVersion7(), 100000, "0123456789", "k1", Quy, Duyet.AddDays(-2));
            w.Duyet(Guid.CreateVersion7(), Duyet);

            Assert.Equal(Duyet, w.DuyetLuc);
            Assert.False(w.CanBaoQuaHanChi(Duyet.AddHours(8), Nguong));
            Assert.True(w.CanBaoQuaHanChi(Duyet.AddHours(24), Nguong));
        }

        [Fact]
        public void Lenh_chua_duyet_hoac_da_chot_thi_khong_bao()
        {
            Withdrawal choDuyet = Withdrawal.Tao(Guid.CreateVersion7(), 100000, "0123456789", "k2", Quy, Duyet.AddDays(-5));
            Assert.False(choDuyet.CanBaoQuaHanChi(Duyet.AddDays(3), Nguong));

            Withdrawal xong = LenhDaDuyet(100000, Duyet);
            xong.HoanTat(Duyet.AddHours(20));
            Assert.False(xong.CanBaoQuaHanChi(Duyet.AddDays(3), Nguong));

            Withdrawal hong = LenhDaDuyet(100000, Duyet);
            hong.ThatBai("khong ro tai khoan", Duyet.AddHours(30));
            Assert.False(hong.CanBaoQuaHanChi(Duyet.AddDays(3), Nguong));
        }

        [Fact]
        public void Vong_quet_phat_dung_mot_event_cho_moi_lenh_qua_han()
        {
            Withdrawal cu1 = LenhDaDuyet(5000000, Duyet);
            Withdrawal cu2 = LenhDaDuyet(120000, Duyet.AddHours(1));
            Withdrawal moi = LenhDaDuyet(300000, Duyet.AddHours(20));
            List<Withdrawal> ds = new List<Withdrawal> { cu1, cu2, moi };

            DateTimeOffset vong1 = Duyet.AddHours(26);
            List<WithdrawalPayoutOverdue> phat = Quet(ds, vong1);
            Assert.Equal(2, phat.Count);
            Assert.Equal(cu1.Id, phat[0].WithdrawalId);
            Assert.Equal(cu2.Id, phat[1].WithdrawalId);
            Assert.Equal(5000000, phat[0].AmountVnd);
            Assert.Equal(cu1.LabelerId, phat[0].UserId);
            Assert.Equal(Duyet, phat[0].ApprovedAt);

            // Vong sau: lenh cu da danh dau → khong phat lai, lenh "moi" van chua toi han.
            Assert.Empty(Quet(ds, vong1.AddMinutes(5)));

            // Mot ngay sau, lenh "moi" toi han → chi no duoc bao.
            List<WithdrawalPayoutOverdue> vong3 = Quet(ds, Duyet.AddHours(20 + 24));
            Assert.Single(vong3);
            Assert.Equal(moi.Id, vong3[0].WithdrawalId);
        }

        /// <summary>Mo phong mot vong quet: lenh nao DanhDauDaBaoQuaHanChi tra true thi phat event.</summary>
        private static List<WithdrawalPayoutOverdue> Quet(List<Withdrawal> ds, DateTimeOffset bayGio)
        {
            List<WithdrawalPayoutOverdue> phat = new List<WithdrawalPayoutOverdue>();
            foreach (Withdrawal w in ds)
            {
                if (w.DanhDauDaBaoQuaHanChi(bayGio, Nguong))
                {
                    phat.Add(DoiSoatSoCaiService.TaoSuKienQuaHan(w));
                }
            }

            return phat;
        }

        // ---- canh bao doi soat: nhac toi da mot lan moi ngay ----

        [Fact]
        public void Khoa_canh_bao_la_ngay_va_loai()
        {
            Assert.Equal("2026-12-10:so_du_lech", CanhBaoDoiSoat.TaoKhoa(new DateOnly(2026, 12, 10), "so_du_lech"));
            Assert.Throws<ArgumentException>(() => CanhBaoDoiSoat.TaoKhoa(new DateOnly(2026, 12, 10), " "));
        }

        [Fact]
        public void Loi_moi_thi_bao_ngay()
        {
            Assert.True(CanhBaoDoiSoat.CanBao(null, Duyet));
        }

        [Fact]
        public void Cung_mot_ngay_lech_chi_nhac_lai_sau_24_gio()
        {
            string khoa = CanhBaoDoiSoat.TaoKhoa(new DateOnly(2026, 12, 9), "chep_loi");
            CanhBaoDoiSoat c = CanhBaoDoiSoat.Tao(khoa, Duyet);
            Assert.Equal(1, c.AlertCount);

            // Cac vong 5 phut sau (loi van con): khong gui them.
            Assert.False(c.DaBaoLai(Duyet.AddMinutes(5)));
            Assert.False(c.DaBaoLai(Duyet.AddHours(23).AddMinutes(59)));
            Assert.Equal(1, c.AlertCount);
            Assert.Equal(Duyet, c.LastAlertAt);

            // Du 24 gio ma van lech: nhac lai mot lan, roi lai chan tiep.
            DateTimeOffset homSau = Duyet.AddHours(24);
            Assert.True(c.DaBaoLai(homSau));
            Assert.Equal(2, c.AlertCount);
            Assert.Equal(homSau, c.LastAlertAt);
            Assert.False(c.DaBaoLai(homSau.AddHours(1)));
            Assert.Equal(2, c.AlertCount);
        }

        [Fact]
        public void Loi_khac_ngay_hoac_khac_loai_khong_chan_nhau()
        {
            Assert.NotEqual(
                CanhBaoDoiSoat.TaoKhoa(new DateOnly(2026, 12, 9), "so_du_lech"),
                CanhBaoDoiSoat.TaoKhoa(new DateOnly(2026, 12, 10), "so_du_lech"));
            Assert.NotEqual(
                CanhBaoDoiSoat.TaoKhoa(new DateOnly(2026, 12, 9), "so_du_lech"),
                CanhBaoDoiSoat.TaoKhoa(new DateOnly(2026, 12, 9), "tai_khoan_am"));
        }
    }
}
