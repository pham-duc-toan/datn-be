using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace MoPhongGoiY
{
    /// <summary>
    /// Mo phong goi y (G2). Moi lan chay = MOT chinh sach tren the gioi ao co dinh theo hat; chay nhieu chinh sach bang chay.py.
    ///   dotnet run -c Release -- --chinh-sach g1 --ten g1 --ra ../ket-qua
    /// </summary>
    public static class Program
    {
        public static int Main(string[] args)
        {
            ThamSoMoPhong ts = new ThamSoMoPhong();
            try
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i];
                    if (a == "--help" || a == "-h")
                    {
                        Console.WriteLine("Xem experiments/goi-y/README.md");
                        return 0;
                    }

                    if (i + 1 >= args.Length)
                    {
                        throw new ArgumentException("Thieu gia tri cho " + a);
                    }

                    string v = args[++i];
                    switch (a)
                    {
                        case "--ten":
                            ts.Ten = v;
                            break;
                        case "--chinh-sach":
                            ts.ChinhSach = DocChinhSach(v);
                            break;
                        case "--hat":
                            ts.Hat = int.Parse(v, CultureInfo.InvariantCulture);
                            break;
                        case "--labeler":
                            ts.SoLabeler = int.Parse(v, CultureInfo.InvariantCulture);
                            break;
                        case "--ngay":
                            ts.SoNgay = int.Parse(v, CultureInfo.InvariantCulture);
                            break;
                        case "--du-an-moi-moi-ngay":
                            ts.DuAnMoiMoiNgay = int.Parse(v, CultureInfo.InvariantCulture);
                            break;
                        case "--phien-moi-ngay":
                            ts.PhienTrungBinhMoiNgay = double.Parse(v, CultureInfo.InvariantCulture);
                            break;
                        case "--chan-bat-dau":
                            ts.ChanBatDau = double.Parse(v, CultureInfo.InvariantCulture);
                            break;
                        case "--kham-pha-moi":
                            ts.KhamPhaMoi = int.Parse(v, CultureInfo.InvariantCulture);
                            break;
                        case "--nguong-du-an-moi":
                            ts.NguongDuAnMoi = long.Parse(v, CultureInfo.InvariantCulture);
                            break;
                        case "--ngay-hoi-phuc-luot-qua":
                            ts.NgayHoiPhucLuotQua = double.Parse(v, CultureInfo.InvariantCulture);
                            break;
                        case "--ngay-hoc":
                            ts.NgayHocLogistic = int.Parse(v, CultureInfo.InvariantCulture);
                            break;
                        case "--song-song":
                            ts.SongSongToiDa = int.Parse(v, CultureInfo.InvariantCulture);
                            break;
                        case "--ra":
                            ts.ThuMucRa = v;
                            break;
                        case "--kich-ban-hoc":
                            ts.KichBanHoc = v;
                            break;
                        case "--python":
                            ts.Python = new List<string>(v.Split(' ', StringSplitOptions.RemoveEmptyEntries));
                            break;
                        default:
                            throw new ArgumentException("Tham so la: " + a);
                    }
                }
            }
            catch (Exception e) when (e is ArgumentException || e is FormatException)
            {
                Console.Error.WriteLine(e.Message);
                return 2;
            }

            Directory.CreateDirectory(Path.Combine(ts.ThuMucRa, "chay"));
            MoPhong mp = new MoPhong(ts);
            Dictionary<string, object?> kq = mp.Chay();
            MoPhong.GhiJson(Path.Combine(ts.ThuMucRa, "chay", ts.Ten + ".json"), kq);
            Console.WriteLine("Xong " + ts.Ten);
            return 0;
        }

        private static KieuChinhSach DocChinhSach(string v)
        {
            if (v == "moi-nhat")
            {
                return KieuChinhSach.MoiNhat;
            }

            if (v == "g1")
            {
                return KieuChinhSach.G1;
            }

            if (v == "logistic")
            {
                return KieuChinhSach.Logistic;
            }

            throw new ArgumentException("chinh-sach: moi-nhat | g1 | logistic");
        }
    }
}
