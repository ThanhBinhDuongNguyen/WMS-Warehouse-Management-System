using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using NexusOms.WmsRma.Api.Contracts;
using NexusOms.WmsRma.Api.Services;

namespace NexusOms.WmsRma.Api.Controllers;

[ApiController]
[Route("internal/contracts/H01")]
public sealed class PurchaseOrdersController(WmsService service, IConfiguration config) : ControllerBase
{
    [HttpPost("commands")]
    [RequestSizeLimit(256_000)]
    public async Task<IActionResult> Receive(PurchaseOrderEnvelope envelope, CancellationToken ct)
    {
        if (!config.GetValue<bool>("ProcurementIntegration:Enabled")) return NotFound();
        if (!HasCredential()) return Unauthorized();

        if (envelope.LegalEntityId != config["ProcurementIntegration:LegalEntityId"] ||
            envelope.Data.WarehouseId != config["ProcurementIntegration:WarehouseId"]) return StatusCode(403);

        HttpContext.Items["wms.integration.warehouse"]=config["ProcurementIntegration:WarehouseId"]!;
        var location = config["ProcurementIntegration:ReceivingLocation"];
        if (string.IsNullOrWhiteSpace(location)) return StatusCode(503);
        try
        {
            var id = await service.ImportPurchaseOrderAsync(envelope, location, ct);
            return Ok(new { messageId = envelope.MessageId, contractId = "H01", schemaVersion = 2,
                correlationId = envelope.CorrelationId, processedAt = DateTime.UtcNow.ToString("O"),
                outcome = "ACCEPTED", data = new { receivingPlanId = id.ToString() } });
        }
        catch (ArgumentException error) { return BadRequest(new { error = error.Message }); }
        catch (InvalidOperationException error) { return Conflict(new { error = error.Message }); }
    }

    [HttpPost("changes")]
    [RequestSizeLimit(256_000)]
    public async Task<IActionResult> Change(PurchaseOrderChangeRequest request, CancellationToken ct)
    {
        if (!config.GetValue<bool>("ProcurementIntegration:Enabled")) return NotFound();
        if (!HasCredential()) return Unauthorized();
        if (request.Change.LegalEntityId != config["ProcurementIntegration:LegalEntityId"] ||
            request.Change.WarehouseId != config["ProcurementIntegration:WarehouseId"]) return StatusCode(403);
        HttpContext.Items["wms.integration.warehouse"]=config["ProcurementIntegration:WarehouseId"]!;
        var location = config["ProcurementIntegration:ReceivingLocation"];
        if (string.IsNullOrWhiteSpace(location)) return StatusCode(503);
        try
        {
            var result = await service.ChangePurchaseOrderAsync(request, location, ct);
            return Ok(new { id = request.Change.Id, phase = request.Phase, outcome = result is null ? "ACCEPTED" : "REJECTED", reason = result });
        }
        catch (ArgumentException error) { return BadRequest(new { error = error.Message }); }
        catch (InvalidOperationException error) { return Conflict(new { error = error.Message }); }
    }

    private bool HasCredential()
    {
        var token = config["ProcurementIntegration:InboundToken"];
        var header = Request.Headers.Authorization.ToString();
        return !string.IsNullOrWhiteSpace(token) && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) &&
            CryptographicOperations.FixedTimeEquals(Hash(token), Hash(header[7..]));
    }

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}
