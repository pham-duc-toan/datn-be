using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;

namespace Crowd.Assistant.Api.Services
{
    /// <summary>Phan hoi cua mot lan GET toi dich vu chu. Body = null khi khong co noi dung / khong phai JSON.</summary>
    public sealed class PhanHoiDichVu
    {
        public int Status { get; init; }

        public JsonNode? Body { get; init; }

        public bool Ok
        {
            get { return Status >= 200 && Status < 300; }
        }
    }

    /// <summary>Dich vu chu khong goi duoc (chua cau hinh dia chi, loi mang): cong cu doi thanh ket cuc loi_dich_vu.</summary>
    public sealed class DichVuChuException : Exception
    {
        public DichVuChuException(string message)
            : base(message)
        {
        }
    }

    /// <summary>
    /// Goi API cua dich vu chu (ke hoach chatbot muc 3 "Goi dich vu chu"). CHI CO GET: tro ly khong the ghi du lieu dau do co
    /// loi o cong cu. Header Authorization cua nguoi hoi duoc chuyen nguyen van — dich vu chu tu kiem quyen nhu khi FE goi (BOLA 3.8).
    /// </summary>
    public interface IDichVuChu
    {
        /// <param name="duongDan">Duong dan nhu qua gateway, vd "/ledger/me/balance?x=1"; dich vu dich chon theo tien to.</param>
        /// <exception cref="DichVuChuException">Khong cau hinh dia chi hoac khong noi duoc.</exception>
        Task<PhanHoiDichVu> GetAsync(string duongDan, string? authorization, CancellationToken ct);
    }

    public sealed class DichVuChu : IDichVuChu
    {
        public const string TenHttpClient = "dich-vu-chu";

        private readonly IHttpClientFactory _factory;
        private readonly IOptions<DichVuChuOptions> _options;

        public DichVuChu(IHttpClientFactory factory, IOptions<DichVuChuOptions> options)
        {
            if (factory == null)
            {
                throw new ArgumentNullException(nameof(factory));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            _factory = factory;
            _options = options;
        }

        /// <summary>Dich vu so huu mot duong dan (theo route cua gateway). null = khong dich vu nao.</summary>
        public static string? TenDichVu(string duongDan)
        {
            string p = duongDan;
            int hoi = p.IndexOf('?');
            if (hoi >= 0)
            {
                p = p.Substring(0, hoi);
            }

            if (p.StartsWith("/projects/search", StringComparison.Ordinal) || p.StartsWith("/projects/feed", StringComparison.Ordinal))
            {
                return "reco";
            }

            string dau = p.Split('/', StringSplitOptions.RemoveEmptyEntries).Length > 0 ? p.Split('/', StringSplitOptions.RemoveEmptyEntries)[0] : string.Empty;
            switch (dau)
            {
                case "projects":
                case "tasks":
                case "annotations":
                    return "project";
                case "ledger":
                    return "ledger";
                case "payments":
                    return "payment";
                case "me":
                case "users":
                    return "identity";
                case "admin":
                    return "admin";
                case "links":
                    return "link";
                default:
                    return null;
            }
        }

        public async Task<PhanHoiDichVu> GetAsync(string duongDan, string? authorization, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(duongDan) || duongDan[0] != '/')
            {
                throw new ArgumentException("Duong dan phai bat dau bang /.", nameof(duongDan));
            }

            string? ten = TenDichVu(duongDan);
            string goc = ten == null ? string.Empty : GocCua(ten);
            if (goc.Length == 0)
            {
                throw new DichVuChuException("Chua cau hinh dia chi dich vu cho " + duongDan.Split('?')[0]);
            }

            try
            {
                HttpClient http = _factory.CreateClient(TenHttpClient);
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, new Uri(goc.TrimEnd('/') + duongDan)))
                {
                    if (!string.IsNullOrEmpty(authorization))
                    {
                        req.Headers.TryAddWithoutValidation("Authorization", authorization);
                    }

                    req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                    using (HttpResponseMessage resp = await http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct))
                    {
                        string chuoi = await resp.Content.ReadAsStringAsync(ct);
                        JsonNode? body = null;
                        if (chuoi.Length > 0)
                        {
                            try
                            {
                                body = JsonNode.Parse(chuoi);
                            }
                            catch (System.Text.Json.JsonException)
                            {
                                body = null;
                            }
                        }

                        return new PhanHoiDichVu { Status = (int)resp.StatusCode, Body = body };
                    }
                }
            }
            catch (HttpRequestException ex)
            {
                throw new DichVuChuException("Khong noi duoc toi dich vu " + ten + ": " + ex.Message);
            }
        }

        private string GocCua(string ten)
        {
            DichVuChuOptions o = _options.Value;
            switch (ten)
            {
                case "identity": return o.IdentityUrl;
                case "project": return o.ProjectUrl;
                case "ledger": return o.LedgerUrl;
                case "payment": return o.PaymentUrl;
                case "admin": return o.AdminUrl;
                case "reco": return o.RecoUrl;
                case "link": return o.LinkUrl;
                default: return string.Empty;
            }
        }
    }
}
