using System;
using System.Buffers.Text;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;

namespace Crowd.Notification.Api.Services
{
    /// <summary>Noi dung da kiem cua mot ve realtime.</summary>
    public sealed class NoiDungVe
    {
        public NoiDungVe(Guid userId, IReadOnlyList<string> vaiTro, DateTimeOffset hetHan)
        {
            if (vaiTro == null)
            {
                throw new ArgumentNullException(nameof(vaiTro));
            }

            UserId = userId;
            VaiTro = vaiTro;
            HetHan = hetHan;
        }

        public Guid UserId { get; }

        /// <summary>Vai tro trong JWT luc xin ve — WebSocket dung de nhan thong bao phat chung dung doi tuong.</summary>
        public IReadOnlyList<string> VaiTro { get; }

        public DateTimeOffset HetHan { get; }
    }

    /// <summary>
    /// Ve mo WebSocket KY BANG HMAC, KHONG LUU o dau (kien truc 3.55, thay bang realtime_tickets). Trinh duyet khong gui
    /// duoc header Authorization khi mo WebSocket, nen nguoi dung xin ve qua API thuong (co JWT) roi mo
    /// ws://.../notifications/realtime?ticket=...
    ///
    ///   ve = base64url(JSON {u: userId, r: [vai tro], e: het han (unix ms)}) + "." + base64url(HMAC-SHA256(khoa, MUC_DICH + phan dau))
    ///
    /// Moi pod dung chung khoa (cau hinh Realtime:TicketKey, &gt;= 32 byte) nen pod nao cung kiem duoc ma khong doc DB.
    /// Sua noi dung (doi userId) thi chu ky khong khop; muon ky lai phai co khoa.
    /// DANH DOI: khong nho ve nao da dung, nen trong thoi han (notification.realtime_ticket_ttl, mac dinh 30 giay) ve
    /// dung lai duoc. Ve chi mo duoc WebSocket thong bao, khong goi duoc API nao khac; gateway khong ghi query string
    /// vao log thi ve khong lo.
    /// </summary>
    public sealed class VeRealtime
    {
        public const string MucCauHinh = "Realtime:TicketKey";

        /// <summary>Tach muc dich: cung khoa nay khong the ky ra thu khac ma bi nham la ve.</summary>
        private const string MucDich = "crowd.realtime-ticket.v1.";

        /// <summary>Ve dai hon the nay chac chan rac — khong ton cong tinh HMAC.</summary>
        public const int DoDaiToiDa = 2048;

        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        private readonly byte[] _khoa;

        public VeRealtime(byte[] khoa)
        {
            if (khoa == null)
            {
                throw new ArgumentNullException(nameof(khoa));
            }

            if (khoa.Length < 32)
            {
                throw new ArgumentException("Khoa ky ve realtime can it nhat 32 byte.", nameof(khoa));
            }

            _khoa = (byte[])khoa.Clone();
        }

        /// <summary>Doc khoa base64 tu cau hinh; thieu / ngan / sai dinh dang → dung khoi dong (fail closed).</summary>
        public static VeRealtime TuCauHinh(IConfiguration cfg)
        {
            if (cfg == null)
            {
                throw new ArgumentNullException(nameof(cfg));
            }

            string? b64 = cfg[MucCauHinh];
            if (string.IsNullOrWhiteSpace(b64))
            {
                throw new InvalidOperationException("Thieu " + MucCauHinh + " (khoa ky ve WebSocket, base64 >= 32 byte; demo: python deploy/tao_env.py).");
            }

            byte[] khoa;
            try
            {
                khoa = Convert.FromBase64String(b64.Trim());
            }
            catch (FormatException)
            {
                throw new InvalidOperationException(MucCauHinh + " khong phai base64.");
            }

            if (khoa.Length < 32)
            {
                throw new InvalidOperationException(MucCauHinh + " can it nhat 32 byte (hien " + khoa.Length + ").");
            }

            return new VeRealtime(khoa);
        }

        public string Ky(Guid userId, IEnumerable<string> vaiTro, DateTimeOffset hetHan)
        {
            PhanThan than = new PhanThan
            {
                U = userId,
                R = vaiTro == null ? new List<string>() : vaiTro.Distinct(StringComparer.Ordinal).ToList(),
                E = hetHan.ToUnixTimeMilliseconds(),
            };
            string dau = Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(than, Json));
            return dau + "." + Base64Url.EncodeToString(ChuKy(dau));
        }

        /// <summary>Ve hop le va con han → noi dung; sai chu ky / sai dinh dang / het han → null.</summary>
        public NoiDungVe? Doc(string? ve, DateTimeOffset bayGio)
        {
            if (string.IsNullOrEmpty(ve) || ve.Length > DoDaiToiDa)
            {
                return null;
            }

            int cham = ve.IndexOf('.', StringComparison.Ordinal);
            if (cham <= 0 || cham != ve.LastIndexOf('.') || cham == ve.Length - 1)
            {
                return null;
            }

            string dau = ve.Substring(0, cham);
            byte[] chuKy;
            byte[] than;
            try
            {
                chuKy = Base64Url.DecodeFromChars(ve.AsSpan(cham + 1));
                than = Base64Url.DecodeFromChars(dau.AsSpan());
            }
            catch (FormatException)
            {
                return null;
            }

            // So sanh thoi gian hang: khong lo chu ky dung bao nhieu byte qua thoi gian phan hoi.
            if (!CryptographicOperations.FixedTimeEquals(chuKy, ChuKy(dau)))
            {
                return null;
            }

            PhanThan? p;
            try
            {
                p = JsonSerializer.Deserialize<PhanThan>(than, Json);
            }
            catch (JsonException)
            {
                return null;
            }

            if (p == null || p.U == Guid.Empty)
            {
                return null;
            }

            DateTimeOffset het = DateTimeOffset.FromUnixTimeMilliseconds(p.E);
            if (het <= bayGio)
            {
                return null;
            }

            return new NoiDungVe(p.U, p.R ?? new List<string>(), het);
        }

        private byte[] ChuKy(string dau)
        {
            return HMACSHA256.HashData(_khoa, Encoding.ASCII.GetBytes(MucDich + dau));
        }

        private sealed class PhanThan
        {
            [JsonPropertyName("u")]
            public Guid U { get; set; }

            [JsonPropertyName("r")]
            public List<string>? R { get; set; }

            [JsonPropertyName("e")]
            public long E { get; set; }
        }
    }
}
