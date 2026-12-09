using System;

namespace Crowd.Admin.Api.Dtos
{
    public sealed class CreateAnnouncementRequest
    {
        public string? Title { get; init; }

        public string? Body { get; init; }

        /// <summary>all | business | labeler (bo trong = all)</summary>
        public string? Audience { get; init; }

        public bool SendEmail { get; init; }
    }

    public sealed class AnnouncementResponse
    {
        public required Guid Id { get; init; }

        public required string Title { get; init; }

        public required string Body { get; init; }

        public required string Audience { get; init; }

        public required bool SendEmail { get; init; }

        public required Guid CreatedBy { get; init; }

        public required DateTimeOffset CreatedAt { get; init; }
    }
}
