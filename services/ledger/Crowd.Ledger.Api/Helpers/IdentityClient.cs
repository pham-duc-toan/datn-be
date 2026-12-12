using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Internal;
using Microsoft.Extensions.Options;

namespace Crowd.Ledger.Api.Helpers
{
    /// <summary>Tra loi cua identity-svc: GET /internal/users/{id}/invoice-buyer.</summary>
    public sealed class NguoiMuaHoaDon
    {
        public Guid UserId { get; init; }

        /// <summary>Ho ten tren CCCD da xac minh; chua xac minh thi ten hien thi.</summary>
        public string Name { get; init; } = string.Empty;

        public string Email { get; init; } = string.Empty;
    }

    /// <summary>
    /// Hoi identity-svc ho ten + email nguoi thue luc XUAT ban ke chi tieu (C30) — thao tac hiem, khong tren duong nong; ket qua
    /// chi in len ban ke, khong luu. Loi / het gio → DichVuKhongSanSangException (503): khong lay duoc thi khong xuat.
    /// </summary>
    public sealed class IdentityClient
    {
        private readonly HttpClient _http;
        private readonly InternalApiOptions _options;

        public IdentityClient(HttpClient http, IOptions<InternalApiOptions> options)
        {
            if (http == null)
            {
                throw new ArgumentNullException(nameof(http));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            _http = http;
            _options = options.Value;
            _http.Timeout = TimeSpan.FromSeconds(_options.TimeoutSeconds <= 0 ? 10 : _options.TimeoutSeconds);
        }

        /// <summary>null = khong co tai khoan.</summary>
        public async Task<NguoiMuaHoaDon?> LayNguoiMuaHoaDonAsync(Guid userId, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(_options.IdentityUrl))
            {
                throw new DichVuKhongSanSangException("Chua cau hinh InternalApi:IdentityUrl.");
            }

            using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, _options.IdentityUrl.TrimEnd('/') + "/internal/users/" + userId + "/invoice-buyer"))
            {
                req.Headers.Add(InternalApiHeaders.Key, _options.Key);
                try
                {
                    using (HttpResponseMessage r = await _http.SendAsync(req, ct))
                    {
                        if (r.StatusCode == HttpStatusCode.NotFound)
                        {
                            return null;
                        }

                        if (!r.IsSuccessStatusCode)
                        {
                            throw new DichVuKhongSanSangException("identity-svc tra " + (int)r.StatusCode + ".");
                        }

                        return await r.Content.ReadFromJsonAsync<NguoiMuaHoaDon>(ct);
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException)
                {
                    throw new DichVuKhongSanSangException("Khong goi duoc identity-svc: " + ex.Message);
                }
            }
        }

        /// <summary>
        /// Tai khoan dang bi khoa? Hoi CHU du lieu luc RUT tien (thao tac hiem) thay vi giu ban sao
        /// user.blocked / user.unblocked. Khong ton tai cung coi la khoa. Loi / het gio →
        /// DichVuKhongSanSangException (503): khong kiem duoc thi KHONG cho rut (fail closed).
        /// </summary>
        public async Task<bool> DaKhoaAsync(Guid userId, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(_options.IdentityUrl))
            {
                throw new DichVuKhongSanSangException("Chua cau hinh InternalApi:IdentityUrl.");
            }

            using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, _options.IdentityUrl.TrimEnd('/') + "/internal/users/lookup"))
            {
                req.Headers.Add(InternalApiHeaders.Key, _options.Key);
                req.Content = JsonContent.Create(new { userIds = new[] { userId } });
                try
                {
                    using (HttpResponseMessage r = await _http.SendAsync(req, ct))
                    {
                        if (!r.IsSuccessStatusCode)
                        {
                            throw new DichVuKhongSanSangException("identity-svc tra " + (int)r.StatusCode + ".");
                        }

                        List<TrangThaiNguoiDung>? ds = await r.Content.ReadFromJsonAsync<List<TrangThaiNguoiDung>>(ct);
                        TrangThaiNguoiDung? u = ds == null ? null : ds.FirstOrDefault(x => x.UserId == userId);
                        return u == null || u.Locked;
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException)
                {
                    throw new DichVuKhongSanSangException("Khong goi duoc identity-svc: " + ex.Message);
                }
            }
        }
    }

    /// <summary>Phan can dung trong tra loi POST /internal/users/lookup cua identity-svc.</summary>
    public sealed class TrangThaiNguoiDung
    {
        public Guid UserId { get; init; }

        public bool Locked { get; init; }
    }

    /// <summary>Dich vu phu thuoc khong tra loi → 503.</summary>
    public sealed class DichVuKhongSanSangException : Exception
    {
        public DichVuKhongSanSangException(string message)
            : base(message)
        {
        }
    }
}
