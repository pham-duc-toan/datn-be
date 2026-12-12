using System;
using System.Security.Cryptography;
using System.Text;

namespace Crowd.Identity.Api.Services
{
    /// <summary>
    /// "Ma nguoi xem" (C24): chuoi 8 ky tu in mo len anh / video / van ban o frontend. Anh lo ra ngoai mang ma nay →
    /// admin tra ra tai khoan (GET /users/admin/viewer-code/{ma}).
    ///
    /// TAT DINH tu id tai khoan: HMAC-SHA256(khoa bi mat, "viewer-code-v1|id|lan") → 40 bit dau → 8 ky tu base32. Khong lo
    /// id (khong co khoa thi khong tinh nguoc duoc, khong do duoc tu mot ma ra id khac). 8 ky tu = 2^40 ma: tren
    /// vai trieu tai khoan co the TRUNG (nghich ly sinh nhat) — luc tao tai khoan, rang buoc UNIQUE ux_users_viewer_code
    /// chan, goi lai voi lan thu tiep theo (lanThu = 1, 2, ...) cho toi khi khong trung. Ma da luu trong cot users.viewer_code
    /// la nguon su that (tra nguoc bang chi muc unique, khong quet bang).
    ///
    /// Bang chu cai bo 0 / O / 1 / I de doc tren hinh khong nham.
    /// </summary>
    public static class MaNguoiXem
    {
        public const int DoDai = 8;

        /// <summary>So lan thu toi da khi trung ma luc tao (xac suat vuot qua gan nhu bang 0).</summary>
        public const int SoLanThuToiDa = 8;

        public const string BangChuCai = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        private const string NhanMien = "viewer-code-v1";

        /// <summary>Ma cua mot tai khoan. khoa = khoa con 32 byte (KhoaDuLieu tach bang HKDF).</summary>
        public static string Tinh(byte[] khoa, Guid userId, int lanThu)
        {
            if (khoa == null)
            {
                throw new ArgumentNullException(nameof(khoa));
            }

            if (lanThu < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(lanThu));
            }

            byte[] vao = Encoding.ASCII.GetBytes(NhanMien + "|" + userId.ToString("N") + "|" + lanThu);
            byte[] bam = HMACSHA256.HashData(khoa, vao);

            // 5 byte dau = 40 bit = 8 nhom 5 bit.
            char[] ra = new char[DoDai];
            ulong bit = 0;
            for (int i = 0; i < 5; i++)
            {
                bit = (bit << 8) | bam[i];
            }

            for (int i = DoDai - 1; i >= 0; i--)
            {
                ra[i] = BangChuCai[(int)(bit & 31)];
                bit >>= 5;
            }

            return new string(ra);
        }

        /// <summary>
        /// Chuan hoa ma admin go / dan vao: bo khoang trang va gach noi, chu hoa. null neu khong dung 8 ky tu trong bang chu cai.
        /// </summary>
        public static string? ChuanHoa(string? nhap)
        {
            if (nhap == null)
            {
                return null;
            }

            StringBuilder sb = new StringBuilder();
            foreach (char c in nhap)
            {
                if (c == ' ' || c == '-' || c == '\t')
                {
                    continue;
                }

                sb.Append(char.ToUpperInvariant(c));
            }

            string ma = sb.ToString();
            if (ma.Length != DoDai)
            {
                return null;
            }

            foreach (char c in ma)
            {
                if (BangChuCai.IndexOf(c, StringComparison.Ordinal) < 0)
                {
                    return null;
                }
            }

            return ma;
        }
    }
}
