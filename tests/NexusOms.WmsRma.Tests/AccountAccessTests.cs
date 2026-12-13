using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
namespace NexusOms.WmsRma.Tests;
public sealed class AccountAccessTests
{
 static async Task<string> Csrf(HttpClient c)=>(await c.GetFromJsonAsync<JsonElement>("/api/wms/auth/csrf")).GetProperty("requestToken").GetString()!;
 static async Task<HttpResponseMessage> Post(HttpClient c,string path,object body){using var r=new HttpRequestMessage(HttpMethod.Post,path){Content=JsonContent.Create(body)};r.Headers.Add("X-CSRF-TOKEN",await Csrf(c));return await c.SendAsync(r);}
 static async Task<JsonElement> Json(HttpResponseMessage r){Assert.True(r.IsSuccessStatusCode,await r.Content.ReadAsStringAsync());return await r.Content.ReadFromJsonAsync<JsonElement>();}
 [Fact] public async Task Receipt_write_permission_does_not_authorize_rma_evidence_or_qc_via_alternate_route_ids()
 {
  using var factory=new EvidenceFactory();using var root=factory.CreateClient(new(){BaseAddress=new Uri("https://localhost"),HandleCookies=true});
  await Json(await Post(root,"/api/wms/auth/login",new{username="admin",password="WmsDemo!2026"}));
  await Json(await Post(root,"/api/access/accounts",new{username="receipt.staff",displayName="Receipt editor, RMA reader",role="Supervisor",enabled=true,expectedVersion=0,view=new[]{"receipts","rma"},edit=new[]{"receipts"},password="MemberDemo!2026",reason="DEMO scoped access test"}));
  var work=await Json(await Post(root,"/api/wms/work-orders",new{kind="Rma",partner="DEMO",reference="ACL-RMA-ORDER",owner="admin",location="Return-QA",sku="NXS-EAR-001",quantity=1}));var id=work.GetProperty("id").GetGuid();
  using var member=factory.CreateClient(new(){BaseAddress=new Uri("https://localhost"),HandleCookies=true});
  await Json(await Post(member,"/api/wms/auth/login",new{username="receipt.staff",password="MemberDemo!2026"}));
  Assert.Equal(HttpStatusCode.OK,(await member.GetAsync($"/api/wms/work-orders/{id}/evidence")).StatusCode);
  using var form=new MultipartFormDataContent();form.Add(new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj\n<<>>\nendobj\n%%EOF")),"file","proof.pdf");
  using var upload=new HttpRequestMessage(HttpMethod.Post,$"/api/wms/work-orders/{id}/evidence"){Content=form};upload.Headers.Add("X-CSRF-TOKEN",await Csrf(member));
  Assert.Equal(HttpStatusCode.Forbidden,(await member.SendAsync(upload)).StatusCode);
  Assert.Equal(HttpStatusCode.Forbidden,(await Post(member,$"/api/wms/work-orders/{id}/qc-corrections/{Guid.NewGuid()}/review",new{expectedVersion=1,approve=false,reason="Must be denied before correction lookup"})).StatusCode);
  Assert.Equal(0,(await member.GetFromJsonAsync<JsonElement>($"/api/wms/work-orders/{id}/evidence")).GetArrayLength());
 }
}
