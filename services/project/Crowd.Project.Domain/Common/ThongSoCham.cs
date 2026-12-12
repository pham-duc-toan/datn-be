using System;
using System.Collections.Generic;
using Crowd.Labeling;

namespace Crowd.Project.Domain.Common
{
    /// <summary>
    /// THONG SO CHAM cua mot du an — cach he thong quyet dinh "khop" va "dat". Nguoi thue KHONG chon cac so nay
    /// (kien truc 3.70): chung la setting CHUNG cua admin tai thoi diem nguoi thue DANG du an, duoc CHOT vao du an
    /// (LabelingProject.ChotThongSoCham) va tu do moi noi cham dung ban da chot — du an dang chay khong doi luat khi
    /// admin doi setting, chi du an dang sau do dung gia tri moi.
    ///
    ///   NguongDatPhanTram     t: ti le cau giong da so toi thieu de DAT (project.pass_threshold_percent), 1..100.
    ///   SanLapSuatPhanTram    lap suat trong (project.fill_slots_enabled / _min_percent): null = tat; 0..t = so bai chua
    ///                         dat nhung dung het cau vang va giong da so tu muc nay tro len duoc nhan suat con trong.
    ///   NguongKhopTheoLoai    labeling.threshold.* theo loai cong cu (khung, da giac...).
    ///   SaiLechSoPhanTram     labeling.number_tolerance_percent: cong cu so lech toi da bao nhieu % khoang [min, max] van tinh khop.
    ///   F1GopToiThieu         quality.consensus_min_f1 (0..1): cong cu dang danh sach — F1 toi thieu de mot nguoi tinh la khop khi gop
    ///                         (kien truc 3.74, cung luc chot voi cac so tren; quality-svc cham theo gia tri da chot, khong doc setting).
    /// </summary>
    public sealed class ThongSoCham
    {
        /// <summary>Gia tri mac dinh cua quality.consensus_min_f1 (cung SettingCatalog) — dung khi khong truyen vao.</summary>
        public const double F1GopMacDinh = 0.8;

        private readonly Dictionary<string, double> _nguongKhopTheoLoai;

        public ThongSoCham(
            int nguongDatPhanTram,
            int? sanLapSuatPhanTram,
            IReadOnlyDictionary<string, double> nguongKhopTheoLoai,
            double saiLechSoPhanTram,
            double f1GopToiThieu = F1GopMacDinh)
        {
            if (nguongKhopTheoLoai == null)
            {
                throw new ArgumentNullException(nameof(nguongKhopTheoLoai));
            }

            if (nguongDatPhanTram < 1 || nguongDatPhanTram > 100)
            {
                throw new InvalidValueException("nguong_dat_khong_hop_le", "Ngưỡng đạt phải từ 1% đến 100%.");
            }

            if (sanLapSuatPhanTram.HasValue && (sanLapSuatPhanTram.Value < 0 || sanLapSuatPhanTram.Value > nguongDatPhanTram))
            {
                throw new InvalidValueException(
                    "san_lap_suat_khong_hop_le",
                    "Mức giống đa số tối thiểu để lấp suất trống phải từ 0% đến ngưỡng đạt (" + nguongDatPhanTram + "%).");
            }

            if (saiLechSoPhanTram < 0 || double.IsNaN(saiLechSoPhanTram) || double.IsInfinity(saiLechSoPhanTram))
            {
                throw new InvalidValueException("sai_lech_so_khong_hop_le", "Độ lệch cho phép của câu trả lời bằng số không được âm.");
            }

            if (f1GopToiThieu < 0 || f1GopToiThieu > 1 || double.IsNaN(f1GopToiThieu))
            {
                throw new InvalidValueException("f1_gop_khong_hop_le", "Độ khớp tối thiểu khi gộp kết quả phải từ 0 đến 1.");
            }

            NguongDatPhanTram = nguongDatPhanTram;
            SanLapSuatPhanTram = sanLapSuatPhanTram;
            SaiLechSoPhanTram = saiLechSoPhanTram;
            F1GopToiThieu = f1GopToiThieu;
            _nguongKhopTheoLoai = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, double> cap in nguongKhopTheoLoai)
            {
                _nguongKhopTheoLoai[cap.Key] = cap.Value;
            }
        }

        public int NguongDatPhanTram { get; }

        public int? SanLapSuatPhanTram { get; }

        public double SaiLechSoPhanTram { get; }

        public double F1GopToiThieu { get; }

        public IReadOnlyDictionary<string, double> NguongKhopTheoLoai
        {
            get { return _nguongKhopTheoLoai; }
        }

        /// <summary>Dang Crowd.Labeling de cham cau vang / bai test / gop nhan.</summary>
        public NguongKhop NguongKhop()
        {
            return new NguongKhop(_nguongKhopTheoLoai, SaiLechSoPhanTram);
        }
    }
}
