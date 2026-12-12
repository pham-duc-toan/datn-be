using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Persistence;
using Crowd.Contracts.Payment;
using Crowd.Payment.Api.Dtos;
using Crowd.Payment.Api.Exceptions;
using Crowd.Payment.Domain.Common;
using Crowd.Payment.Domain.Deposits;
using Crowd.Payment.Domain.Payouts;
using Crowd.Payment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Crowd.Payment.Api.Services
{
    /// <summary>
    /// Chi tien rut BANG TAY: lenh rut (payout.requested tu ledger) vao hang cho; admin chuyen khoan tu tai khoan
    /// cong ty roi xac nhan "da chuyen" (kem ma giao dich ngan hang) hoac "khong chuyen duoc" (kem ly do). Ket qua va
    /// event payout.* ghi trong CUNG transaction (outbox). Hai admin bam cung luc → RowVersion chan mot ben.
    /// </summary>
    public sealed class PayoutService
    {
        /// <summary>Ten "cong" cua tien chi tay — cung tai khoan ngan hang cong ty voi nap chuyen khoan thu cong, nen so
        /// cai ghi chung tai khoan gateway:manual_transfer.</summary>
        public const string KenhChi = PaymentIntent.ChuyenKhoanThuCong;

        private readonly PaymentDbContext _db;
        private readonly PaymentEventPublisher _events;
        private readonly TimeProvider _clock;
        private readonly ILogger<PayoutService> _logger;
        private readonly INguonTrangThaiNguoiDung _trangThai;

        public PayoutService(
            PaymentDbContext db,
            PaymentEventPublisher events,
            TimeProvider clock,
            INguonTrangThaiNguoiDung trangThai,
            ILogger<PayoutService> logger)
        {
            if (trangThai == null)
            {
                throw new ArgumentNullException(nameof(trangThai));
            }

            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (events == null)
            {
                throw new ArgumentNullException(nameof(events));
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
            _events = events;
            _clock = clock;
            _logger = logger;
            _trangThai = trangThai;
        }

        /// <summary>
        /// So tai khoan bi khoa toi da lay tu identity de loc "chi tai khoan bi khoa" (moi khoa nhat truoc). Vuot qua thi chi thay
        /// lenh chi cua chung — bo loc khac dung chi muc, khong quet bang.
        /// </summary>
        public const int SoBiKhoaToiDa = 5000;

        /// <summary>
        /// Mac dinh lenh CHO CHI, cu nhat truoc (chuyen theo thu tu xin rut); trang thai khac thi moi nhat truoc.
        /// Moi dong kem trang thai khoa cua nguoi rut (ghep theo trang). chiTaiKhoanBiKhoa: chi lenh cua nguoi dang bi khoa.
        /// </summary>
        public async Task<PagedResponse<PayoutResponse>> DanhSachAsync(
            PayoutStatus? status, bool chiTaiKhoanBiKhoa, Guid? id, int page, int pageSize, CancellationToken ct)
        {
            if (id.HasValue)
            {
                // Mo tu thong bao "Lenh rut chua duoc chuyen": dung MOT lenh theo khoa chinh (id lenh chi = id lenh rut ben ledger),
                // bat ke trang thai / trang dang xem; bo qua status va lockedOnly. Cung dinh dang trang, kem trang thai khoa.
                Payout? mot = await _db.Payouts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id.Value, ct);
                List<Payout> motLenh = new List<Payout>();
                if (mot != null)
                {
                    motLenh.Add(mot);
                }

                return new PagedResponse<PayoutResponse>
                {
                    Items = await TaoTrangAsync(motLenh, ct),
                    Page = 1,
                    PageSize = 1,
                    Total = motLenh.Count,
                    HasMore = false,
                };
            }

            if (page < 1)
            {
                page = 1;
            }

            if (pageSize < 1 || pageSize > 100)
            {
                pageSize = 20;
            }

            PayoutStatus loc = status.HasValue ? status.Value : PayoutStatus.Requested;
            IQueryable<Payout> q = _db.Payouts.AsNoTracking().Where(p => p.Status == loc);
            if (chiTaiKhoanBiKhoa)
            {
                // Khac DB nen khong JOIN: doc danh sach nguoi dang bi khoa tu view roi loc lenh chi theo IN (ix_payouts_nguoi_rut).
                IReadOnlyList<Guid>? biKhoa = await _trangThai.DanhSachBiKhoaAsync(SoBiKhoaToiDa, ct);
                if (biKhoa == null)
                {
                    throw new DichVuTamThoiKhongDungDuocException("Chưa lấy được danh sách tài khoản bị khoá. Thử lại sau ít phút.");
                }

                if (biKhoa.Count >= SoBiKhoaToiDa)
                {
                    _logger.LogWarning("Loc lenh chi theo tai khoan bi khoa: co tu {Toi} tai khoan bi khoa, chi xet {Toi} tai khoan khoa gan nhat", SoBiKhoaToiDa, SoBiKhoaToiDa);
                }

                Guid[] ids = biKhoa.ToArray();
                q = q.Where(p => ids.Contains(p.LabelerId));
            }

            if (loc == PayoutStatus.Requested)
            {
                // Hang cho chi: chi gom lenh dang cho (index loc ix_payouts_cho_chi), dem duoc.
                int tong = await q.CountAsync(ct);
                List<Payout> cho = await q.OrderBy(p => p.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
                return new PagedResponse<PayoutResponse>
                {
                    Items = await TaoTrangAsync(cho, ct),
                    Page = page,
                    PageSize = pageSize,
                    Total = tong,
                    HasMore = page * pageSize < tong,
                };
            }

            // Lich su (da chuyen / khong chuyen duoc) lon dan theo thoi gian: KHONG dem toan bo, lay du mot dong de biet con trang sau.
            List<Payout> ds = await q.OrderByDescending(p => p.CompletedAt).Skip((page - 1) * pageSize).Take(pageSize + 1).ToListAsync(ct);
            bool conNua = ds.Count > pageSize;
            if (conNua)
            {
                ds.RemoveAt(ds.Count - 1);
            }

            return new PagedResponse<PayoutResponse>
            {
                Items = await TaoTrangAsync(ds, ct),
                Page = page,
                PageSize = pageSize,
                Total = (page - 1) * pageSize + ds.Count,
                HasMore = conNua,
            };
        }

        /// <summary>Admin da chuyen khoan xong → payout.completed: ledger ghi tien da roi he thong, bao nguoi nhan.</summary>
        public async Task<PayoutResponse> DaChuyenAsync(Guid id, string? maGiaoDich, Caller caller, CancellationToken ct)
        {
            Payout p = await LayAsync(id, ct);
            p.DaChuyen(caller.LayUserId(), maGiaoDich, _clock.GetUtcNow());
            _events.Phat(caller, new PayoutCompleted
            {
                WithdrawalId = p.Id,
                LabelerId = p.LabelerId,
                AmountVnd = p.AmountVnd,
                Provider = KenhChi,
                ProviderTxnId = p.ProviderTxnId!,
            });

            await LuuAsync(ct);
            _logger.LogInformation("Lenh chi {PayoutId} da chuyen ({So}d)", p.Id, p.AmountVnd);
            return TaoResponse(p);
        }

        /// <summary>Khong chuyen duoc → payout.failed: ledger tra lai toan bo vao vi nguoi nhan.</summary>
        public async Task<PayoutResponse> KhongChuyenDuocAsync(Guid id, string? lyDo, Caller caller, CancellationToken ct)
        {
            Payout p = await LayAsync(id, ct);
            p.KhongChuyenDuoc(caller.LayUserId(), lyDo, _clock.GetUtcNow());
            _events.Phat(caller, new PayoutFailed
            {
                WithdrawalId = p.Id,
                LabelerId = p.LabelerId,
                AmountVnd = p.AmountVnd,
                Reason = p.FailureReason!,
            });

            await LuuAsync(ct);
            _logger.LogInformation("Lenh chi {PayoutId} khong chuyen duoc", p.Id);
            return TaoResponse(p);
        }

        private async Task<Payout> LayAsync(Guid id, CancellationToken ct)
        {
            Payout? p = await _db.Payouts.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (p == null)
            {
                throw new NotFoundException("Không tìm thấy lệnh chi.");
            }

            return p;
        }

        private async Task LuuAsync(CancellationToken ct)
        {
            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new RuleViolationException("lenh_chi_da_chot", "Lệnh chi vừa được người khác xử lý. Tải lại trang.");
            }
            catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex, "ux_payouts_provider_txn"))
            {
                throw new RuleViolationException("ma_giao_dich_trung", "Mã giao dịch ngân hàng này đã được xác nhận cho lệnh chi khác.");
            }
        }

        /// <summary>Ghep trang thai khoa cua nguoi rut vao ca trang (mot truy van); khong doc duoc → trang thai null.</summary>
        private async Task<List<PayoutResponse>> TaoTrangAsync(List<Payout> trang, CancellationToken ct)
        {
            IReadOnlyDictionary<Guid, TrangThaiKhoaTaiKhoan>? bang = await GhepTrangThaiKhoa.LayChoTrangAsync(trang, _trangThai, ct);
            List<PayoutResponse> kq = new List<PayoutResponse>(trang.Count);
            foreach (Payout p in trang)
            {
                kq.Add(TaoResponse(p, GhepTrangThaiKhoa.Tra(p.LabelerId, bang)));
            }

            return kq;
        }

        private static PayoutResponse TaoResponse(Payout p, TrangThaiKhoaTaiKhoan? khoa = null)
        {
            return new PayoutResponse
            {
                Id = p.Id,
                LabelerId = p.LabelerId,
                AccountLocked = khoa == null ? null : khoa.BiKhoa,
                AccountLockReason = khoa == null || !khoa.BiKhoa ? null : khoa.LyDo,
                AmountVnd = p.AmountVnd,
                BankAccount = p.BankAccount,
                Status = p.Status,
                BankTxnRef = p.ProviderTxnId,
                FailureReason = p.FailureReason,
                ReviewedBy = p.ReviewedBy,
                CreatedAt = p.CreatedAt,
                CompletedAt = p.CompletedAt,
            };
        }
    }
}
