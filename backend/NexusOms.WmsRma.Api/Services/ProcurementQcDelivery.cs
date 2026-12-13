using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Data;

namespace NexusOms.WmsRma.Api.Services;

public sealed class ProcurementQcDelivery(IServiceScopeFactory scopes, IHttpClientFactory clients,
    IConfiguration config, IHostEnvironment environment, ILogger<ProcurementQcDelivery> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.GetValue<bool>("ProcurementIntegration:Enabled")) return;
        var token = config["ProcurementIntegration:OutboundToken"];
        if (!Uri.TryCreate(config["ProcurementIntegration:H02Endpoint"], UriKind.Absolute, out var endpoint) ||
            (endpoint.Scheme != Uri.UriSchemeHttps && !(environment.IsDevelopment() && endpoint.IsLoopback && endpoint.Scheme == Uri.UriSchemeHttp)) ||
            !string.IsNullOrEmpty(endpoint.UserInfo) || string.IsNullOrWhiteSpace(token))
            throw new InvalidOperationException("Configure the H02 endpoint and outbound token.");

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                await DeliverAsync(scope.ServiceProvider.GetRequiredService<WmsDbContext>(), endpoint, token, stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(error, "Procurement QC delivery could not persist its result.");
            }
        }
    }

    private async Task DeliverAsync(WmsDbContext db, Uri endpoint, string token, CancellationToken ct)
    {
        db.IntegrationWarehouse=config["ProcurementIntegration:WarehouseId"]??throw new InvalidOperationException("Configure procurement warehouse.");
        var now = DateTimeOffset.UtcNow;
        var ready = db.ProcurementQcOutbox.Where(item => (item.Status == "Pending" || item.Status == "Retry") &&
            item.NextAttemptTicks <= now.UtcTicks && item.LeaseUntilTicks <= now.UtcTicks);
        var workId = await ready.OrderBy(item => item.NextAttemptTicks).ThenBy(item => item.WorkOrderId)
            .Select(item => (Guid?)item.WorkOrderId).FirstOrDefaultAsync(ct);
        if (workId is not Guid id) return;
        var lease = now.AddMinutes(1).UtcTicks;
        if (await ready.Where(item => item.WorkOrderId == id).ExecuteUpdateAsync(update => update
            .SetProperty(item => item.LeaseUntilTicks, lease)
            .SetProperty(item => item.Attempts, item => item.Attempts + 1), ct) == 0) return;

        var message = await db.ProcurementQcOutbox.AsNoTracking().SingleAsync(item => item.WorkOrderId == id, ct);
        var error = await SendAsync(message, endpoint, token, ct);
        var status = error is null ? "Acknowledged" : message.Attempts >= 16 ? "DeadLetter" : "Retry";
        var next = DateTimeOffset.UtcNow.AddSeconds(Math.Min(300, Math.Pow(2, message.Attempts))).UtcTicks;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (await db.ProcurementQcOutbox.Where(item => item.WorkOrderId == id && item.LeaseUntilTicks == lease)
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.Status, status)
                .SetProperty(item => item.LastError, error).SetProperty(item => item.NextAttemptTicks, next)
                .SetProperty(item => item.LeaseUntilTicks, 0L), ct) > 0)
        {
            await db.WorkOrders.Where(item => item.Id == id).ExecuteUpdateAsync(update =>
                update.SetProperty(item => item.ProcurementQcDelivery, status), ct);
        }
        await tx.CommitAsync(ct);
    }

    private async Task<string?> SendAsync(Domain.ProcurementQcOutbox message, Uri endpoint, string token, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(message.PayloadJson, Encoding.UTF8, "application/json")
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Add("Idempotency-Key", message.IdempotencyKey);
            using var response = await clients.CreateClient("procurement-h02").SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) return "HTTP_" + (int)response.StatusCode;
            using var ack = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var result = ack.RootElement;
            return result.GetProperty("messageId").GetString() == message.MessageId &&
                result.GetProperty("correlationId").GetString() == message.CorrelationId &&
                result.GetProperty("contractId").GetString() == "H02" && result.GetProperty("schemaVersion").GetInt32() == 2 &&
                result.GetProperty("outcome").GetString() == "ACCEPTED" &&
                !string.IsNullOrWhiteSpace(result.GetProperty("data").GetProperty("receiptRef").GetString()) ? null : "ACK_INVALID";
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            return error is HttpRequestException or OperationCanceledException ? "DELIVERY_UNKNOWN" : "ACK_INVALID";
        }
    }
}
