using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NexusOms.WmsRma.Api.Security;

namespace NexusOms.WmsRma.Api.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/wms/auth")]
public sealed class WmsAuthController : ControllerBase
{
    [AllowAnonymous]
    [HttpGet("csrf")]
    public IActionResult Csrf([FromServices] IAntiforgery antiforgery) =>
        Ok(new { requestToken = antiforgery.GetAndStoreTokens(HttpContext).RequestToken });

    [AllowAnonymous]
    [EnableRateLimiting(WmsSecurity.LoginLimiter)]
    [ServiceFilter(typeof(WmsCsrfFilter))]
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var user = HttpContext.RequestServices.GetRequiredService<WmsUsers>().Authenticate(request.Username, request.Password);
        if (user is null) return Unauthorized(new { error = "Thông tin đăng nhập không đúng." });
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, user.Principal());
        return Ok(new { username = user.Username, role = user.Role });
    }

    [HttpGet("me")]
    public IActionResult Me() => Ok(new { username = User.Identity!.Name, role = User.FindFirstValue(ClaimTypes.Role) });

    [ServiceFilter(typeof(WmsCsrfFilter))]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return NoContent();
    }

    public sealed record LoginRequest([Required, StringLength(100)] string Username, [Required, StringLength(300)] string Password);
}
