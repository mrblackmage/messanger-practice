using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Messenger.Core.Services;

namespace Messenger.Api.Controllers;

public class AccountController : Controller
{
    private readonly SignInManager<IdentityUser> _signInManager;
    private readonly UserManager<IdentityUser> _userManager;
    private readonly IUserSyncService _userSyncService;

    public AccountController(
        SignInManager<IdentityUser> signInManager,
        UserManager<IdentityUser> userManager,
        IUserSyncService userSyncService)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _userSyncService = userSyncService;
    }

    [HttpGet]
    public IActionResult Login()
    {
        return View();
    }

    [HttpPost]
    public IActionResult ExternalLogin(
        string provider = "Google",
        string? returnUrl = null)
    {
        var redirectUrl = Url.Action(
            nameof(ExternalLoginCallback),
            "Account",
            new { returnUrl });

        var properties = _signInManager.ConfigureExternalAuthenticationProperties(
            provider,
            redirectUrl!);

        return Challenge(properties, provider);
    }

    [HttpGet]
    public async Task<IActionResult> ExternalLoginCallback(
        string? returnUrl = null,
        string? remoteError = null)
    {
        if (remoteError != null)
        {
            return RedirectToAction(nameof(Login));
        }

        var info = await _signInManager.GetExternalLoginInfoAsync();

        if (info == null)
        {
            return RedirectToAction(nameof(Login));
        }

        // Ищем Identity-пользователя по привязанному Google-аккаунту.
        var identityUser = await _userManager.FindByLoginAsync(
            info.LoginProvider,
            info.ProviderKey);

        if (identityUser == null)
        {
            var email = info.Principal.FindFirst(
                System.Security.Claims.ClaimTypes.Email)?.Value;

            var emailVerified = info.Principal.FindFirst("email_verified")?.Value;

            var name = info.Principal.Identity?.Name ?? email ?? "Google User";

            if (string.IsNullOrWhiteSpace(email) ||
                !string.Equals(emailVerified, "true", StringComparison.OrdinalIgnoreCase))
            {
                return RedirectToAction(nameof(Login));
            }

            // Если пользователь уже зарегистрирован по email,
            // привязываем к нему Google-аккаунт.
            identityUser = await _userManager.FindByEmailAsync(email);

            if (identityUser == null)
            {
                identityUser = new IdentityUser
                {
                    UserName = email,
                    Email = email,
                    EmailConfirmed = true
                };

                var createResult = await _userManager.CreateAsync(identityUser);

                if (!createResult.Succeeded)
                {
                    return RedirectToAction(nameof(Login));
                }
            }

            var loginResult = await _userManager.AddLoginAsync(
                identityUser,
                info);

            if (!loginResult.Succeeded)
            {
                return RedirectToAction(nameof(Login));
            }
        }

        var userEmail = identityUser.Email;

        if (string.IsNullOrWhiteSpace(userEmail))
        {
            return RedirectToAction(nameof(Login));
        }

        var userName = info.Principal.Identity?.Name
                       ?? identityUser.UserName
                       ?? userEmail;

        await _userSyncService.SyncUserAsync(
            identityUser.Id,
            userEmail,
            userName,
            "Google");

        // Создаём обычную Identity application cookie.
        await _signInManager.SignInAsync(
            identityUser,
            isPersistent: false);

        await HttpContext.SignOutAsync(
            IdentityConstants.ExternalScheme);

        return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? LocalRedirect(returnUrl)
            : RedirectToAction("Index", "Home");
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();

        return RedirectToAction("Index", "Home");
    }
}
