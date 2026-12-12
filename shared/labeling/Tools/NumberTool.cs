using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace Crowd.Labeling.Tools
{
    /// <summary>
    /// Mot SO cho ca mau: {"value":4} — thang diem (cham cau tra loi 1..5), so dem (bao nhieu nguoi
    /// trong anh), do dai... Cau hinh: min / max (gioi han), integer (chi so nguyen).
    ///
    /// Cham dap an: |nop − dap an| &lt;= do lech cho phep, la NguongKhop.SaiLechSoPhanTram (setting chung
    /// labeling.number_tolerance_percent) % cua khoang [min, max] cua cong cu. Cong cu khong khai du ca min lan max
    /// thi khong co "khoang" de lay % → phai bang nhau.
    /// </summary>
    internal sealed class NumberTool : IToolKind
    {
        public string Kind
        {
            get { return ToolKinds.Number; }
        }

        public JsonNode KiemVaChuanHoa(JsonNode ketQua, ToolDefinition tool, SampleMetadata mau)
        {
            double v = DocSo(ketQua);

            if (double.IsNaN(v) || double.IsInfinity(v))
            {
                throw Sai(tool, "giá trị không phải số hợp lệ.");
            }

            if (tool.IntegerOnly && v != Math.Floor(v))
            {
                throw Sai(tool, "phải là số nguyên.");
            }

            if (tool.Min.HasValue && v < tool.Min.Value)
            {
                throw Sai(tool, "giá trị " + v + " nhỏ hơn mức tối thiểu " + tool.Min.Value + ".");
            }

            if (tool.Max.HasValue && v > tool.Max.Value)
            {
                throw Sai(tool, "giá trị " + v + " lớn hơn mức tối đa " + tool.Max.Value + ".");
            }

            return TaoKetQua(v, tool);
        }

        public bool Khop(JsonNode nop, JsonNode dapAn, ToolDefinition tool, NguongKhop nguong, SampleMetadata mau)
        {
            return Math.Abs(DocSo(nop) - DocSo(dapAn)) <= SaiLechChoPhep(tool, nguong) + HinhHoc.SaiSoNguong;
        }

        /// <summary>Lech toi da van tinh la khop = % khoang [min, max]; khong co du hai dau khoang → 0 (phai bang).</summary>
        internal static double SaiLechChoPhep(ToolDefinition tool, NguongKhop nguong)
        {
            if (!tool.Min.HasValue || !tool.Max.HasValue)
            {
                return 0;
            }

            return (tool.Max.Value - tool.Min.Value) * nguong.SaiLechSoPhanTram / 100.0;
        }

        private static JsonObject TaoKetQua(double v, ToolDefinition tool)
        {
            JsonObject o = new JsonObject();
            if (tool.IntegerOnly)
            {
                o["value"] = (long)v;
            }
            else
            {
                o["value"] = v;
            }

            return o;
        }

        private static double DocSo(JsonNode ketQua)
        {
            return HinhHoc.So(ketQua["value"]);
        }

        private static LabelFormatException Sai(ToolDefinition tool, string loi)
        {
            return new LabelFormatException("nhan_khong_hop_le", TenHienThi.TienToNhan(tool) + loi);
        }
    }
}
