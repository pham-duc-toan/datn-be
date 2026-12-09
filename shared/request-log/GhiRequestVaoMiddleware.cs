using System;
using System.Diagnostics;
using System.IO;
using System.Security.Claims;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Correlation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging;

namespace Crowd.BuildingBlocks.RequestLog
{
    /// <summary>
    /// Ghi MOI request client goi vao he thong (kien truc 3.56, dinh dang ban ghi 3.57) — dat DAU TIEN o gateway, truoc CORS / gioi han tan suat
    /// / thu hoi phien, nen ca request bi chan (401, 429, preflight) cung co ban ghi.
    ///
    ///   - Body request: bat bo dem (EnableBuffering) roi doc het qua BoGomBody, tra vi tri ve 0 cho Ocelot doc lai.
    ///   - Body phan hoi: dat BanSaoPhanHoiStream thay body — byte van chay thang cho client.
    ///   - WebSocket: chi ghi lan bat tay (giao thuc "websocket"), thoi luong = thoi gian ket noi mo.
    ///   - Ghi ban ghi SAU khi xu ly xong (co ma tra ve, nguoi dung da kiem, service dich); loi khi ghi khong bao gio
    ///     lam hong request.
    /// </summary>
    public sealed class GhiRequestVaoMiddleware
    {
        private const int CoBoDem = 81920;

        private readonly RequestDelegate _next;
        private readonly IGhiRequest _ghi;
        private readonly GhiRequestVaoOptions _options;
        private readonly ILogger<GhiRequestVaoMiddleware> _logger;

        public GhiRequestVaoMiddleware(RequestDelegate next, IGhiRequest ghi, GhiRequestVaoOptions options, ILogger<GhiRequestVaoMiddleware> logger)
        {
            if (next == null)
            {
                throw new ArgumentNullException(nameof(next));
            }

            if (ghi == null)
            {
                throw new ArgumentNullException(nameof(ghi));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _next = next;
            _ghi = ghi;
            _options = options;
            _logger = logger;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            DateTimeOffset batDau = DateTimeOffset.UtcNow;
            Stopwatch dongHo = Stopwatch.StartNew();
            BanGhiRequest b = new BanGhiRequest();
            b.TimeMs = batDau.ToUnixTimeMilliseconds();
            b.Direction = ChieuRequest.Vao;
            b.Request.Service = _options.TenService;
            b.Request.Method = context.Request.Method;
            b.Request.Url = context.Request.GetDisplayUrl();
            b.Request.ClientIp = DiaChiIp(context.Connection.RemoteIpAddress);
            b.Request.From = "client:" + b.Request.ClientIp;
            b.Request.Headers = HeaderJson.Tu(context.Request.Headers);
            b.Request.ContentType = context.Request.ContentType ?? string.Empty;
            bool laWebSocket = context.WebSockets.IsWebSocketRequest;
            b.Request.Protocol = laWebSocket ? GiaoThuc.WebSocket : GiaoThuc.Http;

            try
            {
                b.Request.Body = NoiDungBody.Tu(await DocBodyRequestAsync(context.Request));
            }
            catch (IOException ex)
            {
                // Client ngat giua chung khi dang gui body: van ghi ban ghi, request tu that bai o buoc sau.
                b.Response.Error = "Doc body request loi: " + ex.Message;
            }

            IHttpResponseBodyFeature? cu = laWebSocket ? null : context.Features.Get<IHttpResponseBodyFeature>();
            BanSaoPhanHoiStream? banSao = null;
            if (cu != null)
            {
                banSao = new BanSaoPhanHoiStream(cu.Stream, () => context.Response.ContentType);
                context.Features.Set<IHttpResponseBodyFeature>(new StreamResponseBodyFeature(banSao, cu));
            }

            try
            {
                await _next(context);
            }
            catch (Exception ex)
            {
                b.Response.Error = ex.GetType().Name + ": " + ex.Message;
                throw;
            }
            finally
            {
                if (cu != null)
                {
                    context.Features.Set<IHttpResponseBodyFeature>(cu);
                }

                dongHo.Stop();
                HoanTat(context, b, banSao, dongHo.ElapsedMilliseconds);
                if (banSao != null)
                {
                    await banSao.DisposeAsync();
                }
            }
        }

        private void HoanTat(HttpContext context, BanGhiRequest b, BanSaoPhanHoiStream? banSao, long ms)
        {
            try
            {
                b.Response.Status = context.Response.StatusCode;
                b.Response.DurationMs = ms;
                b.Response.Headers = HeaderJson.Tu(context.Response.Headers);
                b.Response.ContentType = context.Response.ContentType ?? string.Empty;
                if (banSao != null)
                {
                    b.Response.Body = NoiDungBody.Tu(banSao.KetQua());
                }

                string? ma = context.Response.Headers[CorrelationHeaders.HeaderName];
                if (string.IsNullOrEmpty(ma))
                {
                    ma = context.Request.Headers[CorrelationHeaders.HeaderName];
                }

                b.CorrelationId = ma ?? string.Empty;
                b.UserId = NguoiDung(context.User);
                string? dich = _options.DichDen == null ? null : _options.DichDen(context);
                b.Request.To = string.IsNullOrEmpty(dich) ? _options.TenService : dich;
                _ghi.Ghi(b);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // Ghi lich su khong bao gio duoc lam hong request da xu ly xong.
                _logger.LogError(ex, "Lich su request: khong tao duoc ban ghi {Id}", b.Id);
            }
        }

        /// <summary>
        /// IP nguoi goi dang de doc/de loc: IPv4 ma Kestrel boc trong IPv6 ("::ffff:10.0.0.5") tra ve dang IPv4 ("10.0.0.5").
        /// </summary>
        public static string DiaChiIp(System.Net.IPAddress? ip)
        {
            if (ip == null)
            {
                return string.Empty;
            }

            if (ip.IsIPv4MappedToIPv6)
            {
                return ip.MapToIPv4().ToString();
            }

            return ip.ToString();
        }

        private static async Task<KetQuaBody> DocBodyRequestAsync(HttpRequest request)
        {
            bool coBody = (request.ContentLength.HasValue && request.ContentLength.Value > 0)
                          || request.Headers.TransferEncoding.Count > 0;
            if (!coBody)
            {
                return KetQuaBody.Rong;
            }

            request.EnableBuffering();
            using (BoGomBody gom = new BoGomBody(request.ContentType))
            {
                byte[] dem = new byte[CoBoDem];
                int n;
                while ((n = await request.Body.ReadAsync(dem.AsMemory(0, dem.Length))) > 0)
                {
                    gom.Them(new ReadOnlySpan<byte>(dem, 0, n));
                }

                request.Body.Position = 0;
                return gom.KetQua();
            }
        }

        /// <summary>sub cua token da kiem (gateway kiem token o Ocelot); chua dang nhap → rong.</summary>
        public static string NguoiDung(ClaimsPrincipal? user)
        {
            if (user == null || user.Identity == null || !user.Identity.IsAuthenticated)
            {
                return string.Empty;
            }

            Claim? c = user.FindFirst("sub");
            if (c == null)
            {
                c = user.FindFirst(ClaimTypes.NameIdentifier);
            }

            return c == null ? string.Empty : c.Value;
        }
    }

    /// <summary>Tuy chon cua middleware ghi request vao.</summary>
    public sealed class GhiRequestVaoOptions
    {
        public GhiRequestVaoOptions(string tenService, Func<HttpContext, string?>? dichDen)
        {
            if (string.IsNullOrWhiteSpace(tenService))
            {
                throw new ArgumentException("Thieu ten service.", nameof(tenService));
            }

            TenService = tenService;
            DichDen = dichDen;
        }

        public string TenService { get; }

        /// <summary>Service dich cua request (gateway: host Ocelot da chuyen toi); null → ten service ghi.</summary>
        public Func<HttpContext, string?>? DichDen { get; }
    }
}
