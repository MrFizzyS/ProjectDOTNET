using Duende.IdentityServer.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Platform.IdentityServer.Data;

namespace Platform.IdentityServer.Pages.Account;

public class LogoutModel(SignInManager<ApplicationUser> signIn, IIdentityServerInteractionService interaction)
    : PageModel
{
    public async Task<IActionResult> OnGetAsync(string? logoutId)
    {
        await signIn.SignOutAsync();
        var ctx = await interaction.GetLogoutContextAsync(logoutId);
        return string.IsNullOrEmpty(ctx?.PostLogoutRedirectUri) ? Redirect("~/") : Redirect(ctx.PostLogoutRedirectUri);
    }
}