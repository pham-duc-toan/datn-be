using System;
using Crowd.BuildingBlocks.Messaging;

namespace Crowd.Contracts.Admin
{
    /// <summary>
    /// Canh bao van hanh: mot hang doi DLQ co message (VD-D-06, VD-D-12 — hop dong payload nghiem ngat thi loi
    /// hop dong rot vao DLQ, moi health check van xanh). admin-svc phat khi DLQ vuot nguong (va nhac lai theo
    /// ops.alert_repeat); notification-svc gui email toi ops.alert_email.
    /// </summary>
    public sealed record OpsDlqAlert : IEventPayload
    {
        public static string EventType
        {
            get { return "ops.dlq_alert"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        /// <summary>Ten hang doi DLQ (vd ledger-svc.annotation-approved.dlq).</summary>
        public required string Queue { get; init; }

        public required long Depth { get; init; }

        public required int Threshold { get; init; }
    }

    /// <summary>
    /// Canh bao doi soat (kien truc 3.48 — loai 3: loi ky thuat, admin khong tu sua duoc): job doi soat cua
    /// ledger-svc (so cai lech lich su, chep sang kho doi soat loi, tien treo qua han vi worker dung) hoac cua
    /// payment-svc (khong lay duoc bao cao cua cong). notification-svc gui email toi ops.alert_email.
    /// Lech tung giao dich cu the voi cong di theo ops.technical_alert (moi giao dich mot ca), khong theo event nay.
    /// Ledger chong bao trung BEN (bang reconciliation_alerts): cung mot (ngay, kind) con loi thi nhac lai toi da mot lan
    /// moi 24 gio (C12). Lenh rut qua han chua chuyen KHONG di theo event nay — xem withdrawal.payout_overdue (C17).
    /// </summary>
    public sealed record OpsReconciliationAlert : IEventPayload
    {
        public static string EventType
        {
            get { return "ops.reconciliation_alert"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        /// <summary>"so_cai" | "cong_thanh_toan".</summary>
        public required string Area { get; init; }

        /// <summary>Ngay (gio Viet Nam) bi lech, dang yyyy-MM-dd.</summary>
        public required string Day { get; init; }

        /// <summary>Ma loai on dinh: so_du_lech, tai_khoan_am, chep_loi, lich_su_bi_sua, tien_treo_qua_han.</summary>
        public required string Kind { get; init; }

        public required int Count { get; init; }

        /// <summary>Tom tat cho doi ky thuat (toi da vai dong; chi tiet day du xem qua API doi soat cua ledger / payment).</summary>
        public required string Summary { get; init; }
    }

    /// <summary>
    /// Canh bao ky thuat THEO TUNG CA (kien truc 3.74, thay "viec can xu ly tay" cu): mot kiem tra chay nen (doi soat
    /// ledger / payment, consumer, gate) phat hien du lieu hong hoac code loi — chi xay ra khi code loi / du lieu hong, khong
    /// phai viec nghiep vu thuong ngay, nen khong con trang cho admin. Service nao cung phat duoc; notification-svc gui email
    /// toi ops.alert_email (doi ky thuat). Moi ca MOT lan: CaseKey la khoa tat dinh cua ca (vd "ky_quy_con_tien:{projectId}"),
    /// notification luu ben theo khoa nay nen phat lai (restart, nhieu ban, quet lai) khong gui email thu hai.
    /// Title / Description viet cho doi ky thuat (duoc nhac ten service, ma loai).
    /// </summary>
    public sealed record OpsTechnicalAlert : IEventPayload
    {
        public static string EventType
        {
            get { return "ops.technical_alert"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        /// <summary>Khoa tat dinh cua ca (toi da 200 ky tu) — cung ca thi cung khoa, de chong gui trung ben vung.</summary>
        public required string CaseKey { get; init; }

        /// <summary>Service phat hien (vd "ledger-svc").</summary>
        public required string Source { get; init; }

        /// <summary>Ma loai on dinh (vd "ky_quy_con_tien", "thuong_khong_chi_duoc") — de loc / thong ke.</summary>
        public required string Kind { get; init; }

        public required string Title { get; init; }

        public required string Description { get; init; }

        public Guid? ProjectId { get; init; }

        /// <summary>Nguoi lien quan (nguoi lam, nguoi thue...).</summary>
        public Guid? UserId { get; init; }

        public long? AmountVnd { get; init; }

        /// <summary>Event goc khong xu ly duoc (neu ca den tu consumer) — de tra lai trong log.</summary>
        public string? SourceEventType { get; init; }

        public Guid? SourceEventId { get; init; }
    }
}
