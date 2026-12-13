using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
namespace Prototype.Access;

public sealed record AccessScreen(string Id,string Label,string Href,string[] ApiPrefixes);
public sealed record AccessModule(string Id,string Title,string LoginPath,string LoginField,string LogoutPath,string CsrfPath,string DemoPassword,string[] DemoUsers,string[] Roles,AccessScreen[] Screens,Dictionary<string,string[]> RoleScreens,Dictionary<string,string[]> RolePermissions);
public sealed record AccessAccount(string Username,string DisplayName,string Role,bool Enabled,int Version,string[] View,string[] Edit,string PasswordHash,Dictionary<string,string[]> Scope,string CreatedBy,long ApprovalLimit);
public sealed record AccessAccountInput(string Username,string DisplayName,string Role,bool Enabled,int ExpectedVersion,string[] View,string[] Edit,string? Password,string Reason,long ApprovalLimit=0,Dictionary<string,string[]>? Scope=null);

public sealed record AccessPerson(string Username,string DisplayName,string Role,string[] Shops);

public sealed class AccessDirectory(AccessModule module,Func<IServiceProvider,string> connection,IServiceProvider services)
{
 internal static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
 readonly PasswordHasher<string> hasher=new();
 SqliteConnection Open(){var db=new SqliteConnection(connection(services));db.Open();using var cmd=db.CreateCommand();cmd.CommandText="CREATE TABLE IF NOT EXISTS access_accounts (username TEXT PRIMARY KEY COLLATE NOCASE, payload TEXT NOT NULL); CREATE TABLE IF NOT EXISTS access_audit (id INTEGER PRIMARY KEY AUTOINCREMENT, actor TEXT NOT NULL, subject TEXT NOT NULL, at TEXT NOT NULL, details TEXT NOT NULL);";cmd.ExecuteNonQuery();return db;}
 public AccessAccount? Find(string? name){if(string.IsNullOrEmpty(name))return null;using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT payload FROM access_accounts WHERE username=$name";cmd.Parameters.AddWithValue("$name",name);return cmd.ExecuteScalar() is string json?JsonSerializer.Deserialize<AccessAccount>(json,Json):null;}
 public bool Current(ClaimsPrincipal? user){var a=Find(user?.FindFirstValue("access_account"));return a is {Enabled:true}&&user?.FindFirstValue("access_version")==a.Version.ToString();}
 public bool Admin(ClaimsPrincipal user)=>user.Identity?.IsAuthenticated==true&&!user.HasClaim(x=>x.Type=="access_account")&&(user.IsInRole("Admin")||user.IsInRole("admin")||(module.Id=="wms"&&user.Identity.Name=="admin"&&user.IsInRole("Supervisor")));
 public Dictionary<string,string[]> Scope(ClaimsPrincipal user)=>user.Claims.Where(c=>new[]{"legalEntity","legal_entity","shop","channel","warehouse"}.Contains(c.Type)).GroupBy(x=>x.Type).ToDictionary(x=>x.Key,x=>x.Select(c=>c.Value).Distinct().ToArray());
 bool Within(AccessAccount account,ClaimsPrincipal user){var parent=Scope(user);return account.Scope.Count>0&&account.Scope.All(x=>parent.TryGetValue(x.Key,out var values)&&x.Value.All(values.Contains));}
 public bool Can(ClaimsPrincipal user,string screen,bool write=false){if(Admin(user))return true;if(user.HasClaim(x=>x.Type=="access_account")){var a=Find(user.FindFirstValue("access_account"));return a is {Enabled:true}&&(write?a.Edit:a.View).Contains(screen);}var roles=user.FindAll(ClaimTypes.Role).Select(x=>x.Value);return roles.Any(r=>(!write||!r.Equals("Viewer",StringComparison.OrdinalIgnoreCase))&&module.RoleScreens.GetValueOrDefault(r,[]).Contains(screen));}
 string? LoginName(ClaimsPrincipal user){var id=user.FindFirstValue(ClaimTypes.NameIdentifier);if(id?.StartsWith("demo-")==true&&module.DemoUsers.Contains(id[5..]))return id[5..];return id??user.Identity?.Name;}
 public object Session(ClaimsPrincipal user){var a=user.HasClaim(x=>x.Type=="access_account")?Find(user.FindFirstValue("access_account")):null;var admin=Admin(user);return new{username=a?.Username??LoginName(user),displayName=a?.DisplayName??user.FindFirstValue("nexus_display_name")??user.Identity?.Name??user.FindFirstValue(ClaimTypes.NameIdentifier),roles=user.FindAll(ClaimTypes.Role).Select(x=>x.Value),isAdmin=admin,view=module.Screens.Where(x=>Can(user,x.Id)).Select(x=>x.Id),edit=a?.Edit??(admin?module.Screens.Select(x=>x.Id).ToArray():[]),scope=Scope(user),version=a?.Version};}
 public IReadOnlyList<AccessPerson> People(string shop,string requiredScreen){using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT payload FROM access_accounts ORDER BY username";using var reader=cmd.ExecuteReader();var result=new List<AccessPerson>();while(reader.Read()){var a=JsonSerializer.Deserialize<AccessAccount>(reader.GetString(0),Json)!;if(a.Enabled&&a.Scope.TryGetValue("shop",out var shops)&&shops.Contains(shop)&&a.Edit.Contains(requiredScreen))result.Add(new(a.Username,a.DisplayName,a.Role,shops));}return result;}
 public object List(ClaimsPrincipal user){using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT payload FROM access_accounts ORDER BY username";using var reader=cmd.ExecuteReader();var rows=new List<object>();while(reader.Read()){var a=JsonSerializer.Deserialize<AccessAccount>(reader.GetString(0),Json)!;if(Within(a,user))rows.Add(View(a));}return rows;}
 static object View(AccessAccount a)=>new{a.Username,a.DisplayName,a.Role,a.Enabled,a.Version,a.View,a.Edit,a.Scope,a.CreatedBy,a.ApprovalLimit};
 public async Task<IResult> Save(HttpContext ctx,AccessAccountInput input)
 {
  if(!Admin(ctx.User))return Results.Forbid();
  if(input.Username is null||!Regex.IsMatch(input.Username,"^[a-z][a-z0-9._-]{2,63}$")||module.DemoUsers.Contains(input.Username,StringComparer.OrdinalIgnoreCase)||input.Username is "admin" or "administrator"||string.IsNullOrWhiteSpace(input.DisplayName)||input.DisplayName.Length>100||!module.Roles.Contains(input.Role)||string.IsNullOrWhiteSpace(input.Reason)||input.Reason.Length>1000||input.View is null||input.Edit is null||input.View.Distinct().Count()!=input.View.Length||input.Edit.Distinct().Count()!=input.Edit.Length||input.View.Except(module.Screens.Select(x=>x.Id)).Any()||input.Edit.Except(input.View).Any()||input.ApprovalLimit<0)
   return Results.BadRequest(new{message="Thông tin tài khoản/quyền không hợp lệ. Tên đăng nhập: 3–64 ký tự a-z, số, dấu . _ -. Quyền thao tác phải thuộc màn được xem."});
  if(input.Role.Equals("Viewer",StringComparison.OrdinalIgnoreCase)&&input.Edit.Length>0)return Results.BadRequest(new{message="Vai trò chỉ xem không được cấp quyền thao tác. Chọn vai trò nghiệp vụ phù hợp trước."});
  var configured=ctx.RequestServices.GetRequiredService<IConfiguration>();
  if(new[]{"OperatorAccounts","FinanceUsers","WmsUsers","OmsUsers"}.Any(section=>configured.GetSection(section).GetChildren().Any(x=>string.Equals(x["Username"]??x["Id"],input.Username,StringComparison.OrdinalIgnoreCase))))return Results.Conflict(new{message="Tên đã thuộc tài khoản cấu hình của hệ thống."});
  var previous=Find(input.Username);
  if(previous is not null&&!Within(previous,ctx.User))return Results.NotFound();
  if((previous?.Version??0)!=input.ExpectedVersion)return Results.Conflict(new{message="Tài khoản đã thay đổi. Tải lại trước khi lưu."});
  if(input.Password is not null&&input.Password.Length is <10 or >128||previous is null&&input.Password is null)return Results.BadRequest(new{message="Mật khẩu mới cần 10–128 ký tự."});
  var parentScope=Scope(ctx.User);var scope=input.Scope??previous?.Scope??parentScope;
  if(scope.Count!=parentScope.Count||scope.Any(x=>!parentScope.TryGetValue(x.Key,out var available)||x.Value is not {Length:>0}||x.Value.Distinct().Count()!=x.Value.Length||x.Value.Any(value=>!available.Contains(value))))return Results.BadRequest(new{message="Phạm vi dữ liệu phải thuộc phạm vi của Admin; mỗi loại cần chọn ít nhất một giá trị."});
  var ceilingClaim=module.Id=="wms"?ctx.User.FindFirstValue("wms-adjustment-limit"):ctx.User.FindFirstValue("maxApprovalMinor");
  if(long.TryParse(ceilingClaim,out var ceiling)&&input.ApprovalLimit>ceiling)return Results.BadRequest(new{message="Hạn mức cấp cho tài khoản con vượt hạn mức của Admin."});
  if(scope.Count==0)return Results.BadRequest(new{message="Tài khoản quản trị chưa có phạm vi dữ liệu hợp lệ."});
  var a=new AccessAccount(input.Username,input.DisplayName.Trim(),input.Role,input.Enabled,input.ExpectedVersion+1,input.View,input.Edit,input.Password is null?previous!.PasswordHash:hasher.HashPassword(input.Username,input.Password),scope,previous?.CreatedBy??(ctx.User.Identity?.Name??"admin"),input.ApprovalLimit);
  using var db=Open();using var tx=db.BeginTransaction(deferred:false);using var cmd=db.CreateCommand();cmd.Transaction=tx;
  cmd.CommandText="SELECT payload FROM access_accounts WHERE username=$name";cmd.Parameters.AddWithValue("$name",a.Username);var current=cmd.ExecuteScalar() as string;
  if((current is null?0:JsonSerializer.Deserialize<AccessAccount>(current,Json)!.Version)!=input.ExpectedVersion)return Results.Conflict(new{message="Tài khoản vừa được cập nhật. Tải lại trước khi lưu."});
  cmd.CommandText="INSERT INTO access_accounts(username,payload) VALUES($name,$payload) ON CONFLICT(username) DO UPDATE SET payload=excluded.payload";cmd.Parameters.AddWithValue("$payload",JsonSerializer.Serialize(a,Json));cmd.ExecuteNonQuery();cmd.Parameters.Clear();
  cmd.CommandText="INSERT INTO access_audit(actor,subject,at,details) VALUES($actor,$subject,$at,$details)";cmd.Parameters.AddWithValue("$actor",ctx.User.Identity?.Name??"admin");cmd.Parameters.AddWithValue("$subject",a.Username);cmd.Parameters.AddWithValue("$at",DateTimeOffset.UtcNow.ToString("O"));cmd.Parameters.AddWithValue("$details",JsonSerializer.Serialize(new{before=previous is null?null:View(previous),after=View(a),reason=input.Reason.Trim(),passwordReset=input.Password is not null},Json));cmd.ExecuteNonQuery();tx.Commit();await Task.CompletedTask;return Results.Ok(View(a));
 }
 public ClaimsPrincipal? Authenticate(AccessAccount a,string password){if(!a.Enabled||password.Length is <1 or >128||hasher.VerifyHashedPassword(a.Username,a.PasswordHash,password)==PasswordVerificationResult.Failed)return null;var claims=new List<Claim>{new(ClaimTypes.Name,a.Username),new(ClaimTypes.NameIdentifier,a.Username),new(ClaimTypes.Role,a.Role),new("access_account",a.Username),new("access_version",a.Version.ToString()),new("nexus_display_name",a.DisplayName),new("wms-adjustment-limit",a.ApprovalLimit.ToString()),new("maxApprovalMinor",a.ApprovalLimit.ToString()),new("currency","VND")};if(module.Id=="procurement"&&a.Role=="Buyer")claims.Add(new(ClaimTypes.Role,"Requester"));foreach(var scope in a.Scope)claims.AddRange(scope.Value.Select(x=>new Claim(scope.Key,x)));claims.AddRange(a.View.Select(x=>new Claim("access_view",x)));claims.AddRange(a.Edit.Select(x=>new Claim("access_edit",x)));if(module.Id=="pim")claims.AddRange(module.RolePermissions.GetValueOrDefault(a.Role,[]).Select(p=>new Claim("pim_permission",p)));return new(new ClaimsIdentity(claims,CookieAuthenticationDefaults.AuthenticationScheme));}
}
public static class AccessSetup
{
 public static void AddPrototypeAccess(this WebApplicationBuilder builder,AccessModule module,Func<IServiceProvider,string> connection)
 {
  builder.Services.AddSingleton(module);builder.Services.AddScoped(sp=>new AccessDirectory(module,connection,sp));
  builder.Services.PostConfigure<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme,options=>{var native=options.Events.OnValidatePrincipal;options.Events.OnValidatePrincipal=async ctx=>{if(ctx.Principal?.HasClaim(x=>x.Type=="access_account")!=true){await native(ctx);return;}if(ctx.HttpContext.RequestServices.GetRequiredService<AccessDirectory>().Current(ctx.Principal))return;ctx.RejectPrincipal();await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);};});
 }
 static async Task<bool> Csrf(HttpContext ctx,AccessModule module){if(module.Id=="finance")return ctx.Request.Headers["X-Finance-Client"]=="web";if(module.Id=="oms")return ctx.Request.Headers["X-Nexus-Request"]=="1";try{await ctx.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(ctx);return true;}catch(AntiforgeryValidationException){return false;}}
 public static void UsePrototypeAccess(this WebApplication app)
 {
  app.Use(async(ctx,next)=>{
   var module=ctx.RequestServices.GetRequiredService<AccessModule>();var directory=ctx.RequestServices.GetRequiredService<AccessDirectory>();var path=ctx.Request.Path.Value?.TrimEnd('/')??"";
   if(path==module.LoginPath&&ctx.Request.Method=="POST"){
    ctx.Request.EnableBuffering();JsonDocument? body=null;try{body=await JsonDocument.ParseAsync(ctx.Request.Body);}catch(JsonException){}finally{ctx.Request.Body.Position=0;}
    using(body){if(body?.RootElement.ValueKind==JsonValueKind.Object&&body.RootElement.TryGetProperty(module.LoginField,out var name)&&name.ValueKind==JsonValueKind.String&&directory.Find(name.GetString()) is {} a){
      if(!await Csrf(ctx,module)){ctx.Response.StatusCode=400;await ctx.Response.WriteAsJsonAsync(new{message="CSRF token không hợp lệ."});return;}
      var password=body.RootElement.TryGetProperty("password",out var pass)&&pass.ValueKind==JsonValueKind.String?pass.GetString()??"":"";var principal=directory.Authenticate(a,password);if(principal is null){ctx.Response.StatusCode=401;await ctx.Response.WriteAsJsonAsync(new{message="Tài khoản hoặc mật khẩu không đúng."});return;}await ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,principal);await ctx.Response.WriteAsJsonAsync(new{username=a.Username,userId=a.Username,displayName=a.DisplayName,roles=new[]{a.Role}});return;
    }}
   }
   if(path.StartsWith("/api/access",StringComparison.OrdinalIgnoreCase)&&ctx.Request.Method is not("GET" or "HEAD" or "OPTIONS")&&!await Csrf(ctx,module)){ctx.Response.StatusCode=400;await ctx.Response.WriteAsJsonAsync(new{message="CSRF token không hợp lệ."});return;}
   if(ctx.User.Identity?.IsAuthenticated==true&&!directory.Admin(ctx.User)&&!ctx.User.IsInRole("Integration")&&!path.StartsWith("/api/wms/integrations/",StringComparison.OrdinalIgnoreCase)&&path.StartsWith("/api/",StringComparison.OrdinalIgnoreCase)&&!path.StartsWith("/api/access",StringComparison.OrdinalIgnoreCase)&&!path.Contains("/auth/",StringComparison.OrdinalIgnoreCase)&&path is not("/api/session" or "/api/logout")){
    var screens=module.Screens.Where(x=>x.ApiPrefixes.Any(p=>path.Equals(p,StringComparison.OrdinalIgnoreCase)||path.StartsWith(p+"/",StringComparison.OrdinalIgnoreCase))).ToArray();
    var reading=ctx.Request.Method is "GET" or "HEAD" or "OPTIONS";
    var shared=reading&&(path is "/api/growth/meta" or "/api/demo-accounts" or "/api/health"||module.Id=="oms"&&path=="/api/workspace"||module.Id=="pim"&&path is "/api/pim/families" or "/api/pim/brands" or "/api/pim/owners"||module.Id=="wms"&&path=="/api/wms/policy"||module.Id=="procurement"&&(path=="/api/procurement/catalog"||path.StartsWith("/api/procurement/policies/")));
    var dependency=reading&&module.Id=="finance"&&((path.StartsWith("/api/finance/import-batches")&&(directory.Can(ctx.User,"classification")||directory.Can(ctx.User,"reconciliation")))||(path.StartsWith("/api/finance/classification")&&directory.Can(ctx.User,"reconciliation")));
    var relatedRead=reading&&(module.Id=="procurement"&&((path.StartsWith("/api/procurement/orders")&&(directory.Can(ctx.User,"receipts")||directory.Can(ctx.User,"matching")))||(path.StartsWith("/api/procurement/receipts")&&directory.Can(ctx.User,"matching"))||(path.StartsWith("/api/procurement/suppliers")&&(directory.Can(ctx.User,"rfq")||directory.Can(ctx.User,"orders"))))||module.Id=="pim"&&((path.StartsWith("/api/pim/products")&&(directory.Can(ctx.User,"operations")||directory.Can(ctx.User,"assets")||directory.Can(ctx.User,"reports")))||((path.StartsWith("/api/pim/assets")||path.StartsWith("/api/pim/mappings"))&&directory.Can(ctx.User,"reports"))));
    if(!shared&&!dependency&&!relatedRead&&!screens.Any(s=>directory.Can(ctx.User,s.Id,!reading))){ctx.Response.StatusCode=403;await ctx.Response.WriteAsJsonAsync(new{code="ACCESS_DENIED",message="Tài khoản chưa được cấp quyền truy cập chức năng này."});return;}
   }
   await next();
  });
  app.MapGet("/api/access/options",(AccessModule module,IWebHostEnvironment env)=>new{module.Id,module.Title,module.LoginPath,module.LoginField,module.LogoutPath,module.CsrfPath,screens=module.Screens.Select(x=>new{x.Id,x.Label,x.Href}),roles=module.Roles,demoUsers=env.IsDevelopment()?module.DemoUsers:[],demoPassword=env.IsDevelopment()?module.DemoPassword:null}).AllowAnonymous();
  app.MapGet("/api/access/session",(HttpContext ctx,AccessDirectory directory)=>directory.Session(ctx.User)).RequireAuthorization();
  app.MapGet("/api/access/accounts",(HttpContext ctx,AccessDirectory directory)=>directory.Admin(ctx.User)?Results.Ok(directory.List(ctx.User)):Results.Forbid()).RequireAuthorization();
  app.MapPost("/api/access/accounts",(HttpContext ctx,AccessDirectory directory,AccessAccountInput input)=>directory.Save(ctx,input)).RequireAuthorization();
 }
}
