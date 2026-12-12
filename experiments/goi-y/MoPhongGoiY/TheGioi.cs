using System;
using System.Collections.Generic;
using Crowd.Reco.Domain;

namespace MoPhongGoiY
{
    /// <summary>Mot labeler ao: so thich THAT va ky nang THAT la an; bo goi y chi thay ho so (SoThich) hoc dan tu hanh vi.</summary>
    public sealed class LabelerAn
    {
        public int Id { get; set; }

        public Guid UserId { get; set; }

        public double[] ThichLinhVuc { get; set; } = new double[0];

        public double[] ThichNgonNgu { get; set; } = new double[0];

        public double[] ThichLoaiDuLieu { get; set; } = new double[0];

        public double[] ThichCongCu { get; set; } = new double[0];

        /// <summary>Ky nang that theo loai cong cu (0-1).</summary>
        public double[] KyNang { get; set; } = new double[0];

        /// <summary>He so toc do (1 = trung binh, lon hon = cham hon).</summary>
        public double TocDo { get; set; }

        public double NhayTien { get; set; }

        /// <summary>So lan mo cho moi ngay (trung binh).</summary>
        public double HoatDong { get; set; }

        public int CapDo { get; set; }

        public int? UyTin { get; set; }

        public bool DaXacMinh { get; set; }

        public SoThich SoThich { get; set; } = new SoThich();

        public HashSet<Guid> LoaiTru { get; set; } = new HashSet<Guid>();

        public Dictionary<Guid, LuotQua> LuotQua { get; set; } = new Dictionary<Guid, LuotQua>();

        public LabelerGoiY GoiY { get; set; } = null!;

        /// <summary>Dang lam bai den phut nay (khong mo cho).</summary>
        public double BanDenPhut { get; set; }

        public double TongDoanhThu { get; set; }
    }

    /// <summary>Mot du an ao: thuoc tinh co dinh + trang thai chay (dem nguoi thay / bat dau / nop).</summary>
    public sealed class DuAnAn
    {
        public int Id { get; set; }

        public Guid Guid { get; set; }

        public Guid ChuId { get; set; }

        public int LoaiDuLieu { get; set; }

        public int[] LinhVuc { get; set; } = new int[0];

        public int[] NgonNgu { get; set; } = new int[0];

        public int[] CongCu { get; set; } = new int[0];

        public long Thuong { get; set; }

        public int Suat { get; set; }

        public int SoCau { get; set; }

        /// <summary>Giay moi cau that (nguoi lam trung binh).</summary>
        public double GiayMoiCau { get; set; }

        public double DoKho { get; set; }

        public double MoLuc { get; set; }

        public double HetHan { get; set; }

        public bool CanKiemTra { get; set; }

        /// <summary>Ban mau bat bien cua du an (the, thuong, suat...) — dung de tinh thay doi bo dem.</summary>
        public DuAnGoiY AnhThe { get; set; } = null!;

        // ---- trang thai chay
        public int DaNop { get; set; }

        public int DangLam { get; set; }

        public int DaBatDau { get; set; }

        public int DaDat { get; set; }

        public HashSet<int> DaThay { get; set; } = new HashSet<int>();

        /// <summary>Giay moi cau cua cac bai da nop, giu da sap xep de lay trung vi.</summary>
        public List<double> GiayMau { get; set; } = new List<double>();

        public int Thay24 { get; set; }

        public int BatDau24 { get; set; }

        public double LanBatDauDau { get; set; } = -1;

        public bool DuSuatSom { get; set; }

        public bool DangNhan(double phut)
        {
            return phut >= MoLuc && phut < HetHan && (DaDat + DangLam) < Suat;
        }

        public double? TrungViGiay()
        {
            if (GiayMau.Count == 0)
            {
                return null;
            }

            return GiayMau[GiayMau.Count / 2];
        }

        public void ThemGiayMau(double giay)
        {
            int i = GiayMau.BinarySearch(giay);
            if (i < 0)
            {
                i = ~i;
            }

            GiayMau.Insert(i, giay);
        }
    }

    public sealed class TheGioiAn
    {
        public List<LabelerAn> Labeler { get; set; } = new List<LabelerAn>();

        /// <summary>Lich du an: moi du an ke ca du an da mo truoc ngay 0, sap theo luc mo.</summary>
        public List<DuAnAn> LichDuAn { get; set; } = new List<DuAnAn>();
    }

    public static class XayTheGioi
    {
        public const int SoChuDuAn = 60;
        private static readonly double[] TrongSoGio = new double[]
        {
            0.2, 0.1, 0.05, 0.05, 0.1, 0.3, 0.8, 1.2, 1.4, 1.3, 1.1, 1.2,
            1.5, 1.2, 1.0, 1.0, 1.1, 1.3, 1.8, 2.4, 2.8, 2.6, 1.6, 0.7,
        };

        private static readonly double[] TrongSoGioMoDuAn = new double[]
        {
            0, 0, 0, 0, 0, 0, 0.5, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 0.5, 0,
        };

        public static TheGioiAn Xay(ThamSoMoPhong ts, DateTimeOffset goc, double chuKyQuenNgay)
        {
            TheGioiAn g = new TheGioiAn();
            DateTimeOffset dangKy = goc.AddDays(-1);
            for (int i = 0; i < ts.SoLabeler; i++)
            {
                g.Labeler.Add(TaoLabeler(ts, i, dangKy, chuKyQuenNgay));
            }

            // Du an: tu 7 ngay truoc ngay 0 (de ngay 0 da co ~300-500 du an mo), giu cai con song sau luc 0.
            int soDuAn = 0;
            List<DuAnAn> tam = new List<DuAnAn>();
            for (int ngay = -8; ngay < ts.SoNgay; ngay++)
            {
                Random r = new Random(Hat.Seed(ts.Hat, 20, ngay + 100, 0));
                int n = Hat.Poisson(r, ts.DuAnMoiMoiNgay);
                for (int k = 0; k < n; k++)
                {
                    Random rp = new Random(Hat.Seed(ts.Hat, 21, ngay + 100, k));
                    double moLuc = ngay * 1440.0 + ChonPhutTrongNgay(rp, TrongSoGioMoDuAn);
                    double vongDoi = (ts.VongDoiToiThieuNgay + rp.NextDouble() * (ts.VongDoiToiDaNgay - ts.VongDoiToiThieuNgay)) * 1440.0;
                    if (moLuc + vongDoi <= 0)
                    {
                        continue;
                    }

                    DuAnAn p = TaoDuAn(rp, moLuc, vongDoi);
                    tam.Add(p);
                }
            }

            tam.Sort((a, b) =>
            {
                int c = a.MoLuc.CompareTo(b.MoLuc);
                return c != 0 ? c : a.GiayMoiCau.CompareTo(b.GiayMoiCau);
            });
            foreach (DuAnAn p in tam)
            {
                p.Id = soDuAn;
                p.Guid = Hat.TaoGuid(2, soDuAn);
                p.AnhThe = DungAnhThe(p, goc);
                g.LichDuAn.Add(p);
                soDuAn++;
            }

            return g;
        }

        public static double ChonPhutTrongNgay(Random r, double[] trongSoGio)
        {
            int gio = Hat.ChonCoTrongSo(r, trongSoGio);
            return gio * 60.0 + r.NextDouble() * 60.0;
        }

        public static double ChonPhutPhien(Random r)
        {
            return ChonPhutTrongNgay(r, TrongSoGio);
        }

        private static double[] TaoThich(Random r, int n, int soYeuThich, List<int> yeuThich)
        {
            double[] t = new double[n];
            for (int i = 0; i < n; i++)
            {
                double u = r.NextDouble();
                t[i] = 0.5 * u * u;
            }

            int dem = 0;
            while (dem < soYeuThich && dem < n)
            {
                int i = r.Next(n);
                if (!yeuThich.Contains(i))
                {
                    yeuThich.Add(i);
                    t[i] = 0.65 + 0.35 * r.NextDouble();
                    dem++;
                }
            }

            return t;
        }

        private static string ChonMa(Random r, string[] ten, List<int> yeuThich, double xacSuatTheoThich)
        {
            if (yeuThich.Count > 0 && r.NextDouble() < xacSuatTheoThich)
            {
                return ten[yeuThich[r.Next(yeuThich.Count)]];
            }

            return ten[r.Next(ten.Length)];
        }

        private static LabelerAn TaoLabeler(ThamSoMoPhong ts, int id, DateTimeOffset dangKy, double chuKy)
        {
            Random r = new Random(Hat.Seed(ts.Hat, 10, id, 0));
            LabelerAn l = new LabelerAn();
            l.Id = id;
            l.UserId = Hat.TaoGuid(1, id);

            List<int> ycLv = new List<int>();
            List<int> ycNn = new List<int>();
            List<int> ycLdl = new List<int>();
            List<int> ycCc = new List<int>();
            l.ThichLinhVuc = TaoThich(r, DanhMuc.LinhVuc.Length, 1 + r.Next(3), ycLv);
            l.ThichNgonNgu = TaoThich(r, DanhMuc.NgonNgu.Length, r.NextDouble() < 0.25 ? 2 : 1, ycNn);
            l.ThichLoaiDuLieu = TaoThich(r, DanhMuc.LoaiDuLieu.Length, 1 + r.Next(2), ycLdl);
            l.ThichCongCu = TaoThich(r, DanhMuc.CongCu.Length, 2 + r.Next(3), ycCc);
            // Gan tieng Viet: da so labeler biet tieng Viet.
            if (r.NextDouble() < 0.9 && !ycNn.Contains(0))
            {
                ycNn.Add(0);
                l.ThichNgonNgu[0] = 0.65 + 0.35 * r.NextDouble();
            }

            double nangLuc = Hat.Kep(0.62 + 0.15 * Hat.Chuan(r), 0.2, 0.95);
            l.KyNang = new double[DanhMuc.CongCu.Length];
            for (int i = 0; i < l.KyNang.Length; i++)
            {
                l.KyNang[i] = Hat.Kep(nangLuc + 0.10 * Hat.Chuan(r), 0.05, 0.99);
            }

            if (nangLuc < 0.5)
            {
                l.CapDo = 1;
            }
            else if (nangLuc < 0.58)
            {
                l.CapDo = 2;
            }
            else if (nangLuc < 0.66)
            {
                l.CapDo = 3;
            }
            else if (nangLuc < 0.74)
            {
                l.CapDo = 4;
            }
            else
            {
                l.CapDo = 5;
            }

            if (r.NextDouble() < 0.85)
            {
                l.UyTin = (int)Math.Round(100 * Hat.Kep(nangLuc + 0.08 * Hat.Chuan(r), 0.1, 0.98));
            }

            l.DaXacMinh = r.NextDouble() < 0.8;
            l.TocDo = Hat.LogChuan(r, 1.0, 0.25);
            l.NhayTien = Hat.Kep(1.0 + 0.3 * Hat.Chuan(r), 0.2, 2.0);
            l.HoatDong = ts.PhienTrungBinhMoiNgay * Hat.LogChuan(r, Math.Exp(-0.18), 0.6);

            // Dang ky: 75% co chon so thich; moi the lay tu so thich that voi xac suat 0,65-0,8, con lai ngau nhien (nhieu).
            SoThich st = new SoThich();
            if (r.NextDouble() < 0.75)
            {
                List<string> lv = new List<string>();
                int soLv = 1 + r.Next(3);
                for (int k = 0; k < soLv; k++)
                {
                    string m = ChonMa(r, DanhMuc.LinhVuc, ycLv, 0.65);
                    if (!lv.Contains(m))
                    {
                        lv.Add(m);
                    }
                }

                List<string> nn = new List<string> { ChonMa(r, DanhMuc.NgonNgu, ycNn, 0.8) };
                List<string> ldl = new List<string>();
                int soLdl = 1 + r.Next(2);
                for (int k = 0; k < soLdl; k++)
                {
                    string m = ChonMa(r, DanhMuc.LoaiDuLieu, ycLdl, 0.65);
                    if (!ldl.Contains(m))
                    {
                        ldl.Add(m);
                    }
                }

                MoPhong.CongSoThich(st, HanhVi.TuDangKy(lv, nn, ldl), dangKy, chuKy);
            }

            l.SoThich = st;
            l.GoiY = new LabelerGoiY
            {
                UserId = l.UserId,
                Level = l.CapDo,
                Reputation = l.UyTin,
                IdentityVerified = l.DaXacMinh,
                Adult = true,
                SoThich = l.SoThich,
                LoaiTru = l.LoaiTru,
                ThanhVien = new HashSet<Guid>(),
                DoanhNghiepChan = new HashSet<Guid>(),
                DaLuotQua = l.LuotQua,
            };
            return l;
        }

        private static DuAnAn TaoDuAn(Random r, double moLuc, double vongDoiPhut)
        {
            DuAnAn p = new DuAnAn();
            p.MoLuc = moLuc;
            p.HetHan = moLuc + vongDoiPhut;
            p.ChuId = Hat.TaoGuid(3, r.Next(SoChuDuAn));
            p.LoaiDuLieu = Hat.ChonCoTrongSo(r, DanhMuc.TrongSoLoaiDuLieu);

            int[] congCuCoThe = DanhMuc.CongCuTheoLoai[p.LoaiDuLieu];
            double[] tsCc = DanhMuc.TrongSoCongCuTheoLoai[p.LoaiDuLieu];
            int chinh = Hat.ChonCoTrongSo(r, tsCc);
            List<int> cc = new List<int> { congCuCoThe[chinh] };
            if (r.NextDouble() < 0.3)
            {
                int phu = Hat.ChonCoTrongSo(r, tsCc);
                if (congCuCoThe[phu] != congCuCoThe[chinh])
                {
                    cc.Add(congCuCoThe[phu]);
                }
            }

            p.CongCu = cc.ToArray();

            double[] tsLv = new double[DanhMuc.LinhVuc.Length];
            for (int i = 0; i < tsLv.Length; i++)
            {
                tsLv[i] = 1.0 / Math.Sqrt(i + 1);
            }

            List<int> lv = new List<int> { Hat.ChonCoTrongSo(r, tsLv) };
            if (r.NextDouble() < 0.3)
            {
                int them = Hat.ChonCoTrongSo(r, tsLv);
                if (!lv.Contains(them))
                {
                    lv.Add(them);
                }
            }

            p.LinhVuc = lv.ToArray();

            List<int> nn = new List<int> { Hat.ChonCoTrongSo(r, DanhMuc.TrongSoNgonNgu) };
            if (r.NextDouble() < 0.1)
            {
                int them = Hat.ChonCoTrongSo(r, DanhMuc.TrongSoNgonNgu);
                if (!nn.Contains(them))
                {
                    nn.Add(them);
                }
            }

            p.NgonNgu = nn.ToArray();

            p.SoCau = (int)Math.Round(Hat.Kep(Hat.LogChuan(r, 12, 0.6), 3, 80));
            double giayMax = 0;
            foreach (int c in p.CongCu)
            {
                giayMax = Math.Max(giayMax, DanhMuc.GiayCoBan[c]);
            }

            p.GiayMoiCau = giayMax * Hat.LogChuan(r, 1.0, 0.25);
            double phut = Math.Max(1.0, p.SoCau * p.GiayMoiCau / 60.0);
            double donGiaPhut = Hat.LogChuan(r, 3500, 0.45);
            p.Thuong = (long)(Math.Round(Hat.Kep(phut * donGiaPhut, 10000, 300000) / 1000.0) * 1000);
            p.Suat = (int)Math.Round(Hat.Kep(Hat.LogChuan(r, 35, 0.9), 2, 300));
            p.DoKho = Hat.Kep(0.5 + 0.12 * Hat.Chuan(r), 0.25, 0.8);
            p.CanKiemTra = r.NextDouble() < 0.15;
            return p;
        }

        private static DuAnGoiY DungAnhThe(DuAnAn p, DateTimeOffset goc)
        {
            List<string> lv = new List<string>();
            foreach (int i in p.LinhVuc)
            {
                lv.Add(DanhMuc.LinhVuc[i]);
            }

            List<string> nn = new List<string>();
            foreach (int i in p.NgonNgu)
            {
                nn.Add(DanhMuc.NgonNgu[i]);
            }

            List<string> cc = new List<string>();
            List<CongCuGoiY> tools = new List<CongCuGoiY>();
            foreach (int i in p.CongCu)
            {
                cc.Add(DanhMuc.CongCu[i]);
                tools.Add(new CongCuGoiY { Name = DanhMuc.CongCu[i], Kind = DanhMuc.CongCu[i], Classes = new List<string>() });
            }

            Random r = new Random(Hat.Seed(1, 30, p.Id, 0));
            int? minLevel = null;
            int? minRep = null;
            if (r.NextDouble() < 0.15)
            {
                minLevel = 2 + r.Next(2);
            }

            if (r.NextDouble() < 0.10)
            {
                minRep = r.NextDouble() < 0.5 ? 50 : 70;
            }

            bool xacMinh = r.NextDouble() < 0.10;
            bool nhayCam = r.NextDouble() < 0.06;
            DateTimeOffset moLuc = goc.AddMinutes(p.MoLuc);
            return new DuAnGoiY
            {
                Id = p.Guid,
                OwnerId = p.ChuId,
                Name = "du-an-" + p.Id,
                Description = string.Empty,
                Modality = DanhMuc.LoaiDuLieu[p.LoaiDuLieu],
                Domains = lv,
                Languages = nn,
                ToolKinds = cc,
                RewardVnd = p.Thuong,
                Slots = p.Suat,
                QuestionCount = p.SoCau,
                Deadline = goc.AddMinutes(p.HetHan),
                PublishedAt = moLuc,
                IsPrivate = false,
                MinLevel = minLevel,
                MinReputation = minRep,
                RequireEntranceTest = p.CanKiemTra,
                RequireVerifiedIdentity = xacMinh,
                SensitiveContent = nhayCam,
                NdaRequired = false,
                Accepting = true,
                SubmittedCount = 0,
                InProgressCount = 0,
                StartedCount = 0,
                MedianSecondsPerQuestion = null,
                Tools = tools,
                SeenCount = 0,
                OpenedAt = moLuc,
            };
        }
    }
}
