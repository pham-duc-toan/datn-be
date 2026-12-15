using System;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Assistant.Api.Services;
using Crowd.Assistant.Api.Workers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Crowd.Assistant.Tests
{
    /// <summary>Client goi model qua API chuan OpenAI: dung body, loi → loi_model, het han tong → huy (ke hoach chatbot 3.4).</summary>
    public sealed class LlmClientTests
    {
        private static LlmClient Tao(HandlerGia handler, Action<LlmOptions>? sua = null)
        {
            LlmOptions o = new LlmOptions { BaseUrl = "http://ollama.test:11434/v1", Model = "qwen3.5:4b" };
            if (sua != null)
            {
                sua(o);
            }

            return new LlmClient(new FactoryGia(handler), Options.Create(o), NullLogger<LlmClient>.Instance);
        }

        private static HttpResponseMessage Json(string json)
        {
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
        }

        private static JsonArray TinMau()
        {
            return new JsonArray { new JsonObject { ["role"] = "user", ["content"] = "xin chao" } };
        }

        [Fact]
        public async Task Gui_dung_url_va_body_chuan_openai_co_cong_cu()
        {
            HandlerGia h = new HandlerGia { XuLy = (r, ct) => Task.FromResult(Json("{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"chao ban\"}}]}")) };
            JsonArray tools = new JsonArray { new JsonObject { ["type"] = "function", ["function"] = new JsonObject { ["name"] = "xem_so_du" } } };

            JsonObject tin = await Tao(h).HoiAsync(TinMau(), tools, CancellationToken.None);

            Assert.Equal("chao ban", (string?)tin["content"]);
            Assert.Equal("http://ollama.test:11434/v1/chat/completions", h.YeuCau[0].RequestUri!.ToString());
            Assert.Equal(HttpMethod.Post, h.YeuCau[0].Method);
            JsonObject body = (JsonObject)JsonNode.Parse(h.Body[0])!;
            Assert.Equal("qwen3.5:4b", (string?)body["model"]);
            Assert.Equal("none", (string?)body["reasoning_effort"]);
            Assert.Equal("auto", (string?)body["tool_choice"]);
            Assert.False((bool)body["stream"]!);
            Assert.True((double)body["temperature"]! <= 0.3);
            Assert.Equal("xem_so_du", (string?)body["tools"]![0]!["function"]!["name"]);
            Assert.Equal("xin chao", (string?)body["messages"]![0]!["content"]);
        }

        [Fact]
        public async Task Khong_co_cong_cu_thi_khong_gui_tools_va_tool_choice()
        {
            HandlerGia h = new HandlerGia { XuLy = (r, ct) => Task.FromResult(Json("{\"choices\":[{\"message\":{\"content\":\"ok\"}}]}")) };

            await Tao(h).HoiAsync(TinMau(), null, CancellationToken.None);

            JsonObject body = (JsonObject)JsonNode.Parse(h.Body[0])!;
            Assert.Null(body["tools"]);
            Assert.Null(body["tool_choice"]);
        }

        [Fact]
        public async Task Tra_ve_nguyen_tool_calls_cua_model()
        {
            string json = "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"\",\"tool_calls\":[{\"id\":\"c1\",\"type\":\"function\",\"function\":{\"name\":\"xem_so_du\",\"arguments\":\"{}\"}}]}}]}";
            HandlerGia h = new HandlerGia { XuLy = (r, ct) => Task.FromResult(Json(json)) };
            JsonObject tin = await Tao(h).HoiAsync(TinMau(), null, CancellationToken.None);
            Assert.Equal("xem_so_du", (string?)tin["tool_calls"]![0]!["function"]!["name"]);
        }

        [Fact]
        public async Task Model_tra_loi_5xx_la_loi_model()
        {
            HandlerGia h = new HandlerGia { XuLy = (r, ct) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("hong") }) };
            LoiTroLyException ex = await Assert.ThrowsAsync<LoiTroLyException>(() => Tao(h).HoiAsync(TinMau(), null, CancellationToken.None));
            Assert.Equal(AssistantMetrics.KetCucLoiModel, ex.KetCuc);
        }

        [Fact]
        public async Task Khong_noi_duoc_ollama_la_loi_model()
        {
            HandlerGia h = new HandlerGia { XuLy = (r, ct) => throw new HttpRequestException("connection refused") };
            LoiTroLyException ex = await Assert.ThrowsAsync<LoiTroLyException>(() => Tao(h).HoiAsync(TinMau(), null, CancellationToken.None));
            Assert.Equal(AssistantMetrics.KetCucLoiModel, ex.KetCuc);
        }

        [Fact]
        public async Task Tra_ve_la_hoac_json_hong_la_loi_model()
        {
            foreach (string xau in new string[] { "{}", "{\"choices\":[]}", "khong phai json", "{\"choices\":[{\"khong\":1}]}" })
            {
                HandlerGia h = new HandlerGia { XuLy = (r, ct) => Task.FromResult(Json(xau)) };
                LoiTroLyException ex = await Assert.ThrowsAsync<LoiTroLyException>(() => Tao(h).HoiAsync(TinMau(), null, CancellationToken.None));
                Assert.Equal(AssistantMetrics.KetCucLoiModel, ex.KetCuc);
            }
        }

        [Fact]
        public async Task Het_han_tong_huy_lan_goi_dang_treo()
        {
            HandlerGia h = new HandlerGia
            {
                XuLy = async (r, ct) =>
                {
                    await Task.Delay(TimeSpan.FromSeconds(30), ct);
                    return Json("{}");
                },
            };
            using (CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(150)))
            {
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Tao(h).HoiAsync(TinMau(), null, cts.Token));
            }
        }

        [Fact]
        public async Task Nap_model_goi_api_generate_o_goc_ollama_voi_keep_alive_30_phut()
        {
            HandlerGia h = new HandlerGia { XuLy = (r, ct) => Task.FromResult(Json("{\"done\":true}")) };

            await Tao(h).NapAsync(CancellationToken.None);

            Assert.Equal("http://ollama.test:11434/api/generate", h.YeuCau[0].RequestUri!.ToString());
            JsonObject body = (JsonObject)JsonNode.Parse(h.Body[0])!;
            Assert.Equal("qwen3.5:4b", (string?)body["model"]);
            Assert.Equal("30m", (string?)body["keep_alive"]);
            Assert.Null(body["prompt"]);
        }

        [Fact]
        public void Goc_ollama_bo_duoi_v1()
        {
            Assert.Equal("http://a:1", new LlmOptions { BaseUrl = "http://a:1/v1" }.GocOllama());
            Assert.Equal("http://a:1", new LlmOptions { BaseUrl = "http://a:1/v1/" }.GocOllama());
            Assert.Equal("http://a:1", new LlmOptions { BaseUrl = "http://a:1" }.GocOllama());
        }
    }

    /// <summary>Han tong 75 giay cho ca cau tra loi (dung chung moi lan goi model + dich vu chu).</summary>
    public sealed class HanTongTests
    {
        [Fact]
        public async Task Het_gio_thi_token_huy_va_da_het_gio_bat()
        {
            using (HanTong han = HanTong.Tao(TimeSpan.FromSeconds(75), TimeProvider.System, CancellationToken.None))
            {
                Assert.False(han.DaHetGio);
                Assert.False(han.Token.IsCancellationRequested);
            }

            using (HanTong han = HanTong.Tao(TimeSpan.FromMilliseconds(80), TimeProvider.System, CancellationToken.None))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(400));
                Assert.True(han.Token.IsCancellationRequested);
                Assert.True(han.DaHetGio);
            }
        }

        [Fact]
        public void Khach_ngat_ket_noi_khong_bi_tinh_la_het_gio()
        {
            using (CancellationTokenSource khach = new CancellationTokenSource())
            using (HanTong han = HanTong.Tao(TimeSpan.FromSeconds(75), TimeProvider.System, khach.Token))
            {
                khach.Cancel();
                Assert.True(han.Token.IsCancellationRequested);
                Assert.False(han.DaHetGio);
            }
        }
    }

    /// <summary>NapModelWorker (ke hoach chatbot 3.5): nap luc khoi dong va moi 10 phut; loi chi log Warning; WarmUp=false thi tat.</summary>
    public sealed class NapModelWorkerTests
    {
        private sealed class LogGhi : ILogger<NapModelWorker>
        {
            public System.Collections.Generic.List<LogLevel> Muc { get; } = new System.Collections.Generic.List<LogLevel>();

            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull
            {
                return null;
            }

            public bool IsEnabled(LogLevel logLevel)
            {
                return true;
            }

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                Muc.Add(logLevel);
            }
        }

        private sealed class LlmNapLoi : ILlmClient
        {
            public int SoLanNap { get; private set; }

            public Task<JsonObject> HoiAsync(JsonArray messages, JsonArray? tools, CancellationToken ct)
            {
                throw new NotSupportedException();
            }

            public Task NapAsync(CancellationToken ct)
            {
                SoLanNap++;
                throw new HttpRequestException("ollama chua chay");
            }
        }

        [Fact]
        public void Chu_ky_nap_la_10_phut()
        {
            Assert.Equal(TimeSpan.FromMinutes(10), NapModelWorker.ChuKy);
        }

        [Fact]
        public async Task Nap_mot_lan_thanh_cong_goi_client_dung_mot_lan()
        {
            LlmGia llm = new LlmGia();
            NapModelWorker w = new NapModelWorker(llm, Options.Create(new LlmOptions()), NullLogger<NapModelWorker>.Instance);

            Assert.True(await w.NapMotLanAsync(CancellationToken.None));
            Assert.Equal(1, llm.SoLanNap);
        }

        [Fact]
        public async Task Loi_nap_chi_ghi_warning_khong_nem_ngoai_le()
        {
            LlmNapLoi llm = new LlmNapLoi();
            LogGhi log = new LogGhi();
            NapModelWorker w = new NapModelWorker(llm, Options.Create(new LlmOptions()), log);

            Assert.False(await w.NapMotLanAsync(CancellationToken.None));

            Assert.Equal(1, llm.SoLanNap);
            Assert.Equal(new LogLevel[] { LogLevel.Warning }, log.Muc.ToArray());
        }

        [Fact]
        public async Task Tat_warmup_thi_worker_khong_nap_lan_nao()
        {
            LlmGia llm = new LlmGia();
            NapModelWorker w = new NapModelWorker(llm, Options.Create(new LlmOptions { WarmUp = false }), NullLogger<NapModelWorker>.Instance);

            await w.StartAsync(CancellationToken.None);
            await Task.Delay(200);
            await w.StopAsync(CancellationToken.None);

            Assert.Equal(0, llm.SoLanNap);
        }

        [Fact]
        public async Task Bat_warmup_thi_nap_ngay_luc_khoi_dong()
        {
            LlmGia llm = new LlmGia();
            NapModelWorker w = new NapModelWorker(llm, Options.Create(new LlmOptions { WarmUp = true }), NullLogger<NapModelWorker>.Instance);

            await w.StartAsync(CancellationToken.None);
            for (int i = 0; i < 50 && llm.SoLanNap == 0; i++)
            {
                await Task.Delay(50);
            }

            await w.StopAsync(CancellationToken.None);

            Assert.Equal(1, llm.SoLanNap);
        }
    }
}
