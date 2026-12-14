using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Crowd.Project.Infrastructure.Search
{
    /// <summary>Cau hinh cum Elasticsearch tim kiem (muc "Search"). User cua project-svc co quyen GHI + quan ly index projects*.</summary>
    public sealed class SearchOptions
    {
        public const string SectionName = "Search";

        public string Url { get; set; } = string.Empty;

        public string User { get; set; } = string.Empty;

        public string Password { get; set; } = string.Empty;
    }

    /// <summary>Cum tim kiem khong tra loi / tra loi loi — worker dong bo lui lai thu sau, khong bao gio bo cuoc.</summary>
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

    /// <summary>Phia GHI cua cum tim kiem (project-svc la noi duy nhat ghi — kien truc 3.62). Tach interface de test worker khong can ES.</summary>
    public interface IGhiTimKiem
    {
        /// <summary>false = chua cau hinh Search:Url (worker khong chay).</summary>
        bool CoCauHinh { get; }

        /// <summary>Tao index hien tai + chuyen alias "projects" sang no + xoa index cu. Idempotent, an toan khi nhieu instance cung chay.</summary>
        Task DamBaoChiMucAsync(CancellationToken ct);

        /// <summary>
        /// Ghi mot lo (_bulk): upsert tai lieu + xoa id. Tra ve tap id GHI LOI (rong = sach) — chi dong loi nay phai thu lai.
        /// Ca lo khong toi duoc cum / cum tra 5xx → TimKiemKhongSanSangException.
        /// </summary>
        Task<IReadOnlySet<Guid>> GhiLoAsync(IReadOnlyCollection<TaiLieuTimKiem> ghi, IReadOnlyCollection<Guid> xoa, CancellationToken ct);

        /// <summary>Xoa SACH moi tai lieu trong index (seed: DB bi drop + nap lai thi tai lieu cu khong duoc con lai).</summary>
        Task XoaSachAsync(CancellationToken ct);
    }

    /// <summary>
    /// Client HTTP toi cum es-search (kien truc 3.62) — khong dung thu vien client rieng: vai loi goi REST la du.
    /// Ghi qua alias "projects" (index that projects_v2): doi mapping = tao projects_v3, chuyen alias, xoa index cu.
    /// Moi loi mang / HTTP 5xx → TimKiemKhongSanSangException.
    /// </summary>
    public sealed class EsGhiTimKiem : IGhiTimKiem
    {
        public const string Alias = "projects";
        public const string ChiMucHienTai = "projects_v2";

        /// <summary>Index cu (con est_minutes) — xoa khi chuyen alias sang projects_v2.</summary>
        public const string ChiMucCu = "projects_v1";

        /// <summary>
        /// Analyzer: name / mo ta giu dau (standard + lowercase); ".khong_dau" bo dau (asciifolding — "y te" khop "Y tế");
        /// ".ghep" shingle 2 am tiet (tieng Viet: "gan nhan" khop dung cum, xep tren khop roi rac); name_goi_y
        /// search_as_you_type khong dau cho goi y khi dang go.
        /// </summary>
        public const string Mapping = @"{
  ""settings"": {
    ""number_of_shards"": 1,
    ""number_of_replicas"": 0,
    ""refresh_interval"": ""1s"",
    ""analysis"": {
      ""filter"": {
        ""ghep_2"": { ""type"": ""shingle"", ""min_shingle_size"": 2, ""max_shingle_size"": 2, ""output_unigrams"": false }
      },
      ""analyzer"": {
        ""co_dau"": { ""type"": ""custom"", ""tokenizer"": ""standard"", ""filter"": [""lowercase""] },
        ""khong_dau"": { ""type"": ""custom"", ""tokenizer"": ""standard"", ""filter"": [""lowercase"", ""asciifolding""] },
        ""ghep"": { ""type"": ""custom"", ""tokenizer"": ""standard"", ""filter"": [""lowercase"", ""asciifolding"", ""ghep_2""] }
      }
    }
  },
  ""mappings"": {
    ""dynamic"": ""strict"",
    ""properties"": {
      ""id"": { ""type"": ""keyword"" },
      ""name"": { ""type"": ""text"", ""analyzer"": ""co_dau"", ""fields"": {
        ""khong_dau"": { ""type"": ""text"", ""analyzer"": ""khong_dau"" },
        ""ghep"": { ""type"": ""text"", ""analyzer"": ""ghep"" } } },
      ""name_goi_y"": { ""type"": ""search_as_you_type"", ""analyzer"": ""khong_dau"" },
      ""description"": { ""type"": ""text"", ""analyzer"": ""co_dau"", ""fields"": { ""khong_dau"": { ""type"": ""text"", ""analyzer"": ""khong_dau"" } } },
      ""tool_questions"": { ""type"": ""text"", ""analyzer"": ""co_dau"", ""fields"": { ""khong_dau"": { ""type"": ""text"", ""analyzer"": ""khong_dau"" } } },
      ""class_names"": { ""type"": ""text"", ""analyzer"": ""co_dau"", ""fields"": { ""khong_dau"": { ""type"": ""text"", ""analyzer"": ""khong_dau"" } } },
      ""modality"": { ""type"": ""keyword"" },
      ""domains"": { ""type"": ""keyword"" },
      ""languages"": { ""type"": ""keyword"" },
      ""tool_kinds"": { ""type"": ""keyword"" },
      ""owner_id"": { ""type"": ""keyword"" },
      ""reward_vnd"": { ""type"": ""long"" },
      ""slots"": { ""type"": ""integer"" },
      ""question_count"": { ""type"": ""integer"" },
      ""deadline"": { ""type"": ""date"" },
      ""published_at"": { ""type"": ""date"" },
      ""min_level"": { ""type"": ""integer"" },
      ""min_reputation"": { ""type"": ""integer"" },
      ""require_verified_identity"": { ""type"": ""boolean"" },
      ""sensitive_content"": { ""type"": ""boolean"" },
      ""is_private"": { ""type"": ""boolean"" },
      ""require_entrance_test"": { ""type"": ""boolean"" }
    }
  }
}";

        private readonly HttpClient _http;

        // Chung moi instance EsGhiTimKiem (typed client tao moi theo request) — kiem index mot lan moi tien trinh.
        private static volatile bool _daCoChiMuc;

        public EsGhiTimKiem(HttpClient http)
        {
            if (http == null)
            {
                throw new ArgumentNullException(nameof(http));
            }

            _http = http;
        }

        /// <summary>Dat dia chi + Basic auth + han cho mot HttpClient (goi tu DI). Han cho 30 giay: mot lo bulk toi 500 tai lieu.</summary>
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

            http.Timeout = TimeSpan.FromSeconds(30);
            if (!string.IsNullOrEmpty(o.User))
            {
                string the = Convert.ToBase64String(Encoding.UTF8.GetBytes(o.User + ":" + o.Password));
                http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", the);
            }
        }

        public bool CoCauHinh
        {
            get { return _http.BaseAddress != null; }
        }

        public async Task DamBaoChiMucAsync(CancellationToken ct)
        {
            if (_daCoChiMuc)
            {
                return;
            }

            // Alias da tro dung vao index hien tai (va chi no) → xong. Khong thi tao index + chuyen alias.
            List<string> dangGiu = await ChiMucGiuAliasAsync(ct);
            if (!(dangGiu.Count == 1 && dangGiu[0] == ChiMucHienTai))
            {
                using (HttpResponseMessage tao = await GuiAsync(HttpMethod.Put, ChiMucHienTai, Mapping, ct))
                {
                    if (!tao.IsSuccessStatusCode)
                    {
                        string loi = await tao.Content.ReadAsStringAsync(ct);
                        // Nhieu instance cung tao: 400 resource_already_exists coi nhu xong.
                        if (!loi.Contains("resource_already_exists_exception", StringComparison.Ordinal))
                        {
                            throw new TimKiemKhongSanSangException("Tao index " + ChiMucHienTai + " loi: " + loi);
                        }
                    }
                }

                // Mot lenh nguyen tu: go alias khoi cac index dang giu no (vd projects_v1) + gan vao index hien tai — nguoi doc
                // khong bao gio thay khoang trong. Chi go index CO THAT (vua doc) nen khong lenh nao bi 404.
                StringBuilder chuyen = new StringBuilder("{\"actions\":[");
                foreach (string chiMuc in dangGiu)
                {
                    if (chiMuc != ChiMucHienTai)
                    {
                        chuyen.Append("{\"remove\":{\"index\":\"").Append(chiMuc).Append("\",\"alias\":\"").Append(Alias).Append("\"}},");
                    }
                }

                chuyen.Append("{\"add\":{\"index\":\"").Append(ChiMucHienTai).Append("\",\"alias\":\"").Append(Alias).Append("\"}}]}");
                using (HttpResponseMessage a = await GuiAsync(HttpMethod.Post, "_aliases", chuyen.ToString(), ct))
                {
                    string kq = await KiemAsync(a, "Chuyen alias", ct);
                    using (JsonDocument d = JsonDocument.Parse(kq))
                    {
                        JsonElement coLoi;
                        if (d.RootElement.TryGetProperty("errors", out coLoi) && coLoi.ValueKind == JsonValueKind.True)
                        {
                            // Co the ban khac vua chuyen xong (go index da bi go) — kiem lai bang cach doc alias.
                            List<string> sau = await ChiMucGiuAliasAsync(ct);
                            if (!(sau.Count == 1 && sau[0] == ChiMucHienTai))
                            {
                                throw new TimKiemKhongSanSangException("Chuyen alias loi: " + kq);
                            }
                        }
                    }
                }
            }

            // Index cu: xoa neu con (404 = da xoa roi).
            using (HttpResponseMessage x = await GuiAsync(HttpMethod.Delete, ChiMucCu, null, ct))
            {
                if (!x.IsSuccessStatusCode && x.StatusCode != HttpStatusCode.NotFound)
                {
                    await KiemAsync(x, "Xoa index cu", ct);
                }
            }

            _daCoChiMuc = true;
        }

        /// <summary>Cac index dang giu alias "projects" (rong neu alias chua co).</summary>
        private async Task<List<string>> ChiMucGiuAliasAsync(CancellationToken ct)
        {
            List<string> kq = new List<string>();
            using (HttpResponseMessage r = await GuiAsync(HttpMethod.Get, "_alias/" + Alias, null, ct))
            {
                if (r.StatusCode == HttpStatusCode.NotFound)
                {
                    return kq;
                }

                string s = await KiemAsync(r, "Doc alias", ct);
                using (JsonDocument d = JsonDocument.Parse(s))
                {
                    foreach (JsonProperty chiMuc in d.RootElement.EnumerateObject())
                    {
                        kq.Add(chiMuc.Name);
                    }
                }
            }

            return kq;
        }

        public async Task<IReadOnlySet<Guid>> GhiLoAsync(IReadOnlyCollection<TaiLieuTimKiem> ghi, IReadOnlyCollection<Guid> xoa, CancellationToken ct)
        {
            if (ghi == null)
            {
                throw new ArgumentNullException(nameof(ghi));
            }

            if (xoa == null)
            {
                throw new ArgumentNullException(nameof(xoa));
            }

            HashSet<Guid> loi = new HashSet<Guid>();
            if (ghi.Count == 0 && xoa.Count == 0)
            {
                return loi;
            }

            StringBuilder sb = new StringBuilder();
            foreach (TaiLieuTimKiem t in ghi)
            {
                sb.Append("{\"index\":{\"_id\":\"").Append(t.Id.ToString()).Append("\"}}\n");
                sb.Append(t.Nguon.ToJsonString()).Append('\n');
            }

            foreach (Guid id in xoa)
            {
                sb.Append("{\"delete\":{\"_id\":\"").Append(id.ToString()).Append("\"}}\n");
            }

            using (HttpResponseMessage r = await GuiAsync(HttpMethod.Post, Alias + "/_bulk", sb.ToString(), ct, "application/x-ndjson"))
            {
                if (r.StatusCode == HttpStatusCode.NotFound)
                {
                    // Index / alias bi xoa duoi chan ta: lan sau tao lai.
                    _daCoChiMuc = false;
                }

                string body = await KiemAsync(r, "Ghi lo", ct);
                using (JsonDocument d = JsonDocument.Parse(body))
                {
                    if (!d.RootElement.GetProperty("errors").GetBoolean())
                    {
                        return loi;
                    }

                    foreach (JsonElement muc in d.RootElement.GetProperty("items").EnumerateArray())
                    {
                        foreach (JsonProperty x in muc.EnumerateObject())
                        {
                            int st = x.Value.GetProperty("status").GetInt32();
                            // Xoa id khong co (404) la binh thuong.
                            if (st < 300 || (x.Name == "delete" && st == 404))
                            {
                                continue;
                            }

                            JsonElement ma;
                            Guid id;
                            if (x.Value.TryGetProperty("_id", out ma) && Guid.TryParse(ma.GetString(), out id))
                            {
                                loi.Add(id);
                            }
                        }
                    }

                    return loi;
                }
            }
        }

        public async Task XoaSachAsync(CancellationToken ct)
        {
            await DamBaoChiMucAsync(ct);
            // refresh=true: xoa xong la het ngay. conflicts=proceed: ban ghi vua doi giua chung khong lam hong lenh.
            using (HttpResponseMessage r = await GuiAsync(
                HttpMethod.Post, Alias + "/_delete_by_query?refresh=true&conflicts=proceed", "{\"query\":{\"match_all\":{}}}", ct))
            {
                await KiemAsync(r, "Xoa sach index", ct);
            }
        }

        private async Task<HttpResponseMessage> GuiAsync(HttpMethod method, string duong, string? body, CancellationToken ct, string loai = "application/json")
        {
            if (_http.BaseAddress == null)
            {
                throw new TimKiemKhongSanSangException("Chua cau hinh Search:Url.");
            }

            HttpRequestMessage req = new HttpRequestMessage(method, duong);
            if (body != null)
            {
                req.Content = new StringContent(body, Encoding.UTF8);
                req.Content.Headers.ContentType = new MediaTypeHeaderValue(loai);
            }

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

        private static async Task<string> KiemAsync(HttpResponseMessage r, string viec, CancellationToken ct)
        {
            string s = await r.Content.ReadAsStringAsync(ct);
            if (!r.IsSuccessStatusCode)
            {
                throw new TimKiemKhongSanSangException(viec + " loi HTTP " + (int)r.StatusCode + ": " + (s.Length > 500 ? s.Substring(0, 500) : s));
            }

            return s;
        }
    }
}
