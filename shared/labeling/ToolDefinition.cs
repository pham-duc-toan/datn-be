using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json.Nodes;

namespace Crowd.Labeling
{
    /// <summary>
    /// Mot CONG CU trong tap nhan cua du an, vd:
    ///     {"name":"vat_the","kind":"bbox","classes":["xe","nguoi"],"maxItems":50}
    ///
    /// "name" la khoa cua ket qua trong nhan: nhan nop len co dang
    ///     {"vat_the": [ ...cac khung... ], "loai_anh": {"labelIds":["ngoai_troi"]}}
    /// </summary>
    public sealed class ToolDefinition
    {
        public const int MaxItemsMacDinh = 1000;
        public const int MaxLengthMacDinh = 5000;

        private ToolDefinition()
        {
            Name = string.Empty;
            Kind = string.Empty;
            Classes = Array.Empty<string>();
            Attributes = Array.Empty<AttributeDefinition>();
        }

        public string Name { get; private set; }

        /// <summary>Mot trong ToolKinds (classification, bbox, polygon, span, mask, track, ranking...).</summary>
        public string Kind { get; private set; }

        /// <summary>Cac lop duoc chon. Rong voi cong cu khong chon lop (transcription, freeText, number, pairwise, ranking).</summary>
        public IReadOnlyList<string> Classes { get; private set; }

        /// <summary>classification: chon nhieu lop.</summary>
        public bool AllowMultiple { get; private set; }

        /// <summary>Nhan BAT BUOC co ket qua cua cong cu nay (cong cu dang danh sach van duoc nop mang rong).</summary>
        public bool Required { get; private set; }

        /// <summary>Cong cu dang danh sach (ToolKinds.LaDanhSach): so phan tu toi thieu / toi da.</summary>
        public int MinItems { get; private set; }

        public int MaxItems { get; private set; }

        /// <summary>transcription / freeText: so ky tu toi da.</summary>
        public int MaxLength { get; private set; }

        /// <summary>pairwise: cho phep chon "hoa".</summary>
        public bool AllowTie { get; private set; }

        // KHONG con "matchThreshold" va "tolerance" trong tung cong cu (kien truc 3.70): nguoi thue khong chinh cach cham.
        // Nguong khop theo loai cong cu (labeling.threshold.*) va do lech cho phep cua cong cu so
        // (labeling.number_tolerance_percent) la setting chung cua admin, CHOT vao du an luc publish (xem NguongKhop).
        // Tap nhan cu / client cu van gui hai truong nay thi duoc nhan roi BO QUA (Doc khong doc, ToJson khong ghi).

        /// <summary>Cong cu dang danh sach: thuoc tinh cua tung doi tuong.</summary>
        public IReadOnlyList<AttributeDefinition> Attributes { get; private set; }

        /// <summary>number: gioi han gia tri (null = khong gioi han).</summary>
        public double? Min { get; private set; }

        public double? Max { get; private set; }

        /// <summary>number: chi nhan so nguyen (thang diem, so dem).</summary>
        public bool IntegerOnly { get; private set; }

        /// <summary>Chi bbox: cho phep khung XOAY ("angle" do quanh tam) — giay to chup nghieng, bien so, van ban xien.</summary>
        public bool Rotatable { get; private set; }

        /// <summary>
        /// Cau hoi cua cong cu, labeler thay ngay tren cong cu (vd "Khoanh tat ca xe trong anh"). Da cat khoang trang;
        /// null = chua dat — luu nhap duoc, project-svc chan publish (chua_co_cau_hoi).
        /// </summary>
        public string? Question { get; private set; }

        public AttributeDefinition? ThuocTinh(string ten)
        {
            foreach (AttributeDefinition a in Attributes)
            {
                if (a.Name == ten)
                {
                    return a;
                }
            }

            return null;
        }

        public bool CoLop(string lop)
        {
            foreach (string c in Classes)
            {
                if (string.Equals(c, lop, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        internal static ToolDefinition Doc(JsonObject o)
        {
            ToolDefinition t = new ToolDefinition();
            t.Name = o["name"]!.GetValue<string>();
            t.Kind = o["kind"]!.GetValue<string>();

            List<string> lop = new List<string>();
            JsonArray? mang = o["classes"] as JsonArray;
            if (mang != null)
            {
                foreach (JsonNode? n in mang)
                {
                    lop.Add(n!.GetValue<string>().Trim());
                }
            }

            t.Classes = lop;
            t.AllowMultiple = DocBool(o, "allowMultiple", false);
            t.Required = DocBool(o, "required", true);
            t.MinItems = DocInt(o, "minItems", 0);
            t.MaxItems = DocInt(o, "maxItems", MaxItemsMacDinh);
            t.MaxLength = DocInt(o, "maxLength", MaxLengthMacDinh);
            t.AllowTie = DocBool(o, "allowTie", true);

            List<AttributeDefinition> thuocTinh = new List<AttributeDefinition>();
            JsonArray? mangThuocTinh = o["attributes"] as JsonArray;
            if (mangThuocTinh != null)
            {
                foreach (JsonNode? n in mangThuocTinh)
                {
                    thuocTinh.Add(AttributeDefinition.Doc((JsonObject)n!));
                }
            }

            t.Attributes = thuocTinh;

            t.Min = DocSoThuc(o, "min");
            t.Max = DocSoThuc(o, "max");
            t.IntegerOnly = DocBool(o, "integer", false);
            t.Rotatable = DocBool(o, "rotatable", false);

            JsonNode? cauHoi = o["question"];
            if (cauHoi != null)
            {
                string q = cauHoi.GetValue<string>().Trim();
                t.Question = q.Length == 0 ? null : q;
            }

            return t;
        }

        /// <summary>Ghi lai dang CHUAN (dien gia tri mac dinh tuong minh) — ban luu va ban sao giua cac service y het nhau.</summary>
        internal JsonObject ToJson()
        {
            JsonObject o = new JsonObject();
            o["name"] = Name;
            o["kind"] = Kind;
            o["required"] = Required;

            if (Classes.Count > 0)
            {
                JsonArray mang = new JsonArray();
                foreach (string c in Classes)
                {
                    mang.Add(c);
                }

                o["classes"] = mang;
            }

            if (Kind == ToolKinds.Classification)
            {
                o["allowMultiple"] = AllowMultiple;
            }

            if (ToolKinds.LaDanhSach(Kind))
            {
                o["minItems"] = MinItems;
                o["maxItems"] = MaxItems;
            }

            if (Kind == ToolKinds.Transcription || Kind == ToolKinds.FreeText)
            {
                o["maxLength"] = MaxLength;
            }

            if (Kind == ToolKinds.Pairwise)
            {
                o["allowTie"] = AllowTie;
            }

            // Cac truong duoi day chi ghi khi cong cu co — ban chuan cua tap nhan cu khong doi.
            if (Attributes.Count > 0)
            {
                JsonArray mang = new JsonArray();
                foreach (AttributeDefinition a in Attributes)
                {
                    mang.Add(a.ToJson());
                }

                o["attributes"] = mang;
            }

            if (Kind == ToolKinds.Number)
            {
                o["integer"] = IntegerOnly;

                if (Min.HasValue)
                {
                    o["min"] = Min.Value;
                }

                if (Max.HasValue)
                {
                    o["max"] = Max.Value;
                }
            }

            if (Rotatable)
            {
                o["rotatable"] = true;
            }

            if (Question != null)
            {
                o["question"] = Question;
            }

            return o;
        }

        private static bool DocBool(JsonObject o, string ten, bool macDinh)
        {
            JsonNode? n = o[ten];
            return n == null ? macDinh : n.GetValue<bool>();
        }

        private static double? DocSoThuc(JsonObject o, string ten)
        {
            JsonNode? n = o[ten];
            if (n == null)
            {
                return null;
            }

            return double.Parse(n.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        private static int DocInt(JsonObject o, string ten, int macDinh)
        {
            JsonNode? n = o[ten];
            return n == null ? macDinh : Crowd.Labeling.Tools.HinhHoc.SoNguyen(n, "tap_nhan_sai_dinh_dang");
        }
    }
}
