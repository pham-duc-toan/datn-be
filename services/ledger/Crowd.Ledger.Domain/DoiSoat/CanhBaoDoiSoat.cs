using System;
using System.Globalization;

namespace Crowd.Ledger.Domain.DoiSoat
{
    /// <summary>
    /// Lan canh bao ky thuat cuoi cung cua MOT loi doi soat (bang reconciliation_alerts, khoa = "ngay:loai", vd
    /// "2026-12-10:so_du_lech"). Chong bao trung BEN (song qua khoi dong lai, dung chung giua cac ban ledger): cung mot
    /// ngay lech chi nhac toi da mot lan moi <see cref="NhacToiDa"/> khi loi con do; sach loi thi xoa dong de loi tai dien
    /// duoc bao lai ngay.
    /// </summary>
    public sealed class CanhBaoDoiSoat
    {
        /// <summary>Cung mot loi chi nhac lai sau khoang nay (C12: toi da mot lan moi ngay).</summary>
        public static readonly TimeSpan NhacToiDa = TimeSpan.FromHours(24);

        /// <summary>Do rong cot key.</summary>
        public const int DoDaiKhoaToiDa = 80;

        private CanhBaoDoiSoat()
        {
            Key = string.Empty;
        }

        public string Key { get; private set; }

        public DateTimeOffset LastAlertAt { get; private set; }

        /// <summary>So lan da gui canh bao cho loi nay (de doi ky thuat thay loi keo dai bao lau).</summary>
        public int AlertCount { get; private set; }

        /// <summary>Khoa on dinh cua mot loi: ngay (gio Viet Nam) + ma loai.</summary>
        public static string TaoKhoa(DateOnly ngay, string loai)
        {
            if (string.IsNullOrWhiteSpace(loai))
            {
                throw new ArgumentException("Thieu ma loai.", nameof(loai));
            }

            string khoa = ngay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ":" + loai;
            if (khoa.Length > DoDaiKhoaToiDa)
            {
                throw new ArgumentException("Khoa canh bao qua dai: " + khoa, nameof(loai));
            }

            return khoa;
        }

        /// <summary>Chua bao bao gio (lanCuoi null) hoac da qua <see cref="NhacToiDa"/> ke tu lan bao truoc → duoc bao.</summary>
        public static bool CanBao(DateTimeOffset? lanCuoi, DateTimeOffset bayGio)
        {
            return !lanCuoi.HasValue || lanCuoi.Value + NhacToiDa <= bayGio;
        }

        public static CanhBaoDoiSoat Tao(string khoa, DateTimeOffset luc)
        {
            CanhBaoDoiSoat c = new CanhBaoDoiSoat();
            c.Key = khoa;
            c.LastAlertAt = luc;
            c.AlertCount = 1;
            return c;
        }

        /// <summary>Ghi them mot lan bao nua. Tra false (khong doi gi) neu chua toi han nhac.</summary>
        public bool DaBaoLai(DateTimeOffset luc)
        {
            if (!CanBao(LastAlertAt, luc))
            {
                return false;
            }

            LastAlertAt = luc;
            AlertCount = AlertCount + 1;
            return true;
        }
    }
}
