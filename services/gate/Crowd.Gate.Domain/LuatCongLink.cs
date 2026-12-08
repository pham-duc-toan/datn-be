using System;
using System.Collections.Generic;
using Crowd.Labeling;

namespace Crowd.Gate.Domain
{
    /// <summary>Ket cuc cua mot lan nop bai tren trang vuot link.</summary>
    public enum KetQuaLuot
    {
        /// <summary>Dat cau vang va duoc tinh tien cho nguoi chia se.</summary>
        TinhTien,

        /// <summary>Truot cau vang: cap bo cau moi, khong token, khong tien.</summary>
        TruotCauVang,

        /// <summary>Dat nhung IP nay da tinh mot luot cho link trong cua so (24 gio).</summary>
        TrungIp,

        /// <summary>Dat nhung chinh chu link tu vuot (cung tai khoan / cung IP luc tao link) — VD-L-04.</summary>
        TuVuot,

        /// <summary>Dat nhung du an het ngan sach cong link — VD-L-03.</summary>
        HetNganSach,

        /// <summary>
        /// Khong co du an nao phuc vu duoc. Cong link dang bat → HET LUOT: khong phat token, khong mo link dich
        /// (kien truc 3.53). Cong link bi admin tat (gate.enabled = false) → chi dem nguoc roi mo link.
        /// </summary>
        KhongCoCauHoi,
    }

    /// <summary>
    /// Luat thuan cua cong link — khong database, khong Redis: test duoc bang tay.
    /// </summary>
    public static class LuatCongLink
    {
        /// <summary>
        /// Du an chay duoc tren trang vuot link khong: MOI cong cu cua tap nhan phai thuoc setting
        /// gate.allowed_tools — DUNG luat project-svc kiem luc publish (LabelingProject.CongCuKhongHopCongLink,
        /// kien truc 3.53). Hai ben cung mot nguon nen du an nao publish duoc voi cong link thi gate deu phuc vu;
        /// admin bo bot cong cu khoi setting thi du an dang chay voi cong cu do roi khoi cong o lan nap lai ke tiep.
        /// Tra ve ly do khong ho tro, null neu ho tro.
        /// </summary>
        public static string? LyDoKhongHoTro(LabelSchema tapNhan, IReadOnlyCollection<string> congCuChoPhep)
        {
            if (tapNhan == null)
            {
                throw new ArgumentNullException(nameof(tapNhan));
            }

            if (congCuChoPhep == null)
            {
                throw new ArgumentNullException(nameof(congCuChoPhep));
            }

            foreach (ToolDefinition t in tapNhan.Tools)
            {
                if (!congCuChoPhep.Contains(t.Kind))
                {
                    return "Cong cu '" + t.Name + "' (" + t.Kind + ") khong nam trong gate.allowed_tools.";
                }
            }

            return null;
        }

        /// <summary>Doc setting gate.allowed_tools ("classification,pairwise,...") thanh tap loai cong cu.</summary>
        public static HashSet<string> DocCongCuChoPhep(string? giaTri)
        {
            HashSet<string> kq = new HashSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrWhiteSpace(giaTri))
            {
                return kq;
            }

            foreach (string s in giaTri.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                kq.Add(s);
            }

            return kq;
        }

        /// <summary>
        /// Dat khi MOI cau vang deu khop dap an (cham bang dung luat cua Crowd.Labeling,
        /// nguong theo setting labeling.threshold.*). Thieu cau tra loi = sai.
        /// </summary>
        public static bool DatCauVang(
            IReadOnlyList<Guid> cauVang,
            IReadOnlyDictionary<Guid, LabelPayload> traLoi,
            IReadOnlyDictionary<Guid, LabelPayload> dapAn,
            LabelSchema tapNhan,
            NguongKhop nguong)
        {
            if (cauVang == null)
            {
                throw new ArgumentNullException(nameof(cauVang));
            }

            if (traLoi == null)
            {
                throw new ArgumentNullException(nameof(traLoi));
            }

            if (dapAn == null)
            {
                throw new ArgumentNullException(nameof(dapAn));
            }

            foreach (Guid id in cauVang)
            {
                LabelPayload? cua;
                LabelPayload? dung;
                if (!traLoi.TryGetValue(id, out cua) || !dapAn.TryGetValue(id, out dung))
                {
                    return false;
                }

                if (!cua.KhopDapAn(tapNhan, dung, nguong))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Phan loai mot lan nop DA DAT cau vang. Thu tu kiem quan trong: tu vuot truoc
        /// trung IP (tu vuot khong duoc "an" luot IP cua khach that), het ngan sach cuoi
        /// cung (luot van hop le, chi la khong con tien tra).
        /// </summary>
        public static KetQuaLuot PhanLoai(bool coCauHoi, bool laChuLink, bool cungIpNguoiTao, bool ipDaTinhTrongCuaSo, bool conNganSach)
        {
            if (!coCauHoi)
            {
                return KetQuaLuot.KhongCoCauHoi;
            }

            if (laChuLink || cungIpNguoiTao)
            {
                return KetQuaLuot.TuVuot;
            }

            if (ipDaTinhTrongCuaSo)
            {
                return KetQuaLuot.TrungIp;
            }

            if (!conNganSach)
            {
                return KetQuaLuot.HetNganSach;
            }

            return KetQuaLuot.TinhTien;
        }

        /// <summary>
        /// Tien mot luot (kien truc 3.51 — phi MOT DAU): nguoi thue tra (don gia + phi) moi nhan nhu kenh
        /// chuyen nghiep; nguoi chia se nhan TRON don gia; nen tang giu dung phan phi nguoi thue tra.
        /// Vi du don gia 1.000, phi 300 (30%): sharer 1.000, nen tang 300, ky quy 1.300.
        /// </summary>
        public static TienLuot TinhTien(int soNhanThat, long donGiaVnd, long phiMoiNhanVnd)
        {
            if (soNhanThat < 0 || donGiaVnd < 0 || phiMoiNhanVnd < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(soNhanThat), "Khong duoc am.");
            }

            long sharer = checked(soNhanThat * donGiaVnd);
            long nenTang = checked(soNhanThat * phiMoiNhanVnd);
            return new TienLuot(sharer, nenTang);
        }

        /// <summary>Ky quy mot luot tieu ton — gate chi phuc vu du an con ngan sach >= so nay.</summary>
        public static long ChiPhiMotLuot(int soCauThat, long donGiaVnd, long phiMoiNhanVnd)
        {
            return checked(soCauThat * (donGiaVnd + phiMoiNhanVnd));
        }
    }

    public sealed class TienLuot
    {
        public TienLuot(long sharerVnd, long nenTangVnd)
        {
            SharerVnd = sharerVnd;
            NenTangVnd = nenTangVnd;
        }

        public long SharerVnd { get; }

        public long NenTangVnd { get; }

        public long TongVnd
        {
            get { return SharerVnd + NenTangVnd; }
        }
    }
}
