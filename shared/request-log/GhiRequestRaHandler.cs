using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Correlation;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Crowd.BuildingBlocks.RequestLog
{
    /// <summary>
    /// Ghi moi loi goi HttpClient toi BEN THU BA (kien truc 3.56): Turnstile, Google Safe Browsing, cong thanh toan,
    /// nguon nhap ngoai (S3 / Google Drive / link HTTP). Gan vao HttpClient cua tung ben bang AddRequestLogHandler().
    ///
    ///   - Body request: nap vao bo nho (LoadIntoBufferAsync) roi doc — HttpClient van gui duoc.
    ///   - Body phan hoi dang chu: nap het roi doc (API ben thu ba tra JSON nho).
    ///   - Body phan hoi dang FILE (tai dataset vai GB): KHONG nap — boc stream, hash trong luc noi goi doc; ban ghi duoc
    ///     gui khi doc het (hoac khi stream bi dong giua chung — ghi ro la doc chua het).
    ///   - Loi mang / het gio: ghi ban ghi voi status 0 + loi roi nem lai nguyen loi cho noi goi.
    /// </summary>
    public sealed class GhiRequestRaHandler : DelegatingHandler
    {
        private readonly IGhiRequest _ghi;
        private readonly string _tenService;
        private readonly IHttpContextAccessor? _http;
        private readonly ILogger _logger;

        public GhiRequestRaHandler(IGhiRequest ghi, string tenService, IHttpContextAccessor? http, ILogger logger)
        {
            if (ghi == null)
            {
                throw new ArgumentNullException(nameof(ghi));
            }

            if (string.IsNullOrWhiteSpace(tenService))
            {
                throw new ArgumentException("Thieu ten service.", nameof(tenService));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _ghi = ghi;
            _tenService = tenService;
            _http = http;
            _logger = logger;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            BanGhiRequest b = new BanGhiRequest();
            b.TimeMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            b.Direction = ChieuRequest.Ra;
            b.Request.Protocol = GiaoThuc.Http;
            b.Request.Service = _tenService;
            b.Request.From = _tenService;
            b.Request.Method = request.Method.Method;
            b.Request.Url = request.RequestUri == null ? string.Empty : request.RequestUri.ToString();
            b.Request.To = request.RequestUri == null ? string.Empty : request.RequestUri.Authority;
            b.CorrelationId = MaChuoi();
            if (request.Content != null)
            {
                await request.Content.LoadIntoBufferAsync(cancellationToken);
                byte[] guiDi = await request.Content.ReadAsByteArrayAsync(cancellationToken);
                string? ct = request.Content.Headers.ContentType == null ? null : request.Content.Headers.ContentType.ToString();
                b.Request.ContentType = ct ?? string.Empty;
                b.Request.Body = NoiDungBody.Tu(BoGomBody.Doc(ct, guiDi));
            }

            b.Request.Headers = HeaderJson.Tu(request.Headers, request.Content == null ? null : request.Content.Headers);
            Stopwatch dongHo = Stopwatch.StartNew();
            HttpResponseMessage response;
            try
            {
                response = await base.SendAsync(request, cancellationToken);
            }
            catch (Exception ex)
            {
                b.Response.DurationMs = dongHo.ElapsedMilliseconds;
                b.Response.Error = ex.GetType().Name + ": " + ex.Message;
                GhiAnToan(b);
                throw;
            }

            b.Response.Status = (int)response.StatusCode;
            b.Response.Headers = HeaderJson.Tu(response.Headers, response.Content == null ? null : response.Content.Headers);
            string? ctTra = response.Content == null || response.Content.Headers.ContentType == null
                ? null
                : response.Content.Headers.ContentType.ToString();
            b.Response.ContentType = ctTra ?? string.Empty;
            if (response.Content == null)
            {
                b.Response.DurationMs = dongHo.ElapsedMilliseconds;
                GhiAnToan(b);
                return response;
            }

            if (LoaiBody.LaVanBan(ctTra) == false)
            {
                // File: hash trong luc noi goi doc, ghi ban ghi khi doc xong.
                response.Content = new NoiDungBamHash(response.Content, ctTra, kq =>
                {
                    b.Response.DurationMs = dongHo.ElapsedMilliseconds;
                    b.Response.Body = NoiDungBody.Tu(kq.Body);
                    if (!kq.DocHet)
                    {
                        b.Response.Error = "Noi goi dong body phan hoi truoc khi doc het — hash / kich thuoc la cua phan da doc.";
                    }

                    GhiAnToan(b);
                });
                return response;
            }

            await response.Content.LoadIntoBufferAsync(cancellationToken);
            byte[] nhanVe = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            b.Response.DurationMs = dongHo.ElapsedMilliseconds;
            b.Response.Body = NoiDungBody.Tu(BoGomBody.Doc(ctTra, nhanVe));
            GhiAnToan(b);
            return response;
        }

        private string MaChuoi()
        {
            if (_http == null || _http.HttpContext == null)
            {
                return string.Empty;
            }

            string? ma = _http.HttpContext.Request.Headers[CorrelationHeaders.HeaderName];
            return ma ?? string.Empty;
        }

        private void GhiAnToan(BanGhiRequest b)
        {
            try
            {
                _ghi.Ghi(b);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _logger.LogError(ex, "Lich su request: khong ghi duoc ban ghi goi ra {Id}", b.Id);
            }
        }
    }

    /// <summary>Ket qua doc xong body phan hoi dang file.</summary>
    public sealed class KetThucDoc
    {
        public KetThucDoc(KetQuaBody body, bool docHet)
        {
            Body = body;
            DocHet = docHet;
        }

        public KetQuaBody Body { get; }

        public bool DocHet { get; }
    }

    /// <summary>Boc body phan hoi dang file: noi goi doc nhu binh thuong, tung khuc di qua BoGomBody.</summary>
    public sealed class NoiDungBamHash : HttpContent
    {
        private readonly HttpContent _goc;
        private readonly string? _contentType;
        private readonly Action<KetThucDoc> _xong;

        public NoiDungBamHash(HttpContent goc, string? contentType, Action<KetThucDoc> xong)
        {
            if (goc == null)
            {
                throw new ArgumentNullException(nameof(goc));
            }

            if (xong == null)
            {
                throw new ArgumentNullException(nameof(xong));
            }

            _goc = goc;
            _contentType = contentType;
            _xong = xong;
            foreach (System.Collections.Generic.KeyValuePair<string, System.Collections.Generic.IEnumerable<string>> h in goc.Headers)
            {
                Headers.TryAddWithoutValidation(h.Key, h.Value);
            }
        }

        protected override async Task<Stream> CreateContentReadStreamAsync()
        {
            Stream s = await _goc.ReadAsStreamAsync();
            return new BamKhiDocStream(s, new BoGomBody(_contentType), _goc.Headers.ContentLength, _xong);
        }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            using (Stream doc = await CreateContentReadStreamAsync())
            {
                await doc.CopyToAsync(stream);
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            long? goc = _goc.Headers.ContentLength;
            length = goc ?? 0;
            return goc.HasValue;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _goc.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    /// <summary>Stream chi doc: moi khuc doc duoc di qua BoGomBody; het (hoac bi dong) thi bao MOT lan.</summary>
    public sealed class BamKhiDocStream : Stream
    {
        private readonly Stream _goc;
        private readonly BoGomBody _gom;
        private readonly Action<KetThucDoc> _xong;
        private readonly long? _doDai;
        private bool _daBao;

        /// <param name="doDai">Content-Length (neu co): noi goi doc du so byte roi dong ma khong doc toi EOF van tinh la doc het.</param>
        public BamKhiDocStream(Stream goc, BoGomBody gom, long? doDai, Action<KetThucDoc> xong)
        {
            if (goc == null)
            {
                throw new ArgumentNullException(nameof(goc));
            }

            if (gom == null)
            {
                throw new ArgumentNullException(nameof(gom));
            }

            if (xong == null)
            {
                throw new ArgumentNullException(nameof(xong));
            }

            _goc = goc;
            _gom = gom;
            _doDai = doDai;
            _xong = xong;
        }

        private void Bao(bool docHet)
        {
            if (_daBao)
            {
                return;
            }

            _daBao = true;
            _xong(new KetThucDoc(_gom.KetQua(), docHet));
        }

        private int SauKhiDoc(byte[] buffer, int offset, int n)
        {
            if (n == 0)
            {
                Bao(true);
            }
            else
            {
                _gom.Them(new ReadOnlySpan<byte>(buffer, offset, n));
            }

            return n;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return SauKhiDoc(buffer, offset, _goc.Read(buffer, offset, count));
        }

        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            int n = await _goc.ReadAsync(buffer.AsMemory(offset, count), cancellationToken);
            return SauKhiDoc(buffer, offset, n);
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            int n = await _goc.ReadAsync(buffer, cancellationToken);
            if (n == 0)
            {
                Bao(true);
            }
            else
            {
                _gom.Them(buffer.Span.Slice(0, n));
            }

            return n;
        }

        public override bool CanRead
        {
            get { return true; }
        }

        public override bool CanSeek
        {
            get { return false; }
        }

        public override bool CanWrite
        {
            get { return false; }
        }

        public override long Length
        {
            get { return _goc.Length; }
        }

        public override long Position
        {
            get { return _goc.Position; }
            set { throw new NotSupportedException(); }
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Bao(_doDai.HasValue && _gom.KichThuoc >= _doDai.Value);
                _gom.Dispose();
                _goc.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
