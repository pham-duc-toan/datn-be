using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.RequestLog;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace Crowd.BuildingBlocks.RequestLog.Tests
{
    /// <summary>Gom ban ghi vao danh sach thay vi Kafka.</summary>
    internal sealed class GhiVaoDanhSach : IGhiRequest
    {
        public List<BanGhiRequest> Ds { get; } = new List<BanGhiRequest>();

        public void Ghi(BanGhiRequest banGhi)
        {
            Ds.Add(banGhi);
        }
    }

    /// <summary>Handler gia lap ben thu ba.</summary>
    internal sealed class BenThuBa : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _traLoi;

        public BenThuBa(Func<HttpRequestMessage, HttpResponseMessage> traLoi)
        {
            _traLoi = traLoi;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(_traLoi(request));
        }
    }

    public sealed class LoaiBodyTests
    {
        [Theory]
        [InlineData("application/json; charset=utf-8", true)]
        [InlineData("application/problem+json", true)]
        [InlineData("application/x-www-form-urlencoded", true)]
        [InlineData("text/html", true)]
        [InlineData("message/rfc822", true)]
        [InlineData("image/png", false)]
        [InlineData("video/mp4", false)]
        [InlineData("application/octet-stream", false)]
        [InlineData("multipart/form-data; boundary=x", false)]
        public void Phan_loai_theo_content_type(string ct, bool vanBan)
        {
            Assert.Equal(vanBan, LoaiBody.LaVanBan(ct));
        }

        [Fact]
        public void Khong_co_content_type_la_chua_biet()
        {
            Assert.Null(LoaiBody.LaVanBan(null));
            Assert.Null(LoaiBody.LaVanBan("  "));
        }
    }

    public sealed class BoGomBodyTests
    {
        private static string Sha(byte[] b)
        {
            return Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
        }

        [Fact]
        public void Body_chu_giu_nguyen_ca_hash()
        {
            byte[] b = Encoding.UTF8.GetBytes("{\"matKhau\":\"bí mật\"}");
            KetQuaBody kq = BoGomBody.Doc("application/json", b);
            Assert.Equal(LoaiBody.VanBan, kq.Loai);
            Assert.Equal("{\"matKhau\":\"bí mật\"}", kq.NoiDung);
            Assert.Equal(b.Length, kq.KichThuoc);
            Assert.Equal(Sha(b), kq.Sha256);
        }

        [Fact]
        public void Body_file_chi_giu_hash_va_kich_thuoc()
        {
            byte[] anh = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0, 1, 2, 3 };
            KetQuaBody kq = BoGomBody.Doc("image/png", anh);
            Assert.Equal(LoaiBody.TepTin, kq.Loai);
            Assert.Equal(string.Empty, kq.NoiDung);
            Assert.Equal(8, kq.KichThuoc);
            Assert.Equal(Sha(anh), kq.Sha256);
        }

        [Fact]
        public void Gom_tung_khuc_cho_cung_hash_voi_ca_khoi()
        {
            byte[] b = new byte[100000];
            new Random(7).NextBytes(b);
            using (BoGomBody g = new BoGomBody("application/zip"))
            {
                g.Them(new ReadOnlySpan<byte>(b, 0, 30000));
                g.Them(new ReadOnlySpan<byte>(b, 30000, 70000));
                Assert.Equal(Sha(b), g.KetQua().Sha256);
            }
        }

        [Fact]
        public void Khong_content_type_thi_xet_byte()
        {
            Assert.Equal(LoaiBody.VanBan, BoGomBody.Doc(null, Encoding.UTF8.GetBytes("xin chào")).Loai);
            Assert.Equal(LoaiBody.TepTin, BoGomBody.Doc(null, new byte[] { 65, 0, 66 }).Loai);
            Assert.Equal(LoaiBody.TepTin, BoGomBody.Doc(null, new byte[] { 0xC3, 0x28 }).Loai);
        }

        [Fact]
        public void Body_rong_la_none()
        {
            Assert.Equal(LoaiBody.Khong, BoGomBody.Doc("application/json", Array.Empty<byte>()).Loai);
        }

        [Fact]
        public void Body_request_dang_chu_khong_co_tran_giu_nguyen_van()
        {
            // Lon hon tran ban sao phan hoi (16 MiB) van giu nguyen: body request la bang chung nguoi dung da gui gi.
            byte[] b = new byte[BoGomBody.TranPhanHoi + 1];
            Array.Fill(b, (byte)'a');
            KetQuaBody kq = BoGomBody.Doc("text/csv", b);
            Assert.Equal(LoaiBody.VanBan, kq.Loai);
            Assert.Equal(b.Length, kq.NoiDung.Length);
            Assert.Equal(Sha(b), kq.Sha256);
        }

        [Fact]
        public void Ban_sao_phan_hoi_qua_tran_chi_con_hash()
        {
            byte[] b = Encoding.UTF8.GetBytes("0123456789ABC");
            using (BoGomBody g = new BoGomBody("text/csv", 10))
            {
                g.Them(b);
                KetQuaBody kq = g.KetQua();
                Assert.Equal(LoaiBody.VanBanLon, kq.Loai);
                Assert.Equal(string.Empty, kq.NoiDung);
                Assert.Equal(b.Length, kq.KichThuoc);
                Assert.Equal(Sha(b), kq.Sha256);
            }
        }

        [Fact]
        public void Khai_la_chu_nhung_khong_phai_utf8_thi_la_file()
        {
            KetQuaBody kq = BoGomBody.Doc("application/json", new byte[] { 0x7B, 0xC3, 0x28, 0x7D });
            Assert.Equal(LoaiBody.TepTin, kq.Loai);
            Assert.Equal(4, kq.KichThuoc);
        }
    }

    public sealed class GhiRequestKafkaTests
    {
        private static string[] Cap(string ten, string giaTri)
        {
            return new string[] { ten, giaTri };
        }

        private static NoiDungBody Chu(string text, string sha)
        {
            return new NoiDungBody { Kind = LoaiBody.VanBan, Size = text.Length, Sha256 = sha, Text = text };
        }

        [Fact]
        public void Message_gom_cot_loc_va_hai_doan_request_response()
        {
            BanGhiRequest b = new BanGhiRequest();
            b.TimeMs = 1765249445678;
            b.UserId = "u1";
            b.CorrelationId = "c1";
            b.Request.Method = "POST";
            b.Request.Headers.Add(Cap("X-B", "2"));
            b.Request.Headers.Add(Cap("X-A", "1"));
            b.Request.Headers.Add(Cap("X-A", "3"));
            b.Request.Body = Chu("abc", "aa");
            b.Response.Status = 201;
            b.Response.Body = new NoiDungBody { Kind = LoaiBody.TepTin, Size = 9, Sha256 = "bb" };

            byte[] json = GhiRequestKafka.ThanhByte(b, 67108864);
            using (JsonDocument d = JsonDocument.Parse(json))
            {
                JsonElement g = d.RootElement;
                Assert.Equal(1765249445678, g.GetProperty("time_ms").GetInt64());
                Assert.Equal("in", g.GetProperty("direction").GetString());
                Assert.Equal("u1", g.GetProperty("user_id").GetString());
                Assert.Equal("c1", g.GetProperty("correlation_id").GetString());
                JsonElement rq = g.GetProperty("request");
                Assert.Equal("abc", rq.GetProperty("body").GetProperty("text").GetString());
                Assert.Equal("[[\"X-B\",\"2\"],[\"X-A\",\"1\"],[\"X-A\",\"3\"]]", rq.GetProperty("headers").GetRawText());
                JsonElement rs = g.GetProperty("response");
                Assert.Equal(201, rs.GetProperty("status").GetInt32());
                // Body file: khong co truong text, chi size + sha256.
                Assert.False(rs.GetProperty("body").TryGetProperty("text", out _));
                Assert.Equal("file", rs.GetProperty("body").GetProperty("kind").GetString());
            }
        }

        [Fact]
        public void Qua_tran_bo_noi_dung_phan_hoi_truoc_giu_nguyen_request()
        {
            BanGhiRequest b = new BanGhiRequest();
            b.Request.Body = Chu(new string('x', 9000), "aa");
            b.Response.Body = Chu(new string('y', 3000), "bb");

            // Tran = 64 KB du phong + 10000 byte: bo phan hoi (du nho hon request) la du — request giu nguyen van.
            GhiRequestKafka.ThanhByte(b, 65536 + 10000);
            Assert.Null(b.Response.Body.Text);
            Assert.Equal(LoaiBody.VanBanLon, b.Response.Body.Kind);
            Assert.Equal("bb", b.Response.Body.Sha256);
            Assert.Equal(9000, b.Request.Body.Text!.Length);
            Assert.Equal(LoaiBody.VanBan, b.Request.Body.Kind);
        }

        [Fact]
        public void Chi_khi_request_mot_minh_van_qua_tran_moi_bo_noi_dung_request()
        {
            BanGhiRequest b = new BanGhiRequest();
            b.Request.Body = Chu(new string('x', 9000), "aa");

            GhiRequestKafka.ThanhByte(b, 65536 + 5000);
            Assert.Null(b.Request.Body.Text);
            Assert.Equal(LoaiBody.VanBanLon, b.Request.Body.Kind);
            Assert.Equal("aa", b.Request.Body.Sha256);
        }
    }

    public sealed class GhiRequestRaTests
    {
        private static HttpClient Client(GhiVaoDanhSach ghi, Func<HttpRequestMessage, HttpResponseMessage> traLoi)
        {
            GhiRequestRaHandler h = new GhiRequestRaHandler(ghi, "payment", null, NullLogger.Instance);
            h.InnerHandler = new BenThuBa(traLoi);
            return new HttpClient(h);
        }

        [Fact]
        public async Task Goi_ra_ghi_du_header_va_body_hai_chieu()
        {
            GhiVaoDanhSach ghi = new GhiVaoDanhSach();
            using (HttpClient c = Client(ghi, r =>
            {
                HttpResponseMessage m = new HttpResponseMessage(HttpStatusCode.OK);
                m.Content = new StringContent("{\"resultCode\":0}", Encoding.UTF8, "application/json");
                return m;
            }))
            {
                HttpRequestMessage yc = new HttpRequestMessage(HttpMethod.Post, "https://test-payment.momo.vn/v2/gateway/api/create");
                yc.Headers.TryAddWithoutValidation("Authorization", "Bearer khoa-that");
                yc.Content = new StringContent("{\"amount\":50000}", Encoding.UTF8, "application/json");
                HttpResponseMessage tl = await c.SendAsync(yc);
                Assert.Equal("{\"resultCode\":0}", await tl.Content.ReadAsStringAsync());
            }

            BanGhiRequest b = Assert.Single(ghi.Ds);
            Assert.Equal(ChieuRequest.Ra, b.Direction);
            Assert.Equal("payment", b.Request.From);
            Assert.Equal("test-payment.momo.vn", b.Request.To);
            Assert.Equal(200, b.Response.Status);
            Assert.Equal("{\"amount\":50000}", b.Request.Body.Text);
            Assert.Equal("{\"resultCode\":0}", b.Response.Body.Text);
            // Khong che: Authorization giu nguyen lam bang chung.
            Assert.Contains(b.Request.Headers, h => h[0] == "Authorization" && h[1] == "Bearer khoa-that");
        }

        [Fact]
        public async Task Header_giu_thu_tu_va_tung_gia_tri_lap_lai()
        {
            GhiVaoDanhSach ghi = new GhiVaoDanhSach();
            using (HttpClient c = Client(ghi, r =>
            {
                HttpResponseMessage m = new HttpResponseMessage(HttpStatusCode.OK);
                m.Headers.TryAddWithoutValidation("Set-Cookie", "a=1; Path=/");
                m.Headers.TryAddWithoutValidation("Set-Cookie", "b=2, c=3");
                return m;
            }))
            {
                HttpRequestMessage yc = new HttpRequestMessage(HttpMethod.Get, "https://safebrowsing.googleapis.com/v4");
                yc.Headers.TryAddWithoutValidation("X-Zeta", "1");
                yc.Headers.TryAddWithoutValidation("X-Alpha", "2");
                yc.Headers.TryAddWithoutValidation("X-Zeta", "3");
                await c.SendAsync(yc);
            }

            BanGhiRequest b = Assert.Single(ghi.Ds);
            Assert.Equal("X-Zeta|1;X-Zeta|3;X-Alpha|2", Noi(b.Request.Headers));
            // Hai dong Set-Cookie giu rieng, gia tri co dau phay khong bi tach / noi.
            Assert.Equal("Set-Cookie|a=1; Path=/;Set-Cookie|b=2, c=3", Noi(b.Response.Headers));
        }

        private static string Noi(List<string[]> headers)
        {
            List<string> ds = new List<string>();
            foreach (string[] h in headers)
            {
                ds.Add(h[0] + "|" + h[1]);
            }

            return string.Join(";", ds);
        }

        [Fact]
        public async Task Phan_hoi_dang_file_chi_ghi_khi_doc_het_va_chi_hash()
        {
            GhiVaoDanhSach ghi = new GhiVaoDanhSach();
            byte[] file = new byte[50000];
            new Random(3).NextBytes(file);
            using (HttpClient c = Client(ghi, r =>
            {
                HttpResponseMessage m = new HttpResponseMessage(HttpStatusCode.OK);
                ByteArrayContent noiDung = new ByteArrayContent(file);
                noiDung.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/zip");
                m.Content = noiDung;
                return m;
            }))
            {
                HttpResponseMessage tl = await c.GetAsync("https://bucket.s3.amazonaws.com/a.zip", HttpCompletionOption.ResponseHeadersRead);
                Assert.Empty(ghi.Ds);
                using (Stream s = await tl.Content.ReadAsStreamAsync())
                {
                    using (MemoryStream ra = new MemoryStream())
                    {
                        await s.CopyToAsync(ra);
                        Assert.Equal(file, ra.ToArray());
                    }
                }
            }

            BanGhiRequest b = Assert.Single(ghi.Ds);
            Assert.Equal(LoaiBody.TepTin, b.Response.Body.Kind);
            Assert.Null(b.Response.Body.Text);
            Assert.Equal(file.Length, b.Response.Body.Size);
            Assert.Equal(Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant(), b.Response.Body.Sha256);
            Assert.Equal(string.Empty, b.Response.Error);
        }

        [Fact]
        public async Task Loi_mang_van_ghi_status_0_roi_nem_lai()
        {
            GhiVaoDanhSach ghi = new GhiVaoDanhSach();
            using (HttpClient c = Client(ghi, r => throw new HttpRequestException("khong ket noi duoc")))
            {
                await Assert.ThrowsAsync<HttpRequestException>(() => c.GetAsync("https://challenges.cloudflare.com/turnstile"));
            }

            BanGhiRequest b = Assert.Single(ghi.Ds);
            Assert.Equal(0, b.Response.Status);
            Assert.Contains("khong ket noi duoc", b.Response.Error, StringComparison.Ordinal);
        }
    }

    public sealed class GhiRequestVaoTests
    {
        [Fact]
        public async Task Middleware_ghi_body_request_va_ban_sao_phan_hoi()
        {
            GhiVaoDanhSach ghi = new GhiVaoDanhSach();
            string? docDuoc = null;
            RequestDelegate tiep = async ctx =>
            {
                // Ocelot doc lai body sau middleware.
                using (StreamReader r = new StreamReader(ctx.Request.Body, Encoding.UTF8, false, 1024, true))
                {
                    docDuoc = await r.ReadToEndAsync();
                }

                ctx.Response.StatusCode = 201;
                ctx.Response.ContentType = "application/json";
                await ctx.Response.WriteAsync("{\"id\":\"p1\"}");
            };
            GhiRequestVaoMiddleware mw = new GhiRequestVaoMiddleware(
                tiep, ghi, new GhiRequestVaoOptions("gateway", c => "project:8102"), NullLogger<GhiRequestVaoMiddleware>.Instance);

            DefaultHttpContext ctx = new DefaultHttpContext();
            ctx.Request.Method = "POST";
            ctx.Request.Scheme = "http";
            ctx.Request.Host = new HostString("localhost", 18080);
            ctx.Request.Path = "/projects";
            ctx.Request.ContentType = "application/json";
            ctx.Request.Headers["Cookie"] = "phien=abc";
            ctx.Request.Headers.Append("X-Lap", "mot");
            ctx.Request.Headers.Append("X-Lap", "hai");
            byte[] gui = Encoding.UTF8.GetBytes("{\"ten\":\"Du an A\"}");
            ctx.Request.Body = new MemoryStream(gui);
            ctx.Request.ContentLength = gui.Length;
            MemoryStream thatRa = new MemoryStream();
            ctx.Response.Body = thatRa;
            ctx.Connection.RemoteIpAddress = IPAddress.Parse("10.88.0.9");

            await mw.InvokeAsync(ctx);

            Assert.Equal("{\"ten\":\"Du an A\"}", docDuoc);
            Assert.Equal("{\"id\":\"p1\"}", Encoding.UTF8.GetString(thatRa.ToArray()));
            BanGhiRequest b = Assert.Single(ghi.Ds);
            Assert.Equal(ChieuRequest.Vao, b.Direction);
            Assert.Equal("client:10.88.0.9", b.Request.From);
            Assert.Equal("project:8102", b.Request.To);
            Assert.Equal(201, b.Response.Status);
            Assert.Equal("{\"ten\":\"Du an A\"}", b.Request.Body.Text);
            Assert.Equal("{\"id\":\"p1\"}", b.Response.Body.Text);
            Assert.Contains(b.Request.Headers, h => h[0] == "Cookie" && h[1] == "phien=abc");
            // Header lap lai: moi gia tri mot cap, dung thu tu.
            Assert.Equal("mot|hai", string.Join("|", b.Request.Headers.FindAll(h => h[0] == "X-Lap").ConvertAll(h => h[1])));
        }

        [Fact]
        public void Ip_v4_boc_trong_v6_ghi_dang_v4()
        {
            Assert.Equal("10.88.0.1", GhiRequestVaoMiddleware.DiaChiIp(IPAddress.Parse("::ffff:10.88.0.1")));
            Assert.Equal("2001:db8::1", GhiRequestVaoMiddleware.DiaChiIp(IPAddress.Parse("2001:db8::1")));
            Assert.Equal(string.Empty, GhiRequestVaoMiddleware.DiaChiIp(null));
        }
    }
}
