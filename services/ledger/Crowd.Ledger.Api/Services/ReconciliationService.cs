using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Ledger.Api.Dtos;
using Crowd.Ledger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Ledger.Api.Services
{
    /// <summary>
    /// DOI SOAT (FM-05) — kiem so cai con lanh khong, bang chinh cac bat bien:
    ///
    ///   1. accounts.balance == SUM(vao) − SUM(ra) tung tai khoan (bo nho dem khong lech su that)
    ///   2. Tong so du MOI tai khoan = 0                            (tien khong tu sinh / tu mat)
    ///   3. Khong tai khoan nao am, tru tai khoan cong
    ///
    /// Khong con kiem "moi but toan co tong = 0": moi hang transfers tu can bang (mot nguon, mot
    /// dich, so tien duong — CHECK cua database chan hang sai).
    ///
    /// Chay tren MOT snapshot (transaction REPEATABLE READ) de khong bao lech gia
    /// khi dang co giao dich bay (VD-M-13).
    /// </summary>
    public sealed class ReconciliationService
    {
        private readonly LedgerDbContext _db;

        public ReconciliationService(LedgerDbContext db)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            _db = db;
        }

        public async Task<ReconciliationResponse> DoiSoatAsync(CancellationToken ct)
        {
            var tx = await _db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);

            try
            {
                // FULL JOIN: bat ca tai khoan co trong transfers ma thieu dong accounts.
                List<string> soDuLech = await _db.Database.SqlQueryRaw<string>(
                        "WITH bien_dong AS ( " +
                        "    SELECT to_account AS code, amount AS d FROM transfers " +
                        "    UNION ALL " +
                        "    SELECT from_account, -amount FROM transfers " +
                        "), tong AS (SELECT code, SUM(d)::bigint AS s FROM bien_dong GROUP BY code) " +
                        "SELECT COALESCE(a.code, t.code) || ': balance=' || COALESCE(a.balance::text, 'khong_co') " +
                        "       || ', vao-ra=' || COALESCE(t.s, 0) AS \"Value\" " +
                        "  FROM accounts a FULL JOIN tong t ON t.code = a.code " +
                        " WHERE a.code IS NULL OR a.balance <> COALESCE(t.s, 0)")
                    .ToListAsync(ct);

                long tongToanHeThong = await _db.Database.SqlQueryRaw<long>(
                        "SELECT COALESCE(SUM(balance), 0)::bigint AS \"Value\" FROM accounts")
                    .FirstAsync(ct);

                List<string> am = await _db.Accounts.AsNoTracking()
                    .Where(a => a.Balance < 0 && !a.Code.StartsWith("gateway:"))
                    .Select(a => a.Code + "=" + a.Balance)
                    .ToListAsync(ct);

                int soLanChuyen = await _db.Transfers.CountAsync(ct);

                await tx.CommitAsync(ct);

                return new ReconciliationResponse
                {
                    Healthy = tongToanHeThong == 0 && soDuLech.Count == 0 && am.Count == 0,
                    TransferCount = soLanChuyen,
                    GrandTotal = tongToanHeThong,
                    BalanceMismatches = soDuLech,
                    NegativeAccounts = am,
                };
            }
            finally
            {
                await tx.DisposeAsync();
            }
        }
    }
}
