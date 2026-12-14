using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Crowd.Reco.Infrastructure.Search
{
    /// <summary>Cau hinh cum Elasticsearch tim kiem (muc "Search"). User cua reco-svc CHI DOC index projects*.</summary>
    public sealed class SearchOptions
    {
        public const string SectionName = "Search";

        public string Url { get; set; } = string.Empty;

        public string User { get; set; } = string.Empty;

        public string Password { get; set; } = string.Empty;
    }

    /// <summary>Cum tim kiem khong tra loi / tra loi loi — API tra 503 bang loi, feed khong anh huong.</summary>
    public sealed class TimKiemKhongSanSangException : Exception
    {
        public TimKiemKhongSanSangException(string message, Exception? inner)
            : base(message, inner)
        {
        }

        public TimKiemKhongSanSangException()
        {
        }

        public TimKiemKhongSanSangException(string message)
            : base(message)
        {
        }
    }

    /// <summary>
    /// Client HTTP toi cum es-search (kien truc 3.62) — CHI DOC. Index (mapping, tao index, ghi / xoa tai lieu) la viec cua
    /// project-svc, noi duy nhat ghi Elasticsearch; reco-svc chi chay _search tren alias "projects".
    /// Moi loi mang / HTTP 5xx / alias chua co → TimKiemKhongSanSangException.
    /// </summary>
    public sealed class EsTimKiem
    {
        public const string Alias = "projects";

        private readonly HttpClient _http;

        public EsTimKiem(HttpClient http)
        {
            if (http == null)
            {
                throw new ArgumentNullException(nameof(http));
            }

            _http = http;
        }

        /// <summary>Dat dia chi + Basic auth + han cho mot HttpClient (goi tu DI).</summary>
        public static void CauHinh(HttpClient http, SearchOptions o)
        {
            if (http == null)
            {
                throw new ArgumentNullException(nameof(http));
            }

            if (o == null)
            {
                throw new ArgumentNullException(nameof(o));
            }

            if (!string.IsNullOrWhiteSpace(o.Url))
            {
                http.BaseAddress = new Uri(o.Url.TrimEnd('/') + "/");
            }

            http.Timeout = TimeSpan.FromSeconds(5);
            if (!string.IsNullOrEmpty(o.User))
            {
                string the = Convert.ToBase64String(Encoding.UTF8.GetBytes(o.User + ":" + o.Password));
                http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", the);
            }
        }

        /// <summary>Chay mot truy van _search tren alias; tra JSON ket qua.</summary>
        public async Task<JsonDocument> TimAsync(JsonObject truyVan, CancellationToken ct)
        {
            if (truyVan == null)
            {
                throw new ArgumentNullException(nameof(truyVan));
            }

            using (HttpResponseMessage r = await GuiAsync(Alias + "/_search", truyVan.ToJsonString(), ct))
            {
                string s = await r.Content.ReadAsStringAsync(ct);
                if (!r.IsSuccessStatusCode)
                {
                    throw new TimKiemKhongSanSangException("Tim loi HTTP " + (int)r.StatusCode + ": " + (s.Length > 500 ? s.Substring(0, 500) : s));
                }

                return JsonDocument.Parse(s);
            }
        }

        private async Task<HttpResponseMessage> GuiAsync(string duong, string body, CancellationToken ct)
        {
            if (_http.BaseAddress == null)
            {
                throw new TimKiemKhongSanSangException("Chua cau hinh Search:Url.");
            }

            HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, duong);
            req.Content = new StringContent(body, Encoding.UTF8);
            req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

            try
            {
                return await _http.SendAsync(req, ct);
            }
            catch (HttpRequestException ex)
            {
                throw new TimKiemKhongSanSangException("Khong ket noi duoc cum tim kiem.", ex);
            }
            catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
            {
                throw new TimKiemKhongSanSangException("Cum tim kiem qua han tra loi.", ex);
            }
            finally
            {
                req.Dispose();
            }
        }
    }
}
