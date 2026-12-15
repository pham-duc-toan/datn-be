using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Crowd.Assistant.Api.Exceptions
{
    /// <summary>Loi nghiep vu cua assistant-svc: mang san ma HTTP va code cho frontend.</summary>
    public sealed class AssistantException : Exception
    {
        public AssistantException(int status, string code, string message)
            : base(message)
        {
            Status = status;
            Code = code;
        }

        public int Status { get; }

        public string Code { get; }

        public static AssistantException CauHoiRong()
        {
            return new AssistantException(400, "cau_hoi_rong", "Bạn chưa nhập câu hỏi.");
        }

        public static AssistantException CauHoiQuaDai(int toiDa)
        {
            return new AssistantException(400, "cau_hoi_qua_dai", "Câu hỏi dài quá " + toiDa + " ký tự, bạn hãy rút gọn lại.");
        }

        public static AssistantException TrangKhongHopLe()
        {
            return new AssistantException(400, "trang_khong_hop_le", "Đường dẫn trang không hợp lệ.");
        }

        public static AssistantException MaTinKhongHopLe()
        {
            return new AssistantException(400, "ma_tin_khong_hop_le", "Thiếu mã tin nhắn.");
        }

        public static AssistantException ConTroKhongHopLe()
        {
            return new AssistantException(400, "con_tro_khong_hop_le", "Con trỏ phân trang không hợp lệ.");
        }

        /// <summary>Khong co, hoac la cuoc tro chuyen cua NGUOI KHAC (BOLA: khong tiet lo no ton tai).</summary>
        public static AssistantException KhongTimThay()
        {
            return new AssistantException(404, "khong_tim_thay", "Không tìm thấy cuộc trò chuyện.");
        }

        public static AssistantException DangTraLoi()
        {
            return new AssistantException(409, "dang_tra_loi", "Trợ lý đang trả lời câu trước, bạn đợi một chút rồi gửi lại.");
        }

        public static AssistantException TroLyBan()
        {
            return new AssistantException(503, "tro_ly_ban", "Trợ lý đang bận, bạn thử lại sau ít phút.");
        }

        public static AssistantException KhongCoVaiTro()
        {
            return new AssistantException(403, "khong_co_vai_tro", "Tài khoản không có vai trò dùng được trợ lý.");
        }
    }

    /// <summary>AssistantException → ProblemDetails co truong "code" (cung hinh dang voi cac service khac).</summary>
    public sealed class ApiExceptionHandler : IExceptionHandler
    {
        private readonly IProblemDetailsService _problemDetails;

        public ApiExceptionHandler(IProblemDetailsService problemDetails)
        {
            if (problemDetails == null)
            {
                throw new ArgumentNullException(nameof(problemDetails));
            }

            _problemDetails = problemDetails;
        }

        public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            if (httpContext == null)
            {
                throw new ArgumentNullException(nameof(httpContext));
            }

            AssistantException? ex = exception as AssistantException;
            if (ex == null)
            {
                return false;
            }

            httpContext.Response.StatusCode = ex.Status;
            ProblemDetails chiTiet = new ProblemDetails();
            chiTiet.Status = ex.Status;
            chiTiet.Title = ex.Code;
            chiTiet.Detail = ex.Message;
            chiTiet.Extensions["code"] = ex.Code;

            return await _problemDetails.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = chiTiet,
                Exception = exception,
            });
        }
    }
}
