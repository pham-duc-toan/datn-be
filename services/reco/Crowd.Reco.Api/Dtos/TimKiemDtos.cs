using System;
using System.Collections.Generic;

namespace Crowd.Reco.Api.Dtos
{
    /// <summary>GET /projects/search — the cung dang feed + tong so + dem theo nhom (chi trang dau).</summary>
    public sealed class TimKiemResponse
    {
        public required IReadOnlyList<FeedCard> Items { get; init; }

        public string? NextCursor { get; init; }

        /// <summary>So du an khop (theo ES, truoc chot chan thu hai — co the lech vai du an vua dong).</summary>
        public required long Total { get; init; }

        /// <summary>Dem theo nhom de hien canh bo loc; null o trang sau.</summary>
        public TimKiemNhom? Facets { get; init; }

        public required string RequestId { get; init; }

        /// <summary>Ma phien "tim_…" — frontend gui kem luot hien / mo; khong tinh "da luot qua".</summary>
        public required string SessionId { get; init; }
    }

    public sealed class TimKiemNhom
    {
        public required IReadOnlyList<DemNhom> Modality { get; init; }

        public required IReadOnlyList<DemNhom> Domains { get; init; }

        public required IReadOnlyList<DemNhom> Languages { get; init; }

        public required IReadOnlyList<DemNhom> Tools { get; init; }
    }

    public sealed class DemNhom
    {
        public required string Key { get; init; }

        public required long Count { get; init; }
    }

    /// <summary>GET /projects/search/suggest — mot ten du an goi y khi dang go.</summary>
    public sealed class GoiYTen
    {
        public required Guid Id { get; init; }

        public required string Name { get; init; }
    }
}
