using System;
using System.Linq;
using Microsoft.Extensions.Configuration;
using Ocelot.Configuration.File;

namespace Crowd.Gateway.Tests
{
    /// <summary>
    /// Route cua assistant-svc: bat buoc token, chi GET / POST / DELETE, va gateway cho toi da 90 giay (mot cau hoi cho model
    /// toi ~75 giay; route khac dung mac dinh cua Ocelot).
    /// </summary>
    public sealed class RouteTroLyTests
    {
        private static readonly string[] PhuongThucMong = new string[] { "Delete", "Get", "Post" };

        private static FileRoute DocRouteTroLy()
        {
            IConfiguration cfg = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("ocelot.json", optional: false, reloadOnChange: false)
                .Build();
            FileConfiguration f = new FileConfiguration();
            cfg.Bind(f);
            return f.Routes.Single(r => r.UpstreamPathTemplate == "/assistant/{everything}");
        }

        [Fact]
        public void Route_tro_ly_bat_buoc_bearer_toi_cong_8113_va_cho_toi_da_90_giay()
        {
            FileRoute r = DocRouteTroLy();

            Assert.Equal("Bearer", Assert.Single(r.AuthenticationOptions.AuthenticationProviderKeys));
            Assert.Equal(8113, Assert.Single(r.DownstreamHostAndPorts).Port);
            Assert.Equal(90, r.Timeout);
            Assert.Equal(PhuongThucMong, r.UpstreamHttpMethod.OrderBy(x => x, StringComparer.Ordinal).ToArray());
        }
    }
}
