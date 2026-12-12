using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Crowd.Admin.Api.Entities;
using Crowd.BuildingBlocks.Tags;

namespace Crowd.Admin.Api.Services
{
    /// <summary>
    /// Sinh ma cho mau bai toan tu TEN (admin khong nhap ma). Ham thuan, de test:
    /// "Phân loại cảm xúc" → "phan-loai-cam-xuc"; trung thi them "-2", "-3"...; ten chi toan ky tu dac biet → "mau-" + chuoi ngau nhien.
    /// </summary>
    public static class MaMauBaiToan
    {
        /// <summary>Tien to cua ma du phong khi ten khong con chu / so nao sau khi chuan hoa.</summary>
        public const string TienToDuPhong = "mau-";

        private const int DoDaiChuoiDuPhong = 6;

        private const string BangChuSo = "abcdefghijklmnopqrstuvwxyz0123456789";

        /// <summary>
        /// Ma goc tu ten: bo dau tieng Viet (đ → d), chu thuong, ky tu khong phai chu / so → '-', gop gach, cat dau / cuoi gach,
        /// gioi han <see cref="MaThe.DoDaiToiDa"/> ky tu (chua lai cho hau to "-N" trong cot 60 ky tu). Rong → "".
        /// </summary>
        public static string GocTuTen(string? ten)
        {
            return MaThe.TuChu(ten);
        }

        /// <summary>Ma du phong "mau-xxxxxx" (6 ky tu a-z0-9 ngau nhien).</summary>
        public static string DuPhong()
        {
            StringBuilder sb = new StringBuilder(TienToDuPhong.Length + DoDaiChuoiDuPhong);
            sb.Append(TienToDuPhong);
            for (int i = 0; i < DoDaiChuoiDuPhong; i++)
            {
                sb.Append(BangChuSo[RandomNumberGenerator.GetInt32(BangChuSo.Length)]);
            }

            return sb.ToString();
        }

        /// <summary>Ma ung vien thu thu tu n (n = 1 → chinh ma goc; n ≥ 2 → "goc-n").</summary>
        public static string UngVien(string goc, int thuTu)
        {
            if (goc == null)
            {
                throw new ArgumentNullException(nameof(goc));
            }

            if (thuTu <= 1)
            {
                return goc;
            }

            string ma = goc + "-" + thuTu.ToString(CultureInfo.InvariantCulture);
            if (ma.Length > MauBaiToan.DoDaiMaToiDa)
            {
                // Chi xay ra khi goc dai bat thuong va thu tu rat lon — cat bot goc de cot vua do dai.
                string hauTo = "-" + thuTu.ToString(CultureInfo.InvariantCulture);
                ma = goc.Substring(0, MauBaiToan.DoDaiMaToiDa - hauTo.Length).TrimEnd('-') + hauTo;
            }

            return ma;
        }

        /// <summary>Cac ma ung vien thu tu [tu, tu + soLuong) — de hoi CSDL mot lan bang IN (khop chinh xac, dung chi muc duy nhat).</summary>
        public static List<string> DanhSachUngVien(string goc, int tu, int soLuong)
        {
            List<string> ds = new List<string>(soLuong);
            for (int i = 0; i < soLuong; i++)
            {
                ds.Add(UngVien(goc, tu + i));
            }

            return ds;
        }

        /// <summary>
        /// Thu tu nho nhat trong [tu, tu + soLuong) ma ma ung vien chua co trong daDung. Het cho trong → -1.
        /// </summary>
        public static int ThuTuConTrong(string goc, int tu, int soLuong, ISet<string> daDung)
        {
            if (daDung == null)
            {
                throw new ArgumentNullException(nameof(daDung));
            }

            for (int i = 0; i < soLuong; i++)
            {
                if (!daDung.Contains(UngVien(goc, tu + i)))
                {
                    return tu + i;
                }
            }

            return -1;
        }
    }
}
