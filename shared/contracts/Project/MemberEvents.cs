using System;
using Crowd.BuildingBlocks.Messaging;

namespace Crowd.Contracts.Project
{
    // Ba event nhan ban bang project_members sang task_db / annotation_db /
    // media_db (docs muc 3.8). Ban sao do la nen cua phan quyen chieu ngang
    // o moi service thuc thi (VD-S-14).

    public sealed record MemberAdded : IEventPayload
    {
        public static string EventType
        {
            get { return "member.added"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        public required Guid ProjectId { get; init; }

        public required Guid UserId { get; init; }

        public required ProjectMemberRole Role { get; init; }

        /// <summary>
        /// Duong vao (them sau, khong bat buoc — ban cu khong co): owner_invite (chu du an moi
        /// truc tiep), invite_code, join, entrance_test, join_request. notification-svc chi bao
        /// cho nguoi duoc moi khi la owner_invite; cac service nhan ban bo qua truong nay.
        /// </summary>
        public string? Via { get; init; }

        /// <summary>Ten du an luc vao — de thong bao co ten (khong bat buoc).</summary>
        public string? ProjectName { get; init; }
    }

    /// <summary>Gia tri cua MemberAdded.Via.</summary>
    public static class MemberJoinVia
    {
        public const string OwnerInvite = "owner_invite";
        public const string InviteCode = "invite_code";
        public const string Join = "join";
        public const string EntranceTest = "entrance_test";
        public const string JoinRequest = "join_request";

        /// <summary>Nguoi duoc moi chap nhan loi moi cho (sau khi dang ky / dong y dieu khoan).</summary>
        public const string Invitation = "invitation";
    }

    /// <summary>Labeler gui don xin tham gia du an che do duyet → bao chu du an.</summary>
    public sealed record JoinRequestSubmitted : IEventPayload
    {
        public static string EventType
        {
            get { return "join_request.submitted"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        public required Guid RequestId { get; init; }

        public required Guid ProjectId { get; init; }

        public required string ProjectName { get; init; }

        public required Guid OwnerId { get; init; }

        public required Guid UserId { get; init; }

        /// <summary>Don sinh tu bai test dau vao: diem dat.</summary>
        public int? ScorePercent { get; init; }
    }

    /// <summary>Chu du an duyet / tu choi don → bao labeler. Duyet thi member.added di kem.</summary>
    public sealed record JoinRequestDecided : IEventPayload
    {
        public static string EventType
        {
            get { return "join_request.decided"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        public required Guid RequestId { get; init; }

        public required Guid ProjectId { get; init; }

        public required string ProjectName { get; init; }

        public required Guid UserId { get; init; }

        public required bool Approved { get; init; }

        public string? Reason { get; init; }
    }

    /// <summary>
    /// Thanh vien bi chan khoi MOT du an. Nguoi nghe: reco-svc (loai du an khoi goi y), notification-svc (bao nguoi bi chan,
    /// chi khi Via = project). Chan kieu "chan trong du an" huy ca bai da nop (kien truc 3.68).
    /// </summary>
    public sealed record MemberBlocked : IEventPayload
    {
        public static string EventType
        {
            get { return "member.blocked"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        public required Guid ProjectId { get; init; }

        public required Guid UserId { get; init; }

        /// <summary>Gia tri MemberBlockedVia: chu du an chan rieng trong du an, hay chan lan theo danh sach chan cua nguoi thue.</summary>
        public string? Via { get; init; }

        /// <summary>Ten du an luc chan — de thong bao co ten (khong bat buoc).</summary>
        public string? ProjectName { get; init; }

        /// <summary>So bai DA NOP vua bi huy do lan chan nay (0 = khong co; null = ban cu / duong chan khong dem).</summary>
        public int? VoidedSubmittedCount { get; init; }
    }

    /// <summary>Gia tri cua MemberBlocked.Via.</summary>
    public static class MemberBlockedVia
    {
        /// <summary>Chu du an bam "Chan" nguoi lam trong mot du an.</summary>
        public const string Project = "project";

        /// <summary>Nguoi thue dua labeler vao danh sach chan → chan o moi du an dang tham gia.</summary>
        public const string OwnerList = "owner_list";
    }

    /// <summary>Bo chan: thanh vien hoat dong tro lai.</summary>
    public sealed record MemberUnblocked : IEventPayload
    {
        public static string EventType
        {
            get { return "member.unblocked"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        public required Guid ProjectId { get; init; }

        public required Guid UserId { get; init; }
    }

    /// <summary>
    /// Nguoi thue CHAN / BO CHAN mot labeler o cap nguoi thue (danh sach chan, ap cho moi du an cua ho — ke ca du an
    /// labeler chua tham gia nen khong co member.blocked). Nguoi nghe: reco-svc (loai du an cua nguoi thue khoi goi y
    /// cho labeler do — kien truc 3.39) va notification-svc (MOT thong bao gop cho nguoi bi chan, kien truc 3.74 — chi khi
    /// Blocked = true va ProjectCount &gt; 0). Phat o cuoi lenh chan, kem so du an / bai da nop bi huy lan chan do.
    /// </summary>
    public sealed record OwnerBlocklistChanged : IEventPayload
    {
        public static string EventType
        {
            get { return "owner_blocklist.changed"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        public required Guid OwnerId { get; init; }

        public required Guid LabelerId { get; init; }

        /// <summary>true = vua chan; false = vua bo chan.</summary>
        public required bool Blocked { get; init; }

        /// <summary>So du an cua nguoi thue vua chan labeler nay lan chan do (0 = chua tham gia du an nao; null = bo chan / ban cu).</summary>
        public int? ProjectCount { get; init; }

        /// <summary>So bai DA NOP vua bi huy o cac du an chua ket thuc lan chan do (null = bo chan / ban cu).</summary>
        public int? VoidedSubmittedCount { get; init; }
    }

    public sealed record MemberRemoved : IEventPayload
    {
        public static string EventType
        {
            get { return "member.removed"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        public required Guid ProjectId { get; init; }

        public required Guid UserId { get; init; }
    }

    /// <summary>
    /// Chu du an moi nguoi nhung CHUA them thang duoc (email chua co tai khoan, hoac du an can nguoi do tu
    /// dong y canh bao / ky NDA). Nguoi nghe: notification — gui email moi (kem link dang ky neu chua co tai
    /// khoan) va thong bao trong ung dung neu da co.
    /// </summary>
    public sealed record ProjectInvitationCreated : IEventPayload
    {
        public static string EventType
        {
            get { return "project.invitation_created"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        public required Guid InvitationId { get; init; }

        public required Guid ProjectId { get; init; }

        public required string ProjectName { get; init; }

        /// <summary>Dia chi nhan thu moi (da chuan hoa).</summary>
        public required string Email { get; init; }

        /// <summary>null = email chua co tai khoan.</summary>
        public Guid? UserId { get; init; }

        /// <summary>Phai tu dong y canh bao noi dung / ky NDA truoc khi chap nhan.</summary>
        public required bool RequiresConsent { get; init; }

        public required DateTimeOffset ExpiresAt { get; init; }
    }
}
