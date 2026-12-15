using System;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Assistant.Api.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Crowd.Assistant.Api.Workers
{
    /// <summary>
    /// Nap model truoc (ke hoach chatbot 3.5, Q9): luc khoi dong va moi 10 phut gui /api/generate khong co prompt de Ollama giu model
    /// trong bo nho (keep_alive 30 phut) — cau hoi dau khong phai cho nap model. Loi chi log Warning, khong chan khoi dong, khong
    /// lam /health/ready do. Llm:WarmUp = false thi tat han.
    /// </summary>
    public sealed class NapModelWorker : BackgroundService
    {
        public static readonly TimeSpan ChuKy = TimeSpan.FromMinutes(10);

        /// <summary>Nap model lan dau co the mat vai chuc giay (doc 3-4 GB tu o dia): cho toi da bay nhieu.</summary>
        private static readonly TimeSpan HanMotLan = TimeSpan.FromSeconds(180);

        private readonly ILlmClient _llm;
        private readonly IOptions<LlmOptions> _options;
        private readonly ILogger<NapModelWorker> _logger;

        public NapModelWorker(ILlmClient llm, IOptions<LlmOptions> options, ILogger<NapModelWorker> logger)
        {
            if (llm == null)
            {
                throw new ArgumentNullException(nameof(llm));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _llm = llm;
            _options = options;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (!_options.Value.WarmUp)
            {
                return;
            }

            // Tra quyen dieu khien ngay: khoi dong khong cho Ollama.
            await Task.Yield();
            while (!stoppingToken.IsCancellationRequested)
            {
                await NapMotLanAsync(stoppingToken);
                try
                {
                    await Task.Delay(ChuKy, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        /// <summary>Mot lan nap. Tra true neu thanh cong; loi (Ollama tat, chua keo model...) chi log Warning.</summary>
        public async Task<bool> NapMotLanAsync(CancellationToken ct)
        {
            try
            {
                using (CancellationTokenSource han = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    han.CancelAfter(HanMotLan);
                    await _llm.NapAsync(han.Token);
                }

                return true;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return false;
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Chua nap duoc model {Model} (se thu lai sau {Phut} phut): {Loi}", _options.Value.Model, ChuKy.TotalMinutes, ex.Message);
                return false;
            }
        }
    }
}
