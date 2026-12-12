using System;
using System.Collections.Generic;
using Crowd.Project.Domain.Common;

namespace Crowd.Project.Domain.Reports
{
    public enum ReportState
    {
        Open,

        /// <summary>Chu du an xem va thay mau khong co van de.</summary>
        Dismissed,

        /// <summary>Mau bi loai khoi du an (samples.excluded_at) — do chu du an.</summary>
        Excluded,
    }

    /// <summary>
    /// Labeler bao mot CAU loi trong bai lam (FL-07): file khong mo duoc, noi dung khong phu hop, mo ta
    /// khong ro... — de lai ghi chu cho chu du an. Chu du an loai mau → cau do bi bo khoi phan cham va khoi file
    /// ket qua. Moi bai bao mot cau toi da mot lan (UNIQUE (attempt, sample)).
    /// </summary>
    public sealed class SampleReport
    {
        public const int DoDaiGhiChuToiDa = 1000;

        /// <summary>Ly do bao loi: hong (file / noi dung khong hien), khong phu hop, khong ro, khac.</summary>
        public static readonly IReadOnlyList<string> LyDoHopLe = new string[] { "broken", "inappropriate", "unclear", "other" };

        private SampleReport()
        {
            Reason = string.Empty;
        }

        public Guid Id { get; private set; }

        public Guid AttemptId { get; private set; }

        public Guid ProjectId { get; private set; }

        public Guid SampleId { get; private set; }

        public Guid LabelerId { get; private set; }

        public string Reason { get; private set; }

        public string? Note { get; private set; }

        public ReportState State { get; private set; }

        public DateTimeOffset CreatedAt { get; private set; }

        public DateTimeOffset? ResolvedAt { get; private set; }

        /// <summary>Chu du an da xu ly; null = luot bao den sau khi cau da bi loai (dong ngay, khong ai xu ly).</summary>
        public Guid? ResolvedBy { get; private set; }

        public static SampleReport Tao(
            Guid attemptId, Guid projectId, Guid sampleId, Guid labelerId, string? lyDo, string? ghiChu, DateTimeOffset luc)
        {
            string ly = (lyDo ?? string.Empty).Trim().ToLowerInvariant();
            if (!((IList<string>)LyDoHopLe).Contains(ly))
            {
                throw new InvalidValueException("ly_do_khong_hop_le", "reason: broken | inappropriate | unclear | other.");
            }

            string? note = ghiChu == null ? null : ghiChu.Trim();
            if (note != null && note.Length > DoDaiGhiChuToiDa)
            {
                throw new InvalidValueException("ghi_chu_qua_dai", "Ghi chú tối đa " + DoDaiGhiChuToiDa + " ký tự.");
            }

            if (ly == "other" && string.IsNullOrEmpty(note))
            {
                throw new InvalidValueException("thieu_ghi_chu", "Lý do “khác” phải kèm ghi chú.");
            }

            SampleReport r = new SampleReport();
            r.Id = Guid.CreateVersion7();
            r.AttemptId = attemptId;
            r.ProjectId = projectId;
            r.SampleId = sampleId;
            r.LabelerId = labelerId;
            r.Reason = ly;
            r.Note = string.IsNullOrEmpty(note) ? null : note;
            r.State = ReportState.Open;
            r.CreatedAt = luc;
            return r;
        }

        public void XuLy(ReportState ketQua, Guid? nguoiXuLy, DateTimeOffset luc)
        {
            if (ketQua == ReportState.Open)
            {
                throw new ArgumentOutOfRangeException(nameof(ketQua));
            }

            if (State != ReportState.Open)
            {
                return;
            }

            State = ketQua;
            ResolvedBy = nguoiXuLy;
            ResolvedAt = luc;
        }
    }
}
