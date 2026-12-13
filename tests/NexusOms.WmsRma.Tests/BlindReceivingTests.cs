using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
namespace NexusOms.WmsRma.Tests;
public sealed class BlindReceivingTests
{
    static HttpClient Client(EvidenceFactory f)=>f.CreateClient(new(){BaseAddress=new Uri("https://localhost")});
    static async Task<HttpResponseMessage> Post(HttpClient c,string path,object body){var token=(await c.GetFromJsonAsync<JsonElement>("/api/wms/auth/csrf")).GetProperty("requestToken").GetString();using var r=new HttpRequestMessage(HttpMethod.Post,path){Content=JsonContent.Create(body)};r.Headers.Add("X-CSRF-TOKEN",token);return await c.SendAsync(r);}
    static async Task Login(HttpClient c,string user)=>(await Post(c,"/api/wms/auth/login",new{username=user,password="WmsDemo!2026"})).EnsureSuccessStatusCode();
    static async Task<JsonElement> Receipt(HttpClient c){var r=await Post(c,"/api/wms/work-orders",new{kind="Receipt",partner="Test supplier",reference="BLIND-PO",owner="operator",location="BLIND-DOCK",sku="NXS-EAR-001",quantity=10,note="10 expected, hidden until locked"});r.EnsureSuccessStatusCode();return await r.Content.ReadFromJsonAsync<JsonElement>();}
    static object Count(int round,int number,int version,Guid key,bool seal=true,Guid? proof=null)=>new{round,counted=number,sealIntact=seal,reason="Signed count source",evidenceId=proof,requestId=key,expectedVersion=version};
    [Fact]
    public async Task FirstCountIsBlindImmutableRetrySafeAndVarianceNeedsIndependentRecountBeforeQc()
    {
        using var f=new EvidenceFactory();using var c=Client(f);await Login(c,"operator");var created=await Receipt(c);var id=created.GetProperty("id").GetGuid();var path=$"/api/wms/work-orders/{id}";
        Assert.Equal(JsonValueKind.Null,created.GetProperty("quantity").ValueKind);Assert.Equal(JsonValueKind.Null,created.GetProperty("note").ValueKind);
        var before=await c.GetFromJsonAsync<JsonElement>(path+"/receiving");Assert.Equal(JsonValueKind.Null,before.GetProperty("expectedQuantity").ValueKind);
        var list=(await c.GetFromJsonAsync<JsonElement>("/api/wms/work-orders")).EnumerateArray().Single(x=>x.GetProperty("id").GetGuid()==id);Assert.Equal(JsonValueKind.Null,list.GetProperty("quantity").ValueKind);
        var key=Guid.NewGuid();var first=await Post(c,path+"/receiving/counts",Count(1,9,0,key));Assert.Equal(HttpStatusCode.OK,first.StatusCode);var locked=await first.Content.ReadFromJsonAsync<JsonElement>();Assert.Equal(10,locked.GetProperty("expectedQuantity").GetInt32());Assert.True(locked.GetProperty("recountRequired").GetBoolean());
        Assert.Equal(HttpStatusCode.OK,(await Post(c,path+"/receiving/counts",Count(1,9,0,key))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await Post(c,path+"/receiving/counts",Count(1,8,0,key))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await Post(c,path+"/receiving/counts",Count(2,9,1,Guid.NewGuid()))).StatusCode);
        await Login(c,"supervisor");(await Post(c,path+"/scan",new{code="NXS-EAR-001"})).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest,(await Post(c,path+"/transition",new{status="ReadyToPutAway",countedQuantity=9,rejectedQuantity=0})).StatusCode);
        await Login(c,"operator2");(await Post(c,path+"/receiving/counts",Count(2,9,1,Guid.NewGuid()))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest,(await Post(c,path+"/transition",new{status="ReadyToPutAway",countedQuantity=9,rejectedQuantity=0})).StatusCode);
        await Login(c,"supervisor");(await Post(c,path+"/transition",new{status="ReadyToPutAway",countedQuantity=9,rejectedQuantity=0})).EnsureSuccessStatusCode();
        var inventory=await c.GetFromJsonAsync<JsonElement>("/api/wms/inventory");var bin=inventory.EnumerateArray().Single(x=>x.GetProperty("location").GetString()=="BLIND-DOCK");Assert.Equal(9,bin.GetProperty("onHand").GetInt32());Assert.Equal(9,bin.GetProperty("quarantine").GetInt32());Assert.Equal(0,bin.GetProperty("atp").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest,(await Post(c,path+"/transition",new{status="Cancelled",reason="Cannot erase physical receipt"})).StatusCode);
        (await Post(c,path+"/transition",new{status="PutAway"})).EnsureSuccessStatusCode();(await Post(c,path+"/transition",new{status="PutAway"})).EnsureSuccessStatusCode();
        inventory=await c.GetFromJsonAsync<JsonElement>("/api/wms/inventory");Assert.Equal(9,inventory.EnumerateArray().Single(x=>x.GetProperty("location").GetString()=="BLIND-DOCK").GetProperty("onHand").GetInt32());
        Assert.Equal(HttpStatusCode.Conflict,(await Post(c,path+"/receiving/counts",Count(2,10,2,Guid.NewGuid()))).StatusCode);
        await Login(c,"hanoi");Assert.Equal(HttpStatusCode.NotFound,(await c.GetAsync(path+"/receiving")).StatusCode);
    }
    [Fact]
    public async Task BrokenSealNeedsUploadedProofAndIndependentHoldDecisionBeforeQc()
    {
        using var f=new EvidenceFactory();using var c=Client(f);await Login(c,"operator");var created=await Receipt(c);var id=created.GetProperty("id").GetGuid();var path=$"/api/wms/work-orders/{id}";
        Assert.Equal(HttpStatusCode.Conflict,(await Post(c,path+"/receiving/counts",Count(1,10,0,Guid.NewGuid(),false))).StatusCode);
        using var upload=new MultipartFormDataContent();upload.Add(new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.7\nProof of damaged seal")),"file","seal.pdf");using var req=new HttpRequestMessage(HttpMethod.Post,path+"/evidence"){Content=upload};req.Headers.Add("X-CSRF-TOKEN",(await c.GetFromJsonAsync<JsonElement>("/api/wms/auth/csrf")).GetProperty("requestToken").GetString());var proof=await c.SendAsync(req);proof.EnsureSuccessStatusCode();var proofId=(await proof.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await Post(c,path+"/receiving/counts",Count(1,10,0,Guid.NewGuid(),false,proofId))).EnsureSuccessStatusCode();
        await Login(c,"operator2");(await Post(c,path+"/scan",new{code="NXS-EAR-001"})).EnsureSuccessStatusCode();Assert.Equal(HttpStatusCode.BadRequest,(await Post(c,path+"/transition",new{status="ReadyToPutAway",countedQuantity=10,rejectedQuantity=0})).StatusCode);
        await Login(c,"supervisor");(await Post(c,path+"/receiving/resolve-hold",new{expectedVersion=1,evidenceId=proofId,reason="Independent inspection: outer seal damaged; items intact"})).EnsureSuccessStatusCode();
        var state=await c.GetFromJsonAsync<JsonElement>(path+"/receiving");Assert.False(state.GetProperty("physicalHold").GetBoolean());Assert.Equal("supervisor",state.GetProperty("holdResolvedBy").GetString());
        await Login(c,"operator2");var recount=Count(2,10,2,Guid.NewGuid(),false,proofId);
        (await Post(c,path+"/receiving/counts",recount)).EnsureSuccessStatusCode();
        await Login(c,"supervisor");state=await c.GetFromJsonAsync<JsonElement>(path+"/receiving");
        Assert.True(state.GetProperty("physicalHold").GetBoolean());Assert.Equal(JsonValueKind.Null,state.GetProperty("holdResolvedBy").ValueKind);
        Assert.Equal(HttpStatusCode.BadRequest,(await Post(c,path+"/transition",new{status="ReadyToPutAway",countedQuantity=10,rejectedQuantity=0})).StatusCode);
        (await Post(c,path+"/receiving/resolve-hold",new{expectedVersion=3,evidenceId=proofId,reason="Re-inspected after second count"})).EnsureSuccessStatusCode();
        await Login(c,"operator2");(await Post(c,path+"/receiving/counts",recount)).EnsureSuccessStatusCode();
        state=await c.GetFromJsonAsync<JsonElement>(path+"/receiving");Assert.False(state.GetProperty("physicalHold").GetBoolean());
        await Login(c,"supervisor");(await Post(c,path+"/transition",new{status="ReadyToPutAway",countedQuantity=10,rejectedQuantity=0})).EnsureSuccessStatusCode();
        await Login(c,"viewer");Assert.Equal(HttpStatusCode.Forbidden,(await Post(c,path+"/receiving/counts",Count(2,10,2,Guid.NewGuid()))).StatusCode);
    }
    [Fact]
    public async Task RecountAdjustsPhysicalQuarantineAndPutAwayReleasesOnlyQcAcceptedWithoutAddingAgain()
    {
        using var f=new EvidenceFactory();using var c=Client(f);await Login(c,"operator");var created=await Receipt(c);var path=$"/api/wms/work-orders/{created.GetProperty("id").GetGuid()}";
        async Task<JsonElement> Bin()=>(await c.GetFromJsonAsync<JsonElement>("/api/wms/inventory")).EnumerateArray().Single(x=>x.GetProperty("location").GetString()=="BLIND-DOCK");
        (await Post(c,path+"/receiving/counts",Count(1,8,0,Guid.NewGuid()))).EnsureSuccessStatusCode();var bin=await Bin();Assert.Equal(8,bin.GetProperty("onHand").GetInt32());Assert.Equal(8,bin.GetProperty("quarantine").GetInt32());Assert.Equal(0,bin.GetProperty("atp").GetInt32());
        await Login(c,"operator2");var recount=Count(2,9,1,Guid.NewGuid());(await Post(c,path+"/receiving/counts",recount)).EnsureSuccessStatusCode();(await Post(c,path+"/receiving/counts",recount)).EnsureSuccessStatusCode();bin=await Bin();Assert.Equal(9,bin.GetProperty("onHand").GetInt32());Assert.Equal(9,bin.GetProperty("quarantine").GetInt32());
        await Login(c,"supervisor");(await Post(c,path+"/scan",new{code="NXS-EAR-001"})).EnsureSuccessStatusCode();(await Post(c,path+"/transition",new{status="ReadyToPutAway",countedQuantity=9,rejectedQuantity=2})).EnsureSuccessStatusCode();Assert.Equal(9,(await Bin()).GetProperty("quarantine").GetInt32());
        (await Post(c,path+"/transition",new{status="PutAway"})).EnsureSuccessStatusCode();(await Post(c,path+"/transition",new{status="PutAway"})).EnsureSuccessStatusCode();bin=await Bin();Assert.Equal(9,bin.GetProperty("onHand").GetInt32());Assert.Equal(2,bin.GetProperty("quarantine").GetInt32());
        var ledger=(await c.GetFromJsonAsync<JsonElement>("/api/wms/stock-movements")).EnumerateArray().Where(x=>x.GetProperty("location").GetString()=="BLIND-DOCK").ToArray();Assert.Equal(9,ledger.Sum(x=>x.GetProperty("quantity").GetInt32()));Assert.Equal(3,ledger.Length);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(10)]
    public async Task RejectedReceiptDispositionRequiresEvidenceIndependentActorAndPostsOnlyOnce(int rejected)
    {
        using var f=new EvidenceFactory();using var c=Client(f);await Login(c,"operator");var created=await Receipt(c);var code=created.GetProperty("code").GetString();var path=$"/api/wms/work-orders/{created.GetProperty("id").GetGuid()}";
        (await Post(c,path+"/receiving/counts",Count(1,10,0,Guid.NewGuid()))).EnsureSuccessStatusCode();await Login(c,"supervisor");(await Post(c,path+"/scan",new{code="NXS-EAR-001"})).EnsureSuccessStatusCode();
        (await Post(c,path+"/transition",new{status="ReadyToPutAway",countedQuantity=10,rejectedQuantity=rejected})).EnsureSuccessStatusCode();
        if(rejected<10)(await Post(c,path+"/transition",new{status="PutAway"})).EnsureSuccessStatusCode();
        object Dispose(Guid proof,int version=2)=>new{expectedVersion=version,disposition="Rtv",evidenceId=proof,reason="Signed rejected goods handover to supplier; no financial posting"};
        Assert.Equal(HttpStatusCode.Conflict,(await Post(c,path+"/receiving/rejected-disposition",Dispose(Guid.NewGuid()))).StatusCode);
        await Login(c,"operator");Assert.Equal(HttpStatusCode.Conflict,(await Post(c,path+"/receiving/rejected-disposition",Dispose(Guid.NewGuid()))).StatusCode);
        await Login(c,"operator2");Assert.Equal(HttpStatusCode.Conflict,(await Post(c,path+"/receiving/rejected-disposition",Dispose(Guid.NewGuid()))).StatusCode);
        using var upload=new MultipartFormDataContent();upload.Add(new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.7\nRejected goods handover")),"file","handover.pdf");using var request=new HttpRequestMessage(HttpMethod.Post,path+"/evidence"){Content=upload};request.Headers.Add("X-CSRF-TOKEN",(await c.GetFromJsonAsync<JsonElement>("/api/wms/auth/csrf")).GetProperty("requestToken").GetString());var file=await c.SendAsync(request);file.EnsureSuccessStatusCode();var proof=(await file.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict,(await Post(c,path+"/receiving/rejected-disposition",Dispose(proof,99))).StatusCode);
        await Login(c,"viewer");Assert.Equal(HttpStatusCode.Forbidden,(await Post(c,path+"/receiving/rejected-disposition",Dispose(proof))).StatusCode);await Login(c,"hanoi");Assert.Equal(HttpStatusCode.Conflict,(await Post(c,path+"/receiving/rejected-disposition",Dispose(proof))).StatusCode);
        await Login(c,"operator2");(await Post(c,path+"/receiving/rejected-disposition",Dispose(proof))).EnsureSuccessStatusCode();(await Post(c,path+"/receiving/rejected-disposition",Dispose(proof))).EnsureSuccessStatusCode();
        var state=await c.GetFromJsonAsync<JsonElement>(path+"/receiving");Assert.False(state.GetProperty("canDisposeRejected").GetBoolean());Assert.Equal("operator2",state.GetProperty("rejectedDisposedBy").GetString());Assert.Equal(rejected,state.GetProperty("rejectedQuantity").GetInt32());
        var bin=(await c.GetFromJsonAsync<JsonElement>("/api/wms/inventory")).EnumerateArray().Single(x=>x.GetProperty("location").GetString()=="BLIND-DOCK");Assert.Equal(10-rejected,bin.GetProperty("onHand").GetInt32());Assert.Equal(0,bin.GetProperty("quarantine").GetInt32());
        var ledger=(await c.GetFromJsonAsync<JsonElement>("/api/wms/stock-movements")).EnumerateArray();Assert.Equal(-rejected,Assert.Single(ledger.Where(x=>x.GetProperty("reference").GetString()==code+":REJECTED")).GetProperty("quantity").GetInt32());
    }

}
