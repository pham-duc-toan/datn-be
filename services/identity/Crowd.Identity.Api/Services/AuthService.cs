using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Crowd.BuildingBlocks.Auth.Jwt;
using Crowd.BuildingBlocks.Messaging;
using Crowd.BuildingBlocks.Persistence;
using Crowd.BuildingBlocks.Persistence.Outbox;
using Crowd.BuildingBlocks.Settings;
using Crowd.Contracts.Identity;
using Crowd.Identity.Api.Dtos;
using Crowd.Identity.Api.Entities;
using Crowd.Identity.Api.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Crowd.Identity.Api.Services
{
    /// <summary>
    /// Nghiep vu dang ky, dang nhap, lam moi token, dang xuat.
    ///
    /// Dang ky SCOPED — cung vong doi voi IdentityDbContext va IOutboxWriter
    /// (moi request mot ban).
    ///
    /// Dau vao da duoc controller kiem hinh dang (AuthRequestValidator) truoc
    /// khi toi day; service chi lo nghiep vu.
    /// </summary>
    public sealed class AuthService
    {
        private readonly IdentityDbContext _db;
        private readonly IOutboxWriter _outbox;
        private readonly MatKhauService _matKhau;
        private readonly TokenIssuer _tokenIssuer;
        private readonly MaTaiKhoanService _maTaiKhoan;
        private readonly TimeProvider _clock;
        private readonly ILogger<AuthService> _logger;
        private readonly KhoaDuLieu _khoa;
        private readonly ISettings _settings;
        private readonly NguonUyTin _uyTin;

        public AuthService(
            IdentityDbContext db,
            IOutboxWriter outbox,
            MatKhauService matKhau,
            TokenIssuer tokenIssuer,
            MaTaiKhoanService maTaiKhoan,
            TimeProvider clock,
            ILogger<AuthService> logger,
            KhoaDuLieu khoa,
            ISettings settings,
            NguonUyTin uyTin)
        {
            if (uyTin == null)
            {
                throw new ArgumentNullException(nameof(uyTin));
            }

            _uyTin = uyTin;

            if (khoa == null)
            {
                throw new ArgumentNullException(nameof(khoa));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            _khoa = khoa;
            _settings = settings;

            if (maTaiKhoan == null)
            {
                throw new ArgumentNullException(nameof(maTaiKhoan));
            }

            _maTaiKhoan = maTaiKhoan;

            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (outbox == null)
            {
                throw new ArgumentNullException(nameof(outbox));
            }

            if (matKhau == null)
            {
                throw new ArgumentNullException(nameof(matKhau));
            }

            if (tokenIssuer == null)
            {
                throw new ArgumentNullException(nameof(tokenIssuer));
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
            _outbox = outbox;
            _matKhau = matKhau;
            _tokenIssuer = tokenIssuer;
            _clock = clock;
            _logger = logger;
        }

        // =====================================================================
        // DANG KY
        // =====================================================================

        public async Task<DangKyKetQua> DangKyAsync(
            RegisterRequest body,
            Guid correlationId,
            CancellationToken ct)
        {
            if (body == null)
            {
                throw new ArgumentNullException(nameof(body));
            }

            string email = User.ChuanHoaEmail(body.Email!);

            // DUONG NHANH: bao loi dep ngay. Khong phai co che chan trung —
            // UNIQUE tren cot email moi la thu chan that (xem catch ben duoi).
            bool daCo = await _db.Users.AnyAsync(u => u.Email == email, ct);
            if (daCo)
            {
                return DangKyKetQua.EmailDaTonTai();
            }

            string username = User.ChuanHoaUsername(body.Username);
            if (await _db.Users.AnyAsync(u => u.Username == username, ct))
            {
                return DangKyKetQua.UsernameDaTonTai();
            }

            List<string> vaiTro = body.Roles!.Distinct(StringComparer.Ordinal).ToList();

            User user = User.Tao(email, username, body.DisplayName!.Trim(), vaiTro, _clock.GetUtcNow());
            user.DatPasswordHash(_matKhau.Bam(user, body.Password!));

            // So thich chon MOT LAN luc dang ky (3.38) — chi labeler (validator da chan vai tro khac). The sai dinh dang
            // → InvalidValueException (400) truoc khi luu.
            if (body.Skills != null && vaiTro.Contains(CrowdRoles.Labeler))
            {
                user.CapNhatKyNang(
                    body.Skills.Domains ?? Array.Empty<string>(),
                    body.Skills.Languages ?? Array.Empty<string>(),
                    body.Skills.Modalities ?? Array.Empty<string>());
            }

            _db.Users.Add(user);

            // Phat user.registered trong CUNG transaction voi viec tao tai khoan.
            // Tai khoan co ma event mat -> khong ai gui email xac thuc.
            // Event co ma tai khoan khong -> email gui cho mot nguoi khong ton tai.
            // Outbox dam bao khong co truong hop nao trong hai truong hop do.
            UserRegistered ruot = new UserRegistered
            {
                UserId = user.Id,
                Email = user.Email,
                DisplayName = user.DisplayName,
                Roles = vaiTro,
                // v2 (3.39): the so thich da chuan hoa — reco-svc khoi tao bo dem so thich, sau do tu hoc tu hanh vi.
                Domains = user.Domains,
                Languages = user.Languages,
                Modalities = user.Modalities,
            };

            // actor = null: truoc khi dang ky thanh cong thi chua co danh tinh nao
            // de gan hanh dong nay vao.
            _outbox.Enqueue(EventEnvelope.Create(
                producer: "identity-svc",
                correlationId: correlationId,
                payload: ruot));

            // Gui link xac thuc email (FC-01) cung transaction. Chua co danh tinh nen dung Caller he thong
            // chi de mang correlationId.
            await _maTaiKhoan.GuiXacThucEmailAsync(user, Caller.HeThong(correlationId, null), ct);

            // Ma nguoi xem (C24): tat dinh tu id; trung ma (hiem, 2^40 ma) thi UNIQUE ux_users_viewer_code chan → tinh lai
            // voi lan thu ke tiep. Thuc the van o trang thai Added sau khi SaveChanges loi nen goi lai duoc.
            int lanThu = 0;
            while (true)
            {
                user.DatMaNguoiXem(_khoa.TinhMaNguoiXem(user.Id, lanThu));
                try
                {
                    await _db.SaveChangesAsync(ct);
                    break;
                }
                catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex, "ux_users_viewer_code") && lanThu < MaNguoiXem.SoLanThuToiDa)
                {
                    lanThu = lanThu + 1;
                }
                catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex, "ux_users_email"))
                {
                    // Hai nguoi dang ky cung email trong cung mot khoanh khac: ca hai
                    // lot qua AnyAsync o tren, database chon ra mot nguoi.
                    return DangKyKetQua.EmailDaTonTai();
                }
                catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex, "ux_users_username"))
                {
                    return DangKyKetQua.UsernameDaTonTai();
                }
            }

            return DangKyKetQua.ThanhCong(user.Id);
        }

        // =====================================================================
        // DANG NHAP
        // =====================================================================

        public async Task<DangNhapKetQua> DangNhapAsync(LoginRequest body, CancellationToken ct)
        {
            if (body == null)
            {
                throw new ArgumentNullException(nameof(body));
            }

            // Dang nhap bang email HOAC username: co "@" o giua la email; "@ten" (go kem @ dau) van la username.
            string dinhDanh = body.Email!.Trim();
            User? user;
            if (dinhDanh.IndexOf('@', 1) > 0)
            {
                string email = User.ChuanHoaEmail(dinhDanh);
                user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
            }
            else
            {
                string username = User.ChuanHoaUsername(dinhDanh);
                user = await _db.Users.FirstOrDefaultAsync(u => u.Username == username, ct);
            }

            if (user == null)
            {
                // Van ton du thoi gian nhu khi kiem mat khau that — xem KiemGia().
                _matKhau.KiemGia(body.Password!);
                return DangNhapKetQua.SaiThongTin();
            }

            PasswordVerificationResult ketQua = _matKhau.Kiem(user, body.Password!);

            if (ketQua == PasswordVerificationResult.Failed)
            {
                return DangNhapKetQua.SaiThongTin();
            }

            // Bao "bi khoa" SAU khi mat khau dung, khong phai truoc. Nguoi da
            // biet mat khau thi biet tai khoan ton tai roi — khong lo them gi.
            if (user.Status == UserStatus.Blocked)
            {
                return DangNhapKetQua.BiKhoa();
            }

            // Thuat toan bam da nang cap (vd tang so vong) — tien tay bam lai theo
            // chuan moi, trong luc dang co mat khau goc trong tay.
            if (ketQua == PasswordVerificationResult.SuccessRehashNeeded)
            {
                user.DatPasswordHash(_matKhau.Bam(user, body.Password!));
            }

            // 2FA (FC-04): mat khau dung moi qua MOT lop. Chua cap token — tra ma thu thach, client gui
            // kem ma 6 so o POST /auth/2fa/verify. Thu thach song ngan va gioi han so lan sai.
            bool batHaiLop = await _db.HaiLops.AnyAsync(h => h.UserId == user.Id && h.EnabledAt != null, ct);
            if (batHaiLop)
            {
                TimeSpan song = _settings.ThoiGian(SettingKeys.IdentityTwoFactorChallengeTtl);
                string thuThach = await _maTaiKhoan.PhatThuThachHaiLopAsync(user.Id, song, ct);
                await _db.SaveChangesAsync(ct);

                return DangNhapKetQua.CanHaiLop(new TwoFactorChallengeResponse
                {
                    TwoFactorRequired = true,
                    ChallengeToken = thuThach,
                    ExpiresIn = (int)song.TotalSeconds,
                });
            }

            // Moi lan dang nhap mo mot PHIEN moi (mot dong login_sessions).
            TokenResponse cap = await MoPhienAsync(user, ct);

            await _db.SaveChangesAsync(ct);

            return DangNhapKetQua.ThanhCong(cap);
        }

        // =====================================================================
        // DANG NHAP — BUOC 2: MA 2FA (FC-04)
        // =====================================================================

        /// <summary>
        /// Doi ma thu thach + ma 6 so (hoac ma du phong) lay cap token. Khoa dong thu thach (FOR UPDATE)
        /// de hai request do ma song song khong vuot gioi han so lan sai.
        /// </summary>
        public async Task<XacThucHaiLopKetQua> XacThucHaiLopAsync(string? thuThachGoc, string? ma, string? maDuPhong, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(thuThachGoc) || thuThachGoc.Length > 200)
            {
                return XacThucHaiLopKetQua.Loi(XacThucHaiLopTrangThai.ThuThachKhongHopLe);
            }

            DateTimeOffset bayGio = _clock.GetUtcNow();
            string hash = TokenIssuer.BamRefreshToken(thuThachGoc);
            string mucDich = MucDichMa.TwoFactorLogin.ToString();

            var tx = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                MaTaiKhoan? thuThach = await _db.MaTaiKhoans
                    .FromSqlInterpolated($"SELECT * FROM account_tokens WHERE token_hash = {hash} AND purpose = {mucDich} FOR UPDATE")
                    .FirstOrDefaultAsync(ct);
                if (thuThach == null || !thuThach.DungDuoc(bayGio))
                {
                    return XacThucHaiLopKetQua.Loi(XacThucHaiLopTrangThai.ThuThachKhongHopLe);
                }

                User? user = await _db.Users.FirstOrDefaultAsync(u => u.Id == thuThach.UserId, ct);
                HaiLop? haiLop = await _db.HaiLops.FirstOrDefaultAsync(h => h.UserId == thuThach.UserId, ct);
                if (user == null || haiLop == null || !haiLop.DangBat)
                {
                    // Vua tat 2FA giua hai buoc: thu thach cu khong con y nghia.
                    thuThach.Dung(bayGio);
                    await _db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                    return XacThucHaiLopKetQua.Loi(XacThucHaiLopTrangThai.ThuThachKhongHopLe);
                }

                if (user.Status == UserStatus.Blocked)
                {
                    return XacThucHaiLopKetQua.Loi(XacThucHaiLopTrangThai.BiKhoa);
                }

                bool dung = false;
                if (!string.IsNullOrWhiteSpace(maDuPhong))
                {
                    string? sach = HaiLopService.ChuanHoaMaDuPhong(maDuPhong);
                    dung = sach != null && haiLop.DungMaDuPhong(HaiLopService.BamMaDuPhong(_khoa, sach));
                    if (dung)
                    {
                        _logger.LogInformation("User {UserId} dang nhap bang ma du phong, con {ConLai} ma", user.Id, haiLop.RecoveryHashes.Count);
                    }
                }
                else
                {
                    byte[] biMat = _khoa.GiaiMa(haiLop.SecretCipher);
                    long buoc = Totp.Kiem(biMat, ma, bayGio, haiLop.LastUsedStep);
                    if (buoc >= 0)
                    {
                        haiLop.GhiBuocDaDung(buoc);
                        dung = true;
                    }
                }

                if (!dung)
                {
                    int toiDa = _settings.SoNguyen(SettingKeys.IdentityTwoFactorMaxAttempts);
                    bool hetLuot = thuThach.GhiSai(toiDa, bayGio);
                    await _db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                    if (hetLuot)
                    {
                        _logger.LogWarning("User {UserId} nhap sai ma 2FA {SoLan} lan — huy thu thach", user.Id, toiDa);
                        return XacThucHaiLopKetQua.Loi(XacThucHaiLopTrangThai.HetLuot);
                    }

                    return XacThucHaiLopKetQua.SaiMa(toiDa - thuThach.FailedAttempts);
                }

                thuThach.Dung(bayGio);
                TokenResponse cap = await MoPhienAsync(user, ct);
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return XacThucHaiLopKetQua.ThanhCong(cap);
            }
            finally
            {
                await tx.DisposeAsync();
            }
        }

        // =====================================================================
        // LAM MOI TOKEN — xoay tai cho + phat hien dung lai
        // =====================================================================

        /// <summary>Tra null khi token khong dung duoc (controller doi thanh 401).</summary>
        public async Task<TokenResponse?> LamMoiAsync(string refreshTokenGoc, CancellationToken ct)
        {
            Guid phienId;
            if (!TokenIssuer.DocPhien(refreshTokenGoc, out phienId))
            {
                return null;
            }

            DateTimeOffset bayGio = _clock.GetUtcNow();
            string hash = TokenIssuer.BamRefreshToken(refreshTokenGoc);

            var tx = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                // KHOA DONG PHIEN: hai request lam moi cung luc cua cung mot phien xep hang o day —
                // cai sau thay token da doi (bai hoc VD-D-11: kiem va ghi phai nguyen tu).
                PhienDangNhap? phien = await _db.PhienDangNhaps
                    .FromSqlInterpolated($"SELECT * FROM login_sessions WHERE id = {phienId} FOR UPDATE")
                    .FirstOrDefaultAsync(ct);

                if (phien == null || !phien.ConDung(bayGio))
                {
                    return null;
                }

                if (!phien.LaTokenHienTai(hash))
                {
                    // Dung ma phien nhung KHONG phai token hien tai = mot token CU cua phien bi dem ra
                    // dung. It nhat hai ben dang giu (nguoi dung that va ke da danh cap) — khong phan
                    // biet duoc ai la ai nen thu hoi ca phien: ca hai phai dang nhap lai.
                    //
                    // Doi lai: hai tab cung lam moi bang mot token thi tab sau roi vao day va ca hai
                    // bi dang xuat. Uu tien an toan (frontend dong bo token giua cac tab).
                    phien.ThuHoi(bayGio);
                    await _db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);

                    _logger.LogWarning(
                        "Phat hien dung lai refresh token cua user {UserId}, phien {PhienId} — da thu hoi phien",
                        phien.UserId,
                        phien.Id);
                    return null;
                }

                User? user = await _db.Users.FirstOrDefaultAsync(u => u.Id == phien.UserId, ct);
                if (user == null || user.Status == UserStatus.Blocked)
                {
                    return null;
                }

                string refreshMoi = TokenIssuer.TaoRefreshToken(phien.Id);
                phien.Xoay(TokenIssuer.BamRefreshToken(refreshMoi), bayGio, _tokenIssuer.RefreshTokenLifetime);
                TokenResponse cap = await TaoResponseAsync(user, refreshMoi, ct);

                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return cap;
            }
            finally
            {
                await tx.DisposeAsync();
            }
        }

        // =====================================================================
        // DANG XUAT
        // =====================================================================

        /// <summary>
        /// Thu hoi phien cua refresh token nay. Token khong hop le / phien khong con thi thoi —
        /// dang xuat la idempotent. Chi can dung MA PHIEN + hash khop token hien tai (token cu khong
        /// dang xuat ho duoc nguoi khac).
        ///
        /// Access token dang luu hanh con dung toi khi het han (toi da 15 phut); muon cat ngay thi
        /// dung "dang xuat moi noi" (PhienService — moc thu hoi phien o gateway).
        /// </summary>
        public async Task DangXuatAsync(string? refreshTokenGoc, CancellationToken ct)
        {
            Guid phienId;
            if (!TokenIssuer.DocPhien(refreshTokenGoc, out phienId))
            {
                return;
            }

            string hash = TokenIssuer.BamRefreshToken(refreshTokenGoc!);
            DateTimeOffset? luc = _clock.GetUtcNow();

            await _db.PhienDangNhaps
                .Where(p => p.Id == phienId && p.TokenHash == hash && p.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.RevokedAt, luc), ct);
        }

        /// <summary>
        /// Mo mot phien moi cho user (dang nhap; hoac vua doi mat khau: moi phien cu da bi thu hoi, tra
        /// lai phien moi cho chinh thiet bi dang doi). Chi them vao change tracker, KHONG SaveChanges —
        /// de noi goi quyet dinh transaction.
        /// </summary>
        public async Task<TokenResponse> MoPhienAsync(User user, CancellationToken ct)
        {
            if (user == null)
            {
                throw new ArgumentNullException(nameof(user));
            }

            Guid phienId = Guid.CreateVersion7();
            string refreshGoc = TokenIssuer.TaoRefreshToken(phienId);
            _db.PhienDangNhaps.Add(PhienDangNhap.Mo(
                phienId, user.Id, TokenIssuer.BamRefreshToken(refreshGoc), _clock.GetUtcNow(), _tokenIssuer.RefreshTokenLifetime));

            return await TaoResponseAsync(user, refreshGoc, ct);
        }

        // =====================================================================
        // Ham dung chung
        // =====================================================================

        private async Task<TokenResponse> TaoResponseAsync(User user, string refreshToken, CancellationToken ct)
        {
            // Claim identity_verified / adult (muc 2.9, FP-05; project-svc kiem identity_verified khi nguoi thue publish du
            // an — kien truc 3.50): tinh tuoi tai LUC PHAT token theo ngay Viet Nam.
            XacMinhDanhTinh? xacMinh = await _db.XacMinhDanhTinhs.AsNoTracking()
                .FirstOrDefaultAsync(x => x.UserId == user.Id && x.Status == VerificationStatus.Verified, ct);
            bool daXacMinh = xacMinh != null;
            bool duTuoi = xacMinh != null
                && xacMinh.DuTuoi(_settings.SoNguyen(SettingKeys.IdentityAdultAge), XacMinhDanhTinhService.HomNayVietNam(_clock.GetUtcNow()));

            // Claim level / reputation (3.39): chi de reco-svc loc goi y khong hoi identity moi request. Doc uy tin loi
            // (quality_db tam sap) thi van cap token, chi thieu claim — dang nhap khong phu thuoc quality.
            ThongKeLabeler? thongKe = await _db.ThongKeLabelers.AsNoTracking().FirstOrDefaultAsync(t => t.UserId == user.Id, ct);
            int capDo = thongKe == null ? 1 : thongKe.Level;
            int? uyTin = null;
            if (user.Roles.Contains(CrowdRoles.Labeler))
            {
                try
                {
                    uyTin = await _uyTin.CuaMotNguoiAsync(user.Id, ct);
                }
                catch (Exception ex) when (ex is NpgsqlException || ex is TimeoutException)
                {
                    _logger.LogWarning(ex, "Khong doc duoc uy tin khi phat token — bo claim reputation");
                }
            }

            return new TokenResponse
            {
                AccessToken = _tokenIssuer.TaoAccessToken(user, daXacMinh, duTuoi, capDo, uyTin),
                RefreshToken = refreshToken,
                TokenType = "Bearer",
                ExpiresIn = (int)_tokenIssuer.AccessTokenLifetime.TotalSeconds,
            };
        }
    }
}
