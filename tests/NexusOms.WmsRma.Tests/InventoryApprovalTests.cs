using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
namespace NexusOms.WmsRma.Tests;
public sealed class InventoryApprovalTests
{
    static HttpClient Client(EvidenceFactory f)=>f.CreateClient(new(){BaseAddress=new Uri("https://localhost")});
    static async Task<HttpResponseMessage> Post(HttpClient c,string path,object body,bool attachProof=true)
    {
        if(attachProof&&path is "/api/wms/inventory/adjustments" or "/api/wms/inventory/counts" or "/api/wms/inventory/changes/corrections")
        {
            var payload=JsonSerializer.SerializeToNode(body)!.AsObject();payload["evidenceFileName"]="count-source.pdf";payload["evidenceBase64"]=Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes("%PDF-1.7\nSigned test count evidence"));body=payload;
        }
        var token=(await c.GetFromJsonAsync<JsonElement>("/api/wms/auth/csrf")).GetProperty("requestToken").GetString();
        using var request=new HttpRequestMessage(HttpMethod.Post,path){Content=JsonContent.Create(body)};request.Headers.Add("X-CSRF-TOKEN",token);return await c.SendAsync(request);
    }
    static async Task Login(HttpClient c,string user)=>(await Post(c,"/api/wms/auth/login",new{username=user,password="WmsDemo!2026"})).EnsureSuccessStatusCode();
    static async Task<int> Stock(HttpClient c)=>(await c.GetFromJsonAsync<JsonElement>("/api/wms/inventory")).EnumerateArray().Single(x=>x.GetProperty("sku").GetString()=="NXS-EAR-001"&&x.GetProperty("location").GetString()=="A-01-02").GetProperty("onHand").GetInt32();
    [Fact]
    public async Task ProposalDoesNotWriteStockAndIndependentApprovalIsExactlyOnceAndScoped()
    {
        using var factory=new EvidenceFactory();using var c=Client(factory);await Login(c,"operator");var before=await Stock(c);var key=Guid.NewGuid();
        object Proposal(int amount)=>new{sku="NXS-EAR-001",location="A-01-02",quantity=amount,reason="Signed adjustment evidence",requestId=key};
        var response=await Post(c,"/api/wms/inventory/adjustments",Proposal(5));Assert.Equal(HttpStatusCode.Accepted,response.StatusCode);var item=await response.Content.ReadFromJsonAsync<JsonElement>();var id=item.GetProperty("id").GetGuid();
        Assert.Equal(before,await Stock(c));Assert.Equal("operator",item.GetProperty("proposedBy").GetString());
        var replay=await(await Post(c,"/api/wms/inventory/adjustments",Proposal(5))).Content.ReadFromJsonAsync<JsonElement>();Assert.Equal(id,replay.GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.Conflict,(await Post(c,"/api/wms/inventory/adjustments",Proposal(6))).StatusCode);
        object Review(int version=1)=>new{expectedVersion=version,approve=true,reason="Independent signed check"};
        Assert.Equal(HttpStatusCode.Forbidden,(await Post(c,$"/api/wms/inventory/changes/{id}/review",Review())).StatusCode);
        await Login(c,"hanoi");Assert.Empty((await c.GetFromJsonAsync<JsonElement>("/api/wms/inventory/changes")).EnumerateArray());
        await Login(c,"supervisor");var approved=await Post(c,$"/api/wms/inventory/changes/{id}/review",Review());Assert.Equal(HttpStatusCode.OK,approved.StatusCode);Assert.Equal(before+5,await Stock(c));
        Assert.Equal(HttpStatusCode.OK,(await Post(c,$"/api/wms/inventory/changes/{id}/review",Review())).StatusCode);Assert.Equal(before+5,await Stock(c));
        var ledger=(await c.GetFromJsonAsync<JsonElement>("/api/wms/stock-movements")).EnumerateArray();Assert.Single(ledger.Where(x=>x.GetProperty("reference").GetString()=="APPROVAL:"+id));
        var own=await(await Post(c,"/api/wms/inventory/counts",new{sku="NXS-EAR-001",location="A-01-02",counted=before+6,reason="Count sheet",requestId=Guid.NewGuid()})).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(HttpStatusCode.Conflict,(await Post(c,$"/api/wms/inventory/changes/{own.GetProperty("id").GetGuid()}/review",Review())).StatusCode);
        await Login(c,"viewer");Assert.Equal(HttpStatusCode.Forbidden,(await Post(c,"/api/wms/inventory/adjustments",Proposal(5))).StatusCode);
    }
    [Fact]
    public async Task ChangedStockRejectsApprovalWithoutMovementAndCanBeRejectedWithVersion()
    {
        using var factory=new EvidenceFactory();using var c=Client(factory);await Login(c,"operator");var before=await Stock(c);
        var item=await(await Post(c,"/api/wms/inventory/counts",new{sku="NXS-EAR-001",location="A-01-02",counted=before+2,reason="Count sheet",requestId=Guid.NewGuid()})).Content.ReadFromJsonAsync<JsonElement>();var id=item.GetProperty("id").GetGuid();
        await Login(c,"supervisor");(await Post(c,"/api/wms/inventory/transfers",new{sku="NXS-EAR-001",from="A-01-02",to="TEST-TARGET",quantity=1})).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict,(await Post(c,$"/api/wms/inventory/changes/{id}/review",new{expectedVersion=1,approve=true,reason="Check"})).StatusCode);Assert.Equal(before-1,await Stock(c));
        Assert.Equal(HttpStatusCode.Conflict,(await Post(c,$"/api/wms/inventory/changes/{id}/review",new{expectedVersion=99,approve=false,reason="Stale"})).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await Post(c,$"/api/wms/inventory/changes/{id}/review",new{expectedVersion=1,approve=false,reason="Stock changed; repeat count"})).StatusCode);
        Assert.Equal(before-1,await Stock(c));
        Assert.Equal(HttpStatusCode.Conflict,(await Post(c,"/api/wms/inventory/counts",new{sku="NXS-EAR-001",location="A-01-02",counted=0,reason="Below reserved and quarantine",requestId=Guid.NewGuid()})).StatusCode);
    }
    [Fact]
    public async Task CompensationPreservesOriginalRequiresIndependentApprovalAndCannotBeRepeated()
    {
        using var factory=new EvidenceFactory();using var c=Client(factory);await Login(c,"operator");var before=await Stock(c);
        var proposed=await Post(c,"/api/wms/inventory/adjustments",new{sku="NXS-EAR-001",location="A-01-02",quantity=5,reason="Original signed adjustment",requestId=Guid.NewGuid()});proposed.EnsureSuccessStatusCode();
        var id=(await proposed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();await Login(c,"supervisor");
        var approved=await Post(c,$"/api/wms/inventory/changes/{id}/review",new{expectedVersion=1,approve=true,reason="Verified original"});approved.EnsureSuccessStatusCode();
        var original=(await approved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("movementId").GetGuid();Assert.Equal(before+5,await Stock(c));
        await Login(c,"operator");var key=Guid.NewGuid();object Correction(Guid requestId)=>new{movementId=original,requestId,reason="Original worksheet duplicated; reverse exactly"};
        var correction=await Post(c,"/api/wms/inventory/changes/corrections",Correction(key));Assert.Equal(HttpStatusCode.Accepted,correction.StatusCode);var item=await correction.Content.ReadFromJsonAsync<JsonElement>();var correctionId=item.GetProperty("id").GetGuid();
        Assert.Equal(-5,item.GetProperty("amount").GetInt32());Assert.Equal(original,item.GetProperty("correctionOfMovementId").GetGuid());Assert.Equal(before+5,await Stock(c));
        Assert.Equal(HttpStatusCode.Accepted,(await Post(c,"/api/wms/inventory/changes/corrections",Correction(key))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await Post(c,"/api/wms/inventory/changes/corrections",Correction(Guid.NewGuid()))).StatusCode);
        await Login(c,"hanoi");Assert.Equal(HttpStatusCode.Conflict,(await Post(c,"/api/wms/inventory/changes/corrections",Correction(Guid.NewGuid()))).StatusCode);
        await Login(c,"supervisor");object Review()=>new{expectedVersion=1,approve=true,reason="Checked original and compensation"};
        (await Post(c,$"/api/wms/inventory/changes/{correctionId}/review",Review())).EnsureSuccessStatusCode();
        (await Post(c,$"/api/wms/inventory/changes/{correctionId}/review",Review())).EnsureSuccessStatusCode();Assert.Equal(before,await Stock(c));
        var ledger=(await c.GetFromJsonAsync<JsonElement>("/api/wms/stock-movements")).EnumerateArray();Assert.Equal(5,ledger.Single(x=>x.GetProperty("id").GetGuid()==original).GetProperty("quantity").GetInt32());Assert.Single(ledger.Where(x=>x.GetProperty("reference").GetString()=="APPROVAL:"+correctionId));
        await Login(c,"viewer");Assert.Equal(HttpStatusCode.Forbidden,(await Post(c,"/api/wms/inventory/changes/corrections",Correction(Guid.NewGuid()))).StatusCode);
    }

    [Fact]
    public async Task ReviewerCannotApproveBeyondAssignedQuantityLimitButCanReject()
    {
        using var factory=new EvidenceFactory();using var c=Client(factory);await Login(c,"operator");var before=await Stock(c);
        var proposed=await Post(c,"/api/wms/inventory/adjustments",new{sku="NXS-EAR-001",location="A-01-02",quantity=1001,reason="DEMO large count worksheet",requestId=Guid.NewGuid()});proposed.EnsureSuccessStatusCode();
        var id=(await proposed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();await Login(c,"supervisor");
        var session=await c.GetFromJsonAsync<JsonElement>("/api/wms/auth/me");Assert.Equal(1000,session.GetProperty("adjustmentLimit").GetInt32());
        Assert.Equal(HttpStatusCode.Conflict,(await Post(c,$"/api/wms/inventory/changes/{id}/review",new{expectedVersion=1,approve=true,reason="Beyond authority"})).StatusCode);Assert.Equal(before,await Stock(c));
        (await Post(c,$"/api/wms/inventory/changes/{id}/review",new{expectedVersion=1,approve=false,reason="Escalate to assigned authority"})).EnsureSuccessStatusCode();Assert.Equal(before,await Stock(c));
    }

    [Fact]
    public async Task EvidenceIsRequiredValidatedImmutableDownloadableAndScoped()
    {
        using var factory=new EvidenceFactory();using var c=Client(factory);await Login(c,"operator");
        var key=Guid.NewGuid();object Proposal(string? proof=null)=>new{sku="NXS-EAR-001",location="A-01-02",quantity=1,reason="Signed stock sheet",requestId=key,evidenceFileName=proof is null?null:"sheet.pdf",evidenceBase64=proof};
        Assert.Equal(HttpStatusCode.Conflict,(await Post(c,"/api/wms/inventory/adjustments",Proposal(),false)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await Post(c,"/api/wms/inventory/adjustments",Proposal(Convert.ToBase64String("invalid PDF"u8.ToArray())),false)).StatusCode);
        var bytes="%PDF-1.7\nSigned stock worksheet"u8.ToArray();var saved=await Post(c,"/api/wms/inventory/adjustments",Proposal(Convert.ToBase64String(bytes)),false);saved.EnsureSuccessStatusCode();var item=await saved.Content.ReadFromJsonAsync<JsonElement>();var id=item.GetProperty("id").GetGuid();Assert.False(item.TryGetProperty("evidenceContent",out _));Assert.NotEmpty(item.GetProperty("evidenceSha256").GetString()!);
        var file=await c.GetAsync($"/api/wms/inventory/changes/{id}/evidence");Assert.Equal(bytes,await file.Content.ReadAsByteArrayAsync());Assert.Equal("attachment",file.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal(HttpStatusCode.Conflict,(await Post(c,"/api/wms/inventory/adjustments",Proposal(Convert.ToBase64String("%PDF-1.7 different"u8.ToArray())),false)).StatusCode);
        var list=await c.GetFromJsonAsync<JsonElement>("/api/wms/inventory/changes");var listed=list.EnumerateArray().Single(x=>x.GetProperty("id").GetGuid()==id);Assert.False(listed.TryGetProperty("evidenceContent",out _));Assert.Equal(bytes.Length,listed.GetProperty("evidenceSize").GetInt32());
        await Login(c,"hanoi");Assert.Equal(HttpStatusCode.NotFound,(await c.GetAsync($"/api/wms/inventory/changes/{id}/evidence")).StatusCode);
    }

}
