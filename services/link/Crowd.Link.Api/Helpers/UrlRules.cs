using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Crowd.Link.Api.Entities;
using Crowd.Link.Api.Exceptions;

namespace Crowd.Link.Api.Helpers
{
    /// <summary>Link dich da chuan hoa.</summary>
    public sealed class UrlChuan
    {
        public UrlChuan(string url, string tenMien)
        {
            Url = url;
            TenMien = tenMien;
        }

        public string Url { get; }

        /// <summary>Chu thuong, punycode, khong dau cham cuoi.</summary>
        public string TenMien { get; }
    }

    /// <summary>Luat cho link dich, alias va ma ngau nhien.</summary>
    public static class UrlRules
    {
        private const string BangChu = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

        private static readonly Regex MauAlias = new Regex("^[A-Za-z0-9_-]{3,32}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex MauScheme = new Regex("^[A-Za-z][A-Za-z0-9+.-]*://", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex MauCong = new Regex(":[0-9]{1,5}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>Mot nhan ten mien (da punycode, chu thuong): 1–63 ky tu a-z 0-9 '-' '_', khong bat dau / ket thuc bang '-'.</summary>
        private static readonly Regex MauNhanTenMien = new Regex("^[a-z0-9_]([a-z0-9_-]{0,61}[a-z0-9_])?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly IdnMapping BangIdn = new IdnMapping();

        /// <summary>Ky tu bat dau phan duong dan / query / fragment (sau authority).</summary>
        private static readonly SearchValues<char> KyTuCatDuongDan = SearchValues.Create("/\\?#");

        /// <summary>Kiem va chuan hoa link dich. Tra ve URL tuyet doi + ten mien (chu thuong, punycode).</summary>
        public static UrlChuan ChuanHoa(string? url)
        {
            string s = url == null ? string.Empty : url.Trim();
            if (s.Length == 0 || s.Length > ShortLink.CotUrl)
            {
                throw new LinkException(400, "url_khong_hop_le", "Link đích phải có 1–" + ShortLink.CotUrl + " ký tự.");
            }

            Uri? uri;
            if (!Uri.TryCreate(s, UriKind.Absolute, out uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new LinkException(400, "url_khong_hop_le", "Link đích phải là địa chỉ http(s) đầy đủ.");
            }

            if (uri.UserInfo.Length > 0)
            {
                // "https://google.com@evil.com" — mot kieu gia mao ten mien quen thuoc.
                throw new LinkException(400, "url_khong_hop_le", "Link đích không được chứa thông tin đăng nhập.");
            }

            string tenMien = uri.IdnHost.ToLowerInvariant().TrimEnd('.');
            if (tenMien.Length == 0 || tenMien.Length > ShortLink.CotTenMien || tenMien == "localhost")
            {
                throw new LinkException(400, "url_khong_hop_le", "Tên miền của link đích không hợp lệ.");
            }

            IPAddress? ip;
            if (IPAddress.TryParse(tenMien.Trim('[', ']'), out ip) && LaDiaChiNoiBo(ip))
            {
                throw new LinkException(400, "url_khong_hop_le", "Không rút gọn địa chỉ mạng nội bộ.");
            }

            return new UrlChuan(uri.AbsoluteUri, tenMien);
        }

        /// <summary>tenMien co nam trong (hoac la ten mien con cua) mot ten mien bi chan.</summary>
        public static string? TenMienBiChan(string tenMien, IEnumerable<string> danhSachChan)
        {
            if (danhSachChan == null)
            {
                throw new ArgumentNullException(nameof(danhSachChan));
            }

            foreach (string chan in danhSachChan)
            {
                if (tenMien == chan || tenMien.EndsWith("." + chan, StringComparison.Ordinal))
                {
                    return chan;
                }
            }

            return null;
        }

        /// <summary>Cac ten mien cha cua tenMien (ke ca chinh no): a.b.x.com → a.b.x.com, b.x.com, x.com, com.</summary>
        public static List<string> CacTenMienCha(string tenMien)
        {
            List<string> ds = new List<string>();
            string s = tenMien;
            while (s.Length > 0)
            {
                ds.Add(s);
                int i = s.IndexOf('.', StringComparison.Ordinal);
                if (i < 0)
                {
                    break;
                }

                s = s.Substring(i + 1);
            }

            return ds;
        }

        /// <summary>
        /// Chuan hoa o "Ten mien" cua admin (them / bo chan): nhan ca ten mien tran lan link day du.
        /// Loi → 400 ten_mien_khong_hop_le. Xem <see cref="TachTenMien"/>.
        /// </summary>
        public static string ChuanHoaTenMienChan(string? tenMien)
        {
            string? s = TachTenMien(tenMien);
            if (s == null)
            {
                throw new LinkException(
                    400,
                    "ten_mien_khong_hop_le",
                    "Không nhận ra tên miền hợp lệ. Hãy nhập tên miền (vd: casino.com) hoặc dán link đầy đủ (vd: https://casino.com/trang).");
            }

            return s;
        }

        /// <summary>
        /// Ham thuan: lay ten mien tu chuoi admin nhap. Cat khoang trang; bo scheme (xxx://), userinfo, cong, duong dan,
        /// query, fragment, dau cham cuoi, "*." dau; chu thuong; bo "www."; IDN → punycode.
        /// "https://www.casino.com/abc?x=1" → "casino.com". Khong ra ten mien hop le → null.
        /// </summary>
        public static string? TachTenMien(string? nhap)
        {
            if (nhap == null)
            {
                return null;
            }

            string s = nhap.Trim();
            if (s.Length == 0 || s.Length > ShortLink.CotUrl)
            {
                return null;
            }

            // Bo scheme: "https://", "http://", hoac "//" dau.
            Match scheme = MauScheme.Match(s);
            if (scheme.Success)
            {
                s = s.Substring(scheme.Length);
            }
            else if (s.StartsWith("//", StringComparison.Ordinal))
            {
                s = s.Substring(2);
            }

            // Phan authority dung truoc dau '/', '\', '?', '#' dau tien.
            int cat = s.AsSpan().IndexOfAny(KyTuCatDuongDan);
            if (cat >= 0)
            {
                s = s.Substring(0, cat);
            }

            // Userinfo: lay phan sau '@' cuoi cung.
            int at = s.LastIndexOf('@');
            if (at >= 0)
            {
                s = s.Substring(at + 1);
            }

            // Cong: ":digits" o cuoi (dia chi IPv6 trong ngoac khong ho tro → roi vao nhanh khong hop le o duoi).
            Match cong = MauCong.Match(s);
            if (cong.Success)
            {
                s = s.Substring(0, cong.Index);
            }

            s = s.Trim().TrimEnd('.');
            if (s.StartsWith("*.", StringComparison.Ordinal))
            {
                s = s.Substring(2);
            }

            s = s.TrimStart('.');
            if (s.Length == 0)
            {
                return null;
            }

            // IDN → punycode (chu Viet / chu khac). Loi thu vien → khong hop le.
            try
            {
                s = BangIdn.GetAscii(s);
            }
            catch (ArgumentException)
            {
                return null;
            }

            s = s.ToLowerInvariant().TrimEnd('.');
            if (s.StartsWith("www.", StringComparison.Ordinal) && s.IndexOf('.', 4) > 0)
            {
                s = s.Substring(4);
            }

            if (s.Length == 0 || s.Length > ShortLink.CotTenMien)
            {
                return null;
            }

            foreach (string nhan in s.Split('.'))
            {
                if (!MauNhanTenMien.IsMatch(nhan))
                {
                    return null;
                }
            }

            return s;
        }

        public static void KiemAlias(string alias)
        {
            if (!MauAlias.IsMatch(alias))
            {
                throw new LinkException(400, "alias_khong_hop_le", "Alias gồm 3–32 ký tự chữ, số, '-' hoặc '_'.");
            }
        }

        public static string SinhMa(int doDai)
        {
            StringBuilder sb = new StringBuilder(doDai);
            for (int i = 0; i < doDai; i++)
            {
                sb.Append(BangChu[RandomNumberGenerator.GetInt32(BangChu.Length)]);
            }

            return sb.ToString();
        }

        private static bool LaDiaChiNoiBo(IPAddress ip)
        {
            if (IPAddress.IsLoopback(ip))
            {
                return true;
            }

            if (ip.AddressFamily == AddressFamily.InterNetworkV6)
            {
                return ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6UniqueLocal;
            }

            byte[] b = ip.GetAddressBytes();
            return b[0] == 10
                   || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                   || (b[0] == 192 && b[1] == 168)
                   || (b[0] == 169 && b[1] == 254)
                   || b[0] == 0;
        }
    }
}
