using System;
using Crowd.BuildingBlocks.Messaging;

namespace Crowd.Contracts.Ledger
{
    // Ledger-svc (P1) PHAT hai event nay; project-svc NHAN. Khai truoc o day
    // de project-svc dung duoc ngay — hop dong nam giua hai ben, khong thuoc
    // rieng ben nao.

    /// <summary>
    /// SAGA BUOC 2 (docs 3.4): du tien, da giu ky quy.
    /// v2: them SubmissionRound — ky quy theo (du an, lan gui duyet). project-svc chi nhan khi dung lan dang cho ky quy;
    /// lan cu (nguoi thue da rut ve Nhap) thi bo qua, ledger tu hoan (kien truc 3.71).
    /// </summary>
    public sealed record EscrowReserved : IEventPayload
    {
        public static string EventType
        {
            get { return "escrow.reserved"; }
        }

        public static int Version
        {
            get { return 2; }
        }

        public required Guid ProjectId { get; init; }

        /// <summary>Lan gui duyet cua du an (1, 2, 3...) — chinh la ProjectPublishRequested.SubmissionRound da yeu cau.</summary>
        public required int SubmissionRound { get; init; }

        /// <summary>So tien da giu, so nguyen dong.</summary>
        public required long AmountVnd { get; init; }
    }

    /// <summary>
    /// SAGA BUOC 2 — nhanh that bai: khong du tien, du an ve Nhap.
    /// v2: them OwnerId — notification gui thong bao cho chu du an ma khong can ban sao chu du an.
    /// v3: them SubmissionRound — loi tu choi cua lan gui cu khong duoc keo lan gui moi ve Nhap.
    /// </summary>
    public sealed record EscrowRejected : IEventPayload
    {
        public static string EventType
        {
            get { return "escrow.rejected"; }
        }

        public static int Version
        {
            get { return 3; }
        }

        public required Guid ProjectId { get; init; }

        /// <summary>Lan gui duyet bi tu choi ky quy.</summary>
        public required int SubmissionRound { get; init; }

        public required Guid OwnerId { get; init; }

        /// <summary>Hien cho nguoi thue, vd "So du kha dung 2.000.000d, can 5.000.000d".</summary>
        public required string Reason { get; init; }
    }
}
