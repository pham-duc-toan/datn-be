using System;
using System.Collections.Generic;
using Crowd.BuildingBlocks.Messaging;
using Crowd.Labeling;

namespace Crowd.Contracts.Project
{
    /// <summary>
    /// SAGA BUOC 1 (docs 3.4): nguoi thue bam publish, project-svc xin ledger
    /// giu tien ky quy. Ledger tra loi bang escrow.reserved hoac escrow.rejected.
    /// v2: them SubmissionRound — du an bi tu choi / nguoi thue rut ve Nhap roi gui duyet lai thi ky quy lan moi.
    /// </summary>
    public sealed record ProjectPublishRequested : IEventPayload
    {
        public static string EventType
        {
            get { return "project.publish_requested"; }
        }

        public static int Version
        {
            get { return 2; }
        }

        /// <summary>Cung SubmissionRound tao thanh khoa idempotency cua ledger: moi (du an, lan gui) ky quy DUNG MOT lan.</summary>
        public required Guid ProjectId { get; init; }

        /// <summary>
        /// Lan gui duyet thu may cua du an (1, 2, 3...): moi lan publish tang 1. Ledger ky quy theo (du an, lan gui),
        /// ma giao dich escrow:{du an}:{lan}.
        /// </summary>
        public required int SubmissionRound { get; init; }

        /// <summary>Tai khoan nguoi thue bi tru tien.</summary>
        public required Guid OwnerId { get; init; }

        /// <summary>
        /// So tien can giu, so nguyen dong = so suat x (thuong + phi moi nguoi dat) + ngan sach cong
        /// link (neu bat). Du an lam trung tam: tien di theo CA DU AN, khong theo tung nhan.
        /// </summary>
        public required long EscrowAmountVnd { get; init; }

        /// <summary>
        /// Ten du an luc publish — admin-svc dat lam tieu de muc cho duyet (read model dung tu event). KHONG bat
        /// buoc. ledger KHONG chep ten nay nua (3.24): hoa don hoi ten qua gRPC LedgerData luc xuat.
        /// </summary>
        public string? ProjectName { get; init; }
    }

    /// <summary>
    /// Du an bat dau chay. Mang du cau hinh ma service khac can de lam viec MA KHONG PHAI goi
    /// HTTP nguoc lai project-svc (luat 1, muc 4 docs).
    ///
    /// v2 — DU AN LAM TRUNG TAM (docs 3.18): moi labeler lam HET cac cau cua du an trong MOT bai,
    /// nop ca bai; du an ket thuc (du suat / het han / ket thuc som) thi cham: ti le cau giong da so
    /// &gt;= PassThresholdPercent VA dung het cau vang → duoc RewardVnd. Khong con don gia moi nhan,
    /// redundancy, duyet tung nhan.
    /// </summary>
    public sealed record ProjectPublished : IEventPayload
    {
        public static string EventType
        {
            get { return "project.published"; }
        }

        public static int Version
        {
            get { return 2; }
        }

        public required Guid ProjectId { get; init; }

        public required Guid OwnerId { get; init; }

        /// <summary>Loai du lieu: image | text | audio | video | pair | list (Crowd.Labeling.Modalities).</summary>
        public required string Modality { get; init; }

        /// <summary>
        /// TAP NHAN o dang chuan (Crowd.Labeling.LabelSchema): loai du lieu + danh
        /// sach cong cu. quality-svc, gate-svc chep nguyen khoi nay — kiem nhan,
        /// cham cau vang, gop ket qua deu theo no, khong phai hoi lai project-svc.
        /// </summary>
        public required RawJson LabelSchema { get; init; }

        /// <summary>Tien thuong cho MOT labeler lam dat ca du an, so nguyen dong.</summary>
        public required long RewardVnd { get; init; }

        /// <summary>
        /// Phi nen tang tren MOI nguoi dat, da CHOT luc publish (VD-M-15). Ledger chia khi tra thuong:
        /// ky quy −(thuong + phi) → labeler +thuong, platform +phi.
        /// </summary>
        public required long PlatformFeeVnd { get; init; }

        /// <summary>So suat: toi da bay nhieu labeler lam bai (moi nguoi lam het cac cau).</summary>
        public required int Slots { get; init; }

        /// <summary>t — ti le % cau giong da so toi thieu de dat (admin dat khoang [x, y]).</summary>
        public required int PassThresholdPercent { get; init; }

        /// <summary>
        /// Lap suat trong (quality-svc): so bai dat it hon so suat thi suat con lai trao cho bai giong da so nhieu
        /// nhat (cung % thi nop som hon), dung het cau vang va giong da so &gt;= muc nay. KHONG bat buoc —
        /// null / ban tin cu = khong lap.
        /// </summary>
        public int? FillSlotsMinPercent { get; init; }

        /// <summary>So cau that cua de (khong tinh cau vang) luc publish.</summary>
        public required int QuestionCount { get; init; }

        /// <summary>Han chot: toi han thi project-svc dong thu bai (bai dang lam do dang khong duoc tinh).</summary>
        public required DateTimeOffset Deadline { get; init; }

        public required bool AllowProfessional { get; init; }

        public required bool AllowLinkGateway { get; init; }

        public required bool AllowCollaborative { get; init; }

        /// <summary>
        /// Cong vuot link (kenh phu, tinh tien theo LUOT khach gan, KHONG theo ca bai): gia moi nhan
        /// khach gan va phi nen tang moi nhan. null khi khong bat cong link.
        /// </summary>
        public long? GateUnitPriceVnd { get; init; }

        public long? GatePlatformFeeVnd { get; init; }

        /// <summary>Ngan sach rieng cua cong link (nam trong ky quy). null / 0 khi khong bat.</summary>
        public long? GateBudgetVnd { get; init; }

        /// <summary>true = chi thanh vien duoc moi moi thay du an (FP-05).</summary>
        public required bool IsPrivate { get; init; }

        /// <summary>null = khong gioi han. project-svc loc theo labeler_cache.</summary>
        public int? MinLevel { get; init; }

        /// <summary>Thang 0-100. null = khong gioi han.</summary>
        public int? MinReputation { get; init; }

        public required bool RequireEntranceTest { get; init; }

        public required int SampleCount { get; init; }

        /// <summary>
        /// Noi dung nhay cam (muc 2.9): frontend lam mo mac dinh. KHONG bat buoc — ban tin khong co =
        /// khong nhay cam.
        /// </summary>
        public bool? SensitiveContent { get; init; }
    }

    public sealed record ProjectPaused : IEventPayload
    {
        public static string EventType
        {
            get { return "project.paused"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        public required Guid ProjectId { get; init; }
    }

    public sealed record ProjectResumed : IEventPayload
    {
        public static string EventType
        {
            get { return "project.resumed"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        public required Guid ProjectId { get; init; }
    }

    /// <summary>
    /// Du an bi huy — CHI khi chua co bai nao duoc nop (con bai nop thi phai "ket thuc som" de cham,
    /// khong ai lam khong cong). Bai dang lam bi huy cung transaction; ledger hoan toan bo ky quy.
    /// </summary>
    public sealed record ProjectCancelled : IEventPayload
    {
        public static string EventType
        {
            get { return "project.cancelled"; }
        }

        public static int Version
        {
            get { return 2; }
        }

        public required Guid ProjectId { get; init; }

        public required Guid OwnerId { get; init; }

        /// <summary>
        /// true = da tung ky quy (can hoan tien). false = huy luc con Nhap,
        /// ledger khong phai lam gi.
        /// </summary>
        public required bool WasEscrowed { get; init; }

        public string? Reason { get; init; }
    }

    /// <summary>
    /// Du an tu Cho ky quy / Cho duyet VE NHAP de nguoi thue sua roi gui duyet lai — KHONG phai dong han nen khong dung
    /// project.cancelled (reco, gate, tim kiem, thong bao hieu cancelled la "dong han"). Ledger tra ky quy cua DUNG lan
    /// gui ve vi kha dung (idempotent, dung o moi thu tu toi — kien truc 3.71). Ba nguyen nhan (<see cref="By"/>):
    /// admin tu choi, nguoi thue tu rut, qua han cho duyet.
    /// </summary>
    public sealed record ProjectReturnedToDraft : IEventPayload
    {
        /// <summary>Admin tu choi duyet — notification bao nguoi thue kem ly do.</summary>
        public const string ByAdminRejected = "admin_rejected";

        /// <summary>Nguoi thue bam "Huy gui duyet" — chinh ho vua bam, khong bao.</summary>
        public const string ByOwnerWithdrew = "owner_withdrew";

        /// <summary>Qua han cho duyet (project.approval_timeout), worker tu dua ve — notification bao nguoi thue.</summary>
        public const string ByApprovalExpired = "approval_expired";

        public static string EventType
        {
            get { return "project.returned_to_draft"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        public required Guid ProjectId { get; init; }

        /// <summary>Chu du an: ledger can de tra tien (khi chua kip co dong ky quy) va notification can de bao.</summary>
        public required Guid OwnerId { get; init; }

        /// <summary>Lan gui duyet bi rut ve (ProjectPublishRequested.SubmissionRound).</summary>
        public required int SubmissionRound { get; init; }

        /// <summary>admin_rejected | owner_withdrew | approval_expired.</summary>
        public required string By { get; init; }

        /// <summary>Ly do hien cho nguoi thue (admin_rejected: ly do admin ghi; approval_expired: cau mac dinh). owner_withdrew: null.</summary>
        public string? Reason { get; init; }
    }

    /// <summary>
    /// Du an ket thuc: da cham xong thi chot NGAY (project-svc nhan project.graded → ghi ket qua + chot
    /// dot thu bai trong cung buoc; khong con khieu nai). Ledger hoan phan ky quy con lai SAU KHI da tra du
    /// PassedAttemptCount nguoi: project.graded (toi ledger tu quality-svc) va event nay di cac queue khac
    /// nhau, tien thuong co the toi SAU (bai hoc NC-B-01, TLA+).
    /// </summary>
    public sealed record ProjectCompleted : IEventPayload
    {
        public static string EventType
        {
            get { return "project.completed"; }
        }

        public static int Version
        {
            get { return 2; }
        }

        public required Guid ProjectId { get; init; }

        public required Guid OwnerId { get; init; }

        /// <summary>So bai DUOC THUONG cuoi cung (toi da so suat) — so nguoi ledger phai tra truoc khi hoan. Ten giu nguyen tu ban cu (khi moi bai dat deu duoc thuong).</summary>
        public required int PassedAttemptCount { get; init; }
    }

    /// <summary>
    /// project-svc DA GHI ket qua cham (project.graded cua quality-svc) vao bai lam — so cau duoc chap nhan doc
    /// qua gRPC LabelerStatsData tu luc nay moi tinh ca du an nay. identity xep cac labeler co bai dat vao hang cho
    /// tinh lai cap / huy hieu (kien truc 3.24). Phat MOT lan trong cung transaction voi luc ghi ket qua.
    /// </summary>
    public sealed record ProjectGradingApplied : IEventPayload
    {
        public static string EventType
        {
            get { return "project.grading_applied"; }
        }

        public static int Version
        {
            get { return 1; }
        }

        public required Guid ProjectId { get; init; }

        /// <summary>Labeler co bai DAT trong du an (so cau duoc chap nhan cua ho vua tang).</summary>
        public required IReadOnlyList<Guid> ApprovedLabelerIds { get; init; }
    }
}
