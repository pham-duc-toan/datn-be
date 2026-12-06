using System;
using System.Collections.Generic;

namespace Crowd.Identity.Api.Dtos
{
    /// <summary>POST /users/admin/identity-verifications/{id}/reject.</summary>
    public sealed class RejectVerificationRequest
    {
        public string? Reason { get; init; }
    }

    public sealed class PagedResponse<T>
    {
        public required IReadOnlyList<T> Items { get; init; }

        public required int Page { get; init; }

        public required int PageSize { get; init; }

        public required int Total { get; init; }
    }

    // ---------------- quan tri tai khoan (FM-01) ----------------

    public sealed class AdminUserResponse
    {
        public required Guid UserId { get; init; }

        public required string Email { get; init; }

        public required string Username { get; init; }

        public required string DisplayName { get; init; }

        public required IReadOnlyList<string> Roles { get; init; }

        /// <summary>active | blocked</summary>
        public required string Status { get; init; }

        public DateTimeOffset? BlockedAt { get; init; }

        public string? BlockedReason { get; init; }

        /// <summary>Xac minh danh tinh (CCCD): draft | submitted | verified | rejected; null = chua tao ho so.</summary>
        public string? IdentityStatus { get; init; }

        public required DateTimeOffset CreatedAt { get; init; }
    }

    /// <summary>
    /// GET /users/admin/profiles?ids= — ho so labeler cho admin xu ly ho so gian lan (kien truc 3.45): tai khoan,
    /// cap do, uy tin hien tai, xac minh danh tinh.
    /// </summary>
    public sealed class AdminUserProfileResponse
    {
        public required Guid UserId { get; init; }

        public required string Email { get; init; }

        public required string Username { get; init; }

        public required string DisplayName { get; init; }

        public required IReadOnlyList<string> Roles { get; init; }

        /// <summary>active | blocked</summary>
        public required string Status { get; init; }

        public required DateTimeOffset RegisteredAt { get; init; }

        /// <summary>Chua co thong ke = cap 1 (nhu GET /me/level).</summary>
        public required int Level { get; init; }

        /// <summary>null = chua co bai nao duoc cham (hoac tam chua doc duoc tu quality).</summary>
        public int? Reputation { get; init; }

        public required bool IdentityVerified { get; init; }
    }

    public sealed class BlockUserRequest
    {
        public string? Reason { get; init; }
    }

    /// <summary>
    /// GET /internal/users/{id}/invoice-buyer: nguoi mua tren hoa don thang cua nguoi thue (ledger chup vao hoa don luc
    /// xuat). Ten = ho ten tren CCCD da xac minh, chua xac minh thi ten hien thi.
    /// </summary>
    public sealed class InvoiceBuyerDto
    {
        public required Guid UserId { get; init; }

        public required string Name { get; init; }

        public required string Email { get; init; }
    }
}
