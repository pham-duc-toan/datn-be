using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Messaging;
using Crowd.BuildingBlocks.Persistence.Consumers;
using Crowd.Contracts.Ledger;
using Crowd.Project.Api.Services;
using Crowd.Project.Domain.Projects;
using Crowd.Project.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Crowd.Project.Api.Consumers
{
    /// <summary>
    /// SAGA BUOC 2 — nhanh thanh cong: ledger da giu tien.
    /// Cho ky quy → Cho duyet.
    ///
    /// KHONG SaveChanges: EventConsumer boc processor trong IdempotencyGuard,
    /// guard luu thay doi + dau vet processed_events trong mot transaction.
    /// </summary>
    public sealed class EscrowReservedProcessor : IEventProcessor<EscrowReserved>
    {
        private readonly ProjectDbContext _db;
        private readonly TimeProvider _clock;
        private readonly ILogger<EscrowReservedProcessor> _logger;
        private readonly ProjectService _projects;

        public EscrowReservedProcessor(
            ProjectDbContext db, TimeProvider clock, ILogger<EscrowReservedProcessor> logger, ProjectService projects)
        {
            if (projects == null)
            {
                throw new ArgumentNullException(nameof(projects));
            }

            _projects = projects;

            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _db = db;
            _clock = clock;
            _logger = logger;
        }

        public async Task XuLyAsync(EventEnvelope<EscrowReserved> envelope, CancellationToken ct)
        {
            if (envelope == null)
            {
                throw new ArgumentNullException(nameof(envelope));
            }

            LabelingProject? duAn = await _db.Projects.FirstOrDefaultAsync(p => p.Id == envelope.Payload.ProjectId, ct);

            // Kien truc 3.29 / 3.74. Du an khong con trong he thong ma ledger van giu ky quy: khong co duong nghiep vu nao xoa
            // du an dang cho ky quy (chi xay ra khi code loi / du lieu hong) → LOAI 2: log Error + email doi ky thuat
            // (ops.technical_alert), khong con trang cho admin. Du an con dong nhung da roi Cho ky quy (ve Nhap, da huy sau khi ve
            // Nhap, duyet roi, dang chay...) → LOAI 1, bo qua: moi duong ve Nhap deu phat project.returned_to_draft nen ledger tu
            // hoan ky quy cua lan do (kien truc 3.71); du an da chay roi thi event nay chi la ban giao lai.
            if (duAn == null)
            {
                throw new CaKyThuatException(new CaKyThuat
                {
                    Loai = "ky_quy_du_an_da_huy",
                    TieuDe = "Ledger giữ ký quỹ cho dự án không còn tồn tại",
                    MoTa = "Ledger đã giữ " + CaKyThuat.Tien(envelope.Payload.AmountVnd) + " ký quỹ (lần gửi duyệt " + envelope.Payload.SubmissionRound
                        + ") cho dự án " + envelope.Payload.ProjectId.ToString("D") + " nhưng project-svc không còn dự án này. Kiểm tra vì sao dự án bị xoá "
                        + "khi đang chờ ký quỹ, rồi hoàn ký quỹ đó về ví người thuê bằng bút toán sửa ở ledger.",
                    ProjectId = envelope.Payload.ProjectId,
                    AmountVnd = envelope.Payload.AmountVnd,
                });
            }

            // Du an da ve Nhap (nguoi thue huy gui duyet luc ledger dang giu tien) hoac da gui lai lan khac: ledger TU hoan
            // ky quy cua lan nay (project.returned_to_draft) — phia project chi bo qua, khong keo du an sang Cho duyet.
            if (duAn.Status != ProjectStatus.PendingEscrow)
            {
                throw new BoQuaEventException("du an " + duAn.Id + " da o trang thai " + duAn.Status + ", khong con cho ky quy");
            }

            if (duAn.SubmissionRound != envelope.Payload.SubmissionRound)
            {
                throw new BoQuaEventException(
                    "du an " + duAn.Id + " dang cho ky quy lan " + duAn.SubmissionRound + ", event cua lan " + envelope.Payload.SubmissionRound + " (lan cu da bi rut)");
            }

            duAn.XacNhanDaKyQuy(_clock.GetUtcNow());

            // Setting project.auto_approve: duyet ngay, khong cho admin.
            await _projects.TuDuyetNeuBatAsync(duAn, Caller.HeThong(envelope.CorrelationId, envelope.EventId), ct);

            _logger.LogInformation(
                "Du an {ProjectId} da ky quy {AmountVnd}d, chuyen sang cho duyet",
                duAn.Id,
                envelope.Payload.AmountVnd);
        }
    }

    /// <summary>SAGA BUOC 2 — nhanh that bai: khong du tien. Ve Nhap kem ly do.</summary>
    public sealed class EscrowRejectedProcessor : IEventProcessor<EscrowRejected>
    {
        private readonly ProjectDbContext _db;
        private readonly TimeProvider _clock;
        private readonly ILogger<EscrowRejectedProcessor> _logger;

        public EscrowRejectedProcessor(ProjectDbContext db, TimeProvider clock, ILogger<EscrowRejectedProcessor> logger)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _db = db;
            _clock = clock;
            _logger = logger;
        }

        public async Task XuLyAsync(EventEnvelope<EscrowRejected> envelope, CancellationToken ct)
        {
            if (envelope == null)
            {
                throw new ArgumentNullException(nameof(envelope));
            }

            LabelingProject? duAn = await _db.Projects.FirstOrDefaultAsync(p => p.Id == envelope.Payload.ProjectId, ct);

            // Ky quy bi tu choi = ledger KHONG giu tien → du an da doi trang thai / da xoa thi khong con gi de lam (loai 1).
            if (duAn == null || duAn.Status != ProjectStatus.PendingEscrow)
            {
                throw new BoQuaEventException("du an " + envelope.Payload.ProjectId + " khong con cho ky quy ("
                    + (duAn == null ? "da xoa" : duAn.Status.ToString()) + ")");
            }

            if (duAn.SubmissionRound != envelope.Payload.SubmissionRound)
            {
                throw new BoQuaEventException(
                    "du an " + duAn.Id + " dang cho ky quy lan " + duAn.SubmissionRound + ", loi tu choi cua lan " + envelope.Payload.SubmissionRound + " (lan cu da bi rut)");
            }

            duAn.KyQuyBiTuChoi(envelope.Payload.Reason, _clock.GetUtcNow());

            _logger.LogInformation("Du an {ProjectId} bi tu choi ky quy: {Reason}", duAn.Id, envelope.Payload.Reason);
        }
    }
}
