using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Ocelot.Configuration;
using Ocelot.Configuration.Creator;
using Ocelot.Configuration.File;

namespace Crowd.Gateway.Tests
{
    /// <summary>
    /// Cuon chieu tren K8s: gateway giu ket noi HTTP/1.1 toi ClusterIP cua service, ket noi do dinh vao pod cu. Pod cu nhan
    /// SIGTERM thi Kestrel dong ket noi ranh; request gui dung luc do (PATCH / POST co body khong gui lai duoc) thanh 502.
    /// Chan bang tuoi tho ket noi: moi route phai co PooledConnectionLifetime ngan hon preStopSleepSeconds cua chart tru
    /// thoi gian kube-proxy cap nhat — het preStop thi gateway da bo moi ket noi toi pod dang tat.
    /// </summary>
    public sealed class KetNoiXuongDichVuTests
    {
        /// <summary>Du tru cho kube-proxy go pod khoi Service (giay).</summary>
        private const int DuTruCapNhatService = 3;

        private static FileConfiguration DocOcelot()
        {
            IConfiguration cfg = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("ocelot.json", optional: false, reloadOnChange: false)
                .Build();
            FileConfiguration f = new FileConfiguration();
            cfg.Bind(f);
            return f;
        }

        private static int DocPreStop()
        {
            DirectoryInfo? thuMuc = new DirectoryInfo(AppContext.BaseDirectory);
            while (thuMuc != null && !File.Exists(Path.Combine(thuMuc.FullName, "datn.slnx")))
            {
                thuMuc = thuMuc.Parent;
            }

            Assert.NotNull(thuMuc);
            string values = File.ReadAllText(Path.Combine(thuMuc!.FullName, "deploy", "k8s", "charts", "dich-vu", "values.yaml"));
            Match m = Regex.Match(values, @"^preStopSleepSeconds:\s*(\d+)", RegexOptions.Multiline);
            Assert.True(m.Success, "khong thay preStopSleepSeconds trong chart");
            return int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        }

        [Fact]
        public void Moi_route_dung_ket_noi_song_ngan_hon_preStop_cua_chart()
        {
            FileConfiguration f = DocOcelot();
            int preStop = DocPreStop();
            ServiceProvider sp = new ServiceCollection().BuildServiceProvider();
            HttpHandlerOptionsCreator tao = new HttpHandlerOptionsCreator(sp);

            Assert.NotEmpty(f.Routes);
            foreach (FileRoute r in f.Routes)
            {
                HttpHandlerOptions o = tao.Create(r, f.GlobalConfiguration);
                Assert.True(o.PooledConnectionLifeTime > TimeSpan.Zero, r.UpstreamPathTemplate);
                Assert.True(o.PooledConnectionLifeTime <= TimeSpan.FromSeconds(preStop - DuTruCapNhatService),
                    r.UpstreamPathTemplate + ": ket noi song " + o.PooledConnectionLifeTime + ", preStop " + preStop + "s");
            }
        }
    }
}
