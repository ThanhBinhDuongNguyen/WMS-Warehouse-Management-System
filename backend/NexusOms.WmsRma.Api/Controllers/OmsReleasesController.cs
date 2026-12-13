using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using NexusOms.WmsRma.Api.Contracts;
using NexusOms.WmsRma.Api.Services;

namespace NexusOms.WmsRma.Api.Controllers;

[ApiController]
[Route("api/wms/integrations/oms/releases")]
public sealed class OmsReleasesController(WmsService service, IConfiguration configuration) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<OmsReleaseResult>> Import(OmsReleaseCommand command)
    {
        if (!Authenticate()) return Unauthorized();
        if (!string.Equals(command.WarehouseId, configuration["OmsIntegration:WarehouseId"], StringComparison.Ordinal))
            return StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            return Ok(await service.ImportOmsReleaseAsync(command));
        }
        catch (ArgumentException error)
        {
            return BadRequest(new { error = error.Message });
        }
        catch (InvalidOperationException error)
        {
            return Conflict(new { error = error.Message });
        }
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<OmsReleaseResult>> Get(Guid id)
    {
        if (!Authenticate()) return Unauthorized();
        return await service.GetOmsReleaseAsync(id) is { } release ? Ok(release) : NotFound();
    }

    private bool Authenticate()
    {
        var token = configuration["OmsIntegration:Token"];
        var header = Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(configuration["OmsIntegration:WarehouseId"]) ||
            !header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return false;
        var actual = SHA256.HashData(Encoding.UTF8.GetBytes(header[7..]));
        var expected = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        if (!CryptographicOperations.FixedTimeEquals(actual, expected)) return false;
        HttpContext.Items["wms.integration.warehouse"]=configuration["OmsIntegration:WarehouseId"]!;
        HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "oms-integration")], "OmsIntegration"));
        return true;
    }
}
