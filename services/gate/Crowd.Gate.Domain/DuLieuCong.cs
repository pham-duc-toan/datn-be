using System;
using Crowd.Labeling;

namespace Crowd.Gate.Domain
{
    public enum TrangThaiDuAnCong
    {
        Running,
        Paused,
    }

    /// <summary>
    /// Du an dang len cong link — doc tu view v_gate_projects cua project-svc (kien truc 3.32), KHONG luu o gate.
    /// Luat "du an nao len cong" (da publish, bat cong, chua dong) nam trong view; tap nhan co hop voi khach vang lai
    /// khong thi GateCatalog kiem luc nap (LuatCongLink). Cach cham cau vang (nguong khop theo loai cong cu + lech cong cu so)
    /// la ban DA CHOT trong du an luc dang (kien truc 3.70 / 3.74), doc cung view — khong doc setting luc cham.
    /// </summary>
    public sealed class DuAnCong
    {
        public DuAnCong(
            Guid projectId,
            Guid ownerId,
            string modality,
            string labelSchemaJson,
            long unitPriceVnd,
            long platformFeeVnd,
            TrangThaiDuAnCong status,
            NguongKhop? nguongKhop = null)
        {
            if (modality == null)
            {
                throw new ArgumentNullException(nameof(modality));
            }

            if (labelSchemaJson == null)
            {
                throw new ArgumentNullException(nameof(labelSchemaJson));
            }

            ProjectId = projectId;
            OwnerId = ownerId;
            Modality = modality;
            LabelSchemaJson = labelSchemaJson;
            UnitPriceVnd = unitPriceVnd;
            PlatformFeeVnd = platformFeeVnd;
            Status = status;
            NguongKhop = nguongKhop ?? Crowd.Labeling.NguongKhop.CuaThuVien;
        }

        public Guid ProjectId { get; }

        public Guid OwnerId { get; }

        public string Modality { get; }

        /// <summary>Tap nhan dang chuan (jsonb) — doc qua LabelSchema.Doc khi can.</summary>
        public string LabelSchemaJson { get; }

        public long UnitPriceVnd { get; }

        public long PlatformFeeVnd { get; }

        public TrangThaiDuAnCong Status { get; }

        /// <summary>Nguong khop + lech so DA CHOT cua du an — cham cau vang cua khach vang lai theo day.</summary>
        public NguongKhop NguongKhop { get; }
    }

    /// <summary>Mau cua du an len cong — doc tu view v_gate_samples (mot lan moi du an: sau publish mau khong doi).</summary>
    public sealed class MauCong
    {
        public MauCong(Guid sampleId, Guid projectId, string modality, string? storageKey, RawJson? content, RawJson metadata, string? question)
        {
            if (modality == null)
            {
                throw new ArgumentNullException(nameof(modality));
            }

            if (metadata == null)
            {
                throw new ArgumentNullException(nameof(metadata));
            }

            SampleId = sampleId;
            ProjectId = projectId;
            Modality = modality;
            StorageKey = storageKey;
            Content = content;
            Metadata = metadata;
            Question = question;
        }

        public Guid SampleId { get; }

        public Guid ProjectId { get; }

        public string Modality { get; }

        public string? StorageKey { get; }

        public RawJson? Content { get; }

        public RawJson Metadata { get; }

        /// <summary>Ngu canh / cau hoi rieng cua mau (samples.question, tuy chon) — cau hoi cua cong cu nam trong tap nhan.</summary>
        public string? Question { get; }
    }

    /// <summary>
    /// Cau vang KIEM TRA (QualityCheck) — doc tu view v_gate_gold cung luc voi mau. Cau cua bai test dau vao KHONG
    /// len trang cong khai (view da loc). Dap an chi nam trong bo nho gate, KHONG BAO GIO ra client (VD-Q-01).
    /// </summary>
    public sealed class CauVangCong
    {
        public CauVangCong(Guid sampleId, Guid projectId, LabelPayload dapAn)
        {
            if (dapAn == null)
            {
                throw new ArgumentNullException(nameof(dapAn));
            }

            SampleId = sampleId;
            ProjectId = projectId;
            DapAn = dapAn;
        }

        public Guid SampleId { get; }

        public Guid ProjectId { get; }

        public LabelPayload DapAn { get; }
    }

    /// <summary>Link dang chay — doc tu view v_gate_links cua link-svc (chi link Active).</summary>
    public sealed class LinkCong
    {
        public LinkCong(
            Guid linkId,
            string code,
            Guid ownerId,
            string destinationUrl,
            string? passwordHash,
            DateTimeOffset? expiresAt,
            Guid? campaignId,
            string? creatorIpHash)
        {
            if (code == null)
            {
                throw new ArgumentNullException(nameof(code));
            }

            if (destinationUrl == null)
            {
                throw new ArgumentNullException(nameof(destinationUrl));
            }

            LinkId = linkId;
            Code = code;
            OwnerId = ownerId;
            DestinationUrl = destinationUrl;
            PasswordHash = passwordHash;
            ExpiresAt = expiresAt;
            CampaignId = campaignId;
            CreatorIpHash = creatorIpHash;
        }

        public Guid LinkId { get; }

        public string Code { get; }

        public Guid OwnerId { get; }

        public string DestinationUrl { get; }

        public string? PasswordHash { get; }

        public DateTimeOffset? ExpiresAt { get; }

        public Guid? CampaignId { get; }

        public string? CreatorIpHash { get; }

        /// <summary>View chi tra link Active; con lai la kiem het han.</summary>
        public bool PhucVuDuoc(DateTimeOffset luc)
        {
            return !ExpiresAt.HasValue || luc < ExpiresAt.Value;
        }
    }

    /// <summary>
    /// Ngan sach cong link cua mot du an — doc tu view v_gate_budgets cua ledger (kien truc 3.54).
    ///   TranVnd   : tong so tien cong link duoc tieu trong CA DOI du an (khong tru phan da tieu). Gate so voi TONG DA
    ///               PHAT cua chinh no trong Redis (gate:issued:{du an}), nen ledger xu ly tre bao lau cung khong sao.
    ///   DaChiVnd  : ledger DA CHI that (gate_spent_vnd). Chi dung khi Redis mat trang bo dem: khoi tao lai tu so nay.
    /// </summary>
    public sealed class NganSachCong
    {
        public NganSachCong(long tranVnd, long daChiVnd)
        {
            TranVnd = tranVnd;
            DaChiVnd = daChiVnd;
        }

        public long TranVnd { get; }

        public long DaChiVnd { get; }
    }
}
