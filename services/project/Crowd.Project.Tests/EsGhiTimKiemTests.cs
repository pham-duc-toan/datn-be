using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Project.Infrastructure.Search;
using Xunit;

namespace Crowd.Project.Tests
{
    /// <summary>Nhu PostgresFact, cho test can Elasticsearch that: dat DATN_TEST_ES (vd "http://127.0.0.1:59201", cum KHONG bat mat khau, dung rieng cho test).</summary>
    public sealed class EsFactAttribute : FactAttribute
    {
        public EsFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DATN_TEST_ES")))
            {
                Skip = "Bo qua: dat DATN_TEST_ES (dia chi Elasticsearch tam) de chay test can Elasticsearch that.";
            }
        }
    }

    /// <summary>
    /// Client GHI index tim kiem (kien truc 3.62) tren Elasticsearch THAT: tao index + chuyen alias tu index cu, ghi / xoa _bulk,
    /// loi rieng tung dong (mapping strict), xoa sach. CHAY TREN CUM RIENG CUA TEST (xoa moi index projects*).
    /// </summary>
    public sealed class EsGhiTimKiemTests
    {
        private static string Url
        {
            get { return Environment.GetEnvironmentVariable("DATN_TEST_ES")!.TrimEnd('/'); }
        }

        private static EsGhiTimKiem TaoClient()
        {
            HttpClient http = new HttpClient();
            EsGhiTimKiem.CauHinh(http, new SearchOptions { Url = Url });
            return new EsGhiTimKiem(http);
        }

        private static void DatLaiCoChiMuc()
        {
            typeof(EsGhiTimKiem).GetField("_daCoChiMuc", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, false);
        }

        private static async Task<string> GoiAsync(HttpMethod method, string duong, string? body = null)
        {
            using (HttpClient http = new HttpClient())
            using (HttpRequestMessage req = new HttpRequestMessage(method, Url + "/" + duong))
            {
                if (body != null)
                {
                    req.Content = new StringContent(body, Encoding.UTF8, "application/json");
                }

                using (HttpResponseMessage r = await http.SendAsync(req))
                {
                    return (int)r.StatusCode + " " + await r.Content.ReadAsStringAsync();
                }
            }
        }

        private static TaiLieuTimKiem TaiLieu(Guid id, Action<JsonObject>? them = null)
        {
            Crowd.Project.Domain.Projects.LabelingProject p = TaiLieuTimKiemTests.DangChay();
            JsonObject nguon = TaiLieuTimKiem.Dung(p, TaiLieuTimKiemTests.Dot(p), TaiLieuTimKiemTests.Luc.AddDays(1))!.Nguon;
            nguon["id"] = id.ToString();
            if (them != null)
            {
                them(nguon);
            }

            return new TaiLieuTimKiem { Id = id, Nguon = nguon };
        }

        private static async Task<long> DemAsync()
        {
            await GoiAsync(HttpMethod.Post, "projects/_refresh");
            string r = await GoiAsync(HttpMethod.Get, "projects/_count");
            using (JsonDocument d = JsonDocument.Parse(r.Substring(r.IndexOf(' ', StringComparison.Ordinal) + 1)))
            {
                return d.RootElement.GetProperty("count").GetInt64();
            }
        }

        [EsFact]
        public async Task Chuyen_alias_tu_index_cu_ghi_xoa_loi_rieng_va_xoa_sach()
        {
            // Dung lai tu dau: cum tam khong co index projects*.
            await GoiAsync(HttpMethod.Delete, "projects_v1");
            await GoiAsync(HttpMethod.Delete, "projects_v2");

            // Mo phong cum cu: projects_v1 co alias projects va mot tai lieu.
            await GoiAsync(HttpMethod.Put, "projects_v1");
            await GoiAsync(HttpMethod.Post, "_aliases", "{\"actions\":[{\"add\":{\"index\":\"projects_v1\",\"alias\":\"projects\"}}]}");

            EsGhiTimKiem es = TaoClient();
            DatLaiCoChiMuc();
            await es.DamBaoChiMucAsync(CancellationToken.None);

            // Alias chi tro vao projects_v2, projects_v1 da xoa.
            string alias = await GoiAsync(HttpMethod.Get, "_alias/projects");
            Assert.StartsWith("200", alias, StringComparison.Ordinal);
            Assert.Contains("projects_v2", alias, StringComparison.Ordinal);
            Assert.DoesNotContain("projects_v1", alias, StringComparison.Ordinal);
            Assert.StartsWith("404", await GoiAsync(HttpMethod.Head, "projects_v1"), StringComparison.Ordinal);

            // Chay lai (nhu instance thu hai khoi dong): khong loi, khong doi gi.
            DatLaiCoChiMuc();
            await es.DamBaoChiMucAsync(CancellationToken.None);
            Assert.Contains("projects_v2", await GoiAsync(HttpMethod.Get, "_alias/projects"), StringComparison.Ordinal);

            // Cum moi tinh (khong co alias) cung tao duoc.
            await GoiAsync(HttpMethod.Delete, "projects_v2");
            DatLaiCoChiMuc();
            await es.DamBaoChiMucAsync(CancellationToken.None);
            Assert.StartsWith("200", await GoiAsync(HttpMethod.Get, "_alias/projects"), StringComparison.Ordinal);

            // Ghi 2 tai lieu + xoa mot id khong co (404 la binh thuong).
            Guid a = Guid.NewGuid();
            Guid b = Guid.NewGuid();
            IReadOnlySet<Guid> loi = await es.GhiLoAsync(new List<TaiLieuTimKiem> { TaiLieu(a), TaiLieu(b) }, new List<Guid> { Guid.NewGuid() }, CancellationToken.None);
            Assert.Empty(loi);
            Assert.Equal(2, await DemAsync());

            // Ghi lai cung id = ghi de, khong them dong.
            await es.GhiLoAsync(new List<TaiLieuTimKiem> { TaiLieu(a) }, new List<Guid>(), CancellationToken.None);
            Assert.Equal(2, await DemAsync());

            // Mot tai lieu sai mapping (truong la, mapping strict): chi dong do loi, dong kia van duoc ghi.
            Guid hong = Guid.NewGuid();
            Guid tot = Guid.NewGuid();
            loi = await es.GhiLoAsync(
                new List<TaiLieuTimKiem> { TaiLieu(hong, n => n["est_minutes"] = 5), TaiLieu(tot) }, new List<Guid>(), CancellationToken.None);
            Assert.Single(loi);
            Assert.Contains(hong, loi);
            Assert.Equal(3, await DemAsync());

            // Xoa theo id.
            loi = await es.GhiLoAsync(new List<TaiLieuTimKiem>(), new List<Guid> { a, b }, CancellationToken.None);
            Assert.Empty(loi);
            Assert.Equal(1, await DemAsync());

            // Xoa sach.
            await es.XoaSachAsync(CancellationToken.None);
            Assert.Equal(0, await DemAsync());
        }
    }
}
