using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Crowd.Assistant.Api.Dtos;

namespace Crowd.Assistant.Api.Services
{
    /// <summary>Mot cau hoi can tra loi: ai hoi (vai gi), trang nao, kem token de goi API cua dich vu chu (giai doan sau).</summary>
    public sealed class YeuCauTraLoi
    {
        public Guid UserId { get; init; }

        public string Role { get; init; } = string.Empty;

        public Guid ConversationId { get; init; }

        public string Text { get; init; } = string.Empty;

        public string Page { get; init; } = string.Empty;

        /// <summary>Header Authorization nguyen van cua nguoi hoi — chuyen sang API GET cua dich vu chu.</summary>
        public string? Authorization { get; init; }
    }

    public sealed class KetQuaTraLoi
    {
        public string Text { get; init; } = string.Empty;

        public IReadOnlyList<HanhDongDto> Actions { get; init; } = new List<HanhDongDto>();

        public IReadOnlyList<string> ToolsUsed { get; init; } = new List<string>();
    }

    /// <summary>Model khong tra loi duoc (tat, loi, qua gio). KetCuc la nhan so lieu: loi_model | het_gio.</summary>
    public sealed class LoiTroLyException : Exception
    {
        public LoiTroLyException(string ketCuc, string message)
            : base(message)
        {
            KetCuc = ketCuc;
        }

        public string KetCuc { get; }
    }

    /// <summary>
    /// Noi sinh cau tra loi. Giai doan 1 la cau co dinh (<see cref="TraLoiTam"/>); giai doan 2 thay bang vong goi model +
    /// cong cu ma khong phai sua controller / HoiThoaiService. Khong duoc ghi DB cuoc tro chuyen o day.
    /// </summary>
    public interface ITraLoi
    {
        /// <exception cref="LoiTroLyException">Model khong tra loi duoc → HoiThoaiService doi thanh 503 tro_ly_ban.</exception>
        Task<KetQuaTraLoi> TraLoiAsync(YeuCauTraLoi yeuCau, CancellationToken ct);
    }

    /// <summary>Ban cai tam cua giai doan 1: mot cau co dinh, chua goi model.</summary>
    public sealed class TraLoiTam : ITraLoi
    {
        public const string CauTraLoi = "Trợ lý đang được hoàn thiện nên chưa trả lời được câu hỏi này. Bạn vui lòng quay lại sau nhé.";

        public Task<KetQuaTraLoi> TraLoiAsync(YeuCauTraLoi yeuCau, CancellationToken ct)
        {
            if (yeuCau == null)
            {
                throw new ArgumentNullException(nameof(yeuCau));
            }

            KetQuaTraLoi kq = new KetQuaTraLoi { Text = CauTraLoi };
            return Task.FromResult(kq);
        }
    }
}
