using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using NexusOms.WmsRma.Api.Data;
using NexusOms.WmsRma.Api.Domain;
namespace NexusOms.WmsRma.Tests;
public sealed class QcCorrectionTests
{
    static HttpClient Client(EvidenceFactory f)=>f.CreateClient(new(){BaseAddress=new Uri("https://localhost")});
    static async Task<HttpResponseMessage> Post(HttpClient c,string path,object body){var token=(await c.GetFromJsonAsync<JsonElement>("/api/wms/auth/csrf")).GetProperty("requestToken").GetString();using var r=new HttpRequestMessage(HttpMethod.Post,path){Content=JsonContent.Create(body)};r.Headers.Add("X-CSRF-TOKEN",token);return await c.SendAsync(r);}
    static async Task Login(HttpClient c,string user)=>(await Post(c,"/api/wms/auth/login",new{username=user,password="WmsDemo!2026"})).EnsureSuccessStatusCode();
    static async Task<(Guid Id,Guid Proof)> Setup(EvidenceFactory f,HttpClient c,bool restock=true)
    {
        using(var scope=f.Services.CreateScope()){var db=scope.ServiceProvider.GetRequiredService<WmsDbContext>();db.SerialStocks.Add(new SerialStock{SerialKey="QC-SN",Sku="NXS-EAR-001",Location="CUSTOMER",State="Shipped",LastDeliveryReference="QC-ORDER"});await db.SaveChangesAsync();}
        await Login(c,"operator");var response=await Post(c,"/api/wms/work-orders",new{kind="Rma",partner="Customer",reference="QC-ORDER",owner="operator",location="QC-A",sku="NXS-EAR-001",quantity=1,serial="QC-SN"});response.EnsureSuccessStatusCode();var id=(await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();var path=$"/api/wms/work-orders/{id}";
        using var upload=new MultipartFormDataContent();upload.Add(new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.7\nIndependent QC correction evidence")),"file","qc-correction.pdf");using var r=new HttpRequestMessage(HttpMethod.Post,path+"/evidence"){Content=upload};r.Headers.Add("X-CSRF-TOKEN",(await c.GetFromJsonAsync<JsonElement>("/api/wms/auth/csrf")).GetProperty("requestToken").GetString());var file=await c.SendAsync(r);file.EnsureSuccessStatusCode();var proof=(await file.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await Post(c,path+"/transition",new{status="PhysicallyReceived"})).EnsureSuccessStatusCode();await Login(c,"operator2");(await Post(c,path+"/transition",new{status="QcAccepted"})).EnsureSuccessStatusCode();
        if(restock){await Login(c,"supervisor");(await Post(c,path+"/transition",new{status="Restocked",disposition="Restock"})).EnsureSuccessStatusCode();}return(id,proof);
    }
    static async Task<JsonElement> Propose(HttpClient c,Guid id,Guid proof,Guid? key=null)
    {
        var work=await c.GetFromJsonAsync<JsonElement>($"/api/wms/work-orders/{id}");var response=await Post(c,$"/api/wms/work-orders/{id}/qc-corrections",new{expectedUpdatedAt=work.GetProperty("updatedAt").GetDateTimeOffset(),newStatus="QcHold",evidenceId=proof,reason="Missed quality fault found in signed reinspection",requestId=key??Guid.NewGuid()});Assert.True(response.IsSuccessStatusCode,await response.Content.ReadAsStringAsync());return await response.Content.ReadFromJsonAsync<JsonElement>();
    }
    [Fact]
    public async Task ApprovedCorrectionRequarantinesRestockedSerialWithoutIncreasingPhysicalAndPreservesHistory()
    {
        using var f=new EvidenceFactory();using var c=Client(f);var(id,proof)=await Setup(f,c);await Login(c,"operator");var item=await Propose(c,id,proof);var path=$"/api/wms/work-orders/{id}";var correction=item.GetProperty("id").GetGuid();
        async Task<JsonElement> Bin()=>(await c.GetFromJsonAsync<JsonElement>("/api/wms/inventory")).EnumerateArray().Single(x=>x.GetProperty("location").GetString()=="QC-A");
        Assert.Equal(0,(await Bin()).GetProperty("quarantine").GetInt32());object Review()=>new{expectedVersion=1,approve=true,reason="Independent physical reinspection confirmed"};
        Assert.Equal(HttpStatusCode.Forbidden,(await Post(c,path+$"/qc-corrections/{correction}/review",Review())).StatusCode);await Login(c,"operator2");Assert.Equal(HttpStatusCode.Forbidden,(await Post(c,path+$"/qc-corrections/{correction}/review",Review())).StatusCode);
        await Login(c,"supervisor");(await Post(c,path+$"/qc-corrections/{correction}/review",Review())).EnsureSuccessStatusCode();(await Post(c,path+$"/qc-corrections/{correction}/review",Review())).EnsureSuccessStatusCode();var bin=await Bin();Assert.Equal(1,bin.GetProperty("onHand").GetInt32());Assert.Equal(1,bin.GetProperty("quarantine").GetInt32());
        var work=await c.GetFromJsonAsync<JsonElement>(path);Assert.Equal("QcHold",work.GetProperty("status").GetString());var units=await c.GetFromJsonAsync<JsonElement>("/api/wms/serials?sku=NXS-EAR-001");var unit=units.EnumerateArray().Single(x=>x.GetProperty("serialKey").GetString()=="QC-SN");Assert.Equal("Quarantined",unit.GetProperty("state").GetString());
        var ledger=(await c.GetFromJsonAsync<JsonElement>("/api/wms/stock-movements")).EnumerateArray();Assert.Equal(0,Assert.Single(ledger.Where(x=>x.GetProperty("reference").GetString()=="QC-CORRECTION:"+correction)).GetProperty("quantity").GetInt32());
        await Login(c,"operator2");(await Post(c,path+"/transition",new{status="Disposed",disposition="Rtv"})).EnsureSuccessStatusCode();Assert.Equal(0,(await Bin()).GetProperty("onHand").GetInt32());
        var history=(await c.GetFromJsonAsync<JsonElement>(path+"/history")).EnumerateArray();Assert.Contains(history,x=>x.GetProperty("action").GetString()=="QC correction reviewed");await Login(c,"hanoi");Assert.Equal(HttpStatusCode.NotFound,(await c.GetAsync(path+"/qc-corrections")).StatusCode);
    }
    [Fact]
    public async Task StaleOrMovedGoodsCannotBeRequarantinedAndIndependentSupervisorCanReject()
    {
        using var f=new EvidenceFactory();using var c=Client(f);var(id,proof)=await Setup(f,c);await Login(c,"operator");var item=await Propose(c,id,proof);var path=$"/api/wms/work-orders/{id}/qc-corrections/{item.GetProperty("id").GetGuid()}/review";
        await Login(c,"supervisor");(await Post(c,"/api/wms/inventory/transfers",new{sku="NXS-EAR-001",from="QC-A",to="QC-B",quantity=1,serials=new[]{"QC-SN"}})).EnsureSuccessStatusCode();
        await Login(c,"supervisor2");Assert.Equal(HttpStatusCode.Conflict,(await Post(c,path,new{expectedVersion=1,approve=true,reason="Goods moved"})).StatusCode);
        (await Post(c,path,new{expectedVersion=1,approve=false,reason="Reconcile physical location before proposing again"})).EnsureSuccessStatusCode();
        var work=await c.GetFromJsonAsync<JsonElement>($"/api/wms/work-orders/{id}");Assert.Equal("Restocked",work.GetProperty("status").GetString());
    }
}
