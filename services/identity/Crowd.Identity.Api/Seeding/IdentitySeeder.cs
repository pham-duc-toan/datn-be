using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Identity.Api.Entities;
using Crowd.Identity.Api.Persistence;
using Crowd.Identity.Api.Services;
using Crowd.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Crowd.Identity.Api.Seeding
{
    /// <summary>
    /// Seed TAI KHOAN cua kich ban (KichBanSeed.Users) — gom ca admin, thu
    /// khong the tao qua /auth/register (form dang ky chan tu cap quyen admin).
    ///
    /// Di qua dung User.Tao + MatKhauService.Bam nhu luong dang ky that, chi
    /// khac: ID tat dinh (de cac service khac khop) va KHONG phat user.registered
    /// (khong co email that nao de gui).
    /// </summary>
    public sealed class IdentitySeeder
    {
        private readonly IdentityDbContext _db;
        private readonly MatKhauService _matKhau;
        private readonly KhoaDuLieu _khoa;
        private readonly TimeProvider _clock;
        private readonly ILogger<IdentitySeeder> _logger;

        public IdentitySeeder(IdentityDbContext db, MatKhauService matKhau, KhoaDuLieu khoa, TimeProvider clock, ILogger<IdentitySeeder> logger)
        {
            if (khoa == null)
            {
                throw new ArgumentNullException(nameof(khoa));
            }

            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (matKhau == null)
            {
                throw new ArgumentNullException(nameof(matKhau));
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
            _matKhau = matKhau;
            _khoa = khoa;
            _clock = clock;
            _logger = logger;
        }

        public async Task ChayAsync(CancellationToken ct)
        {
            // Dau moc: admin seed da co → da seed roi, khong lam gi (chay lai an toan).
            Guid adminId = KichBanSeed.User("admin").Id;
            if (await _db.Users.AnyAsync(u => u.Id == adminId, ct))
            {
                _logger.LogInformation("Seed identity: da co du lieu seed — bo qua");
                await DamBaoXacMinhNguoiThueSeedAsync(ct);
                return;
            }

            DateTimeOffset lucTao = _clock.GetUtcNow() - TimeSpan.FromDays(10);
            int soTao = 0;

            HashSet<string> daDung = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> daDungMa = new HashSet<string>(StringComparer.Ordinal);
            foreach (SeedUser su in KichBanSeed.Users)
            {
                string email = User.ChuanHoaEmail(su.Email);

                // Email da bi dang ky tay tu truoc (khac ID) → UNIQUE email se chan.
                // Bo qua tai khoan nay thay vi lam hong ca lan seed.
                if (await _db.Users.AnyAsync(u => u.Email == email, ct))
                {
                    _logger.LogWarning("Seed identity: email {Email} da ton tai voi ID khac — bo qua tai khoan nay", email);
                    continue;
                }

                // Username tu sinh tu email; trung (vd hai email cung phan truoc "@") thi them so.
                string goc = User.UsernameTuEmail(email);
                string username = goc;
                for (int i = 2; daDung.Contains(username) || await _db.Users.AnyAsync(u => u.Username == username, ct); i++)
                {
                    username = goc + i;
                }

                daDung.Add(username);
                User user = User.Tao(email, username, su.DisplayName, su.Roles, lucTao);
                SeedIds.GanId(user, su.Id);
                user.DatPasswordHash(_matKhau.Bam(user, KichBanSeed.MatKhauChung));
                // Tai khoan seed da xac thuc email san (FC-01): kich ban demo rut tien / publish duoc ngay.
                user.XacThucEmail(lucTao);

                // Ma nguoi xem (C24): tat dinh tu id; trung ma voi tai khoan khac (da luu hoac vua them) thi tinh lai lan sau.
                string maNguoiXem = _khoa.TinhMaNguoiXem(user.Id, 0);
                for (int lanThu = 1;
                     daDungMa.Contains(maNguoiXem) || await _db.Users.AnyAsync(u => u.ViewerCode == maNguoiXem, ct);
                     lanThu++)
                {
                    maNguoiXem = _khoa.TinhMaNguoiXem(user.Id, lanThu);
                }

                daDungMa.Add(maNguoiXem);
                user.DatMaNguoiXem(maNguoiXem);

                _db.Users.Add(user);
                soTao = soTao + 1;

                // Labeler seed co the da co bai dat (project seed): xep vao hang cho tinh cap — CapDoWorker doc so
                // cau duoc chap nhan qua gRPC tu project-svc (3.24), cap / huy hieu khop voi bang xep hang.
                if (su.Roles.Contains("labeler"))
                {
                    _db.HangChoTinhCaps.Add(HangChoTinhCap.Tao(su.Id, lucTao));
                }
            }

            SeedOutbox.BoEventChuaGui(_db);
            await _db.SaveChangesAsync(ct);

            _logger.LogInformation(
                "Seed identity: tao {SoTao} tai khoan, mat khau chung '{MatKhau}'",
                soTao,
                KichBanSeed.MatKhauChung);

            await DamBaoXacMinhNguoiThueSeedAsync(ct);
        }

        /// <summary>
        /// Nguoi thue seed da XAC MINH DANH TINH san (CCCD, kien truc 3.50) — kich ban demo publish duoc ngay. So CCCD gia
        /// tat dinh theo thu tu (khong trung nhau, khong trung nguoi that vi ma tinh 000 khong ton tai); chi luu ban bam co
        /// khoa + 4 so cuoi nhu luong that. Chay ca khi tai khoan da seed tu truoc.
        /// </summary>
        private async Task DamBaoXacMinhNguoiThueSeedAsync(CancellationToken ct)
        {
            DateTimeOffset luc = _clock.GetUtcNow() - TimeSpan.FromDays(10);
            int soTao = 0;
            int thuTu = 0;

            foreach (SeedUser su in KichBanSeed.Users)
            {
                if (!su.Roles.Contains("business"))
                {
                    continue;
                }

                thuTu = thuTu + 1;
                if (await _db.XacMinhDanhTinhs.AnyAsync(x => x.UserId == su.Id, ct)
                    || !await _db.Users.AnyAsync(u => u.Id == su.Id, ct))
                {
                    continue;
                }

                string soCccd = "000" + thuTu.ToString("D9", System.Globalization.CultureInfo.InvariantCulture);
                DateOnly ngaySinh = new DateOnly(1985 + (thuTu % 15), 1 + (thuTu % 12), 1 + (thuTu % 28));
                _db.XacMinhDanhTinhs.Add(XacMinhDanhTinh.TaoDaXacMinh(
                    su.Id, su.DisplayName, ngaySinh, _khoa.BamCoKhoa(soCccd), soCccd.Substring(soCccd.Length - 4), luc));
                soTao = soTao + 1;
            }

            if (soTao > 0)
            {
                await _db.SaveChangesAsync(ct);
                _logger.LogInformation("Seed identity: {SoTao} nguoi thue da xac minh danh tinh", soTao);
            }
        }
    }
}
