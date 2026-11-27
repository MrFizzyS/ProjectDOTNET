using System.ComponentModel.DataAnnotations;
using Duende.IdentityServer.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Platform.IdentityServer.Data;

namespace Platform.IdentityServer.Pages.Account;

public class LoginModel(SignInManager<ApplicationUser> signIn, IIdentityServerInteractionService interaction)
    : PageModel
{
    [BindProperty] public InputModel Input { get; set; } = new();

    public class InputModel
    {
        [Required] public string Username { get; set; } = "";
        [Required] public string Password { get; set; } = "";
        public string? ReturnUrl { get; set; }
    }

    public void OnGet(string? returnUrl) => Input.ReturnUrl = returnUrl;

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();

        var result = await signIn.PasswordSignInAsync(Input.Username, Input.Password, false, lockoutOnFailure: true);
        if (result.Succeeded)
        {
            var ctx = await interaction.GetAuthorizationContextAsync(Input.ReturnUrl);
            if (ctx is not null || Url.IsLocalUrl(Input.ReturnUrl)) return Redirect(Input.ReturnUrl!);
            return Redirect("~/");
        }

        ModelState.AddModelError("", result.IsLockedOut ? "Account is locked" : "Invalid credentials");
        return Page();
    }
}