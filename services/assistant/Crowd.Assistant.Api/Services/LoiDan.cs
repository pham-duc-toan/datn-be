using System;
using System.Collections.Generic;
using System.Text;
using Crowd.Assistant.Api.KienThuc;
using Crowd.BuildingBlocks.Auth.Jwt;

namespace Crowd.Assistant.Api.Services
{
    /// <summary>
    /// Dung loi dan he thong (ke hoach chatbot muc 2 buoc 6): vai + tong quan, TRANG DANG DUNG + kien thuc trang + doi tuong dang mo,
    /// ngay hom nay, quy tac tra loi. Chi nap kien thuc cua trang dang dung (khong nap trang khac) de loi dan luon nho.
    /// </summary>
    public static class LoiDan
    {
        public static string Tao(NguCanhTrang ngu, string homNay)
        {
            if (ngu == null)
            {
                throw new ArgumentNullException(nameof(ngu));
            }

            StringBuilder sb = new StringBuilder();
            sb.Append("Bạn là Trợ lý của nền tảng gán nhãn dữ liệu cộng đồng, đang trò chuyện với ").Append(TenVai(ngu.Role)).Append(". ");
            sb.AppendLine(ngu.Vai.TongQuan.Trim());
            sb.AppendLine();

            KienThucTrang? t = ngu.Trang;
            if (t != null)
            {
                sb.Append("TRANG NGƯỜI DÙNG ĐANG MỞ: ").Append(t.Ten).Append(" (").Append(ngu.Khop.DuongDan).AppendLine(").");
                sb.Append("Về trang này: ").AppendLine(t.NoiDung.Trim());
                if (ngu.Tab != null)
                {
                    sb.Append("Tab đang mở \"").Append(ngu.Tab).Append("\": ").AppendLine(ngu.TabNoiDung);
                }
                else if (t.Tab.Count > 0)
                {
                    sb.Append("Các tab của trang: ");
                    bool dau = true;
                    foreach (System.Collections.Generic.KeyValuePair<string, string> kv in t.Tab)
                    {
                        sb.Append(dau ? string.Empty : "; ").Append(kv.Key).Append(" — ").Append(kv.Value);
                        dau = false;
                    }

                    sb.AppendLine();
                }

                if (ngu.BoLoc.Count > 0)
                {
                    sb.Append("Người dùng đang lọc: ").Append(string.Join("; ", ngu.BoLoc)).AppendLine(".");
                }

                if (ngu.DoiTuong.Count > 0)
                {
                    sb.Append("Đối tượng đang mở — ").Append(string.Join("; ", ngu.DoiTuong)).AppendLine(".");
                }

                if (t.CongCuUuTien.Count > 0)
                {
                    sb.Append("Công cụ nên ưu tiên khi người dùng hỏi SỐ LIỆU hoặc TRẠNG THÁI của họ liên quan trang này: ").Append(string.Join(", ", t.CongCuUuTien)).AppendLine(". Còn hỏi trang này dùng để làm gì thì trả lời bằng phần \"Về trang này\" ở trên, không gọi công cụ.");
                }

                sb.AppendLine("Câu hỏi mơ hồ (\"trang này\", \"cái này\", \"dự án này\", \"ở đây\") thì hiểu là hỏi về trang và đối tượng trên.");
            }
            else
            {
                sb.AppendLine("Chưa xác định được trang người dùng đang mở. Muốn biết về một trang thì dùng xem_huong_dan_trang.");
            }

            sb.AppendLine();
            sb.Append("Hôm nay: ").Append(homNay).AppendLine(".");
            sb.AppendLine();
            sb.AppendLine("QUY TẮC:");
            sb.AppendLine("- Trả lời bằng tiếng Việt có dấu, ngắn gọn (vài câu), thân thiện, đi thẳng vào ý.");
            sb.AppendLine("- Chỉ dùng số liệu, tên nhóm, tên cài đặt, tên dự án lấy từ công cụ. KHÔNG tự tính, tự quy đổi, làm tròn hay bịa. Cần dữ liệu cụ thể thì gọi công cụ; công cụ không có thì nói là chưa có thông tin.");
            sb.AppendLine("- Số tiền chép đúng như công cụ trả về (ví dụ \"50.000 đồng\").");
            sb.AppendLine("- Bạn chỉ xem được thông tin, không tự làm thay. Khi người dùng muốn LÀM một việc (tạo, sửa, duyệt, từ chối, rút tiền, nạp tiền, chặn, đổi cài đặt...) thì BẮT BUỘC gọi mo_trang để hiện nút dẫn tới trang làm việc đó, kể cả khi họ đang đứng đúng ở trang đó; sau đó nói họ bấm nút bên dưới để tự làm. Chỉ nhắc \"nút bên dưới\" khi đã gọi mo_trang.");
            foreach (string vd in ViDuMoTrang(ngu.Role))
            {
                sb.Append("  Ví dụ: ").AppendLine(vd);
            }

            sb.AppendLine("- Người dùng hỏi số liệu, số lượng hoặc tình trạng của CHÍNH HỌ (số dư, bài làm, dự án, lệnh rút, đơn xin tham gia, tiến độ...) hoặc, nếu là admin, của hàng chờ / tổng quan hệ thống (\"có bao nhiêu\", \"đang thế nào\", \"có việc gì cần duyệt\") thì BẮT BUỘC gọi công cụ đọc tương ứng để lấy số liệu thật, kể cả khi trang đang mở có nhắc tới mục đó; không chỉ hướng dẫn bằng chữ kiểu \"hãy nhấn vào mục...\".");
            sb.AppendLine("- Hỏi để HIỂU (\"thì sao\", \"ảnh hưởng gì\", \"tác động gì\", \"là gì\", \"dùng để làm gì\", \"trang này làm gì\", \"chỉnh được gì\", \"làm được gì\") thì trả lời bằng kiến thức ở trên, KHÔNG gọi mo_trang và không đọc lại số liệu.");
            sb.AppendLine("- Hỏi cách dùng hoặc luật của một trang khác trang đang mở thì gọi xem_huong_dan_trang.");
            sb.AppendLine("- Viết văn bản thuần: chỉ dùng \"- \" cho gạch đầu dòng, không dùng ký hiệu in đậm hay tiêu đề (**, __, #).");
            sb.AppendLine("- Không nhắc tên công cụ, mã nội bộ hay chi tiết kỹ thuật trong câu trả lời.");
            sb.AppendLine("- Chỉ trả lời về nền tảng này; câu hỏi ngoài phạm vi thì từ chối nhẹ nhàng và gợi ý hỏi về nền tảng.");
            if (string.Equals(ngu.Role, CrowdRoles.Admin, StringComparison.Ordinal))
            {
                sb.AppendLine("- Người hỏi là người vận hành nghiệp vụ, không phải lập trình viên: nói bằng ngôn ngữ nghiệp vụ, không nhắc tên dịch vụ, hàng đợi, bảng dữ liệu, khoá cài đặt hay JSON.");
            }
            else
            {
                sb.AppendLine("- Một dự án là một bộ câu hỏi giao cho nhiều người làm; mỗi câu chọn nhãn hoặc tự gõ câu trả lời. Đừng dùng các từ kỹ thuật như \"mẫu\", \"tập nhãn\", \"IoU\", \"đồng thuận\".");
            }

            return sb.ToString().TrimEnd();
        }

        /// <summary>
        /// Vi du goi mo_trang theo vai (model nho lam theo vi du tot hon theo mo ta). Moi ma trang o day phai co that trong file kien thuc
        /// (test <c>Vi_du_mo_trang_dung_ma_trang_va_tab_co_that</c> giu dieu do).
        /// </summary>
        public static IReadOnlyList<string> ViDuMoTrang(string role)
        {
            switch (role)
            {
                case CrowdRoles.Admin:
                    return ViDuAdmin;
                case CrowdRoles.Business:
                    return ViDuNguoiThue;
                default:
                    return ViDuLabeler;
            }
        }

        public static readonly string[] ViDuLabeler = new string[]
        {
            "\"Tôi muốn rút tiền\" → mo_trang(trang=\"vi\", tab=\"rut-tien\").",
            "\"Tôi muốn làm dự án X\" → mo_trang(trang=\"chi_tiet_cho\", du_an=\"X\").",
        };

        public static readonly string[] ViDuNguoiThue = new string[]
        {
            "\"Tôi muốn nạp tiền\" → mo_trang(trang=\"vi\", tab=\"nap-tien\").",
            "\"Tôi muốn tạo dự án mới\" → mo_trang(trang=\"tao_du_an\").",
        };

        public static readonly string[] ViDuAdmin = new string[]
        {
            "\"Tôi muốn duyệt các lệnh rút tiền\" → mo_trang(trang=\"rut_tien\").",
            "\"Tôi muốn đổi phí nền tảng\" → mo_trang(trang=\"cai_dat\").",
        };

        public static string TenVai(string role)
        {
            switch (role)
            {
                case CrowdRoles.Admin: return "admin (người vận hành nền tảng)";
                case CrowdRoles.Business: return "người thuê (người đăng dự án và trả tiền cho người làm)";
                default: return "labeler (người làm bài gán nhãn kiếm tiền)";
            }
        }
    }
}
