using System;
using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Crowd.Assistant.Api.Services
{
    /// <summary>Goi model qua API chuan OpenAI. Tach thanh interface de test thay model gia bang HttpMessageHandler hoac ban gia.</summary>
    public interface ILlmClient
    {
        /// <summary>
        /// Gui hoi thoai (+ cong cu) toi model, tra ve tin nhan assistant (choices[0].message, co the co tool_calls).
        /// <paramref name="ct"/> la token cua han tong: het han → LoiTroLyException het_gio; loi mang / HTTP → loi_model.
        /// </summary>
        Task<JsonObject> HoiAsync(JsonArray messages, JsonArray? tools, CancellationToken ct);

        /// <summary>Nap model vao bo nho (khong sinh chu) — NapModelWorker goi.</summary>
        Task NapAsync(CancellationToken ct);
    }

    public sealed class LlmClient : ILlmClient
    {
        public const string TenHttpClient = "llm";

        private readonly IHttpClientFactory _factory;
        private readonly IOptions<LlmOptions> _options;
        private readonly ILogger<LlmClient> _logger;

        public LlmClient(IHttpClientFactory factory, IOptions<LlmOptions> options, ILogger<LlmClient> logger)
        {
            if (factory == null)
            {
                throw new ArgumentNullException(nameof(factory));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _factory = factory;
            _options = options;
            _logger = logger;
        }

        public async Task<JsonObject> HoiAsync(JsonArray messages, JsonArray? tools, CancellationToken ct)
        {
            if (messages == null)
            {
                throw new ArgumentNullException(nameof(messages));
            }

            LlmOptions o = _options.Value;
            JsonObject body = new JsonObject
            {
                ["model"] = o.Model,
                ["messages"] = messages.DeepClone(),
                ["stream"] = false,
                // Tat "suy nghi" cua model: cau tra loi nghiep vu ngan, can nhanh va khong ton token.
                ["reasoning_effort"] = "none",
                ["temperature"] = o.Temperature,
                ["max_tokens"] = o.MaxTokens,
            };
            if (tools != null && tools.Count > 0)
            {
                body["tools"] = tools.DeepClone();
                body["tool_choice"] = "auto";
            }

            string url = o.BaseUrl.TrimEnd('/') + "/chat/completions";
            long batDau = Stopwatch.GetTimestamp();
            try
            {
                HttpClient http = _factory.CreateClient(TenHttpClient);
                using (StringContent noiDung = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"))
                using (HttpResponseMessage resp = await http.PostAsync(new Uri(url), noiDung, ct))
                {
                    string chuoi = await resp.Content.ReadAsStringAsync(ct);
                    if (!resp.IsSuccessStatusCode)
                    {
                        string cat = chuoi.Length > 300 ? chuoi.Substring(0, 300) : chuoi;
                        throw new LoiTroLyException(AssistantMetrics.KetCucLoiModel, "Model tra ve " + (int)resp.StatusCode + ": " + cat);
                    }

                    JsonNode? goc = JsonNode.Parse(chuoi);
                    JsonObject? tin = null;
                    JsonArray? choices = goc == null ? null : goc["choices"] as JsonArray;
                    if (choices != null && choices.Count > 0 && choices[0] != null)
                    {
                        tin = choices[0]!["message"] as JsonObject;
                    }

                    if (tin == null)
                    {
                        throw new LoiTroLyException(AssistantMetrics.KetCucLoiModel, "Model tra ve dinh dang la (khong co choices[0].message).");
                    }

                    return tin;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                // Het han tong hay khach ngat ket noi: nguoi goi (TroLyService) phan biet bang HanTong.DaHetGio.
                throw;
            }
            catch (HttpRequestException ex)
            {
                throw new LoiTroLyException(AssistantMetrics.KetCucLoiModel, "Khong goi duoc model (" + ex.Message + ")");
            }
            catch (System.Text.Json.JsonException ex)
            {
                throw new LoiTroLyException(AssistantMetrics.KetCucLoiModel, "Model tra ve JSON hong (" + ex.Message + ")");
            }
            finally
            {
                AssistantMetrics.GhiLuotModel(Stopwatch.GetElapsedTime(batDau).TotalSeconds);
            }
        }

        public async Task NapAsync(CancellationToken ct)
        {
            LlmOptions o = _options.Value;
            JsonObject body = new JsonObject { ["model"] = o.Model, ["keep_alive"] = "30m" };
            HttpClient http = _factory.CreateClient(TenHttpClient);
            using (StringContent noiDung = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"))
            using (HttpResponseMessage resp = await http.PostAsync(new Uri(o.GocOllama() + "/api/generate"), noiDung, ct))
            {
                resp.EnsureSuccessStatusCode();
                _logger.LogDebug("Da nap model {Model} vao bo nho", o.Model);
            }
        }
    }
}
