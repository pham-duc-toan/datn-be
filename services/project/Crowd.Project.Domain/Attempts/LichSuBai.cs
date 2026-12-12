using System;
using System.Collections.Generic;

namespace Crowd.Project.Domain.Attempts
{
    /// <summary>Mot su kien trong vong doi CUA CA BAI: ai lam gi, luc nao.</summary>
    public sealed class SuKienBai
    {
        public const string DaNop = "submitted";
        public const string Dat = "accepted";
        public const string Truot = "excluded";

        /// <summary>Chu du an chan labeler luc du an chua ket thuc — bai bi huy, khong duoc tinh.</summary>
        public const string BiHuy = "voided_by_owner";

        public SuKienBai(string action, Guid? actorId, string? note, DateTimeOffset at)
        {
            if (string.IsNullOrWhiteSpace(action))
            {
                throw new ArgumentException("Thieu hanh dong.", nameof(action));
            }

            Action = action;
            ActorId = actorId;
            Note = note;
            At = at;
        }

        /// <summary>submitted | accepted | excluded | voided_by_owner</summary>
        public string Action { get; }

        /// <summary>null = he thong (cham tu dong).</summary>
        public Guid? ActorId { get; }

        public string? Note { get; }

        public DateTimeOffset At { get; }
    }

    /// <summary>
    /// Lich su bai lam DUNG LAI tu chinh cac cot cua attempts — khong co bang lich su rieng (bo attempt_history,
    /// kien truc 3.31). Moi su kien xay ra TOI DA MOT LAN tren mot bai (nop mot lan; cham mot lan — GhiKetQua giao
    /// lai khong doi) va moc thoi gian / nguoi / ghi chu cua no da nam tren
    /// attempts, nen bang rieng chi la ban chep lai co the lech.
    /// </summary>
    public static class LichSuBai
    {
        public static IReadOnlyList<SuKienBai> Tu(Attempt a)
        {
            if (a == null)
            {
                throw new ArgumentNullException(nameof(a));
            }

            List<SuKienBai> ds = new List<SuKienBai>();

            if (a.SubmittedAt.HasValue)
            {
                ds.Add(new SuKienBai(SuKienBai.DaNop, a.LabelerId, null, a.SubmittedAt.Value));
            }

            if (a.GradedAt.HasValue && a.Passed.HasValue)
            {
                // Ket qua cham la cuoi cung (khong con khieu nai).
                string ghiChu = (a.AgreementPercent.HasValue ? a.AgreementPercent.Value + "% giống đa số, " : string.Empty)
                                + a.GoldCorrect + "/" + a.GoldTotal + " câu vàng";
                ds.Add(new SuKienBai(a.Passed.Value ? SuKienBai.Dat : SuKienBai.Truot, null, ghiChu, a.GradedAt.Value));
            }

            if (a.State == AttemptState.VoidedByOwner && a.EndedAt.HasValue)
            {
                ds.Add(new SuKienBai(
                    SuKienBai.BiHuy,
                    null,
                    a.SubmittedAt.HasValue
                        ? "Chủ dự án chặn người làm — bài đã nộp bị huỷ và không được tính."
                        : "Chủ dự án chặn người làm — bài đang làm bị huỷ.",
                    a.EndedAt.Value));
            }

            return ds;
        }
    }
}
