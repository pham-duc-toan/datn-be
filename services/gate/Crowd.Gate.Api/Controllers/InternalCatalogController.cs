using System;
using System.Threading.Tasks;
using Crowd.BuildingBlocks.Auth.Internal;
using Crowd.Gate.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Crowd.Gate.Api.Controllers
{
    /// <summary>GET /internal/catalog — tom tat bo nho cong link (khong co dap an vang). Khoa noi bo.</summary>
    [ApiController]
    [AllowAnonymous]
    [InternalApi]
    public sealed class InternalCatalogController : ControllerBase
    {
        private readonly GateCatalog _catalog;

        public InternalCatalogController(GateCatalog catalog)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            _catalog = catalog;
        }

        [HttpGet("internal/catalog")]
        public async Task<IActionResult> Catalog()
        {
            return Ok(await _catalog.TomTatAsync());
        }
    }
}
