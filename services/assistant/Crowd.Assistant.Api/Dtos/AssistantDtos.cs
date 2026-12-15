using System;
using System.Collections.Generic;

namespace Crowd.Assistant.Api.Dtos
{
    /// <summary>POST /assistant/conversations/{id}/messages. Text / Page de nullable de thieu truong thi tra 400 co code, khong phai loi chung.</summary>
    public sealed class GuiTinRequest
    {
        public Guid ClientMessageId { get; init; }

        public string? Text { get; init; }

        public string? Page { get; init; }
    }

    public sealed class HanhDongDto
    {
        public string Label { get; init; } = string.Empty;

        public string Href { get; init; } = string.Empty;
    }

    public sealed class TinNhanDto
    {
        public Guid Id { get; init; }

        public int Seq { get; init; }

        public string Sender { get; init; } = string.Empty;

        public string Text { get; init; } = string.Empty;

        public IReadOnlyList<HanhDongDto> Actions { get; init; } = new List<HanhDongDto>();

        public DateTimeOffset CreatedAt { get; init; }
    }

    public sealed class CuocTroChuyenDto
    {
        public Guid Id { get; init; }

        public string? Title { get; init; }

        public DateTimeOffset CreatedAt { get; init; }
    }

    public sealed class CuocTroChuyenMucDto
    {
        public Guid Id { get; init; }

        public string? Title { get; init; }

        public DateTimeOffset LastMessageAt { get; init; }
    }

    public sealed class DanhSachCuocDto
    {
        public IReadOnlyList<CuocTroChuyenMucDto> Items { get; init; } = new List<CuocTroChuyenMucDto>();

        public string? NextCursor { get; init; }
    }

    public sealed class DanhSachTinDto
    {
        public IReadOnlyList<TinNhanDto> Items { get; init; } = new List<TinNhanDto>();

        public bool HasMore { get; init; }
    }

    public sealed class CapHoiDapDto
    {
        public TinNhanDto Question { get; init; } = new TinNhanDto();

        public TinNhanDto Reply { get; init; } = new TinNhanDto();
    }

    public sealed class GoiYDto
    {
        public IReadOnlyList<string> Items { get; init; } = new List<string>();
    }
}
