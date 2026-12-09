using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Admin.Api.Entities;
using Crowd.Admin.Api.Persistence;
using Crowd.BuildingBlocks.Messaging;
using Crowd.BuildingBlocks.Persistence.Consumers;
using Crowd.Contracts.Admin;

namespace Crowd.Admin.Api.Workers
{
    // Viec can xu ly tay (kien truc 3.29 loai 2; bang rieng manual_actions tu 3.33). Tu 3.56 admin KHONG con nghe moi event
    // (AuditConsumer da bo cung nhat ky audit) — chi nghe manual_action.required qua EventConsumer dung chung: queue rieng,
    // chong trung bang processed_events, thu lai / DLQ nhu moi consumer khac. Processor KHONG SaveChanges (guard luu mot lan).
    // manual_action.resolved chi do chinh admin phat SAU khi da dong viec trong cung transaction (ViecTayService) → khong
    // can nghe lai.

    /// <summary>manual_action.required → mo viec (da co → bo qua: event giao lai).</summary>
    public sealed class ManualActionRequiredProcessor : IEventProcessor<ManualActionRequired>
    {
        public const string TenQueue = "admin-svc.manual-action-required";

        private readonly AdminDbContext _db;

        public ManualActionRequiredProcessor(AdminDbContext db)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            _db = db;
        }

        public async Task XuLyAsync(EventEnvelope<ManualActionRequired> envelope, CancellationToken ct)
        {
            if (envelope == null)
            {
                throw new ArgumentNullException(nameof(envelope));
            }

            ManualActionRequired p = envelope.Payload;
            ViecTay? daCo = await _db.ViecTays.FindAsync(new object[] { p.ActionId }, ct);
            if (daCo != null)
            {
                return;
            }

            _db.ViecTays.Add(ViecTay.Mo(p.ActionId, p.Kind, p.Title, p.Description, p.ProjectId, p.UserId, p.AmountVnd, envelope.OccurredAt));
        }
    }
}
