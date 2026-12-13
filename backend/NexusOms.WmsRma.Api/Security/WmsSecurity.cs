using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.RateLimiting;

namespace NexusOms.WmsRma.Api.Security;

internal static class WmsRoles
{
    public const string Viewer = "Viewer";
    public const string Operator = "Operator";
    public const string Supervisor = "Supervisor";
    public const string Write = Operator + "," + Supervisor;
}

internal sealed record WmsUser(string Username, string PasswordHash, string Role, string DisplayName = "", string WarehouseId = "WH-DEMO", string Note = "", int AdjustmentLimit = 0)
{
    public string Stamp => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Role + "\n" + WarehouseId + "\n" + PasswordHash + "\n" + AdjustmentLimit.ToString(System.Globalization.CultureInfo.InvariantCulture))));

    public ClaimsPrincipal Principal() => new(new ClaimsIdentity(
        [
            new(ClaimTypes.Name, Username),
            new(ClaimTypes.Role, Role),
            new("warehouse", WarehouseId),
            new("wms-adjustment-limit", AdjustmentLimit.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new("nexus_display_name", string.IsNullOrEmpty(DisplayName) ? Username : DisplayName),
            new("wms-account-stamp", Stamp)
        ],
        CookieAuthenticationDefaults.AuthenticationScheme));
}

internal sealed class WmsUsers
{
    private readonly Dictionary<string, WmsUser> users = new(StringComparer.OrdinalIgnoreCase);
    private readonly PasswordHasher<WmsUser> hasher = new();
    private readonly WmsUser dummy;

    public WmsUsers(IConfiguration configuration, IWebHostEnvironment environment)
    {
        foreach (var item in configuration.GetSection("WmsUsers").GetChildren())
        {
            var username = item["Username"]?.Trim();
            var hash = item["PasswordHash"];
            var role = item["Role"];
            var warehouse = item["WarehouseId"]?.Trim();
            var rawLimit=item["AdjustmentLimit"];
            if(rawLimit is not null&&(!int.TryParse(rawLimit,out var configuredLimit)||configuredLimit<0))throw new InvalidOperationException("AdjustmentLimit phải là số lượng nguyên không âm.");
            var adjustmentLimit=rawLimit is null?0:int.Parse(rawLimit);
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(hash) ||
                role is not (WmsRoles.Viewer or WmsRoles.Operator or WmsRoles.Supervisor) ||
                !users.TryAdd(username, new WmsUser(username, hash, role, username, string.IsNullOrWhiteSpace(warehouse) ? "WH-DEMO" : warehouse, AdjustmentLimit: adjustmentLimit)))
                throw new InvalidOperationException("Invalid or duplicate WMS operator account.");
        }

        if (users.Count == 0 && environment.IsDevelopment())
        {
            (string Username, string Role, string DisplayName, string WarehouseId, string Note)[] defaults =
            [
                ("admin", WmsRoles.Supervisor, "Quản trị kho", "WH-DEMO", "Quản lý tài khoản, cấp quyền và vận hành kho"),
                ("supervisor", WmsRoles.Supervisor, "Giám sát kho HCM", "WH-DEMO", "Duyệt điều chỉnh tồn, chuyển kho, chính sách & bổ sung"),
                ("supervisor2", WmsRoles.Supervisor, "Giám sát kho HCM 2", "WH-DEMO", "Duyệt độc lập việc sửa kết luận QC; cùng vai trò, ID riêng"),
                ("operator", WmsRoles.Operator, "Vận hành kho 1", "WH-DEMO", "Tạo/nhập/soạn/QC phiếu kho (ID riêng)"),
                ("operator2", WmsRoles.Operator, "Vận hành kho 2", "WH-DEMO", "Cùng vai trò Operator; dùng kiểm thử maker/checker QC & RMA"),
                ("hanoi", WmsRoles.Operator, "Thủ kho Hà Nội", "WH-B", "Chỉ thao tác và xem dữ liệu tại kho WH-B"),
                ("viewer", WmsRoles.Viewer, "Chỉ xem kho", "WH-DEMO", "Chỉ xem tồn kho và nhật ký, không ghi"),
            ];
            foreach (var d in defaults)
            {
                var user = new WmsUser(d.Username, "", d.Role, d.DisplayName, d.WarehouseId, d.Note, d.Role==WmsRoles.Supervisor?1000:0);
                users.Add(user.Username, user with { PasswordHash = hasher.HashPassword(user, "WmsDemo!2026") });
            }
        }

        var placeholder = new WmsUser("", "", WmsRoles.Viewer);
        dummy = placeholder with { PasswordHash = hasher.HashPassword(placeholder, Convert.ToHexString(RandomNumberGenerator.GetBytes(32))) };
    }

    public IEnumerable<WmsUser> All => users.Values;

    public WmsUser? Authenticate(string username, string password)
    {
        var found = users.GetValueOrDefault(username.Trim());
        var candidate = found ?? dummy;
        return hasher.VerifyHashedPassword(candidate, candidate.PasswordHash, password) != PasswordVerificationResult.Failed
            ? found
            : null;
    }

    public bool IsCurrent(ClaimsPrincipal? principal) =>
        principal?.Identity?.Name is { } name && users.TryGetValue(name, out var account) &&
        string.Equals(principal.FindFirstValue("wms-account-stamp"), account.Stamp, StringComparison.Ordinal);
}

internal static class WmsSecurity
{
    public const string LoginLimiter = "wms-login";

    public static void AddWmsSecurity(this WebApplicationBuilder builder)
    {
        var development = builder.Environment.IsDevelopment();
        var secure = development ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        builder.Services.AddSingleton(new WmsUsers(builder.Configuration, builder.Environment));
        var protection = builder.Services.AddDataProtection().SetApplicationName("NexusOms.Wms");
        var path = builder.Configuration["WmsSecurity:DataProtectionPath"]
            ?? Path.Combine(builder.Environment.ContentRootPath, ".data", "keys");
        protection.PersistKeysToFileSystem(Directory.CreateDirectory(path));

        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
        {
            options.Cookie.Name = "Wms.Operator";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = secure;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = false;
            options.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
            options.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
            options.Events.OnValidatePrincipal = async ctx =>
            {
                if (ctx.HttpContext.RequestServices.GetRequiredService<WmsUsers>().IsCurrent(ctx.Principal)) return;
                ctx.RejectPrincipal();
                await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            };
        });
        builder.Services.AddAuthorization();
        builder.Services.AddScoped<WmsCsrfFilter>();
        builder.Services.AddAntiforgery(options =>
        {
            options.HeaderName = "X-CSRF-TOKEN";
            options.Cookie.Name = "Wms.Antiforgery";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = secure;
        });
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(LoginLimiter, ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.Connection.RemoteIpAddress?.ToString() ?? "local",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 15, Window = TimeSpan.FromMinutes(1) }));
        });
    }
}

internal sealed class WmsCsrfFilter(IAntiforgery antiforgery) : IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var method = context.HttpContext.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method)) return;
        try
        {
            await antiforgery.ValidateRequestAsync(context.HttpContext);
        }
        catch (AntiforgeryValidationException)
        {
            context.Result = new BadRequestObjectResult(new { error = "CSRF token không hợp lệ." });
        }
    }
}
