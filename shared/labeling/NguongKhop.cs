using System;
using System.Collections.Generic;

namespace Crowd.Labeling
{
    /// <summary>
    /// THONG SO CHAM cua mot du an (khong phai cua tung cong cu — nguoi thue khong chinh cach cham):
    ///   - nguong khop theo loai cong cu (kind -&gt; nguong), tu setting labeling.threshold.*; loai nao khong co thi
    ///     dung mac dinh cua thu vien;
    ///   - do lech cho phep cua cong cu so, tinh bang % khoang [min, max] cua cong cu (labeling.number_tolerance_percent).
    /// Setting chung do admin dat; project-svc CHOT vao du an luc publish va tu do moi noi cham (project-svc,
    /// quality-svc qua gRPC) dung ban da chot — du an dang chay khong doi luat khi admin doi setting.
    /// </summary>
    public sealed class NguongKhop
    {
        /// <summary>Khong ghi de gi — moi cong cu dung mac dinh cua thu vien.</summary>
        public static readonly NguongKhop CuaThuVien = new NguongKhop(new Dictionary<string, double>(), 0);

        private readonly Dictionary<string, double> _theoLoai;

        public NguongKhop(IReadOnlyDictionary<string, double> theoLoai)
            : this(theoLoai, 0)
        {
        }

        public NguongKhop(IReadOnlyDictionary<string, double> theoLoai, double saiLechSoPhanTram)
        {
            if (saiLechSoPhanTram < 0 || double.IsNaN(saiLechSoPhanTram) || double.IsInfinity(saiLechSoPhanTram))
            {
                throw new ArgumentOutOfRangeException(nameof(saiLechSoPhanTram));
            }

            SaiLechSoPhanTram = saiLechSoPhanTram;
            if (theoLoai == null)
            {
                throw new ArgumentNullException(nameof(theoLoai));
            }

            _theoLoai = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, double> cap in theoLoai)
            {
                _theoLoai[cap.Key] = cap.Value;
            }
        }

        /// <summary>Cong cu so: lech toi da van tinh la khop, % cua khoang [min, max] (0 = phai bang nhau).</summary>
        public double SaiLechSoPhanTram { get; }

        /// <summary>Moi loai da ghi de (kind -&gt; nguong) — gui sang quality-svc khi nho gop nhan qua gRPC.</summary>
        public IReadOnlyDictionary<string, double> TheoLoai
        {
            get { return _theoLoai; }
        }

        public double? Lay(string kind)
        {
            double giaTri;
            if (_theoLoai.TryGetValue(kind, out giaTri))
            {
                return giaTri;
            }

            return null;
        }
    }
}
