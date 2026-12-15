using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Assistant.Api.CongCu;
using Crowd.Assistant.Api.Dtos;
using Crowd.Assistant.Api.Entities;
using Crowd.Assistant.Api.Helpers;
using Crowd.Assistant.Api.KienThuc;
using Crowd.Assistant.Api.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Crowd.Assistant.Api.Services
{
    /// <summary>
    /// Vong hoi dap that (ke hoach chatbot muc 2 buoc 5-8): dung ngu canh trang → loi dan → goi model → model goi cong cu (toi da 3 vong) →
    /// kiem tham so → goi dich vu chu bang token nguoi dung → gop the hanh dong. MOT han tong (Llm:TimeoutSeconds) cho ca cau.
    /// Khong ghi DB cuoc tro chuyen o day (HoiThoaiService ghi); chi DOC 6 tin gan nhat.
    /// </summary>
    public sealed class TroLyService : ITraLoi
    {
        public const int SoTinGanNhat = 6;
        public const int ToiDaVongCongCu = 3;
        private const int ToiDaCongCuMotVong = 4;
        private const int ToiDaDoDaiTraLoi = 4000;

        public const string CauMacDinh = "Mình chưa trả lời được câu này. Bạn thử hỏi lại theo cách khác nhé.";
        /// <summary>Tin nhac them (chi gui model, khong luu vao cuoc tro chuyen).</summary>
        public const string NhacGoiMoTrang = "(Hệ thống) Chưa có nút nào dẫn người dùng tới trang làm việc đó vì bạn chưa gọi công cụ mo_trang. Hãy gọi mo_trang với trang phù hợp, rồi trả lời lại thật ngắn gọn.";

        public const string NhacGoiCongCuDoc = "(Hệ thống) Người dùng đang hỏi số liệu hoặc tình trạng mà bạn chưa gọi công cụ đọc nào. Hãy gọi công cụ đọc phù hợp để lấy số liệu thật rồi trả lời lại thật ngắn gọn; đừng chỉ hướng dẫn bấm vào mục nào đó.";

        public const string CauKhongHieuYeuCau = "Mình chưa xử lý được yêu cầu này. Bạn thử diễn đạt lại rõ hơn nhé.";

        private static readonly Regex KhoiSuyNghi = new Regex("<think>.*?</think>", RegexOptions.Singleline | RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private readonly AssistantDbContext _db;
        private readonly ILlmClient _llm;
        private readonly KienThucStore _kienThuc;
        private readonly DanhMucCongCu _danhMuc;
        private readonly DungNguCanh _dungNguCanh;
        private readonly IDichVuChu _dichVu;
        private readonly IOptions<LlmOptions> _options;
        private readonly TimeProvider _clock;
        private readonly ILogger<TroLyService> _logger;

        public TroLyService(
            AssistantDbContext db,
            ILlmClient llm,
            KienThucStore kienThuc,
            DanhMucCongCu danhMuc,
            DungNguCanh dungNguCanh,
            IDichVuChu dichVu,
            IOptions<LlmOptions> options,
            TimeProvider clock,
            ILogger<TroLyService> logger)
        {
            if (db == null)
            {
                throw new ArgumentNullException(nameof(db));
            }

            if (llm == null)
            {
                throw new ArgumentNullException(nameof(llm));
            }

            if (kienThuc == null)
            {
                throw new ArgumentNullException(nameof(kienThuc));
            }

            if (danhMuc == null)
            {
                throw new ArgumentNullException(nameof(danhMuc));
            }

            if (dungNguCanh == null)
            {
                throw new ArgumentNullException(nameof(dungNguCanh));
            }

            if (dichVu == null)
            {
                throw new ArgumentNullException(nameof(dichVu));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            _db = db;
            _llm = llm;
            _kienThuc = kienThuc;
            _danhMuc = danhMuc;
            _dungNguCanh = dungNguCanh;
            _dichVu = dichVu;
            _options = options;
            _clock = clock;
            _logger = logger;
        }

        public async Task<KetQuaTraLoi> TraLoiAsync(YeuCauTraLoi yeuCau, CancellationToken ct)
        {
            if (yeuCau == null)
            {
                throw new ArgumentNullException(nameof(yeuCau));
            }

            KienThucVai? vai = _kienThuc.TheoVai(yeuCau.Role);
            if (vai == null)
            {
                throw new LoiTroLyException(AssistantMetrics.KetCucLoiModel, "Vai khong co kien thuc: " + yeuCau.Role);
            }

            using (HanTong han = HanTong.Tao(TimeSpan.FromSeconds(_options.Value.TimeoutSeconds), _clock, ct))
            {
                try
                {
                    return await HoiDapAsync(yeuCau, vai, han.Token);
                }
                catch (OperationCanceledException) when (han.DaHetGio && !ct.IsCancellationRequested)
                {
                    throw new LoiTroLyException(AssistantMetrics.KetCucHetGio, "Qua han tong " + _options.Value.TimeoutSeconds + " giay.");
                }
            }
        }

        private async Task<KetQuaTraLoi> HoiDapAsync(YeuCauTraLoi yeuCau, KienThucVai vai, CancellationToken ct)
        {
            NguCanhTrang ngu = await _dungNguCanh.DungAsync(yeuCau.Role, vai, yeuCau.Page, yeuCau.Authorization, ct);
            BoiCanhCongCu boiCanh = new BoiCanhCongCu(yeuCau.Role, yeuCau.UserId, yeuCau.Authorization, vai, ngu, _dichVu, _clock) { CauHoi = yeuCau.Text };

            JsonArray messages = new JsonArray();
            messages.Add(new JsonObject { ["role"] = "system", ["content"] = LoiDan.Tao(ngu, HienThi.HomNay(_clock.GetUtcNow())) });
            foreach (JsonObject tin in await LichSuGanNhatAsync(yeuCau, ct))
            {
                messages.Add(tin);
            }

            JsonArray tools = _danhMuc.LuocDoChoVai(yeuCau.Role, vai);
            List<string> congCuDung = new List<string>();
            List<HanhDongDto> theRo = new List<HanhDongDto>();
            List<HanhDongDto> theTuDong = new List<HanhDongDto>();
            int loiThamSo = 0;
            int vong = 0;
            bool daNhacNut = false;
            bool daNhacDoc = false;

            while (true)
            {
                // Het 3 vong: goi lan cuoi KHONG kem cong cu de model buoc phai tra loi bang chu.
                bool choPhepCongCu = vong < ToiDaVongCongCu;
                JsonObject tin = await _llm.HoiAsync(messages, choPhepCongCu ? tools : null, ct);
                JsonArray? goi = tin["tool_calls"] as JsonArray;
                if (!choPhepCongCu || goi == null || goi.Count == 0)
                {
                    string text = LamSach(tin["content"]);

                    // Nguoi dung muon LAM mot viec (hoac model hua "bam nut ben duoi") ma chua co nut tu mo_trang: nhac DUNG MOT LAN de model goi dung cong cu
                    // (model nho hay chi huong dan bang chu khi trang dang mo da mo ta san cach lam).
                    if (choPhepCongCu && !daNhacNut && theRo.Count == 0 && (HuaNutMaChuaCo(text) || MuonLamViec(yeuCau.Text)))
                    {
                        daNhacNut = true;
                        messages.Add(new JsonObject { ["role"] = "assistant", ["content"] = text });
                        messages.Add(new JsonObject { ["role"] = "user", ["content"] = NhacGoiMoTrang });
                        continue;
                    }

                    // Cau hoi SO LIEU ma model tra loi bang chu, chua goi cong cu nao (vd chi "bam vao muc Viec can duyet"): nhac DUNG MOT LAN doc cong cu.
                    if (choPhepCongCu && !daNhacDoc && vong == 0 && LaCauHoiSoLieu(yeuCau.Text))
                    {
                        daNhacDoc = true;
                        messages.Add(new JsonObject { ["role"] = "assistant", ["content"] = text });
                        messages.Add(new JsonObject { ["role"] = "user", ["content"] = NhacDoc(ngu) });
                        continue;
                    }

                    if (text.Length == 0)
                    {
                        text = CauMacDinh;
                    }

                    return new KetQuaTraLoi
                    {
                        Text = text,
                        Actions = TheHanhDong.Gop(vai, theRo, theTuDong),
                        ToolsUsed = congCuDung,
                    };
                }

                vong++;
                messages.Add(tin.DeepClone());
                int soDaChay = 0;
                foreach (JsonNode? c in goi)
                {
                    JsonObject? loiGoi = c as JsonObject;
                    if (loiGoi == null)
                    {
                        continue;
                    }

                    string idGoi = JsonDoc.Chuoi(loiGoi["id"]) ?? ("call_" + vong + "_" + soDaChay);
                    KetQuaCongCu kq;
                    if (soDaChay >= ToiDaCongCuMotVong)
                    {
                        kq = KetQuaCongCu.Chu("Gọi quá nhiều công cụ cùng lúc, bỏ qua lệnh này.");
                    }
                    else
                    {
                        kq = await ChayMotCongCuAsync(boiCanh, loiGoi, congCuDung, ct);
                    }

                    soDaChay++;
                    if (kq.KetCuc == AssistantMetrics.KetCucThamSoSai)
                    {
                        loiThamSo++;
                    }

                    theRo.AddRange(kq.TheRo ? kq.The : new List<HanhDongDto>());
                    theTuDong.AddRange(kq.TheRo ? new List<HanhDongDto>() : kq.The);
                    messages.Add(new JsonObject { ["role"] = "tool", ["tool_call_id"] = idGoi, ["content"] = kq.NoiDung });
                }

                // Sai tham so: tra loi cho model sua DUNG MOT LAN; lan thu hai van sai thi dung han.
                if (loiThamSo >= 2)
                {
                    return new KetQuaTraLoi
                    {
                        Text = CauKhongHieuYeuCau,
                        Actions = TheHanhDong.Gop(vai, theRo, theTuDong),
                        ToolsUsed = congCuDung,
                    };
                }
            }
        }

        /// <summary>Chay mot loi goi cong cu cua model: kiem ten theo vai, kiem tham so theo luoc do, chay, dem so lieu.</summary>
        private async Task<KetQuaCongCu> ChayMotCongCuAsync(BoiCanhCongCu b, JsonObject loiGoi, List<string> congCuDung, CancellationToken ct)
        {
            JsonObject? ham = loiGoi["function"] as JsonObject;
            string? ten = ham == null ? null : JsonDoc.Chuoi(ham["name"]);
            CongCuDinhNghia? cc = _danhMuc.Tim(b.Role, ten);
            if (cc == null)
            {
                // Ten model tu bia (hoac cong cu cua vai khac): khong goi API; nhan so lieu co dinh de khong no cardinality.
                AssistantMetrics.GhiCongCu("khong_co", AssistantMetrics.KetCucThamSoSai);
                return KetQuaCongCu.LoiThamSo("Không có công cụ này. Chỉ dùng các công cụ đã được liệt kê.");
            }

            if (!congCuDung.Contains(cc.Ten))
            {
                congCuDung.Add(cc.Ten);
            }

            JsonObject? thamSoTho = DocThamSo(ham == null ? null : ham["arguments"]);
            if (thamSoTho == null)
            {
                AssistantMetrics.GhiCongCu(cc.Ten, AssistantMetrics.KetCucThamSoSai);
                return KetQuaCongCu.LoiThamSo("Tham số phải là một đối tượng JSON hợp lệ. Hãy gọi lại đúng một lần.");
            }

            JsonObject sach;
            List<string> loi = cc.Kiem(thamSoTho, b.Vai, out sach);
            if (loi.Count > 0)
            {
                _logger.LogInformation("Cong cu {Ten} nhan tham so sai: {Loi}", cc.Ten, string.Join("; ", loi));
                AssistantMetrics.GhiCongCu(cc.Ten, AssistantMetrics.KetCucThamSoSai);
                return KetQuaCongCu.LoiThamSo("Tham số sai: " + string.Join("; ", loi) + ". Hãy gọi lại đúng một lần.");
            }

            KetQuaCongCu kq;
            try
            {
                kq = await cc.XuLy(b, sach, ct);
            }
            catch (DichVuChuException ex)
            {
                _logger.LogWarning("Cong cu {Ten} khong goi duoc dich vu chu: {Loi}", cc.Ten, ex.Message);
                kq = KetQuaCongCu.LoiDichVu("Hệ thống đang bận, chưa lấy được số liệu. Hãy báo người dùng thử lại sau.");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Loi bat ngo trong cong cu (JSON la...): khong lam hong ca cau tra loi.
                _logger.LogError(ex, "Cong cu {Ten} gap loi", cc.Ten);
                kq = KetQuaCongCu.LoiDichVu("Chưa lấy được số liệu lúc này. Hãy báo người dùng thử lại sau.");
            }

            AssistantMetrics.GhiCongCu(cc.Ten, kq.KetCuc);
            return kq;
        }

        private static JsonObject? DocThamSo(JsonNode? arguments)
        {
            if (arguments == null)
            {
                return new JsonObject();
            }

            JsonObject? daLaDoiTuong = arguments as JsonObject;
            if (daLaDoiTuong != null)
            {
                return daLaDoiTuong;
            }

            string? chuoi = JsonDoc.Chuoi(arguments);
            if (string.IsNullOrWhiteSpace(chuoi))
            {
                return new JsonObject();
            }

            try
            {
                return JsonNode.Parse(chuoi) as JsonObject;
            }
            catch (System.Text.Json.JsonException)
            {
                return null;
            }
        }

        /// <summary>6 tin gan nhat cua cuoc (cu → moi) lam lich su; cau hoi hien tai (da ghi) la tin cuoi.</summary>
        private async Task<List<JsonObject>> LichSuGanNhatAsync(YeuCauTraLoi yeuCau, CancellationToken ct)
        {
            List<TinNhan> ds = await _db.TinNhans.AsNoTracking()
                .Where(m => m.ConversationId == yeuCau.ConversationId)
                .OrderByDescending(m => m.Seq)
                .Take(SoTinGanNhat)
                .ToListAsync(ct);
            ds.Reverse();

            List<JsonObject> kq = new List<JsonObject>();
            foreach (TinNhan m in ds)
            {
                string vaiTin = m.Sender == TinNhan.NguoiDung ? "user" : "assistant";
                kq.Add(new JsonObject { ["role"] = vaiTin, ["content"] = m.Text });
            }

            bool cuoiLaCauHoi = ds.Count > 0 && ds[ds.Count - 1].Sender == TinNhan.NguoiDung && string.Equals(ds[ds.Count - 1].Text, yeuCau.Text, StringComparison.Ordinal);
            if (!cuoiLaCauHoi)
            {
                kq.Add(new JsonObject { ["role"] = "user", ["content"] = yeuCau.Text });
            }

            return kq;
        }

        private static readonly Regex YDinhLam = new Regex(
            "(muốn|cần|giúp|hộ|cho tôi|hãy|làm sao|làm thế nào|cách|như thế nào|thế nào|ở đâu).*(rút tiền|nạp tiền|tạo dự án|tạo link|rút gọn|duyệt|từ chối|chặn|khoá|khóa|đổi cài đặt|đổi phí|chỉnh|sửa|xoá|xóa|huỷ|hủy|gửi duyệt|xin tham gia|đăng dự án|tải lên)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        // Cau hoi SO LIEU / TRANG THAI ("co bao nhieu", "may", "nhung ... gi", "bao gio", "chua"): luon doc cong cu, khong phai y dinh lam viec,
        // du co chu "can", "duyet"... (vd "Hom nay co nhung viec gi can duyet?").
        private static readonly Regex HoiSoLieu = new Regex(
            "(bao nhiêu|\\bmấy\\b|\\bnhững\\b.*\\bgì\\b|\\bcó\\b.*\\bviệc gì\\b|bao giờ|bao lâu|trạng thái (nào|gì)|tình trạng|sao rồi|thế nào rồi|đến đâu|\\bchưa\\s*[?.!]*\\s*$)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>Cau hoi the hien y muon LAM mot viec tren nen tang (rut tien, nap tien, tao du an, duyet...), khac voi hoi so lieu.</summary>
        public static bool MuonLamViec(string cauHoi)
        {
            string thuong = cauHoi.ToLowerInvariant();
            if (HoiSoLieu.IsMatch(thuong))
            {
                return false;
            }

            return YDinhLam.IsMatch(thuong);
        }

        /// <summary>Tin nhac doc cong cu, kem ten cac cong cu uu tien cua trang dang mo (model nho nghe theo ten cu the tot hon loi nhac chung).</summary>
        public static string NhacDoc(NguCanhTrang ngu)
        {
            if (ngu.Trang == null)
            {
                return NhacGoiCongCuDoc;
            }

            List<string> ten = new List<string>();
            foreach (string cc in ngu.Trang.CongCuUuTien)
            {
                if (cc != CongCuChung.XemHuongDanTrang)
                {
                    ten.Add(cc);
                }
            }

            return ten.Count == 0 ? NhacGoiCongCuDoc : NhacGoiCongCuDoc + " Công cụ phù hợp ở trang này: " + string.Join(", ", ten) + ".";
        }

        /// <summary>Cau hoi so luong / tinh trang ("co bao nhieu", "may", "nhung ... gi", "bao gio", "chua"): phai doc cong cu, khong chi chi duong.</summary>
        public static bool LaCauHoiSoLieu(string cauHoi)
        {
            return HoiSoLieu.IsMatch(cauHoi.ToLowerInvariant());
        }

        /// <summary>Cau tra loi nhac toi nut dan trang ("bam nut ben duoi"...).</summary>
        public static bool HuaNutMaChuaCo(string text)
        {
            string t = text.ToLowerInvariant();
            return t.Contains("nút bên dưới", StringComparison.Ordinal)
                || t.Contains("nút phía dưới", StringComparison.Ordinal)
                || t.Contains("nút dưới đây", StringComparison.Ordinal)
                || t.Contains("bấm nút", StringComparison.Ordinal)
                || t.Contains("nhấn nút", StringComparison.Ordinal);
        }

        private static string LamSach(JsonNode? content)
        {
            string text = JsonDoc.Chuoi(content) ?? string.Empty;
            text = KhoiSuyNghi.Replace(text, string.Empty).Trim();
            text = VanBanThuan.ChuanHoa(text).Trim();
            if (text.Length > ToiDaDoDaiTraLoi)
            {
                text = text.Substring(0, ToiDaDoDaiTraLoi).TrimEnd() + "…";
            }

            return text;
        }
    }
}
