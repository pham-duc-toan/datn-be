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
    /// Lech tung giao dich cu the voi cong (can nguoi xu ly) di theo manual_action.required, khong theo event nay.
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

        /// <summary>Ma loai on dinh: so_du_lech, tai_khoan_am, chep_loi, lich_su_bi_sua, tien_treo_qua_han, khong_lay_duoc_bao_cao.</summary>
        public required string Kind { get; init; }

        public required int Count { get; init; }

        /// <summary>Tom tat cho doi ky thuat (toi da vai dong; chi tiet day du xem tren trang doi soat).</summary>
        public required string Summary { get; init; }
    }
}
