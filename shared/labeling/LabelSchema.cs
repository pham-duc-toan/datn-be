using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;
using Crowd.Labeling.Schemas;

namespace Crowd.Labeling
{
    /// <summary>
    /// TAP NHAN cua du an: loai du lieu + danh sach cong cu.
    ///
    ///     {
    ///       "modality": "image",
    ///       "tools": [
    ///         {"name":"loai_anh","kind":"classification","classes":["ngay","dem"],"question":"Anh chup ban ngay hay ban dem?"},
    ///         {"name":"vat_the","kind":"bbox","classes":["xe","nguoi"],"maxItems":50,"question":"Khoanh tat ca xe va nguoi."}
    ///       ]
    ///     }
    ///
    /// Audio/video them "segmentSeconds": cat file dai thanh doan, moi doan mot task.
    ///
    /// MOI CONG CU co "question" rieng (labeler thay ngay tren cong cu) — khong co cau hoi chung cua ca tap nhan
    /// (kien truc 3.35). Luu nhap duoc khi con cong cu thieu cau hoi; project-svc chan publish (CongCuThieuCauHoi).
    /// Mau co the them ngu canh rieng (samples.question), hien o dau cau.
    ///
    /// Kiem hai lop: HINH DANG bang JSON Schema (contracts/labeling/label-schema.schema.json),
    /// roi NGU NGHIA trong code (ten cong cu khong trung, cong cu hop voi loai du
    /// lieu, ten lop khong trung, minItems &lt;= maxItems...).
    ///
    /// Bat bien. Luu (project_db), chep sang quality-svc / gate-svc qua
    /// project.published — o dang CHUAN (ToRawJson) nen moi noi y het nhau.
    /// </summary>
    public sealed class LabelSchema
    {
        private readonly List<ToolDefinition> _tools;

        private LabelSchema(string modality, int? segmentSeconds, List<ToolDefinition> tools)
        {
            Modality = modality;
            SegmentSeconds = segmentSeconds;
            _tools = tools;
        }

        public string Modality { get; }

        public int? SegmentSeconds { get; }

        public IReadOnlyList<ToolDefinition> Tools
        {
            get { return _tools; }
        }

        public static LabelSchema Doc(string json)
        {
            using (JsonDocument doc = DocJson(json))
            {
                return Doc(doc.RootElement);
            }
        }

        public static LabelSchema Doc(RawJson json)
        {
            if (json == null)
            {
                throw new ArgumentNullException(nameof(json));
            }

            return Doc(json.Json);
        }

        public static LabelSchema Doc(JsonElement json)
        {
            // 0. Cong cu DA BO: bao bang ma rieng, ro rang (khong de roi vao loi "loai la" cua JSON Schema).
            KiemCongCuDaBo(json);

            // 1. Hinh dang.
            JsonSchemas.KiemTapNhan(json);

            JsonObject o = (JsonObject)JsonNode.Parse(json.GetRawText())!;
            string modality = o["modality"]!.GetValue<string>();

            int? segment = null;
            JsonNode? seg = o["segmentSeconds"];
            if (seg != null)
            {
                segment = Crowd.Labeling.Tools.HinhHoc.SoNguyen(seg, "tap_nhan_sai_dinh_dang");
            }

            // 2. Ngu nghia.
            if (segment.HasValue && !Modalities.CoThoiGian(modality))
            {
                throw Loi("Cắt file thành đoạn chỉ dùng cho dữ liệu âm thanh / video.");
            }

            List<ToolDefinition> tools = new List<ToolDefinition>();
            HashSet<string> tenDaCo = new HashSet<string>(StringComparer.Ordinal);

            foreach (JsonNode? n in (JsonArray)o["tools"]!)
            {
                ToolDefinition t = ToolDefinition.Doc((JsonObject)n!);
                string viTri = ViTri(tools.Count, t);

                if (!tenDaCo.Add(t.Name))
                {
                    throw Loi(viTri + ": tên khoá “" + t.Name + "” bị trùng với công cụ khác.");
                }

                if (!ToolKinds.HopVoi(t.Kind, modality))
                {
                    throw Loi(viTri + ": không dùng được cho dữ liệu " + TenHienThi.CuaLoaiDuLieu(modality) + ".");
                }

                KiemLop(t, viTri);

                if (ToolKinds.LaDanhSach(t.Kind) && t.MinItems > t.MaxItems)
                {
                    throw Loi(viTri + ": số đối tượng tối thiểu lớn hơn tối đa.");
                }

                KiemThuocTinh(t, viTri);
                KiemSo(t, viTri);
                tools.Add(t);
            }

            return new LabelSchema(modality, segment, tools);
        }

        /// <summary>
        /// Cong cu "Quan he giua doan" (relation) da bo khoi he thong: khong tao moi / sua duoc. Ma loi "cong_cu_da_bo".
        /// </summary>
        private static void KiemCongCuDaBo(JsonElement json)
        {
            JsonElement tools;
            if (json.ValueKind != JsonValueKind.Object || !json.TryGetProperty("tools", out tools) || tools.ValueKind != JsonValueKind.Array)
            {
                return;
            }

            int chiSo = 0;
            foreach (JsonElement t in tools.EnumerateArray())
            {
                JsonElement kind;
                if (t.ValueKind == JsonValueKind.Object && t.TryGetProperty("kind", out kind)
                    && kind.ValueKind == JsonValueKind.String && kind.GetString() == ToolKinds.DaBoQuanHe)
                {
                    throw new LabelFormatException(
                        "cong_cu_da_bo",
                        "Công cụ thứ " + (chiSo + 1) + " (Quan hệ giữa đoạn) không còn được hỗ trợ. "
                        + "Hãy dùng công cụ “" + TenHienThi.CuaCongCu(ToolKinds.Span) + "” hoặc “" + TenHienThi.CuaCongCu(ToolKinds.Classification) + "” thay thế.");
                }

                chiSo++;
            }
        }

        /// <summary>Ten khoa cac cong cu CHUA co cau hoi (theo thu tu khai bao). Rong = du cau hoi, publish duoc.</summary>
        public IReadOnlyList<string> CongCuThieuCauHoi()
        {
            List<string> thieu = new List<string>();
            foreach (ToolDefinition t in _tools)
            {
                if (t.Question == null)
                {
                    thieu.Add(t.Name);
                }
            }

            return thieu;
        }

        public ToolDefinition? Tool(string name)
        {
            foreach (ToolDefinition t in _tools)
            {
                if (t.Name == name)
                {
                    return t;
                }
            }

            return null;
        }

        /// <summary>Lop nay co trong it nhat mot cong cu khong (vd kiem vi du trong huong dan).</summary>
        public bool CoLop(string lop)
        {
            foreach (ToolDefinition t in _tools)
            {
                if (t.CoLop(lop))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Dang CHUAN: dien du gia tri mac dinh, khoa sap xep — luu va chep giua cac service.</summary>
        public RawJson ToRawJson()
        {
            JsonArray tools = new JsonArray();
            foreach (ToolDefinition t in _tools)
            {
                tools.Add(t.ToJson());
            }

            JsonObject o = new JsonObject();
            o["modality"] = Modality;
            if (SegmentSeconds.HasValue)
            {
                o["segmentSeconds"] = SegmentSeconds.Value;
            }

            o["tools"] = tools;
            return RawJson.Tu(o);
        }

        public override string ToString()
        {
            return ToRawJson().Json;
        }

        private static void KiemLop(ToolDefinition t, string viTri)
        {
            HashSet<string> daGap = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string lop in t.Classes)
            {
                if (lop.Length == 0)
                {
                    throw Loi(viTri + ": có lớp để trống tên.");
                }

                // "Meo" va "meo" la mot lop — chong nham lan khi gan.
                if (!daGap.Add(lop))
                {
                    throw Loi(viTri + ": lớp “" + lop + "” bị trùng (không phân biệt hoa thường).");
                }
            }
        }

        private static void KiemThuocTinh(ToolDefinition t, string viTri)
        {
            HashSet<string> tenDaCo = new HashSet<string>(StringComparer.Ordinal);
            foreach (AttributeDefinition a in t.Attributes)
            {
                if (!tenDaCo.Add(a.Name))
                {
                    throw Loi(viTri + ": thuộc tính “" + a.Name + "” bị trùng.");
                }

                HashSet<string> luaChon = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string l in a.Options)
                {
                    if (l.Length == 0 || !luaChon.Add(l))
                    {
                        throw Loi(viTri + ", thuộc tính “" + a.Name + "”: có lựa chọn để trống hoặc bị trùng.");
                    }
                }
            }
        }

        private static void KiemSo(ToolDefinition t, string viTri)
        {
            if (t.Kind != ToolKinds.Number)
            {
                return;
            }

            if (t.Min.HasValue && t.Max.HasValue && t.Min.Value > t.Max.Value)
            {
                throw Loi(viTri + ": giá trị nhỏ nhất lớn hơn giá trị lớn nhất.");
            }

            if (t.IntegerOnly && ((t.Min.HasValue && t.Min.Value != Math.Floor(t.Min.Value)) || (t.Max.HasValue && t.Max.Value != Math.Floor(t.Max.Value))))
            {
                throw Loi(viTri + ": đã chọn số nguyên thì giá trị nhỏ nhất / lớn nhất cũng phải là số nguyên.");
            }
        }

        /// <summary>"Công cụ thứ 2 (Phân loại)" — nguoi thue khong dat ten cong cu (khoa tu sinh), nen chi theo vi tri.</summary>
        private static string ViTri(int chiSo, ToolDefinition t)
        {
            return "Công cụ thứ " + (chiSo + 1) + " (" + TenHienThi.CuaCongCu(t.Kind) + ")";
        }

        private static LabelFormatException Loi(string thongBao)
        {
            return new LabelFormatException("tap_nhan_khong_hop_le", thongBao);
        }

        private static JsonDocument DocJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new LabelFormatException("tap_nhan_sai_dinh_dang", "Tập nhãn trống.");
            }

            try
            {
                return JsonDocument.Parse(json);
            }
            catch (JsonException ex)
            {
                throw new LabelFormatException("Tập nhãn không phải JSON hợp lệ.", ex);
            }
        }
    }
}
