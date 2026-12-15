using System;
using System.Security.Claims;
using Crowd.Assistant.Api.Exceptions;
using Crowd.BuildingBlocks.Auth.Jwt;

namespace Crowd.Assistant.Api.Helpers
{
    /// <summary>
    /// Vai cua nguoi hoi, lay tu claim role cua token. Token co nhieu vai thi lay theo thu tu admin → business → labeler
    /// (vai co nhieu quyen nhat truoc); khong co vai nao thuoc ba vai nay thi 403.
    /// </summary>
    public static class VaiTroNguoiDung
    {
        public static string Lay(ClaimsPrincipal user)
        {
            if (user == null)
            {
                throw new ArgumentNullException(nameof(user));
            }

            if (user.IsInRole(CrowdRoles.Admin))
            {
                return CrowdRoles.Admin;
            }

            if (user.IsInRole(CrowdRoles.Business))
            {
                return CrowdRoles.Business;
            }

            if (user.IsInRole(CrowdRoles.Labeler))
            {
                return CrowdRoles.Labeler;
            }

            throw AssistantException.KhongCoVaiTro();
        }
    }
}
