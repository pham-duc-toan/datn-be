using System;
using System.Globalization;
using System.Text;
using Crowd.Ledger.Domain.Invoices;

namespace Crowd.Ledger.Api.Helpers
{
    /// <summary>
    /// Ban the hien cua hoa don thang: trang HTML in duoc (trinh duyet "In → Luu PDF"). Khong co thue (khong VAT,
    /// khong ma so thue, khong xuat XML cho co quan thue — huong phat trien, kien truc 3.50).
    /// Moi gia tri chen vao HTML deu duoc ma hoa — ten nguoi mua do nguoi dung nhap, khong duoc chen tho.
    /// </summary>
    public static class HoaDonRenderer
    {
        private static readonly CultureInfo Vn = CultureInfo.GetCultureInfo("vi-VN");

        public static string Tien(long so)
        {
            return so.ToString("N0", Vn);
        }

        public static string Html(Invoice h)
        {
            if (h == null)
            {
                throw new ArgumentNullException(nameof(h));
            }

            StringBuilder sb = new StringBuilder();
            sb.Append("<!doctype html><html lang=\"vi\"><head><meta charset=\"utf-8\">");
            sb.Append("<title>Hoa don ").Append(E(h.Serial)).Append('-').Append(E(h.SoHienThi)).Append("</title>");
            sb.Append("<style>body{font-family:Arial,sans-serif;max-width:860px;margin:24px auto;color:#111}")
              .Append("h1{text-align:center;font-size:20px;margin:0}.c{text-align:center}.r{text-align:right}")
              .Append("table{width:100%;border-collapse:collapse;margin-top:12px}td,th{border:1px solid #999;padding:6px;font-size:13px}")
              .Append(".k td{border:none;padding:2px 0}.nho{font-size:12px;color:#444}</style></head><body>");

            sb.Append("<h1>HÓA ĐƠN DỊCH VỤ</h1>");
            sb.Append("<p class=\"c\">Ký hiệu: <b>").Append(E(h.Serial)).Append("</b> &nbsp; Số: <b>").Append(E(h.SoHienThi)).Append("</b> &nbsp; ")
              .Append("Ngày ").Append(h.IssuedAt.ToOffset(TimeSpan.FromHours(7)).ToString("dd 'tháng' MM 'năm' yyyy", CultureInfo.InvariantCulture)).Append("</p>");
            sb.Append("<p class=\"c nho\">Kỳ: tháng ").Append(E(h.Period)).Append("</p>");

            sb.Append("<table class=\"k\">");
            Dong(sb, "Đơn vị cung cấp dịch vụ", h.SellerName);
            Dong(sb, "Địa chỉ", h.SellerAddress);
            sb.Append("<tr><td colspan=\"2\">&nbsp;</td></tr>");
            Dong(sb, "Người thuê", h.BuyerName);
            Dong(sb, "Email", h.BuyerEmail);
            Dong(sb, "Hình thức thanh toán", "Trừ ví trả trước (chuyển khoản / cổng thanh toán)");
            sb.Append("</table>");

            sb.Append("<table><tr><th>STT</th><th>Tên dịch vụ</th><th>ĐVT</th><th>Số lượng</th><th>Thành tiền</th></tr>");
            int stt = 1;
            foreach (InvoiceItem i in h.Items)
            {
                sb.Append("<tr><td class=\"c\">").Append(stt++).Append("</td><td>").Append(E(i.Description)).Append("</td><td class=\"c\">Lượt</td>")
                  .Append("<td class=\"r\">").Append(Tien(i.Quantity)).Append("</td><td class=\"r\">").Append(Tien(i.AmountVnd)).Append("</td></tr>");
            }

            sb.Append("<tr><td colspan=\"4\" class=\"r\"><b>Cộng</b></td><td class=\"r\"><b>").Append(Tien(h.TotalVnd)).Append("</b></td></tr>");
            sb.Append("</table>");
            sb.Append("<p><b>Tổng tiền thanh toán:</b> ").Append(Tien(h.TotalVnd)).Append(" đồng</p>");
            sb.Append("<p><b>Số tiền viết bằng chữ:</b> ").Append(E(h.AmountInWords)).Append("</p>");

            if (h.PassThrough.Count > 0)
            {
                sb.Append("<h3>Bảng kê tiền chi hộ (không thuộc doanh thu, không nằm trong tổng hoá đơn)</h3><table><tr><th>STT</th><th>Nội dung</th><th>Số tiền</th></tr>");
                int k = 1;
                foreach (PassThroughItem p in h.PassThrough)
                {
                    sb.Append("<tr><td class=\"c\">").Append(k++).Append("</td><td>").Append(E(p.Description)).Append("</td><td class=\"r\">")
                      .Append(Tien(p.AmountVnd)).Append("</td></tr>");
                }

                sb.Append("<tr><td colspan=\"2\" class=\"r\"><b>Cộng chi hộ</b></td><td class=\"r\"><b>").Append(Tien(h.PassThroughVnd)).Append("</b></td></tr></table>");
            }

            sb.Append("<p class=\"nho\">Mã hóa đơn nội bộ: ").Append(h.Id).Append(".</p>");
            sb.Append("</body></html>");
            return sb.ToString();
        }

        private static void Dong(StringBuilder sb, string nhan, string giaTri)
        {
            sb.Append("<tr><td style=\"width:190px\">").Append(E(nhan)).Append(":</td><td><b>").Append(E(giaTri)).Append("</b></td></tr>");
        }

        /// <summary>
        /// Thoat 5 ky tu dac biet cua HTML (&amp; &lt; &gt; " '). Khong dung WebUtility.HtmlEncode: no doi ca chu
        /// co dau Latin-1 (à, ã, ì) thanh &amp;#224; — trinh duyet van hien dung nhung ban luu / tim kiem kho doc.
        /// </summary>
        private static string E(string s)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in s ?? string.Empty)
            {
                if (c == '&')
                {
                    sb.Append("&amp;");
                }
                else if (c == '<')
                {
                    sb.Append("&lt;");
                }
                else if (c == '>')
                {
                    sb.Append("&gt;");
                }
                else if (c == '"')
                {
                    sb.Append("&quot;");
                }
                else if (c == '\'')
                {
                    sb.Append("&#39;");
                }
                else
                {
                    sb.Append(c);
                }
            }

            return sb.ToString();
        }
    }
}
