using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Payment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Crowd.Payment.Infrastructure.Providers
{
    /// <summary>Mot dong bao cao quyet toan cua cong: mot giao dich cong da thu / da chi THANH CONG.</summary>
    public sealed class DongQuyetToan
    {
        /// <summary>"nap" | "chi".</summary>
        public string Kind { get; init; } = string.Empty;

        /// <summary>Ma lenh cua merchant (intent id / payout id).</summary>
        public Guid Reference { get; init; }

        public string ProviderTxnId { get; init; } = string.Empty;

        public long AmountVnd { get; init; }

        public DateTimeOffset OccurredAt { get; init; }
    }

    /// <summary>
    /// Cong CO bao cao quyet toan tu dong (kien truc 3.48): lay cac giao dich thanh cong cua cong trong mot khoang
    /// thoi gian. Cong that: VNPay gui file doi soat qua SFTP, MoMo / ZaloPay co API doi soat — chua noi (can hop
    /// dong merchant that); cong nao chua co adapter thi job chi doi soat payment ↔ so cai va ghi "khong_ho_tro".
    /// </summary>
    public interface IBaoCaoQuyetToan
    {
        string Name { get; }

        Task<IReadOnlyList<DongQuyetToan>> LayAsync(DateTimeOffset tu, DateTimeOffset den, CancellationToken ct);

        /// <summary>Tra theo ma lenh, moi ngay (giao dich sat nua dem nam o ngay khac).</summary>
        Task<IReadOnlyList<DongQuyetToan>> TraTheoMaAsync(IReadOnlyCollection<Guid> maLenh, CancellationToken ct);
    }

    /// <summary>So cua cong gia lap (bang sandbox_gateway_txns): ghi khi cong thu / chi that, doc khi lay bao cao.</summary>
    public sealed class SoCongGiaLap
    {
        private readonly IServiceScopeFactory _scopeFactory;

        public SoCongGiaLap(IServiceScopeFactory scopeFactory)
        {
            if (scopeFactory == null)
            {
                throw new ArgumentNullException(nameof(scopeFactory));
            }

            _scopeFactory = scopeFactory;
        }

        public async Task GhiAsync(string providerTxnId, string kind, Guid reference, long amountVnd, DateTimeOffset luc, CancellationToken ct)
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                PaymentDbContext db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();

                // Cong idempotent theo ma giao dich: goi lai (tra cuu, bam tra tien lan hai) khong ghi hai lan.
                await db.Database.ExecuteSqlInterpolatedAsync($@"
                    INSERT INTO sandbox_gateway_txns (provider_txn_id, kind, reference, amount_vnd, occurred_at)
                    VALUES ({providerTxnId}, {kind}, {reference}, {amountVnd}, {luc.ToUniversalTime()})
                    ON CONFLICT (provider_txn_id) DO NOTHING", ct);
            }
        }

        public async Task<IReadOnlyList<DongQuyetToan>> DocAsync(DateTimeOffset tu, DateTimeOffset den, CancellationToken ct)
        {
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                PaymentDbContext db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
                DateTimeOffset a = tu.ToUniversalTime();
                DateTimeOffset b = den.ToUniversalTime();
                return await db.GiaoDichCongGiaLap.AsNoTracking()
                    .Where(x => x.OccurredAt >= a && x.OccurredAt < b)
                    .Select(x => new DongQuyetToan
                    {
                        Kind = x.Kind,
                        Reference = x.Reference,
                        ProviderTxnId = x.ProviderTxnId,
                        AmountVnd = x.AmountVnd,
                        OccurredAt = x.OccurredAt,
                    })
                    .ToListAsync(ct);
            }
        }

        public async Task<IReadOnlyList<DongQuyetToan>> TraAsync(IReadOnlyCollection<Guid> maLenh, CancellationToken ct)
        {
            if (maLenh == null || maLenh.Count == 0)
            {
                return new List<DongQuyetToan>();
            }

            List<Guid> ds = maLenh.ToList();
            using (IServiceScope scope = _scopeFactory.CreateScope())
            {
                PaymentDbContext db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
                return await db.GiaoDichCongGiaLap.AsNoTracking()
                    .Where(x => ds.Contains(x.Reference))
                    .Select(x => new DongQuyetToan
                    {
                        Kind = x.Kind,
                        Reference = x.Reference,
                        ProviderTxnId = x.ProviderTxnId,
                        AmountVnd = x.AmountVnd,
                        OccurredAt = x.OccurredAt,
                    })
                    .ToListAsync(ct);
            }
        }
    }
}
