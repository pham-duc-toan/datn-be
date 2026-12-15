using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Assistant.Api.Dtos;
using Crowd.Assistant.Api.KienThuc;
using Crowd.Assistant.Api.Services;

namespace Crowd.Assistant.Api.CongCu
{
    /// <summary>Nguon gia tri enum cua mot tham so: co dinh (trong <see cref="ThamSoCongCu.GiaTri"/>) hoac lay tu danh sach trang cua vai.</summary>
    public enum NguonGiaTri
    {
        CoDinh,

        /// <summary>Moi ma trang cua vai (xem_huong_dan_trang).</summary>
        MaTrang,

        /// <summary>Ma trang ma mo_trang dung duoc: trang khong co {id}, hoac trang cua mot du an.</summary>
        MaTrangMoDuoc,

        /// <summary>Gop moi tab cua cac trang ma mo_trang dung duoc (moi trang mot tap tab rieng; backend kiem dung cap trang + tab luc chay).</summary>
        TabCuaTrang,
    }

    /// <summary>Mot tham so cua cong cu theo luoc do JSON (kieu, enum, khoang): backend kiem TRUOC khi chay cong cu.</summary>
    public sealed class ThamSoCongCu
    {
        public ThamSoCongCu(string ten, string kieu, string moTa, bool batBuoc)
        {
            Ten = ten;
            Kieu = kieu;
            MoTa = moTa;
            BatBuoc = batBuoc;
        }

        public string Ten { get; }

        /// <summary>string | integer | boolean.</summary>
        public string Kieu { get; }

        public string MoTa { get; }

        public bool BatBuoc { get; }

        public NguonGiaTri Nguon { get; init; } = NguonGiaTri.CoDinh;

        /// <summary>Gia tri enum co dinh (khi Nguon = CoDinh); rong = khong gioi han.</summary>
        public IReadOnlyList<string> GiaTri { get; init; } = new List<string>();

        public long? Min { get; init; }

        public long? Max { get; init; }

        public int DoDaiToiDa { get; init; } = 120;
    }

    /// <summary>Ket qua mot lan chay cong cu: noi dung dua lai cho model + the hanh dong + ket cuc de dem so lieu.</summary>
    public sealed class KetQuaCongCu
    {
        public string NoiDung { get; init; } = string.Empty;

        public string KetCuc { get; init; } = AssistantMetrics.KetCucCongCuOk;

        /// <summary>The do cong cu doc tu them (chi la duong dan noi bo).</summary>
        public List<HanhDongDto> The { get; init; } = new List<HanhDongDto>();

        /// <summary>true = the do model chu y goi mo_trang (uu tien hon the tu them khi gop).</summary>
        public bool TheRo { get; init; }

        public static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            // Giu nguyen chu tieng Viet (khong \uXXXX) de model doc nhu van ban va do ton token.
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        public static KetQuaCongCu Ok(JsonNode noiDung, List<HanhDongDto>? the = null)
        {
            return new KetQuaCongCu { NoiDung = noiDung.ToJsonString(JsonOptions), The = the ?? new List<HanhDongDto>() };
        }

        /// <summary>Ket qua nghiep vu dang chu ngan ("khong thay du an ten ..."): van tinh la ok (cong cu da tra loi).</summary>
        public static KetQuaCongCu Chu(string thongBao, List<HanhDongDto>? the = null)
        {
            JsonObject o = new JsonObject { ["thong_bao"] = thongBao };
            return new KetQuaCongCu { NoiDung = o.ToJsonString(JsonOptions), The = the ?? new List<HanhDongDto>() };
        }

        public static KetQuaCongCu LoiThamSo(string loi)
        {
            JsonObject o = new JsonObject { ["loi"] = loi };
            return new KetQuaCongCu { NoiDung = o.ToJsonString(JsonOptions), KetCuc = AssistantMetrics.KetCucThamSoSai };
        }

        public static KetQuaCongCu LoiDichVu(string loi)
        {
            JsonObject o = new JsonObject { ["loi"] = loi };
            return new KetQuaCongCu { NoiDung = o.ToJsonString(JsonOptions), KetCuc = AssistantMetrics.KetCucLoiDichVu };
        }
    }

    /// <summary>Ngu canh mot cau hoi cho cong cu: nguoi hoi, token chuyen sang dich vu chu, trang dang dung, dong ho.</summary>
    public sealed class BoiCanhCongCu
    {
        public BoiCanhCongCu(
            string role, Guid userId, string? authorization, KienThucVai vai, NguCanhTrang trang, IDichVuChu dichVu, TimeProvider clock)
        {
            Role = role;
            UserId = userId;
            Authorization = authorization;
            Vai = vai;
            Trang = trang;
            DichVu = dichVu;
            Clock = clock;
        }

        public string Role { get; }

        public Guid UserId { get; }

        /// <summary>Cau hoi hien tai cua nguoi dung (null = khong biet): cong cu dung de bo tham so loc ma model tu bia khi nguoi dung khong neu con so.</summary>
        public string? CauHoi { get; init; }

        public string? Authorization { get; }

        public KienThucVai Vai { get; }

        public NguCanhTrang Trang { get; }

        public IDichVuChu DichVu { get; }

        public TimeProvider Clock { get; }

        public DateTimeOffset BayGio
        {
            get { return Clock.GetUtcNow(); }
        }

        /// <summary>Ngay hom nay theo gio Viet Nam (cong cu thu nhap / chi tieu tinh khoang theo ngay VN).</summary>
        public DateOnly HomNayVn
        {
            get { return DateOnly.FromDateTime(BayGio.ToOffset(Crowd.Assistant.Api.Helpers.HienThi.LechVietNam).DateTime); }
        }

        public Task<PhanHoiDichVu> GetAsync(string duongDan, CancellationToken ct)
        {
            return DichVu.GetAsync(duongDan, Authorization, ct);
        }
    }

    public delegate Task<KetQuaCongCu> XuLyCongCu(BoiCanhCongCu boiCanh, JsonObject thamSo, CancellationToken ct);

    /// <summary>Dinh nghia mot cong cu: ten, mo ta cho model, vai duoc dung, tham so, ham chay.</summary>
    public sealed class CongCuDinhNghia
    {
        public CongCuDinhNghia(string ten, string moTa, string[] vais, ThamSoCongCu[] thamSos, XuLyCongCu xuLy)
        {
            Ten = ten;
            MoTa = moTa;
            Vais = vais;
            ThamSos = thamSos;
            XuLy = xuLy;
        }

        public string Ten { get; }

        public string MoTa { get; }

        public string[] Vais { get; }

        public ThamSoCongCu[] ThamSos { get; }

        public XuLyCongCu XuLy { get; }

        public bool DungChoVai(string role)
        {
            return Array.IndexOf(Vais, role) >= 0;
        }

        /// <summary>Gia tri enum thuc cua mot tham so trong ngu canh vai.</summary>
        public static IReadOnlyList<string> GiaTriEnum(ThamSoCongCu t, KienThucVai vai)
        {
            if (t.Nguon == NguonGiaTri.CoDinh)
            {
                return t.GiaTri;
            }

            List<string> kq = new List<string>();
            foreach (KienThucTrang trang in vai.Trang)
            {
                if (t.Nguon == NguonGiaTri.TabCuaTrang)
                {
                    if (!trang.CoId || trang.LoaiDoiTuong != null)
                    {
                        foreach (string tab in trang.Tab.Keys)
                        {
                            if (!kq.Contains(tab))
                            {
                                kq.Add(tab);
                            }
                        }
                    }
                }
                else if (t.Nguon == NguonGiaTri.MaTrang || !trang.CoId || trang.LoaiDoiTuong != null)
                {
                    kq.Add(trang.Ma);
                }
            }

            return kq;
        }

        /// <summary>Luoc do cong cu theo dinh dang OpenAI tools.</summary>
        public JsonObject LuocDo(KienThucVai vai)
        {
            JsonObject props = new JsonObject();
            JsonArray batBuoc = new JsonArray();
            foreach (ThamSoCongCu t in ThamSos)
            {
                JsonObject p = new JsonObject { ["type"] = t.Kieu };
                string moTa = t.MoTa;
                IReadOnlyList<string> enums = GiaTriEnum(t, vai);
                if (enums.Count > 0)
                {
                    JsonArray e = new JsonArray();
                    foreach (string g in enums)
                    {
                        e.Add(JsonValue.Create(g));
                    }

                    p["enum"] = e;
                    if (t.Nguon == NguonGiaTri.MaTrangMoDuoc)
                    {
                        // Model nho khong doan duoc ma → ghi kem ten trang that.
                        List<string> cap = new List<string>();
                        foreach (string ma in enums)
                        {
                            KienThucTrang? tr = vai.TimTheoMa(ma);
                            cap.Add(tr == null ? ma : ma + " = " + tr.Ten);
                        }

                        moTa = moTa + " Các trang: " + string.Join("; ", cap) + ".";
                    }
                    else if (t.Nguon == NguonGiaTri.TabCuaTrang)
                    {
                        // Tab di theo trang: ghi ro trang nao co tab nao de model khong ghep sai.
                        List<string> theoTrang = new List<string>();
                        foreach (KienThucTrang tr in vai.Trang)
                        {
                            if ((!tr.CoId || tr.LoaiDoiTuong != null) && tr.Tab.Count > 0)
                            {
                                theoTrang.Add(tr.Ma + ": " + string.Join(", ", tr.Tab.Keys));
                            }
                        }

                        moTa = moTa + " Tab của từng trang — " + string.Join("; ", theoTrang) + ".";
                    }
                }

                if (t.Min.HasValue)
                {
                    p["minimum"] = t.Min.Value;
                }

                if (t.Max.HasValue)
                {
                    p["maximum"] = t.Max.Value;
                }

                p["description"] = moTa;
                props[t.Ten] = p;
                if (t.BatBuoc)
                {
                    batBuoc.Add(JsonValue.Create(t.Ten));
                }
            }

            JsonObject thamSo = new JsonObject { ["type"] = "object", ["properties"] = props, ["required"] = batBuoc };
            JsonObject ham = new JsonObject { ["name"] = Ten, ["description"] = MoTa, ["parameters"] = thamSo };
            return new JsonObject { ["type"] = "function", ["function"] = ham };
        }

        /// <summary>
        /// Kiem tham so model gui theo luoc do (bat buoc, kieu, enum, khoang, do dai). Tra danh sach loi (rong = hop le) va
        /// <paramref name="sach"/> chi gom cac tham so da biet, da doi kieu (so dang chuoi "2000" → 2000).
        /// </summary>
        public List<string> Kiem(JsonObject? thamSo, KienThucVai vai, out JsonObject sach)
        {
            List<string> loi = new List<string>();
            sach = new JsonObject();
            JsonObject goc = thamSo ?? new JsonObject();
            foreach (ThamSoCongCu t in ThamSos)
            {
                JsonNode? v = goc[t.Ten];
                if (v == null || (v is JsonValue && v.GetValueKind() == JsonValueKind.Null))
                {
                    if (t.BatBuoc)
                    {
                        loi.Add("thiếu tham số \"" + t.Ten + "\"");
                    }

                    continue;
                }

                KiemMot(t, v, vai, sach, loi);
            }

            return loi;
        }

        private static void KiemMot(ThamSoCongCu t, JsonNode v, KienThucVai vai, JsonObject sach, List<string> loi)
        {
            if (t.Kieu == "integer")
            {
                long so;
                if (!DocSoNguyen(v, out so))
                {
                    loi.Add("\"" + t.Ten + "\" phải là số nguyên");
                    return;
                }

                if ((t.Min.HasValue && so < t.Min.Value) || (t.Max.HasValue && so > t.Max.Value))
                {
                    string khoang = (t.Min.HasValue ? t.Min.Value.ToString(CultureInfo.InvariantCulture) : "…") + " đến " + (t.Max.HasValue ? t.Max.Value.ToString(CultureInfo.InvariantCulture) : "…");
                    loi.Add("\"" + t.Ten + "\" phải nằm trong khoảng " + khoang);
                    return;
                }

                sach[t.Ten] = so;
                return;
            }

            if (t.Kieu == "boolean")
            {
                bool b;
                if (!DocLogic(v, out b))
                {
                    loi.Add("\"" + t.Ten + "\" phải là true hoặc false");
                    return;
                }

                sach[t.Ten] = b;
                return;
            }

            string? chuoi = null;
            JsonValue? giaTri = v as JsonValue;
            if (giaTri != null && giaTri.GetValueKind() == JsonValueKind.String)
            {
                chuoi = giaTri.GetValue<string>().Trim();
            }

            if (chuoi == null)
            {
                loi.Add("\"" + t.Ten + "\" phải là chuỗi chữ");
                return;
            }

            if (chuoi.Length == 0)
            {
                if (t.BatBuoc)
                {
                    loi.Add("\"" + t.Ten + "\" không được để trống");
                }

                return;
            }

            if (chuoi.Length > t.DoDaiToiDa)
            {
                loi.Add("\"" + t.Ten + "\" dài quá " + t.DoDaiToiDa + " ký tự");
                return;
            }

            IReadOnlyList<string> enums = GiaTriEnum(t, vai);
            if (enums.Count > 0)
            {
                bool co = false;
                foreach (string g in enums)
                {
                    if (string.Equals(g, chuoi, StringComparison.Ordinal))
                    {
                        co = true;
                        break;
                    }
                }

                if (!co)
                {
                    loi.Add("\"" + t.Ten + "\" phải là một trong: " + string.Join(", ", enums));
                    return;
                }
            }

            sach[t.Ten] = chuoi;
        }

        private static bool DocSoNguyen(JsonNode v, out long so)
        {
            so = 0;
            JsonValue? jv = v as JsonValue;
            if (jv == null)
            {
                return false;
            }

            JsonValueKind loai = jv.GetValueKind();
            if (loai == JsonValueKind.Number)
            {
                long nguyen;
                if (jv.TryGetValue(out nguyen))
                {
                    so = nguyen;
                    return true;
                }

                double d;
                if (!jv.TryGetValue(out d) || d != Math.Floor(d) || Math.Abs(d) > 1e15)
                {
                    return false;
                }

                so = (long)d;
                return true;
            }

            if (loai == JsonValueKind.String)
            {
                return long.TryParse(jv.GetValue<string>().Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out so);
            }

            return false;
        }

        private static bool DocLogic(JsonNode v, out bool b)
        {
            b = false;
            JsonValue? jv = v as JsonValue;
            if (jv == null)
            {
                return false;
            }

            JsonValueKind loai = jv.GetValueKind();
            if (loai == JsonValueKind.True || loai == JsonValueKind.False)
            {
                b = loai == JsonValueKind.True;
                return true;
            }

            if (loai == JsonValueKind.String)
            {
                return bool.TryParse(jv.GetValue<string>().Trim(), out b);
            }

            return false;
        }
    }

    /// <summary>Doc tham so da kiem (sach) tien tay.</summary>
    public static class ThamSoDoc
    {
        public static string? Chuoi(JsonObject a, string ten)
        {
            JsonNode? v = a[ten];
            if (v == null)
            {
                return null;
            }

            return v.GetValue<string>();
        }

        public static long? So(JsonObject a, string ten)
        {
            JsonNode? v = a[ten];
            if (v == null)
            {
                return null;
            }

            return v.GetValue<long>();
        }

        public static bool Dung(JsonObject a, string ten)
        {
            JsonNode? v = a[ten];
            return v != null && v.GetValue<bool>();
        }
    }
}
