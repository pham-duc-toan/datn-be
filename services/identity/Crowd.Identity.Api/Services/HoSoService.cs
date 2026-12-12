using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Persistence;
using Crowd.BuildingBlocks.Settings;
using Crowd.BuildingBlocks.Storage;
using Crowd.Identity.Api.Dtos;
using Crowd.Identity.Api.Entities;
using Crowd.Identity.Api.Exceptions;
using Crowd.Identity.Api.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Crowd.Identity.Api.Services
{
    /// <summary>
    /// Ho so ca nhan (FC-05), ky nang (FL-01), anh dai dien, ho so cong khai (ten + anh + cap do
    /// + huy hieu de man hinh duyet nhan / bang xep hang hien nguoi gan thay vi chi labelerId).
    /// </summary>
    public sealed class HoSoService
    {
        public const int SoHoSoCongKhaiToiDa = 100;

        private static readonly HashSet<string> DuoiAnh = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".webp" };

        private readonly IdentityDbContext _db;
        private readonly IObjectStorage _kho;
        private readonly ISettings _settings;
        private readonly TimeProvider _clock;
        private readonly KhoaDuLieu _khoa;

        public HoSoService(IdentityDbContext db, KhoAnhDaiDien kho, ISettings settings, TimeProvider clock, KhoaDuLieu khoa)
        {
            if (khoa == null)
            {
                throw new ArgumentNullException(nameof(khoa));
            }

            _khoa = khoa;

            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (kho == null)
            {
                throw new ArgumentNullException(nameof(kho));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            _db = db;
            _kho = kho.Kho;
            _settings = settings;
            _clock = clock;
        }

        public async Task<ProfileResponse> CuaToiAsync(Guid userId, CancellationToken ct)
        {
            User u = await LayAsync(userId, ct);
            await DamBaoMaNguoiXemAsync(u, ct);
            return await TaoResponseAsync(u);
        }

        /// <summary>
        /// Tai khoan tao truoc C24 chua co ma nguoi xem → tinh va luu luc dung toi ho so lan dau (mot UPDATE theo khoa chinh,
        /// khong quet bang). Trung ma (hiem) thi tinh lai lan sau; hai request cung luc: ben thua doc lai ma ben thang.
        /// </summary>
        private async Task DamBaoMaNguoiXemAsync(User u, CancellationToken ct)
        {
            if (u.ViewerCode != null)
            {
                return;
            }

            for (int lanThu = 0; lanThu <= MaNguoiXem.SoLanThuToiDa; lanThu++)
            {
                u.DatMaNguoiXem(_khoa.TinhMaNguoiXem(u.Id, lanThu));
                try
                {
                    await _db.SaveChangesAsync(ct);
                    return;
                }
                catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex, "ux_users_viewer_code"))
                {
                    // Trung ma voi tai khoan khac: thuc the van o trang thai Modified, vong sau gan ma moi roi luu lai.
                }
            }

            throw new InvalidOperationException("Khong sinh duoc ma nguoi xem khong trung sau " + MaNguoiXem.SoLanThuToiDa + " lan thu.");
        }

        public async Task<ProfileResponse> CapNhatAsync(Guid userId, UpdateProfileRequest body, CancellationToken ct)
        {
            if (body == null)
            {
                throw new ArgumentNullException(nameof(body));
            }

            User u = await LayAsync(userId, ct);
            u.CapNhatHoSo(body.DisplayName ?? string.Empty, body.Bio);
            if (body.Username != null && User.ChuanHoaUsername(body.Username) != u.Username)
            {
                string moi = User.ChuanHoaUsername(body.Username);
                u.DoiUsername(moi);
                if (await _db.Users.AnyAsync(x => x.Username == moi && x.Id != userId, ct))
                {
                    throw new RuleViolationException("username_da_ton_tai", "Username “" + moi + "” đã có người dùng — chọn tên khác.");
                }
            }

            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex, "ux_users_username"))
            {
                throw new RuleViolationException("username_da_ton_tai", "Username vừa có người khác chọn — chọn tên khác.");
            }

            return await TaoResponseAsync(u);
        }

        /// <summary>Xin link PUT anh dai dien. Key nam duoi thu muc cua chinh nguoi dung.</summary>
        public async Task<AvatarUploadResponse> XinLinkAvatarAsync(Guid userId, AvatarUploadRequest body)
        {
            if (body == null)
            {
                throw new ArgumentNullException(nameof(body));
            }

            string ten = Path.GetFileName((body.FileName ?? string.Empty).Trim());
            string duoi = Path.GetExtension(ten);
            if (ten.Length == 0 || ten.Length > 200 || !DuoiAnh.Contains(duoi))
            {
                throw new InvalidValueException("file_khong_hop_le", "Ảnh đại diện phải là .png, .jpg hoặc .webp.");
            }

            long toiDa = _settings.SoLon(SettingKeys.IdentityAvatarMaxBytes);
            if (body.SizeBytes <= 0 || body.SizeBytes > toiDa)
            {
                throw new InvalidValueException("file_qua_lon", "Ảnh đại diện tối đa " + toiDa + " byte.");
            }

            string key = userId + "/" + Guid.CreateVersion7() + duoi.ToLowerInvariant();
            return new AvatarUploadResponse
            {
                Key = key,
                UploadUrl = await _kho.TaoLinkTaiLenAsync(key),
                Method = "PUT",
                ExpiresAt = _clock.GetUtcNow() + _settings.ThoiGian(SettingKeys.UploadLinkTtl),
            };
        }

        /// <summary>
        /// Gan anh vua tai len (key phai thuoc thu muc cua chinh minh va file THAT SU co trong kho,
        /// dung kich thuoc). key null → go anh.
        /// </summary>
        public async Task<ProfileResponse> DatAvatarAsync(Guid userId, string? key, CancellationToken ct)
        {
            User u = await LayAsync(userId, ct);

            if (key != null)
            {
                if (!key.StartsWith(userId + "/", StringComparison.Ordinal) || key.Length > 300 || key.Contains("..", StringComparison.Ordinal))
                {
                    throw new InvalidValueException("key_khong_hop_le", "Ảnh đại diện không thuộc tài khoản này.");
                }

                ThongTinFile? file = await _kho.ThongTinAsync(key, ct);
                if (file == null)
                {
                    throw new RuleViolationException("chua_tai_anh", "Chưa tải ảnh lên (link đã cấp nhưng chưa có file).");
                }

                if (file.SizeBytes > _settings.SoLon(SettingKeys.IdentityAvatarMaxBytes))
                {
                    throw new InvalidValueException("file_qua_lon", "Ảnh đại diện vượt kích thước cho phép.");
                }
            }

            u.DatAvatar(key);
            await _db.SaveChangesAsync(ct);
            return await TaoResponseAsync(u);
        }

        /// <summary>Ho so cong khai cua nhieu nguoi mot luc (man hinh duyet nhan, bang xep hang). Id la thi bo qua.</summary>
        public async Task<IReadOnlyList<PublicProfileResponse>> CongKhaiAsync(IReadOnlyList<Guid> ids, CancellationToken ct)
        {
            if (ids == null)
            {
                throw new ArgumentNullException(nameof(ids));
            }

            List<Guid> ds = ids.Distinct().ToList();
            if (ds.Count == 0)
            {
                return new List<PublicProfileResponse>();
            }

            if (ds.Count > SoHoSoCongKhaiToiDa)
            {
                throw new InvalidValueException("qua_nhieu_id", "Tối đa " + SoHoSoCongKhaiToiDa + " id mỗi lần.");
            }

            List<User> users = await _db.Users.AsNoTracking().Where(u => ds.Contains(u.Id)).ToListAsync(ct);
            Dictionary<Guid, int> cap = await _db.ThongKeLabelers.AsNoTracking()
                .Where(t => ds.Contains(t.UserId)).ToDictionaryAsync(t => t.UserId, t => t.Level, ct);
            List<HuyHieuDaDat> huyHieu = await _db.HuyHieuDaDats.AsNoTracking()
                .Where(h => ds.Contains(h.UserId)).ToListAsync(ct);

            List<PublicProfileResponse> kq = new List<PublicProfileResponse>();
            foreach (User u in users)
            {
                int capDo;
                kq.Add(new PublicProfileResponse
                {
                    UserId = u.Id,
                    Username = u.Username,
                    DisplayName = u.DisplayName,
                    AvatarUrl = await LinkAvatarAsync(u.AvatarKey),
                    Level = cap.TryGetValue(u.Id, out capDo) ? capDo : 1,
                    Badges = TaoHuyHieu(huyHieu.Where(h => h.UserId == u.Id)),
                });
            }

            return kq;
        }

        // Thay ma the ngay trong CSDL (Q12, tong-hop-dlq muc 4): da co ma moi thi chi bo ma cu (khong trung), chua co
        // thi thay tai cho. Hai cau rieng (ten cot co dinh, khong ghep chuoi).
        private const string GopLinhVucSql =
            "UPDATE users SET skill_domains = CASE WHEN skill_domains @> ARRAY[{1}]::text[] "
            + "THEN array_remove(skill_domains, {0}) ELSE array_replace(skill_domains, {0}, {1}) END "
            + "WHERE skill_domains @> ARRAY[{0}]::text[]";

        private const string GopNgonNguSql =
            "UPDATE users SET skill_languages = CASE WHEN skill_languages @> ARRAY[{1}]::text[] "
            + "THEN array_remove(skill_languages, {0}) ELSE array_replace(skill_languages, {0}, {1}) END "
            + "WHERE skill_languages @> ARRAY[{0}]::text[]";

        /// <summary>
        /// tag.merged: doi ma the cu sang ma moi trong ho so ky nang cua moi nguoi dang gan — MOT cau UPDATE chay trong
        /// CSDL (Q12): truoc day nap moi nguoi co the vao bo nho roi sua tung nguoi, vai tram nghin labeler thi het bo
        /// nho / qua han, thu lai hong y nhu cu roi vao DLQ. Chay trong transaction cua consumer (IdempotencyGuard) nen
        /// van chi mot lan. Tra so tai khoan da doi.
        /// </summary>
        public async Task<int> GopTheAsync(string loai, string maCu, string maMoi, CancellationToken ct)
        {
            if (string.Equals(maCu, maMoi, StringComparison.Ordinal))
            {
                return 0;
            }

            if (loai == Crowd.BuildingBlocks.Tags.MaThe.NgonNgu)
            {
                return await _db.Database.ExecuteSqlRawAsync(GopNgonNguSql, new object[] { maCu, maMoi }, ct);
            }

            if (loai == Crowd.BuildingBlocks.Tags.MaThe.LinhVuc)
            {
                return await _db.Database.ExecuteSqlRawAsync(GopLinhVucSql, new object[] { maCu, maMoi }, ct);
            }

            return 0;
        }

        /// <summary>
        /// Goi y username khi go (o moi labeler, danh sach uu tien / chan): username BAT DAU bang q, tai khoan dang
        /// hoat dong, co vai tro labeler. Chi tra thong tin cong khai (nhu /users/public), toi da 10 dong.
        /// </summary>
        public async Task<IReadOnlyList<PublicProfileResponse>> GoiYUsernameAsync(string? q, int limit, CancellationToken ct)
        {
            string dau = (q ?? "").Trim().TrimStart('@').ToLowerInvariant();
            if (dau.Length == 0)
            {
                return new List<PublicProfileResponse>();
            }

            if (dau.Length > 30)
            {
                throw new InvalidValueException("gia_tri_khong_hop_le", "Từ khoá tìm username tối đa 30 ký tự.");
            }

            int soDong = limit <= 0 ? 8 : Math.Min(limit, 10);
            List<Guid> ids = await _db.Users.AsNoTracking()
                .Where(u => u.Status == UserStatus.Active
                    && u.Username.StartsWith(dau)
                    && EF.Property<List<string>>(u, "_roles").Contains("labeler"))
                .OrderBy(u => u.Username)
                .Take(soDong)
                .Select(u => u.Id)
                .ToListAsync(ct);

            IReadOnlyList<PublicProfileResponse> hoSo = await CongKhaiAsync(ids, ct);
            return hoSo.OrderBy(h => h.Username, StringComparer.Ordinal).ToList();
        }

        public async Task<string?> LinkAvatarAsync(string? key)
        {
            if (key == null)
            {
                return null;
            }

            return await _kho.TaoLinkXemAsync(key);
        }

        public static List<BadgeDto> TaoHuyHieu(IEnumerable<HuyHieuDaDat> ds)
        {
            List<BadgeDto> kq = new List<BadgeDto>();
            foreach (HuyHieuDaDat h in ds.OrderByDescending(x => x.AwardedAt))
            {
                HuyHieu? dinhNghia = CapDo.Tim(h.Badge);
                kq.Add(new BadgeDto { Code = h.Badge, Name = dinhNghia == null ? h.Badge : dinhNghia.Ten, AwardedAt = h.AwardedAt });
            }

            return kq;
        }

        private async Task<ProfileResponse> TaoResponseAsync(User u)
        {
            return new ProfileResponse
            {
                UserId = u.Id,
                Email = u.Email,
                Username = u.Username,
                EmailVerified = u.DaXacThucEmail,
                DisplayName = u.DisplayName,
                Bio = u.Bio,
                AvatarUrl = await LinkAvatarAsync(u.AvatarKey),
                Roles = u.Roles,
                CreatedAt = u.CreatedAt,
                ViewerCode = u.ViewerCode,
            };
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
    }
}
