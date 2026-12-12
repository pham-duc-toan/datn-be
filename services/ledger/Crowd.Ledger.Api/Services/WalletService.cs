using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Persistence;
using Crowd.BuildingBlocks.Settings;
using Crowd.Contracts.Ledger;
using Crowd.Ledger.Api.Dtos;
using Crowd.Ledger.Api.Exceptions;
using Crowd.Ledger.Api.Helpers;
using Crowd.Ledger.Domain.Accounts;
using Crowd.Ledger.Domain.Common;
using Crowd.Ledger.Domain.Escrows;
using Crowd.Ledger.Domain.Transfers;
using Crowd.Ledger.Domain.Withdrawals;
using Crowd.Ledger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Ledger.Api.Services
{
    /// <summary>
    /// Vi cua nguoi dung: xem so du (FB-04, FL-10), lich su (FB-05), rut tien
    /// (FL-11). Moi thu CHI cua chinh nguoi goi — danh tinh lay tu token (VD-S-03).
    /// </summary>
    public sealed class WalletService
    {
        private readonly LedgerDbContext _db;
        private readonly LedgerWriter _writer;
        private readonly LedgerEventPublisher _events;
        private readonly ISettings _settings;
        private readonly TimeProvider _clock;
        private readonly IdentityClient _identity;
        private readonly TenDuAnClient _tenDuAn;

        public WalletService(
            LedgerDbContext db,
            LedgerWriter writer,
            LedgerEventPublisher events,
            ISettings settings,
            TimeProvider clock,
            IdentityClient identity,
            TenDuAnClient tenDuAn)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (writer == null)
            {
                throw new ArgumentNullException(nameof(writer));
            }

            if (events == null)
            {
                throw new ArgumentNullException(nameof(events));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            if (identity == null)
            {
                throw new ArgumentNullException(nameof(identity));
            }

            if (tenDuAn == null)
            {
                throw new ArgumentNullException(nameof(tenDuAn));
            }

            _db = db;
            _writer = writer;
            _events = events;
            _settings = settings;
            _clock = clock;
            _identity = identity;
            _tenDuAn = tenDuAn;
        }

        public async Task<BalanceResponse> SoDuAsync(Caller caller, CancellationToken ct)
        {
            Guid uid = caller.LayUserId();

            List<Guid> duAnDangKyQuy = await _db.Escrows
                .Where(e => e.OwnerId == uid && e.State != EscrowState.Closed && e.State != EscrowState.Returned)
                .Select(e => e.ProjectId)
                .ToListAsync(ct);

            List<string> maEscrow = new List<string>();
            foreach (Guid p in duAnDangKyQuy)
            {
                maEscrow.Add(AccountCodes.ProjectEscrow(p));
            }

            List<string> maCuaToi = new List<string>
            {
                AccountCodes.BusinessAvailable(uid),
                AccountCodes.LabelerAvailable(uid),
            };
            maCuaToi.AddRange(maEscrow);

            Dictionary<string, long> soDu = await _db.Accounts.AsNoTracking()
                .Where(a => maCuaToi.Contains(a.Code))
                .ToDictionaryAsync(a => a.Code, a => a.Balance, ct);

            long escrow = 0;
            foreach (string ma in maEscrow)
            {
                escrow = escrow + Lay(soDu, ma);
            }

            return new BalanceResponse
            {
                BusinessAvailableVnd = Lay(soDu, AccountCodes.BusinessAvailable(uid)),
                EscrowVnd = escrow,
                AvailableVnd = Lay(soDu, AccountCodes.LabelerAvailable(uid)),
            };
        }

        /// <summary>
        /// Moi lan chuyen cham vao VI cua nguoi goi (vi nguoi thue, vi labeler), moi nhat truoc. Ra khoi vi la dong AM,
        /// vao vi la dong DUONG. Ket ky quy du an KHONG tinh: tien da chi tu ket (thuong, luot link) xem o tab Ket qua cua
        /// du an — nho vay ky quy chi la mot dong "Ky quy du an X", va truy van khong phinh theo so du an.
        /// </summary>
        public async Task<PagedResponse<TransactionResponse>> LichSuAsync(Caller caller, int page, int pageSize, CancellationToken ct)
        {
            Guid uid = caller.LayUserId();

            if (page < 1)
            {
                page = 1;
            }

            if (pageSize < 1 || pageSize > 100)
            {
                pageSize = 20;
            }

            List<string> ma = new List<string>
            {
                AccountCodes.BusinessAvailable(uid),
                AccountCodes.LabelerAvailable(uid),
            };

            // Tien RA khoi tai khoan cua toi (dong am) UNION ALL tien VAO (dong duong). Moi nhanh dung
            // mot index: ix_transfers_from / ix_transfers_to.
            IQueryable<DongLichSu> ra = _db.Transfers.AsNoTracking()
                .Where(t => ma.Contains(t.FromAccount))
                .Select(t => new DongLichSu
                {
                    Seq = t.Id,
                    Type = t.Type,
                    Reference = t.Reference,
                    AccountCode = t.FromAccount,
                    CounterpartyAccount = t.ToAccount,
                    AmountVnd = -t.Amount,
                    At = t.CreatedAt,
                });
            IQueryable<DongLichSu> vao = _db.Transfers.AsNoTracking()
                .Where(t => ma.Contains(t.ToAccount))
                .Select(t => new DongLichSu
                {
                    Seq = t.Id,
                    Type = t.Type,
                    Reference = t.Reference,
                    AccountCode = t.ToAccount,
                    CounterpartyAccount = t.FromAccount,
                    AmountVnd = t.Amount,
                    At = t.CreatedAt,
                });
            IQueryable<DongLichSu> q = ra.Concat(vao);

            int tong = await q.CountAsync(ct);
            List<DongLichSu> dong = await q
                .OrderByDescending(x => x.Seq)
                .ThenBy(x => x.AmountVnd)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(ct);

            // Ten du an cho dong co dau kia la ket ky quy (ky quy, hoan, thuong, luot link) — mot lan goi cho ca trang.
            List<Guid> duAnTrongTrang = new List<Guid>();
            foreach (DongLichSu d in dong)
            {
                Guid? p = DuAnCuaTaiKhoan(d.CounterpartyAccount);
                if (p.HasValue && !duAnTrongTrang.Contains(p.Value))
                {
                    duAnTrongTrang.Add(p.Value);
                }
            }

            Dictionary<Guid, string> tenDuAn = new Dictionary<Guid, string>();
            try
            {
                tenDuAn = await _tenDuAn.LayAsync(duAnTrongTrang, ct);
            }
            catch (DichVuKhongSanSangException)
            {
                // project-svc tam khong tra loi: van hien lich su, chi thieu ten du an.
            }

            List<TransactionResponse> items = new List<TransactionResponse>();
            foreach (DongLichSu d in dong)
            {
                Guid? duAnId = DuAnCuaTaiKhoan(d.CounterpartyAccount);
                string? ten = null;
                if (duAnId.HasValue)
                {
                    tenDuAn.TryGetValue(duAnId.Value, out ten);
                }

                items.Add(new TransactionResponse
                {
                    Seq = d.Seq,
                    Type = d.Type,
                    Reference = d.Reference,
                    Description = ten == null ? Transfer.MoTa(d.Type) : Transfer.MoTa(d.Type) + " “" + ten + "”",
                    ProjectId = duAnId,
                    ProjectName = ten,
                    AccountCode = d.AccountCode,
                    CounterpartyAccount = d.CounterpartyAccount,
                    AmountVnd = d.AmountVnd,
                    At = d.At,
                });
            }

            return new PagedResponse<TransactionResponse> { Items = items, Page = page, PageSize = pageSize, Total = tong };
        }

        /// <summary>
        /// Rut tien (FL-11). Header Idempotency-Key bat buoc: bam hai lan (mang cham,
        /// client tu thu lai) chi tao MOT lenh — lan hai tra lai chinh lenh do.
        /// </summary>
        public async Task<WithdrawalResponse> RutAsync(WithdrawRequest body, string? idempotencyKey, Caller caller, CancellationToken ct)
        {
            if (body == null)
            {
                throw new ArgumentNullException(nameof(body));
            }

            Guid uid = caller.LayUserId();
            string khoa = idempotencyKey ?? string.Empty;

            Withdrawal? cu = await _db.Withdrawals.AsNoTracking().FirstOrDefaultAsync(w => w.LabelerId == uid && w.IdempotencyKey == khoa, ct);
            if (cu != null)
            {
                return TaoResponse(cu);
            }

            // Hoi identity (chu du lieu) truoc khi mo transaction — khong goi mang khi dang giu khoa vi.
            if (await _identity.DaKhoaAsync(uid, ct))
            {
                throw new ForbiddenException("tai_khoan_bi_khoa", "Tài khoản đang bị khoá, không rút được tiền.");
            }

            // FC-01: claim email_verified cua access token (identity cap) — khong giu ban sao. Vua xac thuc
            // xong ma token cu chua co claim: client lam moi token (POST /auth/refresh) roi goi lai.
            if (!caller.DaXacThucEmail)
            {
                throw new RuleViolationException(
                    "chua_xac_thuc_email",
                    "Chưa xác thực email — bấm link trong email trước khi rút tiền. Vừa xác thực xong thì đăng nhập lại / làm mới token.");
            }

            DateTimeOffset bayGio = _clock.GetUtcNow();
            Withdrawal w = Withdrawal.Tao(uid, body.AmountVnd, body.BankAccount ?? string.Empty, khoa, QuyDinhTuSetting.Rut(_settings), bayGio);

            var tx = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                // Khoa vi kha dung CUA labeler nay: cac lenh rut cua cung nguoi xep hang, nguoi
                // khac rut song song.
                await _writer.KhoaTaiKhoanAsync(new List<string> { AccountCodes.LabelerAvailable(uid) }, ct);

                // KIEM LAI SAU KHI GIU KHOA. Lan kiem o dau ham chay TRUOC khoa: hai
                // request cung key cung luc deu thay "chua co", request thu hai xep
                // hang sau khoa, toi luot thi so du da bi request dau tru — va bao
                // "khong du so du" oan. Test dong thoi 4 request da bat duoc loi nay.
                Withdrawal? daCo = await _db.Withdrawals.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.LabelerId == uid && x.IdempotencyKey == khoa, ct);
                if (daCo != null)
                {
                    await tx.RollbackAsync(ct);
                    return TaoResponse(daCo);
                }

                long kheDung = await _writer.SoDuAsync(AccountCodes.LabelerAvailable(uid), ct);
                if (kheDung < w.AmountVnd)
                {
                    throw new RuleViolationException(
                        "khong_du_so_du",
                        "Số dư khả dụng " + HoaDonRenderer.Tien(kheDung) + " đ, không đủ rút " + HoaDonRenderer.Tien(w.AmountVnd) + " đ.");
                }

                _db.Withdrawals.Add(w);

                // Tien GIU ngay ca khi con cho duyet — labeler khong rut trung duoc.
                await _writer.GhiAsync(Postings.YeuCauRut(w.Id, uid, w.AmountVnd, bayGio), ct);

                // Setting ledger.withdraw_auto_approve (+ tran so tien): he thong duyet
                // luon va gui payment-svc. Khong thi cho admin duyet.
                if (QuyDinhTuSetting.DuocTuDuyetRut(_settings, w.AmountVnd))
                {
                    w.Duyet(null, bayGio);
                    _events.PhatYeuCauChi(w, caller);
                }
                else
                {
                    // Vao hang doi duyet chung cua admin-svc.
                    _events.Phat(caller, new WithdrawalReviewRequested { WithdrawalId = w.Id, LabelerId = uid, AmountVnd = w.AmountVnd });
                }

                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex, "ux_withdrawals_idempotency"))
            {
                // Hai request cung Idempotency-Key CUNG LUC: ben thang da tao lenh.
                await tx.RollbackAsync(ct);
                _db.ChangeTracker.Clear();

                Withdrawal benThang = await _db.Withdrawals.AsNoTracking().FirstAsync(x => x.LabelerId == uid && x.IdempotencyKey == khoa, ct);
                return TaoResponse(benThang);
            }
            finally
            {
                await tx.DisposeAsync();
            }

            return TaoResponse(w);
        }

        public async Task<IReadOnlyList<WithdrawalResponse>> LenhRutCuaToiAsync(Caller caller, CancellationToken ct)
        {
            Guid uid = caller.LayUserId();
            List<Withdrawal> ds = await _db.Withdrawals.AsNoTracking()
                .Where(w => w.LabelerId == uid)
                .OrderByDescending(w => w.CreatedAt)
                .Take(100)
                .ToListAsync(ct);

            return ds.Select(TaoResponse).ToList();
        }

        internal static WithdrawalResponse TaoResponse(Withdrawal w)
        {
            return new WithdrawalResponse
            {
                Id = w.Id,
                AmountVnd = w.AmountVnd,
                State = w.State,
                CreatedAt = w.CreatedAt,
                FailureReason = w.FailureReason,
                ReviewedAt = w.ReviewedAt,
            };
        }

        /// <summary>"escrow:project:{id}" → id; tai khoan khac → null.</summary>
        private static Guid? DuAnCuaTaiKhoan(string ma)
        {
            const string tienTo = "escrow:project:";
            Guid id;
            if (ma.StartsWith(tienTo, StringComparison.Ordinal) && Guid.TryParse(ma.AsSpan(tienTo.Length), out id))
            {
                return id;
            }

            return null;
        }

        /// <summary>Mot dong lich su doc tu SQL (UNION ALL hai chieu chuyen) — truoc khi them mo ta.</summary>
        private sealed class DongLichSu
        {
            public long Seq { get; set; }

            public TransferType Type { get; set; }

            public string Reference { get; set; } = string.Empty;

            public string AccountCode { get; set; } = string.Empty;

            public string CounterpartyAccount { get; set; } = string.Empty;

            public long AmountVnd { get; set; }

            public DateTimeOffset At { get; set; }
        }

        private static long Lay(Dictionary<string, long> soDu, string ma)
        {
            long v;
            if (soDu.TryGetValue(ma, out v))
            {
                return v;
            }

            return 0;
        }
    }
}
