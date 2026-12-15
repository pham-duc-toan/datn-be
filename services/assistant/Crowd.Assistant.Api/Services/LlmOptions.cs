using System;

namespace Crowd.Assistant.Api.Services
{
    /// <summary>
    /// Cau hinh goi model (cung API chuan OpenAI /v1/chat/completions: Ollama luc phat trien, vLLM tren may chu GPU luc trien khai that).
    /// La cau hinh ha tang, khong phai setting admin.
    /// </summary>
    public sealed class LlmOptions
    {
        public const string SectionName = "Llm";

        public string BaseUrl { get; set; } = "http://localhost:11434/v1";

        public string Model { get; set; } = "qwen3.5:4b";

        /// <summary>
        /// Han TONG cho ca mot cau tra loi (moi lan goi model + moi lan goi dich vu chu cong lai), khong phai han tung lan goi.
        /// Phai nho hon han giu luot (<see cref="HoiThoaiService.ThoiHanGiuLuot"/>, 90 giay) va Timeout cua route gateway.
        /// </summary>
        public int TimeoutSeconds { get; set; } = 75;

        /// <summary>Nap model truoc khi co cau hoi dau (NapModelWorker); tat khi chay test hoac moi truong khong co model.</summary>
        public bool WarmUp { get; set; } = true;

        /// <summary>Nhiet do thap: cau tra loi nghiep vu can on dinh, khong sang tao.</summary>
        public double Temperature { get; set; } = 0.2;

        /// <summary>So token toi da mot lan model sinh ra (cau tra loi ngan; tranh model chay lan man het han tong).</summary>
        public int MaxTokens { get; set; } = 700;

        /// <summary>Goc cua Ollama = BaseUrl bo duoi /v1 (dung cho /api/generate nap model truoc).</summary>
        public string GocOllama()
        {
            string goc = BaseUrl.TrimEnd('/');
            if (goc.EndsWith("/v1", StringComparison.Ordinal))
            {
                goc = goc.Substring(0, goc.Length - 3);
            }

            return goc;
        }
    }

    /// <summary>
    /// Dia chi API cua cac dich vu chu (InternalApi:*Url, giong link-svc). Tro ly goi thang dich vu, khong vong qua gateway.
    /// De trong = dich vu do khong goi duoc (cong cu bao loi_dich_vu).
    /// </summary>
    public sealed class DichVuChuOptions
    {
        public const string SectionName = "InternalApi";

        public string IdentityUrl { get; set; } = string.Empty;

        public string ProjectUrl { get; set; } = string.Empty;

        public string LedgerUrl { get; set; } = string.Empty;

        public string PaymentUrl { get; set; } = string.Empty;

        public string AdminUrl { get; set; } = string.Empty;

        public string RecoUrl { get; set; } = string.Empty;

        public string LinkUrl { get; set; } = string.Empty;
    }
}
