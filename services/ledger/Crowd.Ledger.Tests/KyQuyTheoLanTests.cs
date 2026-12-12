using System;
using System.Collections.Generic;
using System.Linq;
using Crowd.Ledger.Domain.Accounts;
using Crowd.Ledger.Domain.Escrows;
using Crowd.Ledger.Domain.Transfers;

namespace Crowd.Ledger.Tests
{
    /// <summary>
    /// Ky quy theo (du an, lan gui duyet) — C15 / C16, kien truc 3.71. Mo phong ledger trong bo nho bang CHINH luat thuan
    /// (KyQuyTheoLan) va CHINH cac posting that (Postings): kiem tien chay dung o moi thu tu event toi. (Phan khoa hang /
    /// SQL cua MoneyFlowService can database that — kiem o E2E.)
    /// </summary>
    public sealed class KyQuyTheoLanTests
    {
        private static readonly DateTimeOffset Luc = new DateTimeOffset(2026, 12, 12, 8, 0, 0, TimeSpan.Zero);
        private static readonly Guid Chu = Guid.NewGuid();
        private const long NapBanDau = 5_000_000;
        private const long KyQuy = 1_300_000;

        /// <summary>Ledger thu nho: so du tai khoan, cac dong ky quy, nhat ky posting (type + reference), event phat ra.</summary>
        private sealed class MoPhongLedger
        {
            private readonly HashSet<string> _daGhi = new HashSet<string>(StringComparer.Ordinal);

            public Dictionary<string, long> SoDu { get; } = new Dictionary<string, long>(StringComparer.Ordinal);

            public List<ProjectEscrow> Dong { get; } = new List<ProjectEscrow>();

            public List<string> Phat { get; } = new List<string>();

            public List<string> ThamChieu { get; } = new List<string>();

            public long Lay(string ma)
            {
                long v;
                return SoDu.TryGetValue(ma, out v) ? v : 0;
            }

            public void Nap(Guid chu, long tien)
            {
                Ghi(Postings.NapTien(Guid.NewGuid(), chu, tien, "vnpay", Luc));
            }

            private void Ghi(Posting p)
            {
                // Giong LedgerWriter.GhiAsync: cung (Type, Reference) chi ghi MOT lan; tru tai khoan cong khong duoc am.
                if (!_daGhi.Add(p.Type + "|" + p.Reference))
                {
                    return;
                }

                foreach (KeyValuePair<string, long> d in p.ThayDoiSoDu())
                {
                    long moi = Lay(d.Key) + d.Value;
                    if (moi < 0 && !AccountCodes.ChoPhepAm(d.Key))
                    {
                        throw new InvalidOperationException("khong_du_so_du " + d.Key);
                    }

                    SoDu[d.Key] = moi;
                }

                ThamChieu.Add(p.Reference);
            }

            public void YeuCau(Guid duAn, int lan, Guid chu, long tien)
            {
                ProjectEscrow? lanCu = Dong.FirstOrDefault(e => e.ProjectId == duAn && e.DangHieuLuc);
                ViecKhiYeuCauKyQuy viec = KyQuyTheoLan.KhiYeuCau(Dong.Where(e => e.ProjectId == duAn).ToList(), lan);
                if (viec == ViecKhiYeuCauKyQuy.BoQua)
                {
                    return;
                }

                if (viec == ViecKhiYeuCauKyQuy.LanCuDaDuyet)
                {
                    throw new InvalidOperationException("ky_quy_lan_cu_dang_chay");
                }

                if (viec == ViecKhiYeuCauKyQuy.TraLanCuRoiGiu)
                {
                    HoanVeNhap(lanCu!);
                }

                if (Lay(AccountCodes.BusinessAvailable(chu)) < tien)
                {
                    Phat.Add("escrow.rejected:" + lan);
                    return;
                }

                Ghi(Postings.DatKyQuy(duAn, lan, chu, tien, Luc));
                Dong.Add(ProjectEscrow.Tao(duAn, lan, chu, tien, Luc));
                Phat.Add("escrow.reserved:" + lan);
            }

            public void VeNhap(Guid duAn, int lan, Guid chu)
            {
                ProjectEscrow? e = Dong.FirstOrDefault(x => x.ProjectId == duAn && x.SubmissionRound == lan);
                switch (KyQuyTheoLan.KhiVeNhap(e))
                {
                    case ViecKhiVeNhap.GhiBiaMo:
                        Dong.Add(ProjectEscrow.TaoDaRut(duAn, lan, chu, Luc));
                        break;
                    case ViecKhiVeNhap.HoanVeNhap:
                        HoanVeNhap(e!);
                        break;
                    default:
                        break;
                }
            }

            private void HoanVeNhap(ProjectEscrow e)
            {
                long conLai = Lay(AccountCodes.ProjectEscrow(e.ProjectId));
                if (conLai > 0)
                {
                    Ghi(Postings.TraKyQuy(e.ProjectId, e.SubmissionRound, e.OwnerId, conLai, true, Luc));
                }

                e.TraVeNhap(Luc);
            }

            public int SoDongDangHieuLuc(Guid duAn)
            {
                return Dong.Count(e => e.ProjectId == duAn && e.DangHieuLuc);
            }
        }

        private static MoPhongLedger MoiLedger()
        {
            MoPhongLedger l = new MoPhongLedger();
            l.Nap(Chu, NapBanDau);
            return l;
        }

        private static long Vi(MoPhongLedger l)
        {
            return l.Lay(AccountCodes.BusinessAvailable(Chu));
        }

        private static long KyQuyDangGiu(MoPhongLedger l, Guid duAn)
        {
            return l.Lay(AccountCodes.ProjectEscrow(duAn));
        }

        [Fact]
        public void Ky_quy_lan_2_sau_khi_da_tra_lan_1()
        {
            Guid duAn = Guid.NewGuid();
            MoPhongLedger l = MoiLedger();

            l.YeuCau(duAn, 1, Chu, KyQuy);
            Assert.Equal(NapBanDau - KyQuy, Vi(l));
            Assert.Equal(KyQuy, KyQuyDangGiu(l, duAn));

            l.VeNhap(duAn, 1, Chu);
            Assert.Equal(NapBanDau, Vi(l));
            Assert.Equal(0, KyQuyDangGiu(l, duAn));

            l.YeuCau(duAn, 2, Chu, KyQuy);
            Assert.Equal(NapBanDau - KyQuy, Vi(l));
            Assert.Equal(KyQuy, KyQuyDangGiu(l, duAn));
            Assert.Equal(new List<string> { "escrow.reserved:1", "escrow.reserved:2" }, l.Phat);
            Assert.Contains("escrow:" + duAn + ":1", l.ThamChieu);
            Assert.Contains("refund:" + duAn + ":1", l.ThamChieu);
            Assert.Contains("escrow:" + duAn + ":2", l.ThamChieu);

            // Chi mot ky quy dang giu: lan 1 Returned, lan 2 Active.
            Assert.Equal(1, l.SoDongDangHieuLuc(duAn));
            Assert.Equal(EscrowState.Returned, l.Dong.Single(e => e.SubmissionRound == 1).State);
            Assert.Equal(EscrowState.Active, l.Dong.Single(e => e.SubmissionRound == 2).State);
        }

        [Fact]
        public void Event_lap_khong_giu_tien_hai_lan()
        {
            Guid duAn = Guid.NewGuid();
            MoPhongLedger l = MoiLedger();

            l.YeuCau(duAn, 1, Chu, KyQuy);
            l.YeuCau(duAn, 1, Chu, KyQuy);
            Assert.Equal(NapBanDau - KyQuy, Vi(l));
            Assert.Single(l.Dong);
            Assert.Equal(new List<string> { "escrow.reserved:1" }, l.Phat);

            // Ve Nhap giao lai nhieu lan cung chi hoan mot lan.
            l.VeNhap(duAn, 1, Chu);
            l.VeNhap(duAn, 1, Chu);
            Assert.Equal(NapBanDau, Vi(l));

            // Yeu cau lan 1 giao lai SAU khi da tra ve: van khong giu lai.
            l.YeuCau(duAn, 1, Chu, KyQuy);
            Assert.Equal(NapBanDau, Vi(l));
            Assert.Equal(0, l.SoDongDangHieuLuc(duAn));
        }

        [Fact]
        public void Ve_nhap_toi_truoc_ky_quy_thi_ghi_bia_mo_va_khong_giu_tien()
        {
            Guid duAn = Guid.NewGuid();
            MoPhongLedger l = MoiLedger();

            l.VeNhap(duAn, 1, Chu);
            ProjectEscrow bia = Assert.Single(l.Dong);
            Assert.Equal(EscrowState.Returned, bia.State);
            Assert.Equal(0, bia.ReservedVnd);

            l.YeuCau(duAn, 1, Chu, KyQuy);
            Assert.Equal(NapBanDau, Vi(l));
            Assert.Empty(l.Phat);
            Assert.Equal(0, l.SoDongDangHieuLuc(duAn));
        }

        [Fact]
        public void Yeu_cau_lan_2_toi_truoc_khi_ve_nhap_lan_1_thi_tra_lan_1_roi_giu_lan_2()
        {
            Guid duAn = Guid.NewGuid();
            MoPhongLedger l = MoiLedger();

            l.YeuCau(duAn, 1, Chu, KyQuy);
            l.YeuCau(duAn, 2, Chu, KyQuy);      // project.returned_to_draft cua lan 1 chua toi
            Assert.Equal(NapBanDau - KyQuy, Vi(l));
            Assert.Equal(1, l.SoDongDangHieuLuc(duAn));

            l.VeNhap(duAn, 1, Chu);              // toi muon: dong lan 1 da Returned → khong hoan lan hai
            Assert.Equal(NapBanDau - KyQuy, Vi(l));
            Assert.Equal(KyQuy, KyQuyDangGiu(l, duAn));
        }

        [Fact]
        public void Yeu_cau_cu_toi_muon_sau_khi_da_gui_lai_thi_bo_qua()
        {
            Guid duAn = Guid.NewGuid();
            MoPhongLedger l = MoiLedger();

            l.YeuCau(duAn, 2, Chu, KyQuy);
            l.YeuCau(duAn, 1, Chu, KyQuy);
            Assert.Equal(NapBanDau - KyQuy, Vi(l));
            Assert.Equal(1, l.SoDongDangHieuLuc(duAn));
            Assert.Equal(2, l.Dong.Single().SubmissionRound);
        }

        [Fact]
        public void Moi_thu_tu_toi_cua_yeu_cau_1_ve_nhap_1_yeu_cau_2_deu_ra_cung_ket_qua()
        {
            string[] viec = { "yc1", "vn1", "yc2" };
            foreach (int[] thuTu in HoanVi(viec.Length))
            {
                Guid duAn = Guid.NewGuid();
                MoPhongLedger l = MoiLedger();
                ChayThuTu(l, duAn, thuTu.Select(i => viec[i]));

                string ten = string.Join(",", thuTu.Select(i => viec[i]));

                // Cuoi cung: ky quy lan 2 dang giu, dung mot dong dang hieu luc, tien khong mat khong du.
                Assert.True(Vi(l) == NapBanDau - KyQuy, "vi sai o thu tu " + ten);
                Assert.True(KyQuyDangGiu(l, duAn) == KyQuy, "ky quy sai o thu tu " + ten);
                Assert.True(l.SoDongDangHieuLuc(duAn) == 1, "so dong dang hieu luc sai o thu tu " + ten);
                Assert.True(l.Dong.Single(e => e.DangHieuLuc).SubmissionRound == 2, "dong dang hieu luc khong phai lan 2 o thu tu " + ten);
                Assert.True(Vi(l) + KyQuyDangGiu(l, duAn) == NapBanDau, "tien khong bao toan o thu tu " + ten);

                // Moi lan chi duoc bao "da giu" toi da mot lan.
                Assert.True(l.Phat.Count(x => x == "escrow.reserved:2") == 1, "lan 2 phai duoc bao dung mot lan o thu tu " + ten);
                Assert.True(l.Phat.Count(x => x == "escrow.reserved:1") <= 1, "lan 1 bao qua mot lan o thu tu " + ten);
            }
        }

        [Fact]
        public void Moi_thu_tu_toi_cua_bon_event_gui_1_rut_1_gui_2_rut_2_deu_tra_het_tien()
        {
            string[] viec = { "yc1", "vn1", "yc2", "vn2" };
            foreach (int[] thuTu in HoanVi(viec.Length))
            {
                Guid duAn = Guid.NewGuid();
                MoPhongLedger l = MoiLedger();
                ChayThuTu(l, duAn, thuTu.Select(i => viec[i]));

                string ten = string.Join(",", thuTu.Select(i => viec[i]));
                Assert.True(Vi(l) == NapBanDau, "tien chua ve het o thu tu " + ten);
                Assert.True(KyQuyDangGiu(l, duAn) == 0, "ky quy con tien o thu tu " + ten);
                Assert.True(l.SoDongDangHieuLuc(duAn) == 0, "con dong dang hieu luc o thu tu " + ten);
            }
        }

        [Fact]
        public void Thieu_tien_lan_2_thi_bao_tu_choi_dung_lan_va_lan_1_van_duoc_tra()
        {
            Guid duAn = Guid.NewGuid();
            MoPhongLedger l = MoiLedger();

            l.YeuCau(duAn, 1, Chu, KyQuy);
            l.VeNhap(duAn, 1, Chu);
            l.YeuCau(duAn, 2, Chu, NapBanDau + 1);

            Assert.Equal(NapBanDau, Vi(l));
            Assert.Equal(new List<string> { "escrow.reserved:1", "escrow.rejected:2" }, l.Phat);
            Assert.Equal(0, l.SoDongDangHieuLuc(duAn));
        }

        [Fact]
        public void Ky_quy_da_duyet_roi_thi_khong_the_ve_nhap_va_lan_moi_la_loi()
        {
            Guid duAn = Guid.NewGuid();
            ProjectEscrow e = ProjectEscrow.Tao(duAn, 1, Chu, KyQuy, Luc);
            e.GhiDieuKhoan(3, 200_000, 60_000, false, 0);

            Assert.Equal(ViecKhiVeNhap.BoQuaCanhBao, KyQuyTheoLan.KhiVeNhap(e));
            Assert.Throws<InvalidOperationException>(() => e.TraVeNhap(Luc));
            Assert.Equal(ViecKhiYeuCauKyQuy.LanCuDaDuyet, KyQuyTheoLan.KhiYeuCau(new List<ProjectEscrow> { e }, 2));
        }

        [Fact]
        public void Du_an_da_dong_thi_khong_ve_nhap_duoc()
        {
            ProjectEscrow e = ProjectEscrow.Tao(Guid.NewGuid(), 1, Chu, KyQuy, Luc);
            e.Dong(Luc);

            Assert.Equal(ViecKhiVeNhap.BoQuaCanhBao, KyQuyTheoLan.KhiVeNhap(e));
            Assert.Throws<InvalidOperationException>(() => e.TraVeNhap(Luc));
        }

        [Fact]
        public void Lan_gui_phai_tu_1_va_ma_giao_dich_theo_lan()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => ProjectEscrow.Tao(Guid.NewGuid(), 0, Chu, KyQuy, Luc));

            Guid duAn = Guid.NewGuid();
            Assert.Equal("escrow:" + duAn + ":3", Postings.DatKyQuy(duAn, 3, Chu, KyQuy, Luc).Reference);
            Assert.Equal("refund:" + duAn + ":3", Postings.TraKyQuy(duAn, 3, Chu, KyQuy, true, Luc).Reference);
            Assert.Equal("release:" + duAn + ":3", Postings.TraKyQuy(duAn, 3, Chu, KyQuy, false, Luc).Reference);
            Assert.NotEqual(Postings.DatKyQuy(duAn, 1, Chu, KyQuy, Luc).Reference, Postings.DatKyQuy(duAn, 2, Chu, KyQuy, Luc).Reference);
        }

        private static void ChayThuTu(MoPhongLedger l, Guid duAn, IEnumerable<string> viec)
        {
            foreach (string v in viec)
            {
                switch (v)
                {
                    case "yc1":
                        l.YeuCau(duAn, 1, Chu, KyQuy);
                        break;
                    case "vn1":
                        l.VeNhap(duAn, 1, Chu);
                        break;
                    case "yc2":
                        l.YeuCau(duAn, 2, Chu, KyQuy);
                        break;
                    case "vn2":
                        l.VeNhap(duAn, 2, Chu);
                        break;
                    default:
                        throw new InvalidOperationException(v);
                }
            }
        }

        /// <summary>Moi hoan vi cua 0..n-1.</summary>
        private static List<int[]> HoanVi(int n)
        {
            List<int[]> kq = new List<int[]>();
            Sinh(new List<int>(), new bool[n], n, kq);
            return kq;
        }

        private static void Sinh(List<int> dang, bool[] daDung, int n, List<int[]> kq)
        {
            if (dang.Count == n)
            {
                kq.Add(dang.ToArray());
                return;
            }

            for (int i = 0; i < n; i++)
            {
                if (daDung[i])
                {
                    continue;
                }

                daDung[i] = true;
                dang.Add(i);
                Sinh(dang, daDung, n, kq);
                dang.RemoveAt(dang.Count - 1);
                daDung[i] = false;
            }
        }
    }
}
