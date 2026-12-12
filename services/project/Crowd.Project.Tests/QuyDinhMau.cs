using Crowd.Project.Api.Helpers;
using Crowd.Project.Domain.Common;
using Crowd.Settings;

namespace Crowd.Project.Tests
{
    /// <summary>Quy dinh dung gia tri MAC DINH cua catalog setting (store rong).</summary>
    internal static class QuyDinhMau
    {
        private static readonly SettingsStore MacDinh = new SettingsStore();

        public static QuyDinhDuAn DuAn
        {
            get { return QuyDinhTuSetting.DuAn(MacDinh); }
        }

        /// <summary>Thong so cham theo setting mac dinh: t = 80, khong lap suat trong, nguong khop mac dinh, lech so 0.</summary>
        public static ThongSoCham ThongSoCham
        {
            get { return QuyDinhTuSetting.ThongSoChamHienHanh(MacDinh); }
        }

        /// <summary>Quy dinh mac dinh nhung thong so cham la tu chon — gia lap admin doi setting.</summary>
        public static QuyDinhDuAn DuAnVoi(ThongSoCham thongSo)
        {
            QuyDinhDuAn g = DuAn;
            return new QuyDinhDuAn
            {
                DoDaiTenToiDa = g.DoDaiTenToiDa,
                DoDaiMoTaToiDa = g.DoDaiMoTaToiDa,
                ThongSoChamHienHanh = thongSo,
                SoCauToiDa = g.SoCauToiDa,
                SoSuatToiThieu = g.SoSuatToiThieu,
                SoSuatToiDa = g.SoSuatToiDa,
                SoCauTestMacDinh = g.SoCauTestMacDinh,
                NguongDauMacDinh = g.NguongDauMacDinh,
                SoCauTestToiDa = g.SoCauTestToiDa,
                ThuongToiThieu = g.ThuongToiThieu,
                HanChotToiDaNgay = g.HanChotToiDaNgay,
            };
        }

        public static QuyDinhDuLieu DuLieu
        {
            get { return QuyDinhTuSetting.DuLieu(MacDinh); }
        }

        public static QuyDinhBaiTest BaiTest
        {
            get { return QuyDinhTuSetting.BaiTest(MacDinh); }
        }

        public static QuyDinhThanhVien ThanhVien
        {
            get { return QuyDinhTuSetting.ThanhVien(MacDinh); }
        }
    }
}
