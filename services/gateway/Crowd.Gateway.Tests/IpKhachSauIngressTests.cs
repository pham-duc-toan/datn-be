using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Crowd.Gateway.Tests
{
    /// <summary>
    /// IP that cua khach sau ingress (kiem-nhieu-ban 5.2): gateway chay sau ingress-nginx nen Connection.RemoteIpAddress la IP
    /// cua pod ingress. UseForwardedHeaders + ProxyTinCay (dai tin cay cau hinh duoc) tra IP khach cho GioiHanTanSuat va Ocelot
    /// {RemoteIpAddress}; nguoi gui ngoai dai tin cay thi header bi bo qua (khach khong gia IP duoc).
    /// </summary>
    public sealed class IpKhachSauIngressTests
    {
        private static ForwardedHeadersMiddleware TaoMiddleware(string? daiTinCay, RequestDelegate tiep)
        {
            Dictionary<string, string?> cauHinh = new Dictionary<string, string?>();
            if (daiTinCay != null)
            {
                cauHinh["ForwardedHeaders:TrustedNetworks:0"] = daiTinCay;
            }

            IConfiguration cfg = new ConfigurationBuilder().AddInMemoryCollection(cauHinh).Build();
            ForwardedHeadersOptions tuyChon = new ForwardedHeadersOptions();
            ProxyTinCay.CauHinh(tuyChon, cfg);
            return new ForwardedHeadersMiddleware(tiep, NullLoggerFactory.Instance, Options.Create(tuyChon));
        }

        private static async Task<string?> IpSauMiddlewareAsync(string? daiTinCay, string ipNguoiGui, string? xff)
        {
            string? thay = null;
            ForwardedHeadersMiddleware mw = TaoMiddleware(daiTinCay, ctx =>
            {
                thay = ctx.Connection.RemoteIpAddress == null ? null : ctx.Connection.RemoteIpAddress.ToString();
                return Task.CompletedTask;
            });

            DefaultHttpContext http = new DefaultHttpContext();
            http.Connection.RemoteIpAddress = IPAddress.Parse(ipNguoiGui);
            if (xff != null)
            {
                http.Request.Headers["X-Forwarded-For"] = xff;
            }

            await mw.Invoke(http);
            return thay;
        }

        [Fact]
        public async Task Ingress_trong_dai_pod_tin_cay_thi_lay_IP_khach_tu_XForwardedFor()
        {
            // Pod ingress 10.244.1.5 chuyen yeu cau cua khach 203.0.113.7: gioi han dang nhap tinh theo khach, khong theo ingress.
            Assert.Equal("203.0.113.7", await IpSauMiddlewareAsync("10.244.0.0/16", "10.244.1.5", "203.0.113.7"));
        }

        [Fact]
        public async Task Hai_khach_khac_nhau_qua_cung_mot_ingress_la_hai_IP()
        {
            string? a = await IpSauMiddlewareAsync("10.244.0.0/16", "10.244.1.5", "203.0.113.7");
            string? b = await IpSauMiddlewareAsync("10.244.0.0/16", "10.244.1.5", "198.51.100.9");
            Assert.NotEqual(a, b);
        }

        [Fact]
        public async Task Khong_khai_dai_tin_cay_nhu_compose_thi_bo_qua_header_va_giu_IP_nguoi_gui()
        {
            // Compose: khach noi qua docker NAT toi gateway, khong khai ForwardedHeaders → hanh vi cu, header gia bi bo qua.
            Assert.Equal("172.18.0.1", await IpSauMiddlewareAsync(null, "172.18.0.1", "6.6.6.6"));
        }

        [Fact]
        public async Task Nguoi_gui_ngoai_dai_tin_cay_khong_gia_duoc_IP()
        {
            // Ai do tu mang ngoai dai pod tu gui X-Forwarded-For gia: khong duoc tin.
            Assert.Equal("198.51.100.20", await IpSauMiddlewareAsync("10.244.0.0/16", "198.51.100.20", "1.2.3.4"));
        }

        [Fact]
        public async Task Khong_co_header_thi_giu_IP_nguoi_gui()
        {
            Assert.Equal("10.244.1.5", await IpSauMiddlewareAsync("10.244.0.0/16", "10.244.1.5", null));
        }
    }
}
