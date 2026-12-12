using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Crowd.Admin.Api.Dtos
{
    // ---- Mau bai toan (FM-03) ----

    public sealed class TemplateRequest
    {
        // Khong con truong "code": ma do he thong sinh tu ten khi tao, sua mau khong doi ma. Request cu con gui "code" thi bo qua.

        public string? Name { get; init; }

        public string? Description { get; init; }

        /// <summary>Tap nhan (cung dinh dang nhom labelSchema cua PATCH /projects/{id}), co modality; moi cong cu kem "question".</summary>
        public JsonElement LabelSchema { get; init; }

        public long? SuggestedUnitPriceVnd { get; init; }

        public int? SuggestedRedundancy { get; init; }
    }

    public sealed class TemplateResponse
    {
        public required Guid Id { get; init; }

        public required string Code { get; init; }

        public required string Name { get; init; }

        public required string Description { get; init; }

        public required string Modality { get; init; }

        public required JsonNode? LabelSchema { get; init; }

        public long? SuggestedUnitPriceVnd { get; init; }

        public int? SuggestedRedundancy { get; init; }

        public required bool Active { get; init; }

        public required int Version { get; init; }

        public required DateTimeOffset UpdatedAt { get; init; }
    }
}
