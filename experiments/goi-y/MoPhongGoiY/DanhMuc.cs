using System;

namespace MoPhongGoiY
{
    /// <summary>Tap the / loai co that trong domain reco: linh vuc, ngon ngu, loai du lieu (label-schema), loai cong cu (14 loai ket qua).</summary>
    public static class DanhMuc
    {
        public static readonly string[] LinhVuc = new string[]
        {
            "y_te", "giao_thong", "nong_nghiep", "ban_le", "tai_chinh", "giao_duc",
            "phap_ly", "du_lich", "thoi_trang", "am_thuc", "bat_dong_san", "moi_truong",
        };

        public static readonly string[] NgonNgu = new string[] { "vi", "en", "zh", "ja", "ko", "fr" };

        public static readonly double[] TrongSoNgonNgu = new double[] { 0.70, 0.20, 0.04, 0.02, 0.02, 0.02 };

        public static readonly string[] LoaiDuLieu = new string[] { "image", "text", "audio", "video", "pair", "list" };

        public static readonly double[] TrongSoLoaiDuLieu = new double[] { 0.35, 0.25, 0.12, 0.10, 0.10, 0.08 };

        public static readonly string[] CongCu = new string[]
        {
            "bbox", "polygon", "classification", "mask", "keypoint", "polyline", "span",
            "freeText", "ranking", "transcription", "temporalSegment", "track", "pairwise", "number",
        };

        /// <summary>Giay moi cau co ban theo loai cong cu (nguoi lam trung binh).</summary>
        public static readonly double[] GiayCoBan = new double[] { 25, 45, 8, 60, 30, 35, 20, 40, 25, 55, 30, 70, 15, 12 };

        /// <summary>Chi so cong cu hop voi tung loai du lieu.</summary>
        public static readonly int[][] CongCuTheoLoai = new int[][]
        {
            new int[] { 0, 1, 2, 3, 4, 5 },
            new int[] { 2, 6, 7, 8 },
            new int[] { 9, 10, 2 },
            new int[] { 11, 10, 2, 0 },
            new int[] { 12, 2, 8 },
            new int[] { 8, 2, 13 },
        };

        public static readonly double[][] TrongSoCongCuTheoLoai = new double[][]
        {
            new double[] { 3, 1.5, 2, 1, 1, 1 },
            new double[] { 3, 1.5, 1, 1 },
            new double[] { 3, 1.5, 1 },
            new double[] { 2, 2, 1, 1 },
            new double[] { 3, 2, 1 },
            new double[] { 2, 2, 1 },
        };
    }

    /// <summary>Ngau nhien co dinh hat: moi (hat, a, b, c) cho cung mot day so, khong phu thuoc thu tu chay.</summary>
    public static class Hat
    {
        public static ulong Tron(ulong x)
        {
            unchecked
            {
                x += 0x9E3779B97F4A7C15UL;
                x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
                x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
                return x ^ (x >> 31);
            }
        }

        public static int Seed(int hat, long a, long b, long c)
        {
            unchecked
            {
                ulong h = Tron((ulong)hat);
                h = Tron(h ^ (ulong)a);
                h = Tron(h ^ (ulong)b);
                h = Tron(h ^ (ulong)c);
                return (int)(h & 0x7FFFFFFFUL);
            }
        }

        /// <summary>Phan phoi chuan cho cap (a, b) co dinh (nhieu rieng cua tung cap labeler - du an).</summary>
        public static double ChuanCap(int hat, long a, long b)
        {
            unchecked
            {
                ulong h = Tron(Tron((ulong)hat ^ 0xABCDEFUL) ^ (ulong)a);
                h = Tron(h ^ (ulong)b);
                double u1 = ((h >> 11) + 1) * (1.0 / 9007199254740994.0);
                double u2 = (Tron(h) >> 11) * (1.0 / 9007199254740992.0);
                return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
            }
        }

        public static double Chuan(Random r)
        {
            double u1 = 1.0 - r.NextDouble();
            double u2 = r.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }

        public static double LogChuan(Random r, double trungVi, double sigma)
        {
            return trungVi * Math.Exp(sigma * Chuan(r));
        }

        public static int Poisson(Random r, double lambda)
        {
            double l = Math.Exp(-lambda);
            int k = 0;
            double p = 1.0;
            do
            {
                k++;
                p *= r.NextDouble();
            }
            while (p > l);
            return k - 1;
        }

        public static int ChonCoTrongSo(Random r, double[] w)
        {
            double tong = 0;
            for (int i = 0; i < w.Length; i++)
            {
                tong += w[i];
            }

            double x = r.NextDouble() * tong;
            for (int i = 0; i < w.Length; i++)
            {
                x -= w[i];
                if (x <= 0)
                {
                    return i;
                }
            }

            return w.Length - 1;
        }

        public static double Kep(double v, double thap, double cao)
        {
            return Math.Max(thap, Math.Min(cao, v));
        }

        public static double Sigmoid(double z)
        {
            return 1.0 / (1.0 + Math.Exp(-z));
        }

        public static Guid TaoGuid(int loai, int so)
        {
            return new Guid(so, (short)loai, 0, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        }
    }
}
