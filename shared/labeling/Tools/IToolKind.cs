using System.Text.Json.Nodes;

namespace Crowd.Labeling.Tools
{
    /// <summary>
    /// Hanh vi cua MOT loai cong cu. Hinh dang JSON da duoc JSON Schema kiem
    /// truoc khi toi day — o day chi con NGU NGHIA.
    ///
    /// GOP nhan cua nhieu nguoi KHONG nam o day: thuat toan gop chi con o quality-svc (app/gop.py),
    /// project-svc goi qua gRPC LabelAggregation (kien truc 3.24).
    /// </summary>
    internal interface IToolKind
    {
        string Kind { get; }

        /// <summary>
        /// Kiem ket qua theo cau hinh cong cu va thong tin mau (khung trong anh,
        /// doan van trong van ban...). Tra ve ban CHUAN HOA. Sai thi nem
        /// LabelFormatException ma "nhan_khong_hop_le".
        /// </summary>
        JsonNode KiemVaChuanHoa(JsonNode ketQua, ToolDefinition tool, SampleMetadata mau);

        /// <summary>
        /// Ket qua nop co khop dap an khong — cham cau vang, bai test dau vao.
        /// Nguong: theo loai cong cu trong nguong (setting labeling.threshold.* da chot vao du an), loai nao khong
        /// co thi mac dinh cua thu vien. Cong cu khong tu khai nguong rieng (kien truc 3.70).
        /// </summary>
        bool Khop(JsonNode nop, JsonNode dapAn, ToolDefinition tool, NguongKhop nguong, SampleMetadata mau);
    }
}
