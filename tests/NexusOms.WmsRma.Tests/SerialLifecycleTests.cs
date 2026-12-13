using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using NexusOms.WmsRma.Api.Data;
using NexusOms.WmsRma.Api.Domain;
namespace NexusOms.WmsRma.Tests;
public sealed class SerialLifecycleTests
{
 static HttpClient Client(EvidenceFactory f)=>f.CreateClient(new(){BaseAddress=new Uri("https://localhost")});
 static async Task<HttpResponseMessage> Post(HttpClient c,string path,object body){var token=(await c.GetFromJsonAsync<JsonElement>("/api/wms/auth/csrf")).GetProperty("requestToken").GetString();using var r=new HttpRequestMessage(HttpMethod.Post,path){Content=JsonContent.Create(body)};r.Headers.Add("X-CSRF-TOKEN",token);return await c.SendAsync(r);}
 static async Task<JsonElement> Save(HttpClient c,string path,object body){var r=await Post(c,path,body);Assert.True(r.IsSuccessStatusCode,await r.Content.ReadAsStringAsync());return r.StatusCode==HttpStatusCode.NoContent?default:await r.Content.ReadFromJsonAsync<JsonElement>();}
 static async Task Login(HttpClient c,string user)=>await Save(c,"/api/wms/auth/login",new{username=user,password="WmsDemo!2026"});
 static async Task<JsonElement> Work(HttpClient c,string kind,int qty,string reference,string location,string? serial=null)=>await Save(c,"/api/wms/work-orders",new{kind,quantity=qty,reference,location,serial,serialRequired=true,sku="SERIAL-API",partner="Test",owner="operator"});
 static async Task Count(HttpClient c,string path,int qty)=>await Save(c,path+"/receiving/counts",new{round=1,counted=qty,sealIntact=true,reason="Count source",requestId=Guid.NewGuid(),expectedVersion=0});
 static async Task Photo(HttpClient c,string path){using var upload=new MultipartFormDataContent();upload.Add(new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.7\nSerial inspection evidence")),"file","inspection.pdf");using var r=new HttpRequestMessage(HttpMethod.Post,path+"/evidence"){Content=upload};r.Headers.Add("X-CSRF-TOKEN",(await c.GetFromJsonAsync<JsonElement>("/api/wms/auth/csrf")).GetProperty("requestToken").GetString());(await c.SendAsync(r)).EnsureSuccessStatusCode();}
 [Fact]
 public async Task SerialChainReservesScansShipsReturnsAndTransfersWithoutDuplicateStock()
 {
  using var f=new EvidenceFactory();using var c=Client(f);using(var scope=f.Services.CreateScope()){var db=scope.ServiceProvider.GetRequiredService<WmsDbContext>();db.InventoryBalances.Add(new InventoryBalance{Sku="SERIAL-API",Product="Serialized product",Location="MASTER",OnHand=0});await db.SaveChangesAsync();}await Login(c,"supervisor");using(var put=new HttpRequestMessage(HttpMethod.Put,"/api/wms/policy"){Content=JsonContent.Create(new{safetyBuffer=0})}){put.Headers.Add("X-CSRF-TOKEN",(await c.GetFromJsonAsync<JsonElement>("/api/wms/auth/csrf")).GetProperty("requestToken").GetString());(await c.SendAsync(put)).EnsureSuccessStatusCode();}
  await Login(c,"operator");var receipt=await Work(c,"Receipt",2,"PO-SERIAL","SERIAL-A");var receive=$"/api/wms/work-orders/{receipt.GetProperty("id").GetGuid()}";await Count(c,receive,2);await Save(c,receive+"/scan",new{code="SERIAL-API"});
  await Login(c,"operator2");await Save(c,receive+"/transition",new{status="ReadyToPutAway",countedQuantity=2,rejectedQuantity=0,acceptedSerials=new[]{"SN-ONE","SN-TWO"}});await Save(c,receive+"/transition",new{status="PutAway"});
  var units=await c.GetFromJsonAsync<JsonElement>("/api/wms/serials?sku=SERIAL-API");Assert.Equal(2,units.GetArrayLength());Assert.All(units.EnumerateArray(),u=>Assert.Equal("InStock",u.GetProperty("state").GetString()));
  await Login(c,"operator");var delivery=await Work(c,"Delivery",2,"SO-SERIAL","SERIAL-A","SN-ONE\nSN-TWO");var ship=$"/api/wms/work-orders/{delivery.GetProperty("id").GetGuid()}";await Save(c,ship+"/transition",new{status="Picking"});
  Assert.Equal(HttpStatusCode.BadRequest,(await Post(c,ship+"/scan",new{code="SN-ONE",location="WRONG"})).StatusCode);
  var first=await Save(c,ship+"/scan",new{code="sn-one",location="SERIAL-A"});Assert.False(first.GetProperty("scanVerified").GetBoolean());
  first=await Save(c,ship+"/scan",new{code="SN-ONE",location="SERIAL-A"});Assert.Equal(1,first.GetProperty("serialScanCount").GetInt32());
  Assert.Equal(HttpStatusCode.BadRequest,(await Post(c,ship+"/transition",new{status="Packed"})).StatusCode);
  await Save(c,ship+"/scan",new{code="SN-TWO",location="SERIAL-A"});await Save(c,ship+"/transition",new{status="Packed"});await Save(c,ship+"/transition",new{status="HandedOver"});
  await Save(c,ship+"/transition",new{status="HandedOver"});units=await c.GetFromJsonAsync<JsonElement>("/api/wms/serials?sku=SERIAL-API");Assert.All(units.EnumerateArray(),u=>Assert.Equal("SO-SERIAL",u.GetProperty("lastDeliveryReference").GetString()));
  var returned=await Work(c,"Rma",1,"SO-SERIAL","RETURN-SERIAL","SN-ONE");var rma=$"/api/wms/work-orders/{returned.GetProperty("id").GetGuid()}";await Save(c,rma+"/transition",new{status="PhysicallyReceived"});
  await Photo(c,rma);await Login(c,"operator2");await Save(c,rma+"/transition",new{status="QcAccepted"});await Login(c,"supervisor");await Save(c,rma+"/transition",new{status="Restocked",disposition="Restock"});
  Assert.Equal(HttpStatusCode.BadRequest,(await Post(c,"/api/wms/inventory/transfers",new{sku="SERIAL-API",from="RETURN-SERIAL",to="SERIAL-B",quantity=1})).StatusCode);
  await Save(c,"/api/wms/inventory/transfers",new{sku=" SERIAL-API ",from=" RETURN-SERIAL ",to=" SERIAL-B ",quantity=1,serials=new[]{"SN-ONE"}});
  units=await c.GetFromJsonAsync<JsonElement>("/api/wms/serials?sku=SERIAL-API");var one=units.EnumerateArray().Single(x=>x.GetProperty("serialKey").GetString()=="SN-ONE");Assert.Equal("InStock",one.GetProperty("state").GetString());Assert.Equal("SERIAL-B",one.GetProperty("location").GetString());
  var trace=await c.GetFromJsonAsync<JsonElement>(rma+"/serial-history");Assert.Contains(trace.GetProperty("history").EnumerateArray(),x=>x.GetProperty("action").GetString()=="HandedOver");Assert.Contains(trace.GetProperty("history").EnumerateArray(),x=>x.GetProperty("action").GetString()=="Restocked");
  Assert.Equal(HttpStatusCode.Conflict,(await Post(c,"/api/wms/inventory/adjustments",new{sku="SERIAL-API",location="SERIAL-B",quantity=1,reason="Missing serial not allowed",evidenceFileName="serial.pdf",evidenceBase64=Convert.ToBase64String(Encoding.ASCII.GetBytes("%PDF-1.7 serial exception")),requestId=Guid.NewGuid()})).StatusCode);
  await Login(c,"operator");var duplicate=await Work(c,"Receipt",1,"PO-DUPLICATE","SERIAL-C");var duplicatePath=$"/api/wms/work-orders/{duplicate.GetProperty("id").GetGuid()}";await Count(c,duplicatePath,1);await Save(c,duplicatePath+"/scan",new{code="SERIAL-API"});await Login(c,"operator2");Assert.Equal(HttpStatusCode.BadRequest,(await Post(c,duplicatePath+"/transition",new{status="ReadyToPutAway",countedQuantity=1,rejectedQuantity=0,acceptedSerials=new[]{"SN-ONE"}})).StatusCode);
  await Login(c,"operator");var wrong=await Work(c,"Rma",1,"WRONG-ORDER","RETURN-WRONG","SN-TWO");var bad=$"/api/wms/work-orders/{wrong.GetProperty("id").GetGuid()}";await Save(c,bad+"/transition",new{status="PhysicallyReceived"});await Login(c,"operator2");Assert.Equal(HttpStatusCode.BadRequest,(await Post(c,bad+"/transition",new{status="QcAccepted"})).StatusCode);await Photo(c,bad);await Save(c,bad+"/transition",new{status="QcHold"});
  var badView=await c.GetFromJsonAsync<JsonElement>(bad+"/serial-history");Assert.Contains("không khớp",badView.GetProperty("issue").GetString());
  await Login(c,"supervisor");
  using var upload=new MultipartFormDataContent();upload.Add(new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.7\nWrong serial investigation")),"file","investigation.pdf");using var proof=new HttpRequestMessage(HttpMethod.Post,bad+"/evidence"){Content=upload};proof.Headers.Add("X-CSRF-TOKEN",(await c.GetFromJsonAsync<JsonElement>("/api/wms/auth/csrf")).GetProperty("requestToken").GetString());(await c.SendAsync(proof)).EnsureSuccessStatusCode();await Save(c,bad+"/transition",new{status="Disposed",disposition="Rtv"});
  await Login(c,"hanoi");Assert.Equal(0,(await c.GetFromJsonAsync<JsonElement>("/api/wms/serials?sku=SERIAL-API")).GetArrayLength());
 }
}
