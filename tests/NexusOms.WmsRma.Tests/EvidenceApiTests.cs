using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NexusOms.WmsRma.Api.Data;
using NexusOms.WmsRma.Api.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace NexusOms.WmsRma.Tests;

public sealed class EvidenceApiTests
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj\n<<>>\nendobj\n%%EOF");
    private static HttpClient Client(EvidenceFactory factory) => factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = true });
    private static async Task<string> Csrf(HttpClient client) => (await client.GetFromJsonAsync<JsonElement>("/api/wms/auth/csrf")).GetProperty("requestToken").GetString()!;
    private static async Task<HttpResponseMessage> Post(HttpClient client, string path, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-CSRF-TOKEN", await Csrf(client));
        return await client.SendAsync(request);
    }
    private static async Task Login(HttpClient client, string user) => (await Post(client, "/api/wms/auth/login", new { username = user, password = "WmsDemo!2026" })).EnsureSuccessStatusCode();
    private static async Task<JsonElement> Create(HttpClient client)
    {
        var response = await Post(client, "/api/wms/work-orders", new { kind = "Rma", partner = "Test customer", reference = "SO-EVIDENCE", owner = "Assigned owner", location = "Return-QA", sku = "NXS-EAR-001", quantity = 1, serial = "SN-EVIDENCE", returnReason = "Damaged", note = "Test" });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }
    private static async Task<HttpResponseMessage> Upload(HttpClient client, Guid id, byte[] bytes, string name = "proof.pdf", bool csrf = true)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes); file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf"); content.Add(file, "file", name);
        content.Add(new StringContent("spoofed-admin"), "uploadedBy");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/wms/work-orders/{id}/evidence") { Content = content };
        if (csrf) request.Headers.Add("X-CSRF-TOKEN", await Csrf(client));
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task Evidence_persists_restarts_deduplicates_and_respects_warehouse_and_roles()
    {
        var path = Path.Combine(Path.GetTempPath(), $"wms-evidence-{Guid.NewGuid():N}.db");
        Guid workId, evidenceId;
        using (var factory = new EvidenceFactory(path))
        using (var client = Client(factory))
        {
            await Login(client, "operator"); var work = await Create(client); workId = work.GetProperty("id").GetGuid();
            Assert.Equal("SN-EVIDENCE", work.GetProperty("serial").GetString());
            var uploaded = await Upload(client, workId, Pdf); Assert.Equal(HttpStatusCode.Created, uploaded.StatusCode);
            var item = await uploaded.Content.ReadFromJsonAsync<JsonElement>(); evidenceId = item.GetProperty("id").GetGuid();
            Assert.Equal("operator", item.GetProperty("uploadedBy").GetString());
            Assert.Equal(Pdf.Length, item.GetProperty("size").GetInt32());
            Assert.Equal(HttpStatusCode.OK, (await Upload(client, workId, Pdf)).StatusCode);
            var items = await client.GetFromJsonAsync<JsonElement>($"/api/wms/work-orders/{workId}/evidence"); Assert.Equal(1, items.GetArrayLength());
            var history = await client.GetFromJsonAsync<JsonElement>($"/api/wms/work-orders/{workId}/history");
            Assert.Single(history.EnumerateArray().Where(x => x.GetProperty("action").GetString() == "Evidence uploaded"));
            Assert.All(history.EnumerateArray(), x => Assert.Equal("operator", x.GetProperty("actor").GetString()));
            await Login(client, "viewer"); Assert.Equal(HttpStatusCode.Forbidden, (await Upload(client, workId, Pdf)).StatusCode);
            using var download = await client.GetAsync($"/api/wms/work-orders/{workId}/evidence/{evidenceId}");
            Assert.Equal(HttpStatusCode.OK, download.StatusCode); Assert.Equal(Pdf, await download.Content.ReadAsByteArrayAsync());
            Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
            await Login(client, "hanoi");
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/wms/work-orders/{workId}/evidence")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/wms/work-orders/{workId}/evidence/{evidenceId}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/wms/work-orders/{workId}/history")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await Upload(client, workId, Pdf)).StatusCode);
        }
        using (var restarted = new EvidenceFactory(path))
        using (var client = Client(restarted))
        {
            await Login(client, "operator2");
            Assert.Equal(Pdf, await client.GetByteArrayAsync($"/api/wms/work-orders/{workId}/evidence/{evidenceId}"));
        }
    }

    [Fact]
    public async Task Evidence_rejects_fake_formats_oversized_files_and_missing_csrf()
    {
        using var factory = new EvidenceFactory(); using var client = Client(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/wms/work-orders/{Guid.NewGuid()}/evidence")).StatusCode);
        await Login(client, "operator"); var workId = (await Create(client)).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(client, workId, Encoding.UTF8.GetBytes("<script>alert(1)</script>"), "proof.png")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(client, workId, Pdf, "proof.svg")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(client, workId, [])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(client, workId, new byte[5 * 1024 * 1024 + 1])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(client, workId, Pdf, csrf: false)).StatusCode);
        Assert.Equal(0, (await client.GetFromJsonAsync<JsonElement>($"/api/wms/work-orders/{workId}/evidence")).GetArrayLength());
    }

    [Fact]
    public async Task Rma_history_records_real_maker_checker_and_finalizer_and_rejected_actions_do_not_advance()
    {
        using var factory = new EvidenceFactory(); using var client = Client(factory);
        using(var scope=factory.Services.CreateScope()){var db=scope.ServiceProvider.GetRequiredService<WmsDbContext>();db.SerialStocks.Add(new SerialStock{SerialKey="SN-EVIDENCE",Sku="NXS-EAR-001",Location="CUSTOMER",State="Shipped",LastDeliveryReference="SO-EVIDENCE"});await db.SaveChangesAsync();}
        await Login(client, "operator"); var id = (await Create(client)).GetProperty("id").GetGuid(); var endpoint = $"/api/wms/work-orders/{id}/transition";
        (await Upload(client,id,Pdf)).EnsureSuccessStatusCode();
        (await Post(client, endpoint, new { status = "PhysicallyReceived" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, endpoint, new { status = "QcAccepted" })).StatusCode);
        Assert.Equal("PhysicallyReceived", (await client.GetFromJsonAsync<JsonElement>($"/api/wms/work-orders/{id}")).GetProperty("status").GetString());
        await Login(client, "operator2"); (await Post(client, endpoint, new { status = "QcAccepted" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(client, endpoint, new { status = "Restocked", disposition = "Restock" })).StatusCode);
        await Login(client, "supervisor"); (await Post(client, endpoint, new { status = "Restocked", disposition = "Restock" })).EnsureSuccessStatusCode();
        (await Post(client, endpoint, new { status = "Restocked", disposition = "Restock" })).EnsureSuccessStatusCode();
        var history = (await client.GetFromJsonAsync<JsonElement>($"/api/wms/work-orders/{id}/history")).EnumerateArray().ToArray();
        Assert.Equal(5, history.Length);
        Assert.Contains(history, x => x.GetProperty("actor").GetString() == "operator2");
        Assert.Single(history.Where(x => x.GetProperty("actor").GetString() == "supervisor"));
    }
}

internal sealed class EvidenceFactory(string? database = null, Dictionary<string,string?>? settings=null) : WebApplicationFactory<Program>
{
    private readonly string path = database ?? Path.Combine(Path.GetTempPath(), $"wms-evidence-{Guid.NewGuid():N}.db");
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?> {
            ["ConnectionStrings:WmsDb"] = $"Data Source={path};Pooling=False",
            ["WmsSecurity:DataProtectionPath"] = Path.Combine(Path.GetTempPath(), "wms-evidence-keys", Guid.NewGuid().ToString("N")),
            ["Logging:LogLevel:Default"] = "Error"
        }));
        if(settings is not null)builder.ConfigureAppConfiguration((_,configuration)=>configuration.AddInMemoryCollection(settings));
    }
}
