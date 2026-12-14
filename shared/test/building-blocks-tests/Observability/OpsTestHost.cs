using Crowd.BuildingBlocks.Observability;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Crowd.BuildingBlocks.Tests.Observability
{
    /// <summary>
    /// Host Kestrel that tren cong ngau nhien o 127.0.0.1 (khong can goi TestHost) de goi /health/* va /metrics qua HTTP that.
    /// </summary>
    public sealed class OpsTestHost : IAsyncDisposable
    {
        private readonly WebApplication _app;

        private OpsTestHost(WebApplication app, HttpClient http)
        {
            _app = app;
            Http = http;
        }

        public HttpClient Http { get; }

        public IServiceProvider Services
        {
            get { return _app.Services; }
        }

        /// <summary>
        /// Dung host nhu mot service that: AddCrowdObservability (so lieu + trace) + MapCrowdOps; <paramref name="dangKy"/> them
        /// dich vu (phep kiem, gauge...).
        /// </summary>
        public static async Task<OpsTestHost> BatDauAsync(Action<IServiceCollection> dangKy)
        {
            WebApplicationBuilder builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();

            builder.Services.AddCrowdObservability(builder.Configuration, "test-svc");

            dangKy(builder.Services);

            WebApplication app = builder.Build();
            app.MapCrowdOps();
            await app.StartAsync();

            string diaChi = app.Urls.First();
            HttpClient http = new HttpClient { BaseAddress = new Uri(diaChi), Timeout = TimeSpan.FromSeconds(30) };
            return new OpsTestHost(app, http);
        }

        public async ValueTask DisposeAsync()
        {
            Http.Dispose();
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }
}
