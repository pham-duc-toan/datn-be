using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace Crowd.Payment.Domain.DoiSoat
{
    /// <summary>Chieu tien: nap vao he thong hay chi ra (lenh rut).</summary>
    public enum ChieuTien
    {
        Nap,
        Chi,
    }

    /// <summary>Mot giao dich o MOT ben (cong, payment, so cai), dinh danh bang ma lenh cua he thong.</summary>
    public sealed class GiaoDichDoiChieu
    {
        public GiaoDichDoiChieu(ChieuTien chieu, Guid ma, long soTien, string? maCong)
        {
            Chieu = chieu;
            Ma = ma;
            SoTien = soTien;
            MaCong = maCong;
        }

        public ChieuTien Chieu { get; }

        /// <summary>Ma lenh nap (intent id) / ma lenh rut (withdrawal id = payout id).</summary>
        public Guid Ma { get; }

        public long SoTien { get; }

        /// <summary>Ma giao dich phia cong (neu ben do biet).</summary>
        public string? MaCong { get; }

        public string Khoa
        {
            get { return Chieu + ":" + Ma.ToString("N"); }
        }
    }

    /// <summary>Ket qua so hai ben: chi co ben trai, chi co ben phai, co ca hai nhung lech tien.</summary>
    public sealed class KetQuaHaiBen
    {
        public List<GiaoDichDoiChieu> ChiBenTrai { get; } = new List<GiaoDichDoiChieu>();

        public List<GiaoDichDoiChieu> ChiBenPhai { get; } = new List<GiaoDichDoiChieu>();

        /// <summary>(ben trai, ben phai) cung ma, khac so tien.</summary>
        public List<KeyValuePair<GiaoDichDoiChieu, GiaoDichDoiChieu>> LechTien { get; } = new List<KeyValuePair<GiaoDichDoiChieu, GiaoDichDoiChieu>>();

        public int SoKhop { get; set; }

        public bool Khop
        {
            get { return ChiBenTrai.Count == 0 && ChiBenPhai.Count == 0 && LechTien.Count == 0; }
        }
    }

    /// <summary>
    /// DOI SOAT VOI CONG THANH TOAN (kien truc 3.48) — ba ben cho MOT ngay, MOT cong:
    ///   cong (bao cao quyet toan) ↔ payment (lenh nap / lenh chi thanh cong) ↔ so cai (lan chuyen vao / ra tai khoan cong).
    /// Khop theo MA LENH cua he thong (cong nhan ma nay luc tao giao dich nen bao cao co). Mot giao dich sat nua dem
    /// co the nam o ngay khac nhau tren hai ben: dong "chi mot ben" duoc service tra ben kia o ngay truoc / sau
    /// truoc khi coi la lech (DaGiaiThich).
    /// </summary>
    public static class DoiChieuCong
    {
        public static KetQuaHaiBen So(IReadOnlyList<GiaoDichDoiChieu> trai, IReadOnlyList<GiaoDichDoiChieu> phai)
        {
            if (trai == null)
            {
                throw new ArgumentNullException(nameof(trai));
            }

            if (phai == null)
            {
                throw new ArgumentNullException(nameof(phai));
            }

            KetQuaHaiBen kq = new KetQuaHaiBen();
            Dictionary<string, GiaoDichDoiChieu> benPhai = new Dictionary<string, GiaoDichDoiChieu>(StringComparer.Ordinal);
            foreach (GiaoDichDoiChieu g in phai)
            {
                // Mot ben ghi trung mot ma (khong duoc xay ra): coi ban thu hai la "chi ben phai" de lo ra.
                if (!benPhai.TryAdd(g.Khoa, g))
                {
                    kq.ChiBenPhai.Add(g);
                }
            }

            HashSet<string> daGap = new HashSet<string>(StringComparer.Ordinal);
            foreach (GiaoDichDoiChieu g in trai)
            {
                if (!daGap.Add(g.Khoa))
                {
                    kq.ChiBenTrai.Add(g);
                    continue;
                }

                GiaoDichDoiChieu? p;
                if (!benPhai.TryGetValue(g.Khoa, out p))
                {
                    kq.ChiBenTrai.Add(g);
                }
                else if (p.SoTien != g.SoTien)
                {
                    kq.LechTien.Add(new KeyValuePair<GiaoDichDoiChieu, GiaoDichDoiChieu>(g, p));
                }
                else
                {
                    kq.SoKhop++;
                }
            }

            foreach (KeyValuePair<string, GiaoDichDoiChieu> p in benPhai)
            {
                if (!daGap.Contains(p.Key))
                {
                    kq.ChiBenPhai.Add(p.Value);
                }
            }

            return kq;
        }

        /// <summary>
        /// Bo cac dong "chi mot ben" ma ben kia CO o ngay khac voi DUNG so tien (giao dich sat nua dem). Dong ben kia
        /// co nhung khac tien thi chuyen sang LechTien.
        /// </summary>
        public static void GiaiThichKhacNgay(List<GiaoDichDoiChieu> chiMotBen, IReadOnlyDictionary<string, GiaoDichDoiChieu> benKiaNgayKhac,
            List<KeyValuePair<GiaoDichDoiChieu, GiaoDichDoiChieu>> lechTien, bool motBenLaTrai)
        {
            if (chiMotBen == null)
            {
                throw new ArgumentNullException(nameof(chiMotBen));
            }

            if (benKiaNgayKhac == null)
            {
                throw new ArgumentNullException(nameof(benKiaNgayKhac));
            }

            if (lechTien == null)
            {
                throw new ArgumentNullException(nameof(lechTien));
            }

            for (int i = chiMotBen.Count - 1; i >= 0; i--)
            {
                GiaoDichDoiChieu g = chiMotBen[i];
                GiaoDichDoiChieu? kia;
                if (!benKiaNgayKhac.TryGetValue(g.Khoa, out kia))
                {
                    continue;
                }

                chiMotBen.RemoveAt(i);
                if (kia.SoTien != g.SoTien)
                {
                    lechTien.Add(motBenLaTrai
                        ? new KeyValuePair<GiaoDichDoiChieu, GiaoDichDoiChieu>(g, kia)
                        : new KeyValuePair<GiaoDichDoiChieu, GiaoDichDoiChieu>(kia, g));
                }
            }
        }

        /// <summary>Ma viec co dinh (kieu UUID v5): chay lai job khong tao trung viec cho admin.</summary>
        public static Guid MaViec(string khoa)
        {
            if (string.IsNullOrEmpty(khoa))
            {
                throw new ArgumentException("Thieu khoa.", nameof(khoa));
            }

            byte[] bam = SHA256.HashData(Encoding.UTF8.GetBytes(khoa));
            byte[] b = new byte[16];
            Array.Copy(bam, b, 16);
            b[6] = (byte)((b[6] & 0x0F) | 0x50);
            b[8] = (byte)((b[8] & 0x3F) | 0x80);
            return new Guid(b, bigEndian: true);
        }

        public static readonly TimeSpan LechVietNam = TimeSpan.FromHours(7);

        public static DateOnly NgayCua(DateTimeOffset luc)
        {
            return DateOnly.FromDateTime(luc.ToOffset(LechVietNam).DateTime);
        }

        public static DateTimeOffset BatDau(DateOnly ngay)
        {
            return new DateTimeOffset(ngay.ToDateTime(TimeOnly.MinValue), LechVietNam).ToUniversalTime();
        }

        public static DateTimeOffset KetThuc(DateOnly ngay)
        {
            return BatDau(ngay.AddDays(1));
        }
    }
}
