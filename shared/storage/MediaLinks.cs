using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Crowd.BuildingBlocks.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Crowd.BuildingBlocks.Storage
{
    /// <summary>Thong so link xem mau qua media-svc. Doc tu muc "MediaLinks".</summary>
    public sealed class MediaLinksOptions
    {
        public const string SectionName = "MediaLinks";

        /// <summary>Dia chi gateway trinh duyet toi duoc: link xem = {PublicUrl}/media/v/{token}.</summary>
        public string PublicUrl { get; set; } = "http://localhost:8080";

        /// <summary>
        /// Khoa AES-256 (base64, 32 byte) dung CHUNG voi media-svc (bien MEDIA_GRANT_KEY). Service
        /// tu ky link, khong goi HTTP sang media-svc; ai khong co khoa thi khong tao / doc / sua duoc link.
        /// </summary>
        public string GrantKey { get; set; } = string.Empty;
    }

    /// <summary>Mau can phat link xem. StorageKey nam TRONG token da ma hoa — client khong bao gio thay.</summary>
    public sealed class MauCanXem
    {
        public required Guid SampleId { get; init; }

        public required Guid ProjectId { get; init; }

        public required string StorageKey { get; init; }

        public required string Modality { get; init; }

        /// <summary>Video cat doan: giay bat dau CUA MAU trong file (metadata segmentStart, khong cat = 0).</summary>
        public double? BatDau { get; init; }

        /// <summary>Giay ket thuc CUA MAU trong file (metadata segmentEnd, khong cat = durationSec).</summary>
        public double? KetThuc { get; init; }
    }

    /// <summary>Ai xem — ghi vao token de biet link cap cho ai va vai tro nao (khong con chu watermark tu server, C23).</summary>
    public sealed class NguoiXem
    {
        private NguoiXem(Guid? userId, Guid? guestSessionId, string role)
        {
            UserId = userId;
            GuestSessionId = guestSessionId;
            Role = role;
        }

        public Guid? UserId { get; }

        /// <summary>Phien cong link cua khach vang lai (khong dang nhap).</summary>
        public Guid? GuestSessionId { get; }

        /// <summary>labeler | reviewer | owner | admin | guest.</summary>
        public string Role { get; }

        public static NguoiXem Labeler(Guid userId)
        {
            return new NguoiXem(userId, null, "labeler");
        }

        public static NguoiXem Reviewer(Guid userId)
        {
            return new NguoiXem(userId, null, "reviewer");
        }

        public static NguoiXem ChuDuAn(Guid userId)
        {
            return new NguoiXem(userId, null, "owner");
        }

        public static NguoiXem Admin(Guid userId)
        {
            return new NguoiXem(userId, null, "admin");
        }

        public static NguoiXem Khach(Guid guestSessionId)
        {
            return new NguoiXem(null, guestSessionId, "guest");
        }

        /// <summary>Ban xem truoc DUNG CHUNG tren the cho du an (3.40) — khong gan voi ai.</summary>
        public static NguoiXem XemTruoc()
        {
            return new NguoiXem(null, null, "preview");
        }
    }

    /// <summary>Tao link xem mau qua media-svc (thay link MinIO ky san — FP-03).</summary>
    public interface IMediaLinks
    {
        /// <summary>
        /// Link xem: MOT kieu duy nhat "{PublicUrl}/media/v/{token}" — file goc, tua bang Range (C23: khong con ban
        /// watermark / HLS). Video cat doan: frontend phat dung doan [segmentStart, segmentEnd] cua file.
        /// </summary>
        string TaoLink(MauCanXem mau, NguoiXem nguoi);

        /// <summary>
        /// Nhu TaoLink nhung link song toi it nhat <paramref name="songToi"/> (tran MotGioToiDa ke tu bay gio, san la
        /// han thuong storage.view_link_ttl). Dung cho noi KHONG co API lay lai link: bai test dau vao (song bang han bai),
        /// phien vuot link (song bang han phien) — trang lam bai that thi lay lai link qua task nen dung TaoLink thuong.
        /// </summary>
        string TaoLink(MauCanXem mau, NguoiXem nguoi, DateTimeOffset songToi);

        /// <summary>
        /// Link ban xem truoc DUNG CHUNG tren the cho du an (kien truc 3.40): "{PublicUrl}/media/xt/{token}". Token khong gan
        /// nguoi xem, song tron ngay UTC (het han cuoi ngay mai) de trinh duyet / CDN giu lai duoc. TAT DINH theo (mau, ngay
        /// UTC): bao nhieu ban reco, goi bao nhieu lan trong ngay deu ra CUNG mot link (ban ro tat dinh + nonce kieu synthetic
        /// IV, xem MediaGrant.MaHoaTatDinh) → trinh duyet / CDN dung chung cache. null = mau khong co file.
        /// </summary>
        string? TaoLinkXemTruoc(MauCanXem mau);
    }

    /// <summary>
    /// Link = {PublicUrl}/media/v/{token}. Token = AES-256-GCM(JSON quyen xem): media-svc giai ma, kiem
    /// han, roi phat file goc qua proxy (co Range). Ma hoa chu khong chi ky vi trong token co khoa
    /// MinIO — client khong duoc biet. Song bang storage.view_link_ttl (mac dinh 5 phut).
    /// </summary>
    public sealed class MediaLinks : IMediaLinks
    {
        private readonly MediaLinksOptions _options;
        private readonly byte[] _khoa;
        private readonly ISettings _settings;
        private readonly TimeProvider _clock;

        public MediaLinks(IOptions<MediaLinksOptions> options, ISettings settings, TimeProvider clock)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _options = options.Value;
            _khoa = MediaGrant.DocKhoa(_options.GrantKey);
        }

        /// <summary>Tran thoi han cua link song theo bai / phien (TaoLink co songToi).</summary>
        public static readonly TimeSpan MotGioToiDa = TimeSpan.FromHours(1);

        public string TaoLink(MauCanXem mau, NguoiXem nguoi)
        {
            return TaoLinkVoiHan(mau, nguoi, null);
        }

        public string TaoLink(MauCanXem mau, NguoiXem nguoi, DateTimeOffset songToi)
        {
            return TaoLinkVoiHan(mau, nguoi, songToi);
        }

        /// <summary>Het han cua link: san = bay gio + han thuong; co songToi thi keo toi songToi nhung khong qua bay gio + 1 gio.</summary>
        public static DateTimeOffset TinhHetHan(DateTimeOffset bayGio, TimeSpan hanThuong, DateTimeOffset? songToi)
        {
            DateTimeOffset het = bayGio + hanThuong;
            if (songToi.HasValue)
            {
                DateTimeOffset tran = bayGio + MotGioToiDa;
                DateTimeOffset muon = songToi.Value < tran ? songToi.Value : tran;
                if (muon > het)
                {
                    het = muon;
                }
            }

            return het;
        }

        private string TaoLinkVoiHan(MauCanXem mau, NguoiXem nguoi, DateTimeOffset? songToi)
        {
            if (mau == null)
            {
                throw new ArgumentNullException(nameof(mau));
            }

            if (nguoi == null)
            {
                throw new ArgumentNullException(nameof(nguoi));
            }

            DateTimeOffset bayGio = _clock.GetUtcNow();
            TimeSpan han = _settings.ThoiGian(SettingKeys.StorageViewLinkTtl);
            byte[] noiDung = MediaGrant.TaoNoiDung(mau, nguoi, Guid.NewGuid(), bayGio, TinhHetHan(bayGio, han, songToi));
            string token = MediaGrant.MaHoa(_khoa, noiDung, RandomNumberGenerator.GetBytes(MediaGrant.DoDaiNonce));
            return _options.PublicUrl.TrimEnd('/') + "/media/v/" + token;
        }

        public string? TaoLinkXemTruoc(MauCanXem mau)
        {
            if (mau == null)
            {
                throw new ArgumentNullException(nameof(mau));
            }

            if (mau.Modality != "image" && mau.Modality != "video" && mau.Modality != "audio")
            {
                return null;
            }

            DateTimeOffset bayGio = _clock.GetUtcNow();
            DateTimeOffset dauNgay = new DateTimeOffset(bayGio.UtcDateTime.Date, TimeSpan.Zero);
            Guid grantId = MediaGrant.GrantIdXemTruoc(_khoa, mau.SampleId, dauNgay);
            byte[] noiDung = MediaGrant.TaoNoiDung(mau, NguoiXem.XemTruoc(), grantId, dauNgay, dauNgay.AddDays(2), true);
            string token = MediaGrant.MaHoaTatDinh(_khoa, noiDung);
            return _options.PublicUrl.TrimEnd('/') + "/media/xt/" + token;
        }
    }

    /// <summary>
    /// Dinh dang token dung chung voi media-svc (Python: app/grant.py). Doi o day thi doi ca hai ben —
    /// test MediaGrantTests giu mot vector co dinh ma test Python cung giai duoc.
    /// </summary>
    public static class MediaGrant
    {
        public const int DoDaiNonce = 12;
        public const int DoDaiTag = 16;
        public const int PhienBan = 1;

        /// <summary>Du lieu xac thuc kem (AAD): token cua ung dung khac dung cung khoa cung khong lot qua.</summary>
        public static readonly byte[] Aad = Encoding.ASCII.GetBytes("crowd-media-grant-v1");

        public static byte[] DocKhoa(string base64)
        {
            byte[] khoa;
            try
            {
                khoa = Convert.FromBase64String(base64 ?? string.Empty);
            }
            catch (FormatException ex)
            {
                throw new InvalidOperationException("MediaLinks:GrantKey phai la base64 cua 32 byte.", ex);
            }

            if (khoa.Length != 32)
            {
                throw new InvalidOperationException("MediaLinks:GrantKey phai la base64 cua dung 32 byte (AES-256).");
            }

            return khoa;
        }

        /// <summary>
        /// "a" / "b": doan cua mau trong file video — TUY CHON, khong co thi KHONG ghi. Token cu con song vai phut
        /// (co them "m", "wt", "ws") van doc duoc: media-svc bo qua truong thua.
        /// </summary>
        public static byte[] TaoNoiDung(MauCanXem mau, NguoiXem nguoi, Guid grantId, DateTimeOffset luc, DateTimeOffset het)
        {
            return TaoNoiDung(mau, nguoi, grantId, luc, het, false);
        }

        /// <summary>xemTruoc ("xt": 1): token ban xem truoc dung chung — media-svc CHI nhan o /media/xt, tu choi o /media/v.</summary>
        public static byte[] TaoNoiDung(MauCanXem mau, NguoiXem nguoi, Guid grantId, DateTimeOffset luc, DateTimeOffset het, bool xemTruoc)
        {
            if (mau == null)
            {
                throw new ArgumentNullException(nameof(mau));
            }

            if (nguoi == null)
            {
                throw new ArgumentNullException(nameof(nguoi));
            }

            using (MemoryStream ms = new MemoryStream())
            {
                using (Utf8JsonWriter w = new Utf8JsonWriter(ms))
                {
                    w.WriteStartObject();
                    w.WriteNumber("v", PhienBan);
                    w.WriteString("g", grantId);
                    w.WriteString("s", mau.SampleId);
                    w.WriteString("p", mau.ProjectId);
                    w.WriteString("k", mau.StorageKey);
                    w.WriteString("mo", mau.Modality);
                    VietGuid(w, "u", nguoi.UserId);
                    VietGuid(w, "gs", nguoi.GuestSessionId);
                    w.WriteString("r", nguoi.Role);
                    w.WriteNumber("iat", luc.ToUnixTimeSeconds());
                    w.WriteNumber("exp", het.ToUnixTimeSeconds());
                    if (mau.BatDau.HasValue && mau.KetThuc.HasValue && mau.KetThuc.Value > mau.BatDau.Value)
                    {
                        w.WriteNumber("a", Math.Round(mau.BatDau.Value, 3));
                        w.WriteNumber("b", Math.Round(mau.KetThuc.Value, 3));
                    }

                    if (xemTruoc)
                    {
                        w.WriteNumber("xt", 1);
                    }

                    w.WriteEndObject();
                }

                return ms.ToArray();
            }
        }

        /// <summary>Thong tin (info) HKDF tach khoa con dung de sinh nonce tat dinh — khoa con KHONG BAO GIO dung de ma hoa.</summary>
        public static readonly byte[] InfoKhoaNonceTatDinh = Encoding.ASCII.GetBytes("crowd-media-grant-preview-siv-v1");

        /// <summary>Khoa con (HKDF-SHA256 tu khoa token, 32 byte) cho HMAC sinh nonce / grantId tat dinh cua token xem truoc.</summary>
        public static byte[] KhoaConTatDinh(byte[] khoa)
        {
            if (khoa == null)
            {
                throw new ArgumentNullException(nameof(khoa));
            }

            return HKDF.DeriveKey(HashAlgorithmName.SHA256, khoa, 32, null, InfoKhoaNonceTatDinh);
        }

        /// <summary>
        /// Nonce tat dinh kieu synthetic IV: HMAC-SHA256(khoa con, TOAN BO ban ro) cat 12 byte. Nonce chi lap lai khi ban ro
        /// GIONG HET (khi do ban ma cung giong het — an toan); hai ban ro khac nhau chi trung nonce neu va cham 96 bit cua PRF.
        /// </summary>
        public static byte[] NonceTatDinh(byte[] khoa, byte[] noiDung)
        {
            if (noiDung == null)
            {
                throw new ArgumentNullException(nameof(noiDung));
            }

            byte[] mac = HMACSHA256.HashData(KhoaConTatDinh(khoa), noiDung);
            byte[] nonce = new byte[DoDaiNonce];
            Buffer.BlockCopy(mac, 0, nonce, 0, DoDaiNonce);
            return nonce;
        }

        /// <summary>
        /// Ma hoa TAT DINH: cung (khoa, ban ro) → cung token. DUNG CHI cho token xem truoc dung chung (ban ro tat dinh theo
        /// (mau, khung thoi gian), khong gan nguoi xem). AES-GCM tuyet doi khong duoc dung lai nonce cho hai ban ro khac nhau
        /// — nonce lay tu HMAC cua chinh ban ro nen dieu do khong xay ra. Giai ma khong doi (nonce nam trong token).
        /// </summary>
        public static string MaHoaTatDinh(byte[] khoa, byte[] noiDung)
        {
            return MaHoa(khoa, noiDung, NonceTatDinh(khoa, noiDung));
        }

        /// <summary>grantId tat dinh cua token xem truoc: HMAC(khoa con, "xt|mau|moc thoi gian") cat 16 byte.</summary>
        public static Guid GrantIdXemTruoc(byte[] khoa, Guid sampleId, DateTimeOffset dauKhung)
        {
            string goc = "xt|" + sampleId.ToString("D") + "|" + dauKhung.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
            byte[] mac = HMACSHA256.HashData(KhoaConTatDinh(khoa), Encoding.UTF8.GetBytes(goc));
            byte[] g = new byte[16];
            Buffer.BlockCopy(mac, 0, g, 0, 16);
            return new Guid(g);
        }

        /// <summary>token = base64url(nonce 12 byte | ban ma | tag 16 byte).</summary>
        public static string MaHoa(byte[] khoa, byte[] noiDung, byte[] nonce)
        {
            if (khoa == null)
            {
                throw new ArgumentNullException(nameof(khoa));
            }

            if (noiDung == null)
            {
                throw new ArgumentNullException(nameof(noiDung));
            }

            if (nonce == null || nonce.Length != DoDaiNonce)
            {
                throw new ArgumentException("Nonce phai dai 12 byte.", nameof(nonce));
            }

            byte[] banMa = new byte[noiDung.Length];
            byte[] tag = new byte[DoDaiTag];
            using (AesGcm aes = new AesGcm(khoa, DoDaiTag))
            {
                aes.Encrypt(nonce, noiDung, banMa, tag, Aad);
            }

            byte[] tatCa = new byte[DoDaiNonce + banMa.Length + DoDaiTag];
            Buffer.BlockCopy(nonce, 0, tatCa, 0, DoDaiNonce);
            Buffer.BlockCopy(banMa, 0, tatCa, DoDaiNonce, banMa.Length);
            Buffer.BlockCopy(tag, 0, tatCa, DoDaiNonce + banMa.Length, DoDaiTag);
            return Base64Url(tatCa);
        }

        /// <summary>Giai ma — media-svc lam viec nay ben Python; o day de test dinh dang khu hoi.</summary>
        public static byte[] GiaiMa(byte[] khoa, string token)
        {
            byte[] tatCa = TuBase64Url(token);
            if (tatCa.Length < DoDaiNonce + DoDaiTag)
            {
                throw new CryptographicException("Token qua ngan.");
            }

            byte[] nonce = new byte[DoDaiNonce];
            byte[] banMa = new byte[tatCa.Length - DoDaiNonce - DoDaiTag];
            byte[] tag = new byte[DoDaiTag];
            Buffer.BlockCopy(tatCa, 0, nonce, 0, DoDaiNonce);
            Buffer.BlockCopy(tatCa, DoDaiNonce, banMa, 0, banMa.Length);
            Buffer.BlockCopy(tatCa, DoDaiNonce + banMa.Length, tag, 0, DoDaiTag);

            byte[] noiDung = new byte[banMa.Length];
            using (AesGcm aes = new AesGcm(khoa, DoDaiTag))
            {
                aes.Decrypt(nonce, banMa, tag, noiDung, Aad);
            }

            return noiDung;
        }

        private static void VietGuid(Utf8JsonWriter w, string ten, Guid? giaTri)
        {
            if (giaTri.HasValue)
            {
                w.WriteString(ten, giaTri.Value);
            }
            else
            {
                w.WriteNull(ten);
            }
        }

        private static string Base64Url(byte[] du)
        {
            return Convert.ToBase64String(du).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static byte[] TuBase64Url(string s)
        {
            string chuan = (s ?? string.Empty).Replace('-', '+').Replace('_', '/');
            switch (chuan.Length % 4)
            {
                case 2:
                    chuan = chuan + "==";
                    break;
                case 3:
                    chuan = chuan + "=";
                    break;
            }

            return Convert.FromBase64String(chuan);
        }
    }

    public static class MediaLinksExtensions
    {
        /// <summary>Dang ky IMediaLinks (can ISettings da dang ky). Thieu / sai MediaLinks:GrantKey thi loi ngay luc khoi dong.</summary>
        public static IServiceCollection AddMediaLinks(this IServiceCollection services, IConfiguration configuration)
        {
            if (services == null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            if (configuration == null)
            {
                throw new ArgumentNullException(nameof(configuration));
            }

            services.AddOptions<MediaLinksOptions>()
                .Bind(configuration.GetSection(MediaLinksOptions.SectionName))
                .Validate(o => KhoaHopLe(o.GrantKey), "MediaLinks:GrantKey phai la base64 cua dung 32 byte (AES-256).")
                .ValidateOnStart();
            services.TryAddSingleton(TimeProvider.System);
            services.AddSingleton<IMediaLinks, MediaLinks>();
            return services;
        }

        private static bool KhoaHopLe(string? base64)
        {
            try
            {
                MediaGrant.DocKhoa(base64 ?? string.Empty);
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }
    }
}
