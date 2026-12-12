using System;
using Crowd.BuildingBlocks.Settings;
using Crowd.Labeling;
using Crowd.Project.Domain.Common;
using Crowd.Project.Domain.Projects;
using Crowd.Project.Infrastructure.Datasets;
using Crowd.Settings;

namespace Crowd.Project.Api.Helpers
{
    /// <summary>
    /// Doc setting hien tai thanh cac "quy dinh" truyen vao domain. Goi MOI lan can
    /// (khong giu lau) — admin doi setting la thao tac tiep theo dung gia tri moi.
    /// </summary>
    public static class QuyDinhTuSetting
    {
        public static QuyDinhDuAn DuAn(ISettings s)
        {
            if (s == null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            return new QuyDinhDuAn
            {
                DoDaiTenToiDa = Math.Min(s.SoNguyen(SettingKeys.ProjectNameMaxLength), CotDb.TenDuAn),
                DoDaiMoTaToiDa = Math.Min(s.SoNguyen(SettingKeys.ProjectDescriptionMaxLength), CotDb.MoTaDuAn),
                ThongSoChamHienHanh = ThongSoChamHienHanh(s),
                SoCauToiDa = s.SoNguyen(SettingKeys.ProjectMaxQuestions),
                SoSuatToiThieu = s.SoNguyen(SettingKeys.ProjectMinSlots),
                SoSuatToiDa = s.SoNguyen(SettingKeys.ProjectMaxSlots),
                SoCauTestMacDinh = s.SoNguyen(SettingKeys.ProjectEntranceQuestionDefault),
                NguongDauMacDinh = s.SoNguyen(SettingKeys.ProjectEntrancePassPercentDefault),
                SoCauTestToiDa = s.SoNguyen(SettingKeys.ProjectEntranceQuestionMax),
                ThuongToiThieu = s.SoLon(SettingKeys.ProjectMinRewardVnd),
                HanChotToiDaNgay = s.SoNguyen(SettingKeys.ProjectMaxDurationDays),
            };
        }

        /// <summary>
        /// Thong so cham theo setting luc nay: nguong dat t, lap suat trong, nguong khop theo cong cu, lech cong cu so, F1 gop.
        /// Lap suat trong tren nguong dat thi ha xuong bang nguong dat (bai da dat khong can lap).
        /// </summary>
        public static ThongSoCham ThongSoChamHienHanh(ISettings s)
        {
            if (s == null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            int nguongDat = s.SoNguyen(SettingKeys.ProjectPassThresholdPercent);
            int? sanLapSuat = null;
            if (s.DungSai(SettingKeys.ProjectFillSlotsEnabled))
            {
                sanLapSuat = Math.Min(s.SoNguyen(SettingKeys.ProjectFillSlotsMinPercent), nguongDat);
            }

            NguongKhop nguongKhop = NguongKhopTuSetting.Doc(s);
            return new ThongSoCham(nguongDat, sanLapSuat, nguongKhop.TheoLoai, nguongKhop.SaiLechSoPhanTram, s.SoThuc(SettingKeys.QualityConsensusMinF1));
        }

        /// <summary>
        /// Thong so cham co hieu luc cua du an: du an da dang giu ban DA CHOT; du an con Nhap theo setting luc nay
        /// (LabelingProject.ThongSoChamDangDung).
        /// </summary>
        public static ThongSoCham ThongSoChamCua(LabelingProject duAn, ISettings s)
        {
            if (duAn == null)
            {
                throw new ArgumentNullException(nameof(duAn));
            }

            // Du an da chot thi khong can doc setting (danh sach nhieu du an goi lien tiep).
            if (!duAn.ThongSoChamChuaChot())
            {
                return duAn.ThongSoChamDaChot();
            }

            return duAn.ThongSoChamDangDung(ThongSoChamHienHanh(s));
        }

        public static QuyDinhDuLieu DuLieu(ISettings s)
        {
            if (s == null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            return new QuyDinhDuLieu
            {
                DoDaiLoiToiDa = Math.Min(s.SoNguyen(SettingKeys.DatasetErrorSummaryMaxLength), CotDb.TomTatLoi),
                DoDaiTenMauToiDa = Math.Min(s.SoNguyen(SettingKeys.SampleNameMaxLength), CotDb.TenMau),
            };
        }

        public static QuyDinhThanhVien ThanhVien(ISettings s)
        {
            if (s == null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            return new QuyDinhThanhVien
            {
                SoNguoiMoiToiDa = s.SoNguyen(SettingKeys.ProjectMemberBatchMax),
                HanMaMoiToiDa = s.ThoiGian(SettingKeys.ProjectInviteCodeMaxTtl),
                ChoXinLaiSauTuChoi = s.ThoiGian(SettingKeys.ProjectJoinRequestCooldown),
            };
        }

        public static QuyDinhBaiTest BaiTest(ISettings s)
        {
            if (s == null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            return new QuyDinhBaiTest
            {
                SoLanToiDa = s.SoNguyen(SettingKeys.EntranceMaxAttempts),
                ThoiGianLamBai = s.ThoiGian(SettingKeys.EntranceDuration),
            };
        }

        public static ZipLimits Zip(ISettings s)
        {
            if (s == null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            return new ZipLimits
            {
                MaxEntries = s.SoNguyen(SettingKeys.DatasetZipMaxEntries),
                MaxImageBytes = s.SoLon(SettingKeys.DatasetZipImageMaxBytes),
                MaxTotalBytes = s.SoLon(SettingKeys.DatasetZipTotalMaxBytes),
            };
        }
    }
}
