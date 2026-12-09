using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Crowd.BuildingBlocks.RequestLog
{
    public static class LoaiBody
    {
        public const string Khong = "none";
        public const string VanBan = "text";

        /// <summary>Body dang file (anh, video, zip, byte khong phai UTF-8...): chi hash + kich thuoc.</summary>
        public const string TepTin = "file";

        /// <summary>
        /// Body dang chu nhung khong mang nguyen van duoc: phan hoi qua BoGomBody.TranPhanHoi, hoac ca ban ghi vuot gioi
        /// han mot message Kafka (GhiRequestKafka.ThanhByte). Chi con hash + kich thuoc.
        /// </summary>
        public const string VanBanLon = "text_large";

        /// <summary>
        /// Content-type dang CHU (giu nguyen noi dung): text/*, JSON, XML, form, JavaScript, GraphQL. Con lai (anh, video,
        /// am thanh, zip, octet-stream, multipart chua file) la FILE — chi hash. Ham thuan — test duoc.
        /// Khong co content-type → null (chua biet): BoGomBody gom roi xet byte co phai UTF-8 hop le khong.
        /// </summary>
        public static bool? LaVanBan(string? contentType)
        {
            if (string.IsNullOrWhiteSpace(contentType))
            {
                return null;
            }

            string ct = contentType.Trim().ToLowerInvariant();
            int chamPhay = ct.IndexOf(';', StringComparison.Ordinal);
            if (chamPhay >= 0)
            {
                ct = ct.Substring(0, chamPhay).Trim();
            }

            if (ct.StartsWith("text/", StringComparison.Ordinal))
            {
                return true;
            }

            if (ct == "application/json" || ct.EndsWith("+json", StringComparison.Ordinal)
                || ct == "application/xml" || ct.EndsWith("+xml", StringComparison.Ordinal)
                || ct == "application/x-www-form-urlencoded" || ct == "application/javascript"
                || ct == "application/graphql" || ct == "application/x-ndjson" || ct == "message/rfc822")
            {
                return true;
            }

            return false;
        }
    }

    /// <summary>Body da doc: loai, noi dung (chi dang chu), kich thuoc, SHA-256 hex.</summary>
    public sealed class KetQuaBody
    {
        public KetQuaBody(string loai, string noiDung, long kichThuoc, string sha256)
        {
            Loai = loai;
            NoiDung = noiDung;
            KichThuoc = kichThuoc;
            Sha256 = sha256;
        }

        public string Loai { get; }

        public string NoiDung { get; }

        public long KichThuoc { get; }

        public string Sha256 { get; }

        public static readonly KetQuaBody Rong = new KetQuaBody(LoaiBody.Khong, string.Empty, 0, string.Empty);
    }

    /// <summary>
    /// Gom body TUNG KHUC trong luc no chay qua (request doc, response ghi): luon tinh SHA-256 + dem byte; body dang chu
    /// thi giu them ban sao byte de ra chuoi. Body dang file khong bao gio nam tron trong RAM — video vai GB van chi ton
    /// mot bo dem hash.
    /// </summary>
    public sealed class BoGomBody : IDisposable
    {
        /// <summary>
        /// Tran ban sao body dang chu cua PHAN HOI gateway (byte): 16 MiB. Body request KHONG co tran (giu nguyen van nhu
        /// nguoi dung gui — Kestrel da gioi han 30 MB moi request); phan hoi do he thong tu sinh, co the rat dai (danh
        /// sach lon) → qua tran chi giu hash + kich thuoc (LoaiBody.VanBanLon), RAM gateway khong phinh theo phan hoi.
        /// </summary>
        public const long TranPhanHoi = 16L * 1024 * 1024;

        private readonly IncrementalHash _hash;
        private readonly bool? _vanBan;
        private readonly long _tran;
        private MemoryStream? _noiDung;
        private long _kichThuoc;
        private bool _xong;
        private bool _quaTran;

        /// <summary>Khong gioi han ban sao body dang chu (body request).</summary>
        public BoGomBody(string? contentType)
            : this(contentType, long.MaxValue)
        {
        }

        /// <param name="tranVanBan">So byte toi da giu ban sao body dang chu; qua thi chi con hash + kich thuoc.</param>
        public BoGomBody(string? contentType, long tranVanBan)
        {
            if (tranVanBan < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(tranVanBan));
            }

            _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            _vanBan = LoaiBody.LaVanBan(contentType);
            _tran = tranVanBan;
            if (_vanBan != false)
            {
                _noiDung = new MemoryStream();
            }
        }

        public long KichThuoc
        {
            get { return _kichThuoc; }
        }

        public void Them(ReadOnlySpan<byte> khuc)
        {
            if (khuc.Length == 0 || _xong)
            {
                return;
            }

            _hash.AppendData(khuc);
            _kichThuoc = _kichThuoc + khuc.Length;
            if (_noiDung != null)
            {
                if (_kichThuoc > _tran)
                {
                    _noiDung.Dispose();
                    _noiDung = null;
                    _quaTran = true;
                }
                else
                {
                    _noiDung.Write(khuc);
                }
            }
        }

        /// <summary>Ket thuc va tra ket qua (goi mot lan; lan sau tra lai cung ket qua rong neu da xong).</summary>
        public KetQuaBody KetQua()
        {
            if (_xong)
            {
                return KetQuaBody.Rong;
            }

            _xong = true;
            if (_kichThuoc == 0)
            {
                return KetQuaBody.Rong;
            }

            string sha = Convert.ToHexString(_hash.GetHashAndReset()).ToLowerInvariant();
            if (_quaTran)
            {
                // Khong co content-type ma qua tran: khong xet duoc co phai chu khong → coi la file.
                return new KetQuaBody(_vanBan == true ? LoaiBody.VanBanLon : LoaiBody.TepTin, string.Empty, _kichThuoc, sha);
            }

            if (_noiDung == null)
            {
                return new KetQuaBody(LoaiBody.TepTin, string.Empty, _kichThuoc, sha);
            }

            // Khai la chu nhung byte khong phai UTF-8 hop le (hoac co NUL) → khong ra chuoi nguyen van duoc: coi la file.
            string? chu = ChuoiUtf8(_noiDung.ToArray());
            if (chu == null)
            {
                return new KetQuaBody(LoaiBody.TepTin, string.Empty, _kichThuoc, sha);
            }

            return new KetQuaBody(LoaiBody.VanBan, chu, _kichThuoc, sha);
        }

        /// <summary>Byte → chuoi neu la UTF-8 hop le va khong co ky tu NUL (dau hieu file nhi phan); khong thi null.</summary>
        public static string? ChuoiUtf8(byte[] bytes)
        {
            if (bytes == null)
            {
                throw new ArgumentNullException(nameof(bytes));
            }

            try
            {
                string s = new UTF8Encoding(false, true).GetString(bytes);
                if (s.Contains('\0', StringComparison.Ordinal))
                {
                    return null;
                }

                return s;
            }
            catch (DecoderFallbackException)
            {
                return null;
            }
        }

        /// <summary>Doc tron mot mang byte (body da co san trong bo nho) thanh ket qua.</summary>
        public static KetQuaBody Doc(string? contentType, byte[]? bytes)
        {
            if (bytes == null || bytes.Length == 0)
            {
                return KetQuaBody.Rong;
            }

            using (BoGomBody g = new BoGomBody(contentType))
            {
                g.Them(bytes);
                return g.KetQua();
            }
        }

        public void Dispose()
        {
            _hash.Dispose();
            if (_noiDung != null)
            {
                _noiDung.Dispose();
                _noiDung = null;
            }
        }
    }
}
