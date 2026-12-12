using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Messaging;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Crowd.Contracts.Identity;
using Crowd.Identity.Api.Dtos;
using Crowd.Identity.Api.Entities;
using Crowd.Identity.Api.Exceptions;
using Crowd.Identity.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Identity.Api.Services
{
    /// <summary>
    /// Admin khoa / mo tai khoan (FM-01). Khoa:
    ///   - dang nhap bi tu choi (AuthService da kiem UserStatus.Blocked);
    ///   - THU HOI moi refresh token → khong lam moi duoc phien; access token con song toi
    ///     het han (15 phut) — cac service khac chan som hon qua user.blocked;
    ///   - phat user.blocked: project-svc huy bai dang lam + chan mo bai, notification bao (ledger hoi truc tiep luc rut).
    /// Khong cho khoa admin (tranh tu khoa het quyen quan tri).
    /// </summary>
    public sealed class TaiKhoanAdminService
    {
        private readonly IdentityDbContext _db;
        private readonly IOutboxWriter _outbox;
        private readonly TimeProvider _clock;
        private readonly PhienService _phien;

        public TaiKhoanAdminService(IdentityDbContext db, IOutboxWriter outbox, TimeProvider clock, PhienService phien)
        {
            if (phien == null)
            {
                throw new ArgumentNullException(nameof(phien));
            }

            _phien = phien;

            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (outbox == null)
            {
                throw new ArgumentNullException(nameof(outbox));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            _db = db;
            _outbox = outbox;
            _clock = clock;
        }

        public async Task<PagedResponse<AdminUserResponse>> DanhSachAsync(
            string? tim, string? vaiTro, string? trangThai, int page, int pageSize, CancellationToken ct)
        {
            int trang = page < 1 ? 1 : page;
            int co = pageSize < 1 || pageSize > 100 ? 20 : pageSize;

            IQueryable<User> q = _db.Users.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(tim))
            {
                // ILIKE cua Postgres: khong phan biet hoa thuong, chay trong DB. Escape ky tu dai dien.
                string mau = "%" + tim.Trim().Replace("\\", "\\\\", StringComparison.Ordinal)
                    .Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
                q = q.Where(u => EF.Functions.ILike(u.Email, mau) || EF.Functions.ILike(u.Username, mau) || EF.Functions.ILike(u.DisplayName, mau));
            }

            if (!string.IsNullOrWhiteSpace(vaiTro))
            {
                string v = vaiTro.Trim();
                q = q.Where(u => EF.Property<List<string>>(u, "_roles").Contains(v));
            }

            if (!string.IsNullOrWhiteSpace(trangThai))
            {
                UserStatus s;
                if (!Enum.TryParse(trangThai, true, out s))
                {
                    throw new InvalidValueException("trang_thai_khong_hop_le", "status: active | blocked.");
                }

                q = q.Where(u => u.Status == s);
            }

            int tong = await q.CountAsync(ct);
            List<User> ds = await q.OrderByDescending(u => u.CreatedAt).Skip((trang - 1) * co).Take(co).ToListAsync(ct);

            List<Guid> ids = ds.Select(u => u.Id).ToList();
            Dictionary<Guid, VerificationStatus> xacMinh = await _db.XacMinhDanhTinhs.AsNoTracking()
                .Where(p => ids.Contains(p.UserId))
                .ToDictionaryAsync(p => p.UserId, p => p.Status, ct);

            List<AdminUserResponse> items = new List<AdminUserResponse>();
            foreach (User u in ds)
            {
                items.Add(TaoResponse(u, xacMinh));
            }

            return new PagedResponse<AdminUserResponse> { Items = items, Page = trang, PageSize = co, Total = tong };
        }

        /// <summary>
        /// Admin tra ma nguoi xem doc tren anh / video lo ra ngoai → tai khoan (C24). MOT lan doc theo chi muc unique
        /// ux_users_viewer_code, khong quet bang.
        /// </summary>
        public async Task<AdminUserResponse> TraMaNguoiXemAsync(string? ma, CancellationToken ct)
        {
            string? chuan = MaNguoiXem.ChuanHoa(ma);
            if (chuan == null)
            {
                throw new InvalidValueException("ma_khong_hop_le", "Mã người xem gồm đúng 8 ký tự chữ và số (không có chữ O, I và số 0, 1).");
            }

            User? u = await _db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.ViewerCode == chuan, ct);
            if (u == null)
            {
                throw new NotFoundException("Không có tài khoản nào mang mã này.");
            }

            return await TaoResponseAsync(u, ct);
        }

        public async Task<AdminUserResponse> KhoaAsync(Guid userId, string? lyDo, Caller caller, CancellationToken ct)
        {
            string ly = (lyDo ?? string.Empty).Trim();
            if (ly.Length == 0 || ly.Length > 1000)
            {
                throw new InvalidValueException("thieu_ly_do", "Khoá tài khoản phải ghi lý do (tối đa 1000 ký tự).");
            }

            User u = await LayAsync(userId, ct);
            if (u.Roles.Contains("admin"))
            {
                throw new RuleViolationException("khong_khoa_admin", "Không khoá được tài khoản admin.");
            }

            var tx = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                if (await KhoaKhongLuuAsync(u, ly, caller, ct))
                {
                    await _db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                }
            }
            finally
            {
                await tx.DisposeAsync();
            }

            return await TaoResponseAsync(u, ct);
        }

        /// <summary>
        /// He thong tu khoa (vd admin xac nhan ho so gian lan o quality-svc → fraud.case_confirmed).
        /// Goi tu consumer nen KHONG SaveChanges. Tai khoan admin / khong ton tai: bo qua (khong nem loi
        /// — nem loi thi message quay vong vao DLQ ma khong sua duoc gi).
        /// </summary>
        public async Task KhoaTuHeThongAsync(Guid userId, string lyDo, Caller caller, CancellationToken ct)
        {
            User? u = await _db.Users.FirstOrDefaultAsync(x => x.Id == userId, ct);
            if (u == null || u.Roles.Contains("admin"))
            {
                return;
            }

            string ly = lyDo.Length > 1000 ? lyDo.Substring(0, 1000) : lyDo;
            await KhoaKhongLuuAsync(u, ly, caller, ct);
        }

        /// <summary>Khoa + thu hoi moi phien (gateway chan ca access token dang song) + phat user.blocked. Khong luu.</summary>
        private async Task<bool> KhoaKhongLuuAsync(User u, string lyDo, Caller caller, CancellationToken ct)
        {
            DateTimeOffset bayGio = _clock.GetUtcNow();
            if (!u.Khoa(lyDo, bayGio))
            {
                return false;
            }

            await _phien.ThuHoiTatCaAsync(u.Id, "blocked", caller, bayGio, ct);
            Phat(caller, new UserBlocked { UserId = u.Id, Reason = lyDo });
            return true;
        }

        public async Task<AdminUserResponse> MoKhoaAsync(Guid userId, Caller caller, CancellationToken ct)
        {
            User u = await LayAsync(userId, ct);
            if (u.MoKhoa())
            {
                Phat(caller, new UserUnblocked { UserId = userId });
                await _db.SaveChangesAsync(ct);
            }

            return await TaoResponseAsync(u, ct);
        }

        private async Task<User> LayAsync(Guid userId, CancellationToken ct)
        {
            User? u = await _db.Users.FirstOrDefaultAsync(x => x.Id == userId, ct);
            if (u == null)
            {
                throw new NotFoundException("Không tìm thấy tài khoản.");
            }

            return u;
        }

        private void Phat<TPayload>(Caller caller, TPayload payload)
            where TPayload : class, IEventPayload
        {
            _outbox.Enqueue(EventEnvelope.Create(
                producer: "identity-svc",
                correlationId: caller.CorrelationId,
                payload: payload,
                causationId: caller.CausationId,
                actor: caller.TaoActor()));
        }

        private async Task<AdminUserResponse> TaoResponseAsync(User u, CancellationToken ct)
        {
            Dictionary<Guid, VerificationStatus> xacMinh = await _db.XacMinhDanhTinhs.AsNoTracking()
                .Where(p => p.UserId == u.Id)
                .ToDictionaryAsync(p => p.UserId, p => p.Status, ct);
            return TaoResponse(u, xacMinh);
        }

        private static AdminUserResponse TaoResponse(User u, Dictionary<Guid, VerificationStatus> xacMinh)
        {
            VerificationStatus s;
            string? trangThaiXacMinh = null;
            if (xacMinh.TryGetValue(u.Id, out s))
            {
                trangThaiXacMinh = XacMinhDanhTinhService.TenTrangThai(s);
            }

            return new AdminUserResponse
            {
                Username = u.Username,
                UserId = u.Id,
                Email = u.Email,
                DisplayName = u.DisplayName,
                Roles = u.Roles,
                Status = u.Status == UserStatus.Blocked ? "blocked" : "active",
                BlockedAt = u.BlockedAt,
                BlockedReason = u.BlockedReason,
                IdentityStatus = trangThaiXacMinh,
                CreatedAt = u.CreatedAt,
            };
        }
    }
}
