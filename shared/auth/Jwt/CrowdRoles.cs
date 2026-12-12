using System;
using System.Collections.Generic;

namespace Crowd.BuildingBlocks.Auth.Jwt
{
    /// <summary>
    /// Vai tro trong he thong — muc 1.2 cua dac ta. Chuoi chu thuong, khop voi
    /// ActorRole trong envelope va voi claim "role" trong token.
    /// </summary>
    public static class CrowdRoles
    {
        public const string Business = "business";
        public const string Labeler = "labeler";
        public const string Admin = "admin";

        /// <summary>
        /// Vai tro NGUOI DUNG TU CHON duoc luc dang ky (FC-01).
        /// Admin khong nam trong danh sach nay — admin chi duoc cap boi admin khac.
        /// He thong chi co 3 vai tro (business, labeler, admin): chia se link la chuc nang cua labeler,
        /// khong co vai tro rieng.
        /// </summary>
        public static readonly IReadOnlySet<string> TuDangKyDuoc =
            new HashSet<string>(StringComparer.Ordinal) { Business, Labeler };
    }
}
