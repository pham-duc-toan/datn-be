using System;
using System.Collections.Generic;
using Crowd.Labeling;
using Crowd.Project.Domain.Projects;

namespace Crowd.Project.Api.Dtos
{
    // Request: moi truong nullable vi client gui gi len cung duoc. Kiem tra that
    // su nam o DOMAIN (LabelingProject, LabelSchema...) — mot cho duy nhat.
    // Enum nhan/tra dang chuoi camelCase ("running").

    public sealed class CreateProjectRequest
    {
        public string? Name { get; init; }

        public string? Description { get; init; }

        /// <summary>Loai du lieu: image | text | audio | video | pair. Khong doi duoc sau khi tao.</summary>
        public string? Modality { get; init; }

        public ProjectVisibility? Visibility { get; init; }
    }

    /// <summary>
    /// PATCH /projects/{id} — sua cau hinh THEO NHOM. Chi gui nhom muon doi; nhom nao co mat thi gui DU truong
    /// cua nhom do (vd pricing gui ca thuong, so suat, nguong, han chot) vi domain kiem cac truong trong nhom cung
    /// nhau. Nhom vang mat (hoac null) = giu nguyen.
    /// </summary>
    public sealed class PatchProjectRequest
    {
        /// <summary>Ten, mo ta, che do hien thi.</summary>
        public UpdateProjectInfoRequest? Info { get; init; }

        /// <summary>
        /// Tap nhan {"tools":[{..., "question": "..."}], "segmentSeconds"?: ...}; "modality" co the bo (lay theo du an).
        /// Moi cong cu co "question" — cau hoi labeler thay tren cong cu, bat buoc truoc khi publish (3.35).
        /// </summary>
        public System.Text.Json.JsonElement? LabelSchema { get; init; }

        public PricingRequest? Pricing { get; init; }

        public ChannelsRequest? Channels { get; init; }

        public EligibilityRequest? Eligibility { get; init; }

        /// <summary>Canh bao noi dung, NDA, yeu cau xac minh danh tinh.</summary>
        public ProtectionRequest? Protection { get; init; }

        /// <summary>The linh vuc / ngon ngu (goi y du an).</summary>
        public TagsRequest? Tags { get; init; }

        /// <summary>Dong y xoa file goc sau khi dong.</summary>
        public RetentionRequest? Retention { get; init; }
    }

    public sealed class UpdateProjectInfoRequest
    {
        public string? Name { get; init; }

        public string? Description { get; init; }

        public ProjectVisibility? Visibility { get; init; }
    }

    /// <summary>Tien theo CA DU AN (docs 3.18) — ky quy tinh tu dong, khong nhap ngan sach.</summary>
    public sealed class PricingRequest
    {
        /// <summary>Thuong cho MOT nguoi lam dat ca du an.</summary>
        public long RewardVnd { get; init; }

        /// <summary>So suat (so nguoi lam bai), trong [project.min_slots, project.max_slots].</summary>
        public int Slots { get; init; }

        // KHONG con passThresholdPercent / fillSlotsMinPercent (kien truc 3.70): nguong dat va lap suat trong la setting chung
        // cua admin, chot vao du an luc dang du an. Client cu van gui hai truong nay thi bi bo qua (khong loi).

        public DateTimeOffset? Deadline { get; init; }
    }

    public sealed class ChannelsRequest
    {
        public bool AllowProfessional { get; init; }

        public bool AllowLinkGateway { get; init; }

        public bool AllowCollaborative { get; init; }

        /// <summary>Cong link: ngan sach rieng (nam trong ky quy).</summary>
        public long? GateBudgetVnd { get; init; }
    }

    public sealed class EligibilityRequest
    {
        public int? MinLevel { get; init; }

        public int? MinReputation { get; init; }

        public bool RequireEntranceTest { get; init; }

        public int EntranceQuestionCount { get; init; }

        public int EntrancePassPercent { get; init; }
    }

    public sealed class ReasonRequest
    {
        public string? Reason { get; init; }
    }

    // ---- Response ----

    /// <summary>
    /// Chi tiet du an. Cac truong danh dau "chi chu du an" la null khi nguoi
    /// xem la labeler — ngan sach va ly do bi tu choi la thong tin noi bo cua
    /// nguoi thue.
    /// </summary>
    public sealed class ProjectResponse
    {
        public required Guid Id { get; init; }

        public required string Name { get; init; }

        public required string Description { get; init; }

        public required string Modality { get; init; }

        public required ProjectStatus Status { get; init; }

        public required ProjectVisibility Visibility { get; init; }

        /// <summary>Tap nhan dang chuan (Crowd.Labeling): {"modality":..., "tools":[...]}. null = chua dat.</summary>
        public RawJson? LabelSchema { get; init; }

        /// <summary>Thuong cho MOT nguoi lam dat ca du an (moi labeler lam het cac cau trong mot bai).</summary>
        public required long RewardVnd { get; init; }

        /// <summary>So suat (so nguoi lam bai).</summary>
        public required int Slots { get; init; }

        /// <summary>
        /// t — % cau giong da so toi thieu de dat (kem: khong sai cau vang nao). Chi doc: setting chung, da chot luc dang du an
        /// (du an con Nhap: theo setting luc nay).
        /// </summary>
        public required int PassThresholdPercent { get; init; }

        /// <summary>Lap suat trong: muc giong da so toi thieu; null = khong lap. Chi doc, chot nhu PassThresholdPercent.</summary>
        public int? FillSlotsMinPercent { get; init; }

        /// <summary>So cau that cua de (chot luc publish; nhap thi la so mau hien co tru cau vang).</summary>
        public required int QuestionCount { get; init; }

        /// <summary>Cac loai cong cu gan nhan cua de (classification, bbox, ...) — "dang gan nhan".</summary>
        public required IReadOnlyList<string> ToolKinds { get; init; }

        public required long GateUnitPriceVnd { get; init; }

        public required long GateBudgetVnd { get; init; }

        /// <summary>Nguoi thue da bam "Ket thuc som" (dang cho dong thu bai).</summary>
        public DateTimeOffset? FinishRequestedAt { get; init; }

        public DateTimeOffset? GradingStartedAt { get; init; }

        public DateTimeOffset? ClosedAt { get; init; }

        public DateTimeOffset? Deadline { get; init; }

        public required bool AllowProfessional { get; init; }

        public required bool AllowLinkGateway { get; init; }

        public required bool AllowCollaborative { get; init; }

        public int? MinLevel { get; init; }

        public int? MinReputation { get; init; }

        public required bool RequireEntranceTest { get; init; }

        public required int EntranceQuestionCount { get; init; }

        public required int EntrancePassPercent { get; init; }

        public DateTimeOffset? PublishedAt { get; init; }

        /// <summary>Noi dung nhay cam (muc 2.9): frontend lam mo mac dinh, labeler phai dong y canh bao.</summary>
        public bool SensitiveContent { get; init; }

        public string? ContentWarning { get; init; }

        /// <summary>Phai ky NDA truoc khi vao (FP-01); van ban day du o GET /projects/{id}/terms.</summary>
        public bool NdaRequired { get; init; }

        public int NdaVersion { get; init; }

        /// <summary>Chi labeler da xac minh danh tinh (FP-05).</summary>
        public bool RequireVerifiedIdentity { get; init; }

        /// <summary>Phai tu dong y dieu khoan (POST /projects/{id}/consent) truoc khi vao.</summary>
        public bool ConsentRequired { get; init; }

        /// <summary>Ma ly do du an KHONG duoc hien mau xem truoc (NDA / nhay cam / rieng tu); null = duoc.</summary>
        public string? PreviewBlockedReason { get; init; }

        public IReadOnlyList<string> Domains { get; init; } = new List<string>();

        public IReadOnlyList<string> Languages { get; init; } = new List<string>();

        /// <summary>Chu du an: da dong y xoa file goc sau khi dong (muc 3.14).</summary>
        public bool DeleteFilesAfterClose { get; init; }

        public DateTimeOffset? FilesPurgedAt { get; init; }

        /// <summary>
        /// Chi admin: luc nguoi thue da "xoa" du an da ket thuc (an voi chu du an, du lieu giu nguyen — kien truc 3.36).
        /// null = chua xoa (hoac nguoi xem khong phai admin).
        /// </summary>
        public DateTimeOffset? HiddenByOwnerAt { get; init; }

        /// <summary>true = nguoi xem la chu du an.</summary>
        public required bool IsOwner { get; init; }

        // ---- Chi chu du an / admin ----

        public Guid? OwnerId { get; init; }

        /// <summary>Tien ky quy (= so suat x (thuong + phi) + ngan sach cong link). Chi chu du an.</summary>
        public long? EscrowVnd { get; init; }

        public int? PlatformFeePercent { get; init; }

        /// <summary>
        /// Ly do cua lan chuyen trang thai gan nhat. Du an dang o Nhap sau khi bi rut ve: ly do admin tu choi
        /// (returnedBy = admin_rejected) — giao dien hien to o dau trang "Admin từ chối: …, sửa rồi gửi duyệt lại".
        /// Xoa khi publish lai.
        /// </summary>
        public string? StatusReason { get; init; }

        /// <summary>
        /// Chi khi du an dang o Nhap vi bi rut ve: admin_rejected | owner_withdrew | approval_expired | escrow_rejected.
        /// null = Nhap binh thuong. Xoa khi publish lai.
        /// </summary>
        public string? ReturnedBy { get; init; }

        /// <summary>Lan gui duyet (1, 2, 3...); 0 = chua tung publish. Chi chu du an.</summary>
        public int? SubmissionRound { get; init; }

        public DateTimeOffset? CreatedAt { get; init; }

        public DateTimeOffset? UpdatedAt { get; init; }

        /// <summary>
        /// Chu du an duoc lam gi luc nay — chi GET /projects/{id} cua chu du an tra; phan hoi khac (sau khi sua, publish...)
        /// la null, giao dien doc lai chi tiet. Tinh bang chinh cac ham dang chan lenh (LabelingProject.Chan...).
        /// </summary>
        public ProjectCanResponse? Can { get; init; }
    }

    /// <summary>Mot thao tac: duoc lam khong; khong duoc thi kem ma + cau giai thich cho nguoi dung.</summary>
    public sealed class ThaoTacResponse
    {
        public required bool Allowed { get; init; }

        public string? Code { get; init; }

        public string? Reason { get; init; }
    }

    public sealed class ProjectCanResponse
    {
        public required ThaoTacResponse EditInfo { get; init; }

        public required ThaoTacResponse EditSchema { get; init; }

        public required ThaoTacResponse EditPricing { get; init; }

        public required ThaoTacResponse EditChannels { get; init; }

        public required ThaoTacResponse EditEligibility { get; init; }

        public required ThaoTacResponse EditProtection { get; init; }

        public required ThaoTacResponse Upload { get; init; }

        public required ThaoTacResponse EditGold { get; init; }

        public required ThaoTacResponse Publish { get; init; }

        /// <summary>Nut "Huỷ gửi duyệt": mở khi Chờ ký quỹ / Chờ duyệt (về Nháp + hoàn ký quỹ). Khác Cancel ("Huỷ dự án", đóng hẳn).</summary>
        public required ThaoTacResponse WithdrawSubmission { get; init; }

        public required ThaoTacResponse EditTags { get; init; }

        public required ThaoTacResponse EditRetention { get; init; }

        public required ThaoTacResponse Pause { get; init; }

        public required ThaoTacResponse Resume { get; init; }

        public required ThaoTacResponse FinishEarly { get; init; }

        public required ThaoTacResponse Cancel { get; init; }

        public required ThaoTacResponse Delete { get; init; }

        public required ThaoTacResponse AddMembers { get; init; }

        /// <summary>Nut "Chan" nguoi lam: tat khi du an Dang cham (kien truc 3.68, ma dang_cham_khong_chan_duoc).</summary>
        public required ThaoTacResponse BlockMember { get; init; }
    }

    public sealed class ProjectListItem
    {
        public required Guid Id { get; init; }

        public required string Name { get; init; }

        public required string Modality { get; init; }

        public required ProjectStatus Status { get; init; }

        public required ProjectVisibility Visibility { get; init; }

        /// <summary>Thuong cho MOT nguoi lam dat ca du an.</summary>
        public required long RewardVnd { get; init; }

        public required int Slots { get; init; }

        public required int PassThresholdPercent { get; init; }

        public required int QuestionCount { get; init; }

        public required IReadOnlyList<string> ToolKinds { get; init; }

        public DateTimeOffset? Deadline { get; init; }

        public required bool RequireEntranceTest { get; init; }

        public required bool IsOwner { get; init; }

        public bool SensitiveContent { get; init; }

        public bool ConsentRequired { get; init; }

        public bool RequireVerifiedIdentity { get; init; }

        public IReadOnlyList<string> Domains { get; init; } = new List<string>();

        public IReadOnlyList<string> Languages { get; init; } = new List<string>();
    }

    public sealed class PagedResponse<T>
    {
        public required IReadOnlyList<T> Items { get; init; }

        public required int Page { get; init; }

        public required int PageSize { get; init; }

        public required int Total { get; init; }
    }

    /// <summary>Checklist truoc khi publish + gioi han hien hanh de frontend dung form.</summary>
    public sealed class ReadinessResponse
    {
        public required bool Ready { get; init; }

        /// <summary>Ma nhung muc con thieu (chan publish), vd "chua_co_cau_hoi".</summary>
        public required IReadOnlyList<string> Missing { get; init; }

        /// <summary>Ten khoa cac cong cu chua co cau hoi (di kem "chua_co_cau_hoi"); rong = du.</summary>
        public required IReadOnlyList<string> ToolsMissingQuestion { get; init; }

        /// <summary>Canh bao KHONG chan publish, vd "cham_cau_tra_loi_mo_lau".</summary>
        public required IReadOnlyList<string> Warnings { get; init; }

        public required int SampleCount { get; init; }

        /// <summary>So cau that (mau khong phai cau vang) — moi labeler lam het chung nay.</summary>
        public required int QuestionCount { get; init; }

        /// <summary>So cau vang kiem tra tron vao moi bai.</summary>
        public required int QualityGoldCount { get; init; }

        public required int EntranceGoldCount { get; init; }

        /// <summary>Phi nen tang se chot neu publish luc nay.</summary>
        public required int PlatformFeePercent { get; init; }

        /// <summary>Phi tren MOI nguoi dat.</summary>
        public required long PlatformFeePerPassVnd { get; init; }

        /// <summary>Don gia moi nhan khach vang lai (cong link) do ADMIN dat — nguoi thue chi duoc thong bao.</summary>
        public required long GateUnitPriceVnd { get; init; }

        /// <summary>
        /// So cau khach vang lai phai giai MOI luot vuot link = cau vang (gate.gold_per_session) + cau that
        /// (gate.real_per_session) — doc thang tu setting, admin doi thi frontend thay ngay.
        /// </summary>
        public required int GateQuestionsPerSession { get; init; }

        /// <summary>Tien ky quy = so suat x (thuong + phi) + ngan sach cong link.</summary>
        public required long EstimatedCostVnd { get; init; }

        public required ProjectLimits Limits { get; init; }
    }

    /// <summary>Gioi han admin dat (setting) — frontend gioi han o nhap lieu.</summary>
    public sealed class ProjectLimits
    {
        public required int MinSlots { get; init; }

        public required int MaxSlots { get; init; }

        /// <summary>Han chot toi da (ngay) tinh tu hom nay — project.max_duration_days; 0 = khong gioi han.</summary>
        public required int MaxDurationDays { get; init; }

        public required int MaxQuestions { get; init; }

        public required long MinRewardVnd { get; init; }

        // KHONG con passThresholdMin / passThresholdMax / matchThresholds (kien truc 3.70): nguoi thue khong chon nguong dat
        // va khong thay / chinh nguong khop — cach cham la setting chung cua admin.
    }

}
