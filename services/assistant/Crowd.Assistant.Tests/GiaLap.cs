using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Assistant.Api.CongCu;
using Crowd.Assistant.Api.KienThuc;
using Crowd.Assistant.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace Crowd.Assistant.Tests
{
    /// <summary>Model gia: tra loi theo kich ban tung lan goi va ghi lai tung lan goi (messages, tools) de test kiem.</summary>
    internal sealed class LlmGia : ILlmClient
    {
        private readonly Queue<Func<JsonArray, JsonArray?, CancellationToken, Task<JsonObject>>> _kichBan =
            new Queue<Func<JsonArray, JsonArray?, CancellationToken, Task<JsonObject>>>();

        public List<JsonArray> Messages { get; } = new List<JsonArray>();

        public List<JsonArray?> Tools { get; } = new List<JsonArray?>();

        public int SoLanNap { get; private set; }

        public int SoLanGoi
        {
            get { return Messages.Count; }
        }

        /// <summary>Lan goi tiep theo tra mot tin nhan assistant co chu.</summary>
        public LlmGia TraChu(string text)
        {
            _kichBan.Enqueue((m, t, ct) => Task.FromResult(new JsonObject { ["role"] = "assistant", ["content"] = text }));
            return this;
        }

        /// <summary>Lan goi tiep theo model yeu cau mot cong cu.</summary>
        public LlmGia GoiCongCu(string ten, string thamSoJson)
        {
            _kichBan.Enqueue((m, t, ct) => Task.FromResult(TinGoiCongCu(new string[] { ten }, new string[] { thamSoJson })));
            return this;
        }

        public LlmGia GoiNhieuCongCu(string[] ten, string[] thamSoJson)
        {
            _kichBan.Enqueue((m, t, ct) => Task.FromResult(TinGoiCongCu(ten, thamSoJson)));
            return this;
        }

        public LlmGia Tuy(Func<JsonArray, JsonArray?, CancellationToken, Task<JsonObject>> f)
        {
            _kichBan.Enqueue(f);
            return this;
        }

        public static JsonObject TinGoiCongCu(string[] ten, string[] thamSoJson)
        {
            JsonArray goi = new JsonArray();
            for (int i = 0; i < ten.Length; i++)
            {
                goi.Add(new JsonObject
                {
                    ["id"] = "call_" + i,
                    ["type"] = "function",
                    ["function"] = new JsonObject { ["name"] = ten[i], ["arguments"] = thamSoJson[i] },
                });
            }

            return new JsonObject { ["role"] = "assistant", ["content"] = string.Empty, ["tool_calls"] = goi };
        }

        public Task<JsonObject> HoiAsync(JsonArray messages, JsonArray? tools, CancellationToken ct)
        {
            Messages.Add((JsonArray)messages.DeepClone());
            Tools.Add(tools == null ? null : (JsonArray)tools.DeepClone());
            if (_kichBan.Count == 0)
            {
                throw new InvalidOperationException("Het kich ban model gia (goi lan thu " + Messages.Count + ").");
            }

            return _kichBan.Dequeue()(messages, tools, ct);
        }

        public Task NapAsync(CancellationToken ct)
        {
            SoLanNap++;
            return Task.CompletedTask;
        }
    }

    /// <summary>Dich vu chu gia: tra theo tien to duong dan, ghi lai (duong dan, Authorization) cua moi lan goi.</summary>
    internal sealed class DichVuGia : IDichVuChu
    {
        private readonly List<KeyValuePair<string, Func<string, PhanHoiDichVu>>> _luat = new List<KeyValuePair<string, Func<string, PhanHoiDichVu>>>();

        public List<string> DuongDan { get; } = new List<string>();

        public List<string?> Authorization { get; } = new List<string?>();

        public DichVuGia Tra(string tienTo, string json)
        {
            return TraTuy(tienTo, p => new PhanHoiDichVu { Status = 200, Body = JsonNode.Parse(json) });
        }

        public DichVuGia TraLoi(string tienTo, int status)
        {
            return TraTuy(tienTo, p => new PhanHoiDichVu { Status = status, Body = null });
        }

        public DichVuGia TraTuy(string tienTo, Func<string, PhanHoiDichVu> f)
        {
            _luat.Add(new KeyValuePair<string, Func<string, PhanHoiDichVu>>(tienTo, f));
            return this;
        }

        public Task<PhanHoiDichVu> GetAsync(string duongDan, string? authorization, CancellationToken ct)
        {
            DuongDan.Add(duongDan);
            Authorization.Add(authorization);
            foreach (KeyValuePair<string, Func<string, PhanHoiDichVu>> l in _luat)
            {
                if (duongDan.StartsWith(l.Key, StringComparison.Ordinal))
                {
                    return Task.FromResult(l.Value(duongDan));
                }
            }

            return Task.FromResult(new PhanHoiDichVu { Status = 404, Body = null });
        }

        public int SoLanGoiTienTo(string tienTo)
        {
            int dem = 0;
            foreach (string p in DuongDan)
            {
                if (p.StartsWith(tienTo, StringComparison.Ordinal))
                {
                    dem++;
                }
            }

            return dem;
        }
    }

    /// <summary>HttpMessageHandler gia: ghi lai yeu cau, tra theo ham.</summary>
    internal sealed class HandlerGia : HttpMessageHandler
    {
        public List<HttpRequestMessage> YeuCau { get; } = new List<HttpRequestMessage>();

        public List<string> Body { get; } = new List<string>();

        public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> XuLy { get; set; } =
            (r, ct) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            YeuCau.Add(request);
            Body.Add(request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken));
            return await XuLy(request, cancellationToken);
        }
    }

    internal sealed class FactoryGia : IHttpClientFactory
    {
        private readonly HttpMessageHandler _handler;

        public FactoryGia(HttpMessageHandler handler)
        {
            _handler = handler;
        }

        public HttpClient CreateClient(string name)
        {
            return new HttpClient(_handler, false);
        }
    }

    /// <summary>Nap kien thuc THAT (cac file KienThuc/*.json trong thu muc dau ra) va bo cong cu that.</summary>
    internal static class MoiTruongTroLy
    {
        public static readonly DanhMucCongCu DanhMuc = new DanhMucCongCu();

        public static string ThuMucKienThuc
        {
            get { return Path.Combine(AppContext.BaseDirectory, "KienThuc"); }
        }

        public static KienThucStore Store { get; } = KienThucStore.Nap(ThuMucKienThuc, DanhMuc.TenTheoVai());

        public static KienThucVai Vai(string role)
        {
            KienThucVai? v = Store.TheoVai(role);
            if (v == null)
            {
                throw new InvalidOperationException("Khong co kien thuc vai " + role);
            }

            return v;
        }

        public static NguCanhTrang NguCanh(string role, string page)
        {
            KienThucVai v = Vai(role);
            return new NguCanhTrang(role, v, page, KhopTrang.Khop(v, page));
        }

        public static BoiCanhCongCu BoiCanh(string role, string page, IDichVuChu dichVu, string? authorization = "Bearer token-that", TimeProvider? clock = null)
        {
            KienThucVai v = Vai(role);
            NguCanhTrang ngu = NguCanh(role, page);
            Guid? id = ngu.Khop.Id;
            if (ngu.Trang != null && ngu.Trang.LoaiDoiTuong == "du_an" && id.HasValue)
            {
                ngu.DuAnId = id;
            }

            return new BoiCanhCongCu(role, new Guid("a0000000-0000-0000-0000-000000000001"), authorization, v, ngu, dichVu, clock ?? new DongHoGia());
        }

        public static DungNguCanh DungNguCanh(IDichVuChu dichVu)
        {
            return new DungNguCanh(dichVu, NullLogger<DungNguCanh>.Instance);
        }
    }
}
