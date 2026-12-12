using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Crowd.Reco.Domain;

namespace MoPhongGoiY
{
    public sealed class PhienLam
    {
        public LabelerAn L { get; set; } = null!;

        public double Phut { get; set; }

        public long Ma { get; set; }
    }

    /// <summary>Mot the da xep cho mot phien (vector dac trung neu la G1 / logistic).</summary>
    public sealed class TheXep
    {
        public DuAnGoiY P { get; set; } = null!;

        public double[]? X { get; set; }

        public bool KhamPha { get; set; }
    }

    public sealed class LuotLam
    {
        public LabelerAn L { get; set; } = null!;

        public DuAnAn P { get; set; } = null!;

        public double BatDau { get; set; }

        public double KetThuc { get; set; }

        public double PhutCongSuc { get; set; }

        public double GiayMoiCau { get; set; }

        public bool BoDo { get; set; }

        public bool Dat { get; set; }

        public int Dong { get; set; } = -1;
    }

    public sealed class SoLieuNgay
    {
        public long Phien { get; set; }

        public long PhienBan { get; set; }

        public long PhienCoBatDau { get; set; }

        public long LuotHien { get; set; }

        public long BatDau { get; set; }

        public long HetSuat { get; set; }

        public long Mo { get; set; }

        public long KhongQuanTam { get; set; }

        public long BoDo { get; set; }

        public long Nop { get; set; }

        public long Dat { get; set; }

        public long Truot { get; set; }

        public double Tien { get; set; }

        public double PhutCongSuc { get; set; }

        public long TongDuAnMo { get; set; }

        public long SoCuaSo { get; set; }
    }

    /// <summary>
    /// Vong mo phong: moi ngay chia thanh cua so 15 phut. Dau moi cua so: du an moi mo, bai lam xong duoc chot, chup anh du an
    /// (DuAnGoiY bat bien — nhu lan nap view 30 giay cua reco that) va tinh ThongKeCho. Cac phien trong cua so duoc XEP song song
    /// (chi doc), roi ap dung hanh vi lan luot theo thoi gian.
    /// </summary>
    public sealed class MoPhong
    {
        private const double PhutMotNgay = 1440.0;
        private static readonly JsonSerializerOptions TuyChonJson = new JsonSerializerOptions { WriteIndented = true };

        private readonly ThamSoMoPhong _ts;
        private readonly DateTimeOffset _goc = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.FromHours(7));
        private readonly ThongSoGoiY _thongSo;
        private readonly TheGioiAn _gioi;
        private readonly Dictionary<Guid, DuAnAn> _theoGuid = new Dictionary<Guid, DuAnAn>();
        private readonly List<DuAnAn> _dangMo = new List<DuAnAn>();
        private readonly PriorityQueue<LuotLam, double> _hang = new PriorityQueue<LuotLam, double>();
        private readonly KhoDacTrung _kho = new KhoDacTrung();
        private readonly Dictionary<long, int> _hienCuoi = new Dictionary<long, int>();
        private readonly List<DongDat> _dat = new List<DongDat>();
        private readonly SoLieuNgay[] _ngay;
        private readonly long[] _viTriHien;
        private readonly long[] _viTriBatDau;
        private readonly bool _caNhanHoa;
        private readonly Stopwatch _dongHo = new Stopwatch();
        private IMoHinhGoiY _moHinh = MoHinhG1.Instance;
        private int _conTro;
        private JsonElement? _soLieuHoc;
        private double _thoiGianHoc;

        public MoPhong(ThamSoMoPhong ts)
        {
            if (ts == null)
            {
                throw new ArgumentNullException(nameof(ts));
            }

            _ts = ts;
            _caNhanHoa = ts.ChinhSach != KieuChinhSach.MoiNhat;
            _thongSo = new ThongSoGoiY
            {
                KichThuocDanhSach = ts.TheMoiTrang,
                KhamPhaMoi = ts.KhamPhaMoi,
                NguongDuAnMoi = ts.NguongDuAnMoi,
                NgayHoiPhucLuotQua = ts.NgayHoiPhucLuotQua,
            };
            _gioi = XayTheGioi.Xay(ts, _goc, _thongSo.ChuKyQuenNgay);
            _ngay = new SoLieuNgay[ts.SoNgay];
            for (int i = 0; i < _ngay.Length; i++)
            {
                _ngay[i] = new SoLieuNgay();
            }

            _viTriHien = new long[ts.TheMoiTrang];
            _viTriBatDau = new long[ts.TheMoiTrang];
        }

        /// <summary>Cong mot danh sach thay doi bo dem vao ho so — dung dung HanhVi + BoDem.Cong nhu relay that.</summary>
        public static void CongSoThich(SoThich st, List<ThayDoiBoDem> ds, DateTimeOffset luc, double chuKyNgay)
        {
            foreach (ThayDoiBoDem x in ds)
            {
                BoDem? cu = st.Lay(x.Loai, x.Ma);
                BoDem goc = cu != null ? cu : new BoDem(0, 0, luc);
                st.Dat(x.Loai, x.Ma, goc.Cong(x.WA, x.WB, luc, chuKyNgay));
            }
        }

        // ------------------------------------------------------------------ hanh vi an

        private static double TrungBinh(double[] thich, int[] chiSo)
        {
            double t = 0;
            foreach (int i in chiSo)
            {
                t += thich[i];
            }

            return t / chiSo.Length;
        }

        public static double MucHopAn(LabelerAn l, DuAnAn p)
        {
            return 0.40 * TrungBinh(l.ThichLinhVuc, p.LinhVuc)
                   + 0.15 * TrungBinh(l.ThichNgonNgu, p.NgonNgu)
                   + 0.20 * l.ThichLoaiDuLieu[p.LoaiDuLieu]
                   + 0.25 * TrungBinh(l.ThichCongCu, p.CongCu);
        }

        private static double PhutCuaNguoi(LabelerAn l, DuAnAn p)
        {
            return Math.Max(1.0, p.SoCau * p.GiayMoiCau * l.TocDo / 60.0);
        }

        private double PBatDauAn(LabelerAn l, DuAnAn p, int viTri, double h)
        {
            double phut = PhutCuaNguoi(l, p);
            double z = Math.Log(p.Thuong / phut / 3500.0);
            double logit = _ts.ChanBatDau
                           + _ts.HeSoHop * (h - 0.3)
                           + _ts.HeSoTien * l.NhayTien * z
                           + (p.CanKiemTra ? -0.4 : 0.0)
                           - _ts.HeSoViTri * viTri
                           + _ts.DoLechNhieuCap * Hat.ChuanCap(_ts.Hat, l.Id, p.Id);
            return Hat.Sigmoid(logit);
        }

        private static double PBoDoAn(LabelerAn l, DuAnAn p, double h)
        {
            double phut = PhutCuaNguoi(l, p);
            return Hat.Sigmoid(-2.0 + 0.05 * (phut - 10.0) - 2.5 * (h - 0.3));
        }

        private static double PDatAn(LabelerAn l, DuAnAn p)
        {
            double ky = 0;
            foreach (int c in p.CongCu)
            {
                ky += l.KyNang[c];
            }

            ky /= p.CongCu.Length;
            return Hat.Sigmoid(5.0 * (ky - p.DoKho) + 0.8);
        }

        // ------------------------------------------------------------------ vong chinh

        public Dictionary<string, object?> Chay()
        {
            _dongHo.Start();
            int soCuaSo = (int)(PhutMotNgay / _ts.PhutMotCuaSo);
            for (int ngay = 0; ngay < _ts.SoNgay; ngay++)
            {
                if (_ts.ChinhSach == KieuChinhSach.Logistic && ngay == _ts.NgayHocLogistic)
                {
                    HocVaNap(ngay);
                }

                List<PhienLam>[] cua = TaoPhien(ngay, soCuaSo);
                for (int w = 0; w < soCuaSo; w++)
                {
                    XuLyCuaSo(ngay, w, cua);
                }

                SoLieuNgay s = _ngay[ngay];
                Console.WriteLine(string.Format(
                    "[{0}] ngay {1,2}: phien {2,6} thay {3,7} bat dau {4,6} ({5:P1})  tien/phut {6,6:F0}  du an mo {7,4:F0}  {8:F0}s",
                    _ts.Ten, ngay + 1, s.Phien, s.LuotHien, s.BatDau, s.LuotHien == 0 ? 0.0 : (double)s.BatDau / s.LuotHien,
                    s.PhutCongSuc == 0 ? 0.0 : s.Tien / s.PhutCongSuc, s.SoCuaSo == 0 ? 0.0 : (double)s.TongDuAnMo / s.SoCuaSo,
                    _dongHo.Elapsed.TotalSeconds));
            }

            HoanTatDen(double.MaxValue);
            _dongHo.Stop();
            return TaoKetQua();
        }

        private List<PhienLam>[] TaoPhien(int ngay, int soCuaSo)
        {
            List<PhienLam>[] cua = new List<PhienLam>[soCuaSo + 1];
            for (int i = 0; i < cua.Length; i++)
            {
                cua[i] = new List<PhienLam>();
            }

            int thu = (ngay + 1) % 7; // 2026-12-01 la thu Ba
            double heSoNgay = thu >= 5 ? 1.15 : 1.0;
            foreach (LabelerAn l in _gioi.Labeler)
            {
                Random r = new Random(Hat.Seed(_ts.Hat, 1, l.Id, ngay));
                int n = Hat.Poisson(r, l.HoatDong * heSoNgay);
                for (int k = 0; k < n; k++)
                {
                    double trongNgay = XayTheGioi.ChonPhutPhien(r);
                    int w = Math.Min(soCuaSo - 1, (int)(trongNgay / _ts.PhutMotCuaSo));
                    cua[w].Add(new PhienLam { L = l, Phut = ngay * PhutMotNgay + trongNgay, Ma = ngay * 64L + k });
                }
            }

            return cua;
        }

        private void XuLyCuaSo(int ngay, int w, List<PhienLam>[] cua)
        {
            double t0 = ngay * PhutMotNgay + w * _ts.PhutMotCuaSo;
            double t1 = t0 + _ts.PhutMotCuaSo;

            while (_conTro < _gioi.LichDuAn.Count && _gioi.LichDuAn[_conTro].MoLuc <= t0)
            {
                DuAnAn p = _gioi.LichDuAn[_conTro];
                _conTro++;
                _dangMo.Add(p);
                _theoGuid[p.Guid] = p;
            }

            HoanTatDen(t1);
            _dangMo.RemoveAll(p => p.HetHan <= t0);

            List<DuAnGoiY> anh = new List<DuAnGoiY>();
            foreach (DuAnAn p in _dangMo)
            {
                if (p.DangNhan(t0))
                {
                    anh.Add(ChupAnh(p));
                }
            }

            SoLieuNgay s = _ngay[ngay];
            s.TongDuAnMo += anh.Count;
            s.SoCuaSo++;
            DuAnGoiY[] anhMang = anh.ToArray();
            ThongKeCho thongKe = ThongKeCho.Tinh(anhMang);

            // Chon cac phien hop le: khong dang lam bai, moi nguoi mot phien / cua so (phien thua day sang cua so sau).
            List<PhienLam> ds = cua[w];
            ds.Sort((a, b) =>
            {
                int c = a.Phut.CompareTo(b.Phut);
                return c != 0 ? c : a.L.Id.CompareTo(b.L.Id);
            });
            List<PhienLam> hopLe = new List<PhienLam>();
            HashSet<int> daCo = new HashSet<int>();
            foreach (PhienLam ph in ds)
            {
                if (ph.L.BanDenPhut > ph.Phut)
                {
                    s.PhienBan++;
                    continue;
                }

                if (!daCo.Add(ph.L.Id))
                {
                    ph.Phut = Math.Max(ph.Phut, t1);
                    if (w + 1 < cua.Length)
                    {
                        cua[w + 1].Add(ph);
                    }

                    continue;
                }

                hopLe.Add(ph);
            }

            if (hopLe.Count == 0)
            {
                return;
            }

            List<TheXep>[] ketQua = new List<TheXep>[hopLe.Count];
            ParallelOptions po = new ParallelOptions();
            if (_ts.SongSongToiDa > 0)
            {
                po.MaxDegreeOfParallelism = _ts.SongSongToiDa;
            }

            Parallel.For(0, hopLe.Count, po, i =>
            {
                ketQua[i] = XepPhien(hopLe[i], anhMang, thongKe);
            });

            for (int i = 0; i < hopLe.Count; i++)
            {
                XuLyPhien(hopLe[i], ketQua[i]);
            }
        }

        private static DuAnGoiY ChupAnh(DuAnAn p)
        {
            DuAnGoiY g = p.AnhThe;
            return new DuAnGoiY
            {
                Id = g.Id,
                OwnerId = g.OwnerId,
                Name = g.Name,
                Description = g.Description,
                Modality = g.Modality,
                Domains = g.Domains,
                Languages = g.Languages,
                ToolKinds = g.ToolKinds,
                RewardVnd = g.RewardVnd,
                Slots = g.Slots,
                QuestionCount = g.QuestionCount,
                Deadline = g.Deadline,
                PublishedAt = g.PublishedAt,
                IsPrivate = false,
                MinLevel = g.MinLevel,
                MinReputation = g.MinReputation,
                RequireEntranceTest = g.RequireEntranceTest,
                RequireVerifiedIdentity = g.RequireVerifiedIdentity,
                SensitiveContent = g.SensitiveContent,
                NdaRequired = false,
                Accepting = true,
                SubmittedCount = p.DaNop,
                InProgressCount = p.DangLam,
                StartedCount = p.DaBatDau,
                MedianSecondsPerQuestion = p.TrungViGiay(),
                Tools = g.Tools,
                SeenCount = p.DaThay.Count,
                OpenedAt = g.OpenedAt,
            };
        }

        // ------------------------------------------------------------------ xep (song song, chi doc)

        private List<TheXep> XepPhien(PhienLam ph, DuAnGoiY[] anh, ThongKeCho thongKe)
        {
            LabelerAn l = ph.L;
            List<DuAnGoiY> ungVien = new List<DuAnGoiY>();
            foreach (DuAnGoiY p in anh)
            {
                if (DieuKienGoiY.LamDuoc(p, l.GoiY))
                {
                    ungVien.Add(p);
                }
            }

            List<TheXep> kq = new List<TheXep>();
            if (!_caNhanHoa)
            {
                ungVien.Sort((a, b) =>
                {
                    int c = b.PublishedAt.CompareTo(a.PublishedAt);
                    return c != 0 ? c : a.Id.CompareTo(b.Id);
                });
                for (int i = 0; i < ungVien.Count && i < _ts.TheMoiTrang; i++)
                {
                    kq.Add(new TheXep { P = ungVien[i] });
                }

                return kq;
            }

            DateTimeOffset luc = _goc.AddMinutes(ph.Phut);
            List<DuAnDaCham> daCham = new List<DuAnDaCham>(ungVien.Count);
            foreach (DuAnGoiY p in ungVien)
            {
                daCham.Add(ChamDiem.Cham(p, l.GoiY, _moHinh, thongKe, _thongSo, luc));
            }

            Random rXep = new Random(Hat.Seed(_ts.Hat, 4, l.Id, ph.Ma));
            List<DuAnDaCham> xep = XepLai.Xep(daCham, l.GoiY, _thongSo, rXep);
            for (int i = 0; i < xep.Count && i < _ts.TheMoiTrang; i++)
            {
                kq.Add(new TheXep { P = xep[i].DuAn, X = xep[i].DacTrung, KhamPha = xep[i].KhamPha });
            }

            return kq;
        }

        // ------------------------------------------------------------------ hanh vi trong mot phien

        private void XuLyPhien(PhienLam ph, List<TheXep> the)
        {
            LabelerAn l = ph.L;
            int ngay = Math.Min(_ts.SoNgay - 1, (int)(ph.Phut / PhutMotNgay));
            SoLieuNgay s = _ngay[ngay];
            s.Phien++;
            DateTimeOffset luc = _goc.AddMinutes(ph.Phut);
            Random r = new Random(Hat.Seed(_ts.Hat, 2, l.Id, ph.Ma));
            double chuKy = _thongSo.ChuKyQuenNgay;
            bool daBatDau = false;

            for (int i = 0; i < the.Count; i++)
            {
                TheXep th = the[i];
                double uBatDau = r.NextDouble();
                double uMo = r.NextDouble();
                double uKhongQuanTam = r.NextDouble();
                double uTiep = r.NextDouble();

                DuAnAn p = _theoGuid[th.P.Id];
                s.LuotHien++;
                _viTriHien[i]++;
                if (p.DaThay.Add(l.Id) && ph.Phut - p.MoLuc <= PhutMotNgay)
                {
                    p.Thay24++;
                }

                int dong = -1;
                if (th.X != null)
                {
                    long khoa = (long)l.Id * 1000000L + p.Id;
                    int truoc;
                    if (!_hienCuoi.TryGetValue(khoa, out truoc))
                    {
                        truoc = -1;
                    }

                    dong = _kho.Them(th.X, i, ph.Phut, truoc);
                    _hienCuoi[khoa] = dong;
                }

                if (_caNhanHoa)
                {
                    // Luot hien cong b 0,05 vao moi the (relay that); feed "Danh cho ban" dem them mot lan luot qua.
                    CongSoThich(l.SoThich, HanhVi.ThayDoi(HanhVi.HienThe, p.AnhThe), luc, chuKy);
                    LuotQua? cu;
                    int soLan = 1;
                    if (l.LuotQua.TryGetValue(p.Guid, out cu))
                    {
                        soLan = cu.SoLan + 1;
                    }

                    l.LuotQua[p.Guid] = new LuotQua { SoLan = soLan, LanCuoi = luc };
                }

                double h = MucHopAn(l, p);
                double pBatDau = PBatDauAn(l, p, i, h);
                if (uBatDau < pBatDau)
                {
                    if (!p.DangNhan(ph.Phut))
                    {
                        s.HetSuat++;
                    }
                    else
                    {
                        BatDauLam(l, p, ph.Phut, luc, dong, h, r, i);
                        daBatDau = true;
                        break;
                    }
                }
                else
                {
                    double pMo = Math.Min(0.8, 3.0 * pBatDau);
                    if (uMo < pMo)
                    {
                        s.Mo++;
                        l.LuotQua.Remove(p.Guid);
                    }
                    else if (h < 0.3 && uKhongQuanTam < 0.03)
                    {
                        s.KhongQuanTam++;
                        l.LoaiTru.Add(p.Guid);
                        l.LuotQua.Remove(p.Guid);
                        if (_caNhanHoa)
                        {
                            CongSoThich(l.SoThich, HanhVi.ThayDoi(HanhVi.KhongQuanTam, p.AnhThe), luc, chuKy);
                        }
                    }
                }

                if (uTiep > _ts.XacSuatXemTiep)
                {
                    break;
                }
            }

            if (daBatDau)
            {
                s.PhienCoBatDau++;
            }
        }

        private void BatDauLam(LabelerAn l, DuAnAn p, double phut, DateTimeOffset luc, int dong, double h, Random r, int viTri)
        {
            SoLieuNgay s = _ngay[Math.Min(_ts.SoNgay - 1, (int)(phut / PhutMotNgay))];
            s.BatDau++;
            _viTriBatDau[viTri]++;
            p.DangLam++;
            p.DaBatDau++;
            if (p.LanBatDauDau < 0)
            {
                p.LanBatDauDau = phut;
            }

            if (phut - p.MoLuc <= PhutMotNgay)
            {
                p.BatDau24++;
                if (p.DaDat + p.DangLam >= p.Suat)
                {
                    p.DuSuatSom = true;
                }
            }

            l.LoaiTru.Add(p.Guid);
            l.LuotQua.Remove(p.Guid);
            if (_caNhanHoa)
            {
                CongSoThich(l.SoThich, HanhVi.ThayDoi(HanhVi.BatDau, p.AnhThe), luc, _thongSo.ChuKyQuenNgay);
            }

            if (dong >= 0)
            {
                // Nhan "bat dau trong 24 gio" cho moi luot hien cua cap (nguoi, du an) con trong 24 gio.
                int i = dong;
                while (i >= 0 && phut - _kho.Phut(i) <= PhutMotNgay)
                {
                    _kho.DatNhan(i);
                    i = _kho.Truoc(i);
                }
            }

            double giayCau = p.GiayMoiCau * l.TocDo * Hat.LogChuan(r, 1.0, 0.15);
            double phutDayDu = Math.Max(1.0, p.SoCau * giayCau / 60.0);
            bool boDo = r.NextDouble() < PBoDoAn(l, p, h);
            double phutThuc = boDo ? phutDayDu * (0.2 + 0.5 * r.NextDouble()) : phutDayDu;
            bool dat = !boDo && r.NextDouble() < PDatAn(l, p);
            LuotLam a = new LuotLam
            {
                L = l,
                P = p,
                BatDau = phut,
                KetThuc = phut + phutThuc,
                PhutCongSuc = phutThuc,
                GiayMoiCau = giayCau,
                BoDo = boDo,
                Dat = dat,
                Dong = dong,
            };
            l.BanDenPhut = a.KetThuc;
            _hang.Enqueue(a, a.KetThuc);
        }

        /// <summary>Chot cac bai lam xong (nop / bo do) co ket thuc truoc moc: cap nhat du an, ho so, tien.</summary>
        private void HoanTatDen(double moc)
        {
            double chuKy = _thongSo.ChuKyQuenNgay;
            while (_hang.Count > 0)
            {
                LuotLam? a;
                double ketThuc;
                if (!_hang.TryPeek(out a, out ketThuc) || ketThuc > moc)
                {
                    break;
                }

                _hang.Dequeue();
                DuAnAn p = a.P;
                LabelerAn l = a.L;
                SoLieuNgay s = _ngay[Math.Min(_ts.SoNgay - 1, (int)(a.KetThuc / PhutMotNgay))];
                DateTimeOffset luc = _goc.AddMinutes(a.KetThuc);
                p.DangLam--;
                s.PhutCongSuc += a.PhutCongSuc;
                if (a.BoDo)
                {
                    s.BoDo++;
                    if (_caNhanHoa)
                    {
                        CongSoThich(l.SoThich, HanhVi.ThayDoi(HanhVi.BoDo, p.AnhThe), luc, chuKy);
                    }

                    continue;
                }

                s.Nop++;
                p.DaNop++;
                p.ThemGiayMau(a.GiayMoiCau);
                if (_caNhanHoa)
                {
                    CongSoThich(l.SoThich, HanhVi.ThayDoi(HanhVi.Nop, p.AnhThe), luc, chuKy);
                }

                if (a.Dat)
                {
                    s.Dat++;
                    p.DaDat++;
                    s.Tien += p.Thuong;
                    l.TongDoanhThu += p.Thuong;
                }
                else
                {
                    s.Truot++;
                }

                if (_caNhanHoa)
                {
                    CongSoThich(l.SoThich, HanhVi.ThayDoi(a.Dat ? HanhVi.Dat : HanhVi.Truot, p.AnhThe), luc, chuKy);
                }

                if (a.Dong >= 0)
                {
                    _dat.Add(new DongDat { Dong = a.Dong, BatDauPhut = a.BatDau, Dat = a.Dat });
                }
            }
        }

        // ------------------------------------------------------------------ hoc logistic bang reco_hoc.py

        private string ThuMucTam()
        {
            string t = Path.Combine(_ts.ThuMucRa, "tam", _ts.Ten);
            Directory.CreateDirectory(t);
            return t;
        }

        private void HocVaNap(int ngay)
        {
            Stopwatch dh = Stopwatch.StartNew();
            string tam = ThuMucTam();
            double cat = ngay * PhutMotNgay;
            string fStart = Path.Combine(tam, "hoc-start.bin");
            string fPass = Path.Combine(tam, "hoc-pass.bin");
            string fMoHinh = Path.Combine(tam, "mo-hinh.json");
            string fSoLieu = Path.Combine(tam, "hoc-so-lieu.json");

            // Chi lay luot hien da du 24 gio de biet nhan (khong coi luot hien moi la "khong bat dau").
            int nStart = _kho.GhiBatDau(fStart, double.NegativeInfinity, cat - PhutMotNgay);
            int nPass = _kho.GhiDat(fPass, _dat, double.NegativeInfinity, cat);
            Console.WriteLine(string.Format("[{0}] hoc logistic sau {1} ngay: {2} luot hien co nhan, {3} bai da cham", _ts.Ten, ngay, nStart, nPass));

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = _ts.Python[0];
            for (int i = 1; i < _ts.Python.Count; i++)
            {
                psi.ArgumentList.Add(_ts.Python[i]);
            }

            psi.ArgumentList.Add(_ts.KichBanHoc);
            psi.ArgumentList.Add("--start");
            psi.ArgumentList.Add(fStart);
            psi.ArgumentList.Add("--pass");
            psi.ArgumentList.Add(fPass);
            psi.ArgumentList.Add("--ra");
            psi.ArgumentList.Add(fMoHinh);
            psi.ArgumentList.Add("--so-lieu");
            psi.ArgumentList.Add(fSoLieu);
            psi.ArgumentList.Add("--phien-ban");
            psi.ArgumentList.Add("sim-logistic-" + _ts.Ten);
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.UseShellExecute = false;
            psi.Environment["PYTHONIOENCODING"] = "utf-8";
            using (Process? pr = Process.Start(psi))
            {
                if (pr == null)
                {
                    throw new InvalidOperationException("Khong khoi dong duoc python.");
                }

                string o = pr.StandardOutput.ReadToEnd();
                string e = pr.StandardError.ReadToEnd();
                pr.WaitForExit();
                Console.WriteLine(o);
                if (pr.ExitCode != 0)
                {
                    throw new InvalidOperationException("Hoc logistic that bai (ma " + pr.ExitCode + "): " + e);
                }
            }

            // Nap bang loader that cua reco: MoHinhHocMay.Doc.
            _moHinh = MoHinhHocMay.Doc(File.ReadAllText(fMoHinh));
            using (JsonDocument d = JsonDocument.Parse(File.ReadAllText(fSoLieu)))
            {
                _soLieuHoc = d.RootElement.Clone();
            }

            _thoiGianHoc = dh.Elapsed.TotalSeconds;
            Console.WriteLine(string.Format("[{0}] nap mo hinh {1} ({2}) sau {3:F1}s", _ts.Ten, _moHinh.PhienBan, _moHinh.Loai, _thoiGianHoc));
        }

        // ------------------------------------------------------------------ ket qua

        private static Dictionary<string, object?> TongHop(IEnumerable<SoLieuNgay> ds)
        {
            SoLieuNgay t = new SoLieuNgay();
            foreach (SoLieuNgay s in ds)
            {
                t.Phien += s.Phien;
                t.PhienBan += s.PhienBan;
                t.PhienCoBatDau += s.PhienCoBatDau;
                t.LuotHien += s.LuotHien;
                t.BatDau += s.BatDau;
                t.HetSuat += s.HetSuat;
                t.Mo += s.Mo;
                t.KhongQuanTam += s.KhongQuanTam;
                t.BoDo += s.BoDo;
                t.Nop += s.Nop;
                t.Dat += s.Dat;
                t.Truot += s.Truot;
                t.Tien += s.Tien;
                t.PhutCongSuc += s.PhutCongSuc;
                t.TongDuAnMo += s.TongDuAnMo;
                t.SoCuaSo += s.SoCuaSo;
            }

            return DongNgay(t);
        }

        private static Dictionary<string, object?> DongNgay(SoLieuNgay s)
        {
            Dictionary<string, object?> d = new Dictionary<string, object?>();
            d["phien"] = s.Phien;
            d["phien_dang_ban"] = s.PhienBan;
            d["phien_co_bat_dau"] = s.PhienCoBatDau;
            d["luot_hien"] = s.LuotHien;
            d["bat_dau"] = s.BatDau;
            d["ti_le_bat_dau"] = s.LuotHien == 0 ? 0.0 : (double)s.BatDau / s.LuotHien;
            d["ti_le_phien_co_bat_dau"] = s.Phien == 0 ? 0.0 : (double)s.PhienCoBatDau / s.Phien;
            d["bam_vao_het_suat"] = s.HetSuat;
            d["mo_the"] = s.Mo;
            d["khong_quan_tam"] = s.KhongQuanTam;
            d["bo_do"] = s.BoDo;
            d["nop"] = s.Nop;
            d["dat"] = s.Dat;
            d["truot"] = s.Truot;
            d["ti_le_dat"] = s.Nop == 0 ? 0.0 : (double)s.Dat / s.Nop;
            d["ti_le_bo_do"] = (s.Nop + s.BoDo) == 0 ? 0.0 : (double)s.BoDo / (s.Nop + s.BoDo);
            d["tien_thuc_nhan_vnd"] = s.Tien;
            d["phut_cong_suc"] = s.PhutCongSuc;
            d["tien_moi_phut_vnd"] = s.PhutCongSuc == 0 ? 0.0 : s.Tien / s.PhutCongSuc;
            d["du_an_mo_trung_binh"] = s.SoCuaSo == 0 ? 0.0 : (double)s.TongDuAnMo / s.SoCuaSo;
            return d;
        }

        private Dictionary<string, object?> DoPhu()
        {
            Dictionary<string, object?> kq = new Dictionary<string, object?>();
            kq["tu_ngay_3_den_29"] = DoPhuNhom(2 * PhutMotNgay, (_ts.SoNgay - 1) * PhutMotNgay,
                "du an mo tu ngay 3 den het ngay 29 (bo 2 ngay dau khoi dong va ngay cuoi)");
            kq["sau_ngay_hoc"] = DoPhuNhom(_ts.NgayHocLogistic * PhutMotNgay, (_ts.SoNgay - 1) * PhutMotNgay,
                "du an mo sau khi chinh sach logistic bat dau chay (tu ngay " + (_ts.NgayHocLogistic + 1) + " den het ngay 29)");
            return kq;
        }

        private Dictionary<string, object?> DoPhuNhom(double dau, double cuoi, string moTa)
        {
            List<DuAnAn> nhom = _gioi.LichDuAn.Where(p => p.MoLuc >= dau && p.MoLuc < cuoi).ToList();
            Dictionary<string, object?> kq = new Dictionary<string, object?>();
            kq["nhom"] = moTa;
            kq["so_du_an_trong_nhom"] = nhom.Count;
            kq["so_du_an_du_suat_trong_24h"] = nhom.Count(p => p.DuSuatSom);
            int[] muc = new int[] { 25, 50, 100, 200 };
            Dictionary<string, object?> theoMuc = new Dictionary<string, object?>();
            foreach (int x in muc)
            {
                int dem = nhom.Count(p => p.Thay24 >= x || p.DuSuatSom);
                theoMuc["thay_tu_" + x + "_nguoi_trong_24h"] = (double)dem / nhom.Count;
            }

            kq["phu_theo_muc_nguoi_thay"] = theoMuc;
            kq["co_nguoi_bat_dau_trong_24h"] = (double)nhom.Count(p => p.BatDau24 >= 1) / nhom.Count;
            kq["trung_binh_nguoi_thay_trong_24h"] = nhom.Average(p => (double)p.Thay24);
            kq["trung_vi_nguoi_thay_trong_24h"] = TrungVi(nhom.Select(p => (double)p.Thay24).ToList());
            List<DuAnAn> hetHan = nhom.Where(p => p.HetHan <= _ts.SoNgay * PhutMotNgay).ToList();
            kq["so_du_an_da_het_han_trong_mo_phong"] = hetHan.Count;
            kq["het_han_ma_chua_ai_bat_dau"] = hetHan.Count == 0 ? 0.0 : (double)hetHan.Count(p => p.DaBatDau == 0) / hetHan.Count;
            List<double> gio = nhom.Where(p => p.LanBatDauDau >= 0).Select(p => (p.LanBatDauDau - p.MoLuc) / 60.0).ToList();
            kq["trung_vi_gio_toi_nguoi_bat_dau_dau_tien"] = gio.Count == 0 ? (double?)null : TrungVi(gio);
            kq["tong_nguoi_thay_ca_vong_doi_trung_vi"] = TrungVi(nhom.Select(p => (double)p.DaThay.Count).ToList());
            return kq;
        }

        private static double TrungVi(List<double> ds)
        {
            if (ds.Count == 0)
            {
                return 0;
            }

            List<double> sx = ds.OrderBy(x => x).ToList();
            return sx[sx.Count / 2];
        }

        private Dictionary<string, object?> TaoKetQua()
        {
            Dictionary<string, object?> kq = new Dictionary<string, object?>();
            kq["ten"] = _ts.Ten;
            kq["chinh_sach"] = _ts.ChinhSach.ToString();
            Dictionary<string, object?> tsOut = new Dictionary<string, object?>();
            tsOut["hat"] = _ts.Hat;
            tsOut["so_labeler"] = _ts.SoLabeler;
            tsOut["so_ngay"] = _ts.SoNgay;
            tsOut["du_an_moi_moi_ngay"] = _ts.DuAnMoiMoiNgay;
            tsOut["phien_trung_binh_moi_ngay"] = _ts.PhienTrungBinhMoiNgay;
            tsOut["the_moi_trang"] = _ts.TheMoiTrang;
            tsOut["kham_pha_moi"] = _ts.KhamPhaMoi;
            tsOut["nguong_du_an_moi"] = _ts.NguongDuAnMoi;
            tsOut["ngay_hoi_phuc_luot_qua"] = _ts.NgayHoiPhucLuotQua;
            tsOut["ngay_hoc_logistic"] = _ts.NgayHocLogistic;
            kq["tham_so"] = tsOut;
            kq["thoi_gian_chay_giay"] = _dongHo.Elapsed.TotalSeconds;
            kq["thoi_gian_hoc_giay"] = _thoiGianHoc;
            kq["mo_hinh_cuoi"] = _moHinh.PhienBan + " (" + _moHinh.Loai + ")";
            kq["theo_ngay"] = _ngay.Select(s => DongNgay(s)).ToList();
            kq["tong"] = TongHop(_ngay);
            kq["tong_tu_ngay_4"] = TongHop(_ngay.Skip(3));
            kq["tong_tu_ngay_11"] = TongHop(_ngay.Skip(_ts.NgayHocLogistic));
            kq["do_phu_du_an_moi"] = DoPhu();
            kq["phan_bo_vi_tri_hien"] = _viTriHien.ToList();
            kq["phan_bo_vi_tri_bat_dau"] = _viTriBatDau.ToList();
            kq["so_du_an_tong"] = _gioi.LichDuAn.Count;
            if (_soLieuHoc.HasValue)
            {
                kq["hoc"] = _soLieuHoc.Value;
            }

            // File danh gia (cho AUC tren du lieu kiem chia theo thoi gian) — chi G1 / logistic.
            if (_caNhanHoa)
            {
                string tam = ThuMucTam();
                double cat = _ts.NgayHocLogistic * PhutMotNgay;
                double het = _ts.SoNgay * PhutMotNgay;
                int ns = _kho.GhiBatDau(Path.Combine(tam, "danh-gia-start.bin"), cat, het - PhutMotNgay);
                int np = _kho.GhiDat(Path.Combine(tam, "danh-gia-pass.bin"), _dat, cat, het);
                kq["so_dong_danh_gia"] = new Dictionary<string, object?> { { "start", ns }, { "pass", np } };
            }

            return kq;
        }

        public static void GhiJson(string duongDan, Dictionary<string, object?> kq)
        {
            File.WriteAllText(duongDan, JsonSerializer.Serialize(kq, TuyChonJson));
        }
    }
}
