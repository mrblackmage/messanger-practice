using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;
using Messenger.Core.Services;

namespace Messenger.Api.Controllers;

public class AccountController : Controller
{
    private readonly SignInManager<IdentityUser> _signInManager;
    private readonly UserManager<IdentityUser> _userManager;
    private readonly IUserSyncService _userSyncService;
    private readonly IMemoryCache _cache;
    private readonly IConfiguration _configuration;

    public AccountController(SignInManager<IdentityUser> signInManager, UserManager<IdentityUser> userManager,
        IUserSyncService userSyncService, IMemoryCache cache, IConfiguration configuration)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _userSyncService = userSyncService;
        _cache = cache;
        _configuration = configuration;
    }

    [HttpGet]
    public IActionResult Login() => View();

    [HttpGet]
    [HttpPost]
    public IActionResult ExternalLogin(string provider = "Google")
    {
        if (!string.Equals(provider, "Google", StringComparison.Ordinal))
            return BadRequest("Неподдерживаемый провайдер авторизации.");

        var callback = Url.Action(nameof(ExternalLoginCallback), "Account");
        var properties = _signInManager.ConfigureExternalAuthenticationProperties(provider, callback!);
        return Challenge(properties, provider);
    }

    [HttpGet]
    public async Task<IActionResult> ExternalLoginCallback(string? remoteError = null)
    {
        if (!string.IsNullOrWhiteSpace(remoteError))
            return RedirectToWeb(error: "google_login_failed");

        var info = await _signInManager.GetExternalLoginInfoAsync();
        if (info == null) return RedirectToWeb(error: "external_login_info_missing");

        var identityUser = await _userManager.FindByLoginAsync(info.LoginProvider, info.ProviderKey);
        if (identityUser == null)
        {
            var email = info.Principal.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value;
            var verified = info.Principal.FindFirst("email_verified")?.Value;
            if (string.IsNullOrWhiteSpace(email) || !string.Equals(verified, "true", StringComparison.OrdinalIgnoreCase))
                return RedirectToWeb(error: "google_email_not_verified");

            identityUser = await _userManager.FindByEmailAsync(email);
            if (identityUser == null)
            {
                identityUser = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
                var created = await _userManager.CreateAsync(identityUser);
                if (!created.Succeeded) return RedirectToWeb(error: "identity_user_creation_failed");
            }

            var linked = await _userManager.AddLoginAsync(identityUser, info);
            if (!linked.Succeeded)
            {
                var linkedOwner = await _userManager.FindByLoginAsync(info.LoginProvider, info.ProviderKey);
                if (linkedOwner == null || linkedOwner.Id != identityUser.Id)
                    return RedirectToWeb(error: "google_account_link_failed");
            }
        }

        if (string.IsNullOrWhiteSpace(identityUser.Email))
            return RedirectToWeb(error: "google_email_missing");

        var userName = info.Principal.Identity?.Name ?? identityUser.UserName ?? identityUser.Email;
        await _userSyncService.SyncUserAsync(identityUser.Id, identityUser.Email, userName, "Google");
        await _signInManager.SignInAsync(identityUser, isPersistent: false);
        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);

        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _cache.Set("external-login:" + code, identityUser.Id, TimeSpan.FromMinutes(1));
        return RedirectToWeb(code: code);
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    private IActionResult RedirectToWeb(string? code = null, string? error = null)
    {
        var target = _configuration["Web:OAuthCallbackUrl"];
        if (string.IsNullOrWhiteSpace(target) || !Uri.TryCreate(target, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            return StatusCode(500, "Web:OAuthCallbackUrl is not configured correctly.");

        var query = new Dictionary<string, string?>();
        if (!string.IsNullOrWhiteSpace(code)) query["oauth_code"] = code;
        if (!string.IsNullOrWhiteSpace(error)) query["oauth_error"] = error;
        return Redirect(QueryHelpers.AddQueryString(target, query));
    }
}
