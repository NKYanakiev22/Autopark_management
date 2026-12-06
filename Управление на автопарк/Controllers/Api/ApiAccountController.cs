using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using DriveOps.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace DriveOps.Controllers.Api;

[ApiController]
[Route("api/account")]
public sealed class ApiAccountController(
    UserManager<IdentityUser> userManager,
    SignInManager<IdentityUser> signInManager) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    [Consumes("application/json")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var result = await signInManager.PasswordSignInAsync(
            request.Email, request.Password, isPersistent: false, lockoutOnFailure: true);

        return result.Succeeded ? NoContent() : Unauthorized(new { error = "Sign-in failed." });
    }

    [HttpPost("register")]
    [AllowAnonymous]
    [Consumes("application/json")]
    public async Task<IActionResult> Register(RegisterRequest request)
    {
        var user = new IdentityUser { UserName = request.Email, Email = request.Email, EmailConfirmed = true };
        var created = await userManager.CreateAsync(user, request.Password);
        if (!created.Succeeded)
            return BadRequest(new { errors = created.Errors.Select(error => error.Description) });

        var role = await userManager.AddToRoleAsync(user, "User");
        if (!role.Succeeded)
        {
            await userManager.DeleteAsync(user);
            return BadRequest(new { errors = role.Errors.Select(error => error.Description) });
        }

        var claim = await userManager.AddClaimAsync(user, new Claim(ClaimTypes.GivenName, request.FullName));
        if (!claim.Succeeded)
        {
            await userManager.DeleteAsync(user);
            return BadRequest(new { errors = claim.Errors.Select(error => error.Description) });
        }

        await signInManager.SignInAsync(user, isPersistent: false);
        return Created("/api/account/settings", new AccountSettingsDto(request.FullName, request.Email));
    }

    [HttpPost("logout")]
    [Authorize]
    [Consumes("application/json")]
    public async Task<IActionResult> Logout()
    {
        await signInManager.SignOutAsync();
        return NoContent();
    }

    [HttpGet("settings")]
    [Authorize]
    public async Task<IActionResult> Settings()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return Unauthorized();
        var name = (await userManager.GetClaimsAsync(user))
            .FirstOrDefault(claim => claim.Type == ClaimTypes.GivenName)?.Value ?? user.UserName ?? string.Empty;
        return Ok(new AccountSettingsDto(name, user.Email ?? string.Empty));
    }

    [HttpPut("settings")]
    [Authorize]
    [Consumes("application/json")]
    public async Task<IActionResult> UpdateSettings(AccountSettingsRequest request)
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return Unauthorized();

        var duplicate = await userManager.FindByEmailAsync(request.Email);
        if (duplicate is not null && duplicate.Id != user.Id)
            return Conflict(new { error = "That email address is already in use." });

        var changingPassword = !string.IsNullOrWhiteSpace(request.NewPassword);
        if (changingPassword && string.IsNullOrWhiteSpace(request.CurrentPassword))
            return BadRequest(new { error = "Enter your current password to set a new one." });
        if (!changingPassword && (!string.IsNullOrEmpty(request.CurrentPassword) || !string.IsNullOrEmpty(request.ConfirmNewPassword)))
            return BadRequest(new { error = "Provide a new password and confirmation, or clear all password fields." });
        if (changingPassword && request.NewPassword != request.ConfirmNewPassword)
            return BadRequest(new { error = "New password confirmation does not match." });

        if (changingPassword)
        {
            var passwordResult = await userManager.ChangePasswordAsync(user, request.CurrentPassword!, request.NewPassword!);
            if (!passwordResult.Succeeded)
                return BadRequest(new { errors = passwordResult.Errors.Select(error => error.Description) });
        }

        user.Email = request.Email;
        user.UserName = request.Email;
        user.NormalizedEmail = userManager.NormalizeEmail(request.Email);
        user.NormalizedUserName = userManager.NormalizeName(request.Email);
        var updated = await userManager.UpdateAsync(user);
        if (!updated.Succeeded)
            return BadRequest(new { errors = updated.Errors.Select(error => error.Description) });

        var oldName = (await userManager.GetClaimsAsync(user)).FirstOrDefault(claim => claim.Type == ClaimTypes.GivenName);
        if (oldName is not null) await userManager.RemoveClaimAsync(user, oldName);
        await userManager.AddClaimAsync(user, new Claim(ClaimTypes.GivenName, request.FullName));
        await signInManager.RefreshSignInAsync(user);
        return Ok(new AccountSettingsDto(request.FullName, request.Email));
    }
}

public sealed class LoginRequest
{
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;
}

public sealed class RegisterRequest
{
    [Required, StringLength(100)]
    public string FullName { get; set; } = string.Empty;
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;
    [Required, StringLength(100, MinimumLength = 8)]
    public string Password { get; set; } = string.Empty;
    [Required, Compare(nameof(Password))]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public sealed class AccountSettingsRequest
{
    [Required, StringLength(100)]
    public string FullName { get; set; } = string.Empty;
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;
    public string? CurrentPassword { get; set; }
    [StringLength(100, MinimumLength = 8)]
    public string? NewPassword { get; set; }
    [Compare(nameof(NewPassword))]
    public string? ConfirmNewPassword { get; set; }
}

public sealed record AccountSettingsDto(string FullName, string Email);