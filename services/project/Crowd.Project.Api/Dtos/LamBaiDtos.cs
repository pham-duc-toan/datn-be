using System;
using System.Collections.Generic;
using System.Text.Json;
using Crowd.Labeling;

namespace Crowd.Project.Api.Dtos
{
    // =====================================================================
    // BAI LAM (docs 3.18) — labeler lam HET cac cau cua du an, nop CA BAI.
    // =====================================================================

    /// <summary>Mot cau hoi trong bai — du de frontend dung workspace gan nhan.</summary>
    public sealed class AttemptQuestion
    {
        /// <summary>So thu tu trong bai, tu 1 (thu tu rieng cua bai nay).</summary>
        public required int Index { get; init; }

        public required Guid SampleId { get; init; }

        /// <summary>image | text | audio | video | pair | list — frontend mo workspace tuong ung.</summary>
        public required string Modality { get; init; }

        /// <summary>
        /// Link xem file qua media-svc, song ngan: MOT kieu duy nhat — file goc qua proxy co Range (C23: khong con HLS,
        /// khong con chu / dau chim tu server). Video cat doan: frontend phat dung doan [segmentStart, segmentEnd] trong
        /// metadata. null voi text / pair / list.
        /// </summary>
        public string? FileUrl { get; init; }

        public RawJson? Content { get; init; }

        /// <summary>Ngu canh / cau hoi rieng cua mau (tuy chon), hien o dau cau; cau hoi cua tung cong cu nam trong labelSchema.tools[].question.</summary>
        public string? Question { get; init; }

        public required RawJson Metadata { get; init; }

        /// <summary>
        /// Cau tra loi DA NOP (chi co khi bai da nop) — bai dang lam luon null: nhap nam o localStorage cua frontend.
        /// </summary>
        public RawJson? Answer { get; init; }

        public DateTimeOffset? AnsweredAt { get; init; }

        /// <summary>
        /// Chi voi CAU VANG va chi khi bai DA CHAM: true = dung, false = sai (bo trong cung la sai). Khong kem dap an
        /// vang. null = cau that, hoac bai chua cham (kien truc 3.45).
        /// </summary>
        public bool? GoldCorrect { get; init; }
    }

    /// <summary>GET /tasks/admin/attempts/{id} — admin xem mot bai bat ky (ho so gian lan).</summary>
    public sealed class AdminAttemptResponse
    {
        public required string ProjectName { get; init; }

        public required AttemptSummary Summary { get; init; }

        public required AttemptResponse Attempt { get; init; }
    }

    /// <summary>Bai lam day du (bat dau / mo lai) — cau vang tron lan, frontend KHONG phan biet duoc.</summary>
    public sealed class AttemptResponse
    {
        public required Guid AttemptId { get; init; }

        public required Guid ProjectId { get; init; }

        /// <summary>inProgress | submitted | expired | cancelled</summary>
        public required string State { get; init; }

        public required DateTimeOffset StartedAt { get; init; }

        public required DateTimeOffset ExpiresAt { get; init; }

        public DateTimeOffset? SubmittedAt { get; init; }

        public required RawJson LabelSchema { get; init; }

        public required int SchemaVersion { get; init; }

        /// <summary>Thuong neu bai DAT (khi du an ket thuc).</summary>
        public required long RewardVnd { get; init; }

        public required int PassThresholdPercent { get; init; }

        public bool SensitiveContent { get; init; }

        public required int QuestionCount { get; init; }

        public required int AnsweredCount { get; init; }

        public required IReadOnlyList<AttemptQuestion> Questions { get; init; }
    }

    /// <summary>PUT /tasks/attempts/{id}/answers/{sampleId} — {"data": {...}} (nhap, chua kiem luat) hoac {"data": null} (xoa).</summary>
    /// <summary>Mot cau tra loi trong bai nop.</summary>
    public sealed class SubmittedAnswer
    {
        public required Guid SampleId { get; init; }

        /// <summary>Object JSON theo ten cong cu, vd {"label":{"labelIds":["do"]}}. null = bo trong cau nay.</summary>
        public JsonElement? Data { get; init; }
    }

    /// <summary>POST /tasks/attempts/{id}/submit — ca bai trong mot lan (nhap nam o localStorage cua frontend).</summary>
    public sealed class SubmitAttemptRequest
    {
        public List<SubmittedAnswer>? Answers { get; init; }
    }

    /// <summary>Mot cau sai dinh dang khi nop (frontend nhay toi cau do).</summary>
    public sealed class InvalidAnswer
    {
        public required int Index { get; init; }

        public required Guid SampleId { get; init; }

        public required string Code { get; init; }

        public required string Message { get; init; }
    }

    public sealed class SubmitAttemptResponse
    {
        public required Guid AttemptId { get; init; }

        public required DateTimeOffset SubmittedAt { get; init; }

        public required int QuestionCount { get; init; }

        public required int AnsweredCount { get; init; }

        /// <summary>Luon false tu 3.38 (khong con "du suat thi dong thu bai"); giu truong cho client cu.</summary>
        public required bool CollectionFinished { get; init; }
    }

    /// <summary>Tom tat mot bai (danh sach "bai cua toi", bai cua du an).</summary>
    public sealed class AttemptSummary
    {
        public required Guid AttemptId { get; init; }

        public required Guid ProjectId { get; init; }

        /// <summary>
        /// Ten du an. null khi du an da CHAN nguoi xem (hoac khong con ton tai) — dong bai van giu, giao dien hien chu nghieng
        /// "Du an nay khong con ton tai" (C25). Chu du an xem bai cua du an minh luon co ten.
        /// </summary>
        public string? ProjectName { get; init; }

        /// <summary>false = khong co link vao du an / xem lai bai (du an da chan nguoi xem hoac khong con).</summary>
        public required bool ProjectAvailable { get; init; }

        public required Guid LabelerId { get; init; }

        /// <summary>inProgress | submitted | expired | cancelled | voidedByOwner (bi chu du an chan, khong duoc tinh).</summary>
        public required string State { get; init; }

        public required DateTimeOffset StartedAt { get; init; }

        public required DateTimeOffset ExpiresAt { get; init; }

        public DateTimeOffset? SubmittedAt { get; init; }

        public DateTimeOffset? EndedAt { get; init; }

        public required int QuestionCount { get; init; }

        public required int AnsweredCount { get; init; }

        public required long RewardVnd { get; init; }

        public required int PassThresholdPercent { get; init; }

        // ---- Sau khi cham ----

        public int? ComparableCount { get; init; }

        public int? MatchedCount { get; init; }

        public int? AgreementPercent { get; init; }

        /// <summary>Chi hien sau khi cham (truoc do labeler khong biet cau nao la vang).</summary>
        public int? GoldTotal { get; init; }

        public int? GoldCorrect { get; init; }

        public bool? Passed { get; init; }

        /// <summary>Ket qua cuoi — bang Passed (khong con khieu nai); giu truong cho client cu.</summary>
        public bool? FinalPassed { get; init; }

        /// <summary>Duoc tra thuong (trong n suat — n bai dat giong da so nhat). Dat ma false = ngoai suat thuong. null = chua cham.</summary>
        public bool? Rewarded { get; init; }

        public DateTimeOffset? GradedAt { get; init; }
    }

    /// <summary>
    /// Suat thuong va giai doan thu bai cua du an — ai xem du an duoc deu thay. KHONG co so nguoi dang lam / da nop
    /// (kien truc 3.38: labeler chi can biet so suat thuong va han chot; chu du an xem so lieu o API tien do).
    /// </summary>
    public sealed class SlotsResponse
    {
        public required Guid ProjectId { get; init; }

        /// <summary>So suat THUONG: so bai dat giong da so nhat duoc thuong.</summary>
        public required int Slots { get; init; }

        public required int QuestionCount { get; init; }

        public required long RewardVnd { get; init; }

        public required int PassThresholdPercent { get; init; }

        public DateTimeOffset? Deadline { get; init; }

        /// <summary>open | finished | settled</summary>
        public required string Phase { get; init; }

        public DateTimeOffset? CollectionFinishedAt { get; init; }

        public DateTimeOffset? GradedAt { get; init; }

        /// <summary>Bai cua chinh nguoi goi (null = chua lam / khong phai labeler).</summary>
        public AttemptSummary? Mine { get; init; }
    }

    /// <summary>Tien do du an cho chu du an (FB-20).</summary>
    public sealed class ProgressResponse
    {
        public required Guid ProjectId { get; init; }

        /// <summary>So suat THUONG.</summary>
        public required int Slots { get; init; }

        public required int QuestionCount { get; init; }

        public required int InProgress { get; init; }

        public required int Submitted { get; init; }

        public required int Expired { get; init; }

        public required int Cancelled { get; init; }

        /// <summary>So bai bi huy do chu du an chan nguoi lam (dang lam + da nop) — khong tinh vao Submitted.</summary>
        public int VoidedByOwner { get; init; }

        /// <summary>open | finished | settled</summary>
        public required string Phase { get; init; }

        public string? FinishReason { get; init; }

        public DateTimeOffset? Deadline { get; init; }

        public DateTimeOffset? CollectionFinishedAt { get; init; }

        public DateTimeOffset? GradedAt { get; init; }

        public DateTimeOffset? SettledAt { get; init; }

        public int? PassedCount { get; init; }

        /// <summary>Luc du kien dong thu bai: da dong → luc dong; dang mo → han chot (khong con "du suat" — 3.38).</summary>
        public DateTimeOffset? EstimatedCompletionAt { get; init; }

        /// <summary>Ban chup tien do cuoi cua du an da dong va da don du lieu van hanh.</summary>
        public DateTimeOffset? FrozenAt { get; init; }
    }

    // =====================================================================
    // BAO LOI CAU HOI (FL-07)
    // =====================================================================

    /// <summary>POST /tasks/attempts/{id}/reports {"sampleId","reason","note"}.</summary>
    public sealed class ReportSampleRequest
    {
        public Guid? SampleId { get; init; }

        public string? Reason { get; init; }

        public string? Note { get; init; }
    }

    /// <summary>Tra cho labeler sau khi bao: chi luot bao cua CHINH ho (khong lo so nguoi khac da bao).</summary>
    public sealed class SampleReportResponse
    {
        public required Guid Id { get; init; }

        public required Guid SampleId { get; init; }

        public required string Reason { get; init; }

        public string? Note { get; init; }

        public required string State { get; init; }

        public required DateTimeOffset CreatedAt { get; init; }

        public DateTimeOffset? ResolvedAt { get; init; }
    }

    /// <summary>Mot ly do bao + so luot bao voi ly do do (broken | inappropriate | unclear | other).</summary>
    public sealed class ReportReasonCount
    {
        public required string Reason { get; init; }

        public required int Count { get; init; }
    }

    /// <summary>
    /// MOT CAU bi bao loi (GET /tasks/projects/{projectId}/reports): gop moi luot bao cua cau, KHONG co id / ten nguoi bao.
    /// Phan xem cau (modality / fileUrl / content / question / metadata) cung dinh dang voi GET /projects/{id}/samples.
    /// </summary>
    public sealed class ReportedSampleResponse
    {
        public required Guid SampleId { get; init; }

        /// <summary>Ten file goc / nhan cau.</summary>
        public required string SampleName { get; init; }

        public required string Modality { get; init; }

        /// <summary>Link xem BAN GOC qua media-svc, het han sau vai phut. null voi text / pair / list.</summary>
        public string? FileUrl { get; init; }

        /// <summary>Noi dung voi text / pair / list: {"text"}, {"a","b"} hoac {"items"}.</summary>
        public RawJson? Content { get; init; }

        public string? Question { get; init; }

        /// <summary>width/height, durationSec, segmentStart/segmentEnd (video cat doan)...</summary>
        public required RawJson Metadata { get; init; }

        /// <summary>Tong so luot bao cua cau (moi trang thai).</summary>
        public required int ReportCount { get; init; }

        /// <summary>Ly do gop, nhieu luot nhat truoc.</summary>
        public required IReadOnlyList<ReportReasonCount> Reasons { get; init; }

        public required DateTimeOffset LastReportedAt { get; init; }

        /// <summary>open (con luot bao chua xu ly) | dismissed (moi luot da bo qua) | excluded (cau da bi loai).</summary>
        public required string Status { get; init; }
    }

    /// <summary>
    /// Trang cau bi bao: total = so cau khop bo loc status; totalReports = tong luot bao cua cac cau do
    /// (giao dien hien "5 luot bao tren 2 cau").
    /// </summary>
    public sealed class ReportedSamplesResponse
    {
        public required IReadOnlyList<ReportedSampleResponse> Items { get; init; }

        public required int Page { get; init; }

        public required int PageSize { get; init; }

        public required int Total { get; init; }

        public required int TotalReports { get; init; }
    }

    /// <summary>POST /tasks/projects/{projectId}/samples/{sampleId}/reports/resolve {"action": "dismiss|exclude"}.</summary>
    public sealed class ResolveReportRequest
    {
        /// <summary>dismiss | exclude</summary>
        public string? Action { get; init; }
    }

    public sealed class ResolveReportedSampleResponse
    {
        public required Guid SampleId { get; init; }

        /// <summary>dismissed | excluded</summary>
        public required string Status { get; init; }

        /// <summary>So luot bao dang mo vua dong.</summary>
        public required int ClosedReports { get; init; }
    }

    // =====================================================================
    // DON DU LIEU / NOI BO
    // =====================================================================

    public sealed class PurgeResponse
    {
        public required Guid ProjectId { get; init; }

        public required DateTimeOffset PurgedAt { get; init; }

        public required bool PurgedNow { get; init; }

        public required int DeletedReports { get; init; }
    }

    /// <summary>GET /internal/projects/{id}/close-check — project-svc hoi truoc khi HUY du an.</summary>
}
