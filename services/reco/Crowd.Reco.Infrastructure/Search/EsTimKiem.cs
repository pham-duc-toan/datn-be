using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Reco.Domain;

namespace Crowd.Reco.Infrastructure.Search
{
    /// <summary>Cau hinh cum Elasticsearch tim kiem (muc "Search").</summary>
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

    /// <summary>Mot tai lieu du an trong index projects (chi du an DANG NHAN BAI).</summary>
    public sealed class TaiLieuDuAn
    {
        public required Guid Id { get; init; }

        public required JsonObject Nguon { get; init; }

        /// <summary>Dau van tay noi dung — doi thi ghi lai, khong doi thi bo qua.</summary>
        public required string DauVanTay { get; init; }

        /// <summary>Dung tai lieu tu du an trong anh catalog (cung so phut uoc tinh voi the feed).</summary>
        public static TaiLieuDuAn Tu(DuAnGoiY p, ThongKeCho thongKe)
        {
            if (p == null)
            {
                throw new ArgumentNullException(nameof(p));
            }

            if (thongKe == null)
            {
                throw new ArgumentNullException(nameof(thongKe));
            }

            int phut = (int)Math.Max(1, Math.Ceiling(Math.Max(0.5, p.QuestionCount * thongKe.GiayMoiCau(p) / 60.0)));
            JsonObject o = new JsonObject
            {
                ["id"] = p.Id.ToString(),
                ["name"] = p.Name,
                ["name_goi_y"] = p.Name,
                ["description"] = p.Description,
                ["tool_questions"] = Mang(p.Tools.Where(t => !string.IsNullOrWhiteSpace(t.Question)).Select(t => t.Question!)),
                ["class_names"] = Mang(p.Tools.SelectMany(t => t.Classes).Distinct(StringComparer.Ordinal)),
                ["modality"] = p.Modality,
                ["domains"] = Mang(p.Domains),
                ["languages"] = Mang(p.Languages),
                ["tool_kinds"] = Mang(p.ToolKinds),
                ["owner_id"] = p.OwnerId.ToString(),
                ["reward_vnd"] = p.RewardVnd,
                ["slots"] = p.Slots,
                ["question_count"] = p.QuestionCount,
                ["est_minutes"] = phut,
                ["deadline"] = p.Deadline.HasValue ? p.Deadline.Value.UtcDateTime.ToString("O", CultureInfo.InvariantCulture) : null,
                ["published_at"] = p.PublishedAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
                ["min_level"] = p.MinLevel,
                ["min_reputation"] = p.MinReputation,
                ["require_verified_identity"] = p.RequireVerifiedIdentity,
                ["sensitive_content"] = p.SensitiveContent,
                ["is_private"] = p.IsPrivate,
                ["require_entrance_test"] = p.RequireEntranceTest,
            };

            string json = o.ToJsonString();
            string dau = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
            return new TaiLieuDuAn { Id = p.Id, Nguon = o, DauVanTay = dau };
        }

        private static JsonArray Mang(IEnumerable<string> ds)
        {
            JsonArray a = new JsonArray();
            foreach (string s in ds)
            {
                a.Add(s);
            }

            return a;
        }
    }

    /// <summary>
    /// Client HTTP toi cum es-search (kien truc 3.62) — khong dung thu vien client rieng: vai loi goi REST la du.
    /// Doc / ghi qua alias "projects" (index that projects_v1): doi mapping = tao projects_v2, nap lai, doi alias.
    /// Moi loi mang / HTTP 5xx → TimKiemKhongSanSangException.
    /// </summary>
    public sealed class EsTimKiem
    {
        public const string Alias = "projects";
        public const string ChiMucHienTai = "projects_v1";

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
      ""est_minutes"": { ""type"": ""integer"" },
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
        // Chung moi instance EsTimKiem (typed client tao moi theo request) — kiem index mot lan moi tien trinh.
        private static volatile bool _daCoChiMuc;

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

        public bool CoCauHinh
        {
            get { return _http.BaseAddress != null; }
        }

        /// <summary>Tao index + alias neu chua co (nhieu instance cung tao: 400 resource_already_exists coi nhu xong).</summary>
        public async Task DamBaoChiMucAsync(CancellationToken ct)
        {
            if (_daCoChiMuc)
            {
                return;
            }

            using (HttpResponseMessage co = await GuiAsync(HttpMethod.Head, Alias, null, ct))
            {
                if (co.StatusCode == HttpStatusCode.OK)
                {
                    _daCoChiMuc = true;
                    return;
                }
            }

            using (HttpResponseMessage tao = await GuiAsync(HttpMethod.Put, ChiMucHienTai, Mapping, ct))
            {
                if (!tao.IsSuccessStatusCode)
                {
                    string loi = await tao.Content.ReadAsStringAsync(ct);
                    if (!loi.Contains("resource_already_exists_exception", StringComparison.Ordinal))
                    {
                        throw new TimKiemKhongSanSangException("Tao index " + ChiMucHienTai + " loi: " + loi);
                    }
                }
            }

            string alias = "{\"actions\":[{\"add\":{\"index\":\"" + ChiMucHienTai + "\",\"alias\":\"" + Alias + "\"}}]}";
            using (HttpResponseMessage a = await GuiAsync(HttpMethod.Post, "_aliases", alias, ct))
            {
                await KiemAsync(a, "Gan alias", ct);
            }

            _daCoChiMuc = true;
        }

        /// <summary>Ghi mot lo (bulk): upsert tai lieu + xoa id. Tra ve so loi tung dong (0 = sach).</summary>
        public async Task<int> GhiLoAsync(IReadOnlyCollection<TaiLieuDuAn> ghi, IReadOnlyCollection<Guid> xoa, CancellationToken ct)
        {
            if (ghi.Count == 0 && xoa.Count == 0)
            {
                return 0;
            }

            StringBuilder sb = new StringBuilder();
            foreach (TaiLieuDuAn t in ghi)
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
                string body = await KiemAsync(r, "Ghi lo", ct);
                using (JsonDocument d = JsonDocument.Parse(body))
                {
                    if (!d.RootElement.GetProperty("errors").GetBoolean())
                    {
                        return 0;
                    }

                    int loi = 0;
                    foreach (JsonElement muc in d.RootElement.GetProperty("items").EnumerateArray())
                    {
                        foreach (JsonProperty x in muc.EnumerateObject())
                        {
                            int st = x.Value.GetProperty("status").GetInt32();
                            // xoa id khong co (404) la binh thuong.
                            if (st >= 300 && !(x.Name == "delete" && st == 404))
                            {
                                loi++;
                            }
                        }
                    }

                    return loi;
                }
            }
        }

        /// <summary>Moi id dang co trong index (doi chieu toan bo khi khoi dong) — chi lay _id, phan trang search_after.</summary>
        public async Task<HashSet<Guid>> TatCaIdAsync(CancellationToken ct)
        {
            HashSet<Guid> kq = new HashSet<Guid>();
            string? sau = null;
            while (true)
            {
                string body = "{\"size\":5000,\"_source\":false,\"sort\":[{\"id\":\"asc\"}]"
                              + (sau == null ? string.Empty : ",\"search_after\":[\"" + sau + "\"]") + "}";
                using (HttpResponseMessage r = await GuiAsync(HttpMethod.Post, Alias + "/_search", body, ct))
                {
                    string s = await KiemAsync(r, "Doc id", ct);
                    using (JsonDocument d = JsonDocument.Parse(s))
                    {
                        JsonElement hits = d.RootElement.GetProperty("hits").GetProperty("hits");
                        int n = 0;
                        foreach (JsonElement h in hits.EnumerateArray())
                        {
                            n++;
                            Guid id;
                            string? ma = h.GetProperty("_id").GetString();
                            if (ma != null && Guid.TryParse(ma, out id))
                            {
                                kq.Add(id);
                            }

                            sau = ma;
                        }

                        if (n < 5000)
                        {
                            return kq;
                        }
                    }
                }
            }
        }

        /// <summary>Chay mot truy van _search tren alias; tra JSON ket qua.</summary>
        public async Task<JsonDocument> TimAsync(JsonObject truyVan, CancellationToken ct)
        {
            if (truyVan == null)
            {
                throw new ArgumentNullException(nameof(truyVan));
            }

            await DamBaoChiMucAsync(ct);
            using (HttpResponseMessage r = await GuiAsync(HttpMethod.Post, Alias + "/_search", truyVan.ToJsonString(), ct))
            {
                string s = await KiemAsync(r, "Tim", ct);
                return JsonDocument.Parse(s);
            }
        }

        /// <summary>Lam moi index ngay (chi dung cho kiem thu / sau dong bo toan bo).</summary>
        public async Task LamMoiAsync(CancellationToken ct)
        {
            using (HttpResponseMessage r = await GuiAsync(HttpMethod.Post, Alias + "/_refresh", null, ct))
            {
                await KiemAsync(r, "Lam moi", ct);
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
