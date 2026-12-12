using System;
using System.Collections.Generic;
using Crowd.BuildingBlocks.Settings;
using Crowd.Labeling;

namespace Crowd.Settings
{
    /// <summary>
    /// Setting labeling.threshold.* + labeling.number_tolerance_percent -&gt; thong so cham HIEN HANH (nguong theo loai cong
    /// cu, lech cho phep cua cong cu so). Day la gia tri setting luc nay: project-svc goi khi nguoi thue dang du an (chot
    /// vao du an) hoac khi du an con Nhap; du an da dang cham bang ban DA CHOT, khong goi ham nay (kien truc 3.70).
    /// </summary>
    public static class NguongKhopTuSetting
    {
        public static NguongKhop Doc(ISettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            Dictionary<string, double> theoLoai = new Dictionary<string, double>(StringComparer.Ordinal);
            theoLoai[ToolKinds.Bbox] = settings.SoThuc(SettingKeys.LabelingThresholdBbox);
            theoLoai[ToolKinds.Polygon] = settings.SoThuc(SettingKeys.LabelingThresholdPolygon);
            theoLoai[ToolKinds.Span] = settings.SoThuc(SettingKeys.LabelingThresholdSpan);
            theoLoai[ToolKinds.Transcription] = settings.SoThuc(SettingKeys.LabelingThresholdTranscription);
            theoLoai[ToolKinds.TemporalSegment] = settings.SoThuc(SettingKeys.LabelingThresholdTemporalSegment);
            theoLoai[ToolKinds.Keypoint] = settings.SoThuc(SettingKeys.LabelingThresholdKeypoint);
            theoLoai[ToolKinds.Polyline] = settings.SoThuc(SettingKeys.LabelingThresholdPolyline);
            theoLoai[ToolKinds.Mask] = settings.SoThuc(SettingKeys.LabelingThresholdMask);
            theoLoai[ToolKinds.Track] = settings.SoThuc(SettingKeys.LabelingThresholdTrack);
            theoLoai[ToolKinds.Ranking] = settings.SoThuc(SettingKeys.LabelingThresholdRanking);
            return new NguongKhop(theoLoai, settings.SoThuc(SettingKeys.LabelingNumberTolerancePercent));
        }
    }
}
