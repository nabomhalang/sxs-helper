using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Sxs.KeyServer.Pages.Admin;

public sealed class LoginModel(AdminOptions admin) : PageModel
{
    public bool SignedOut { get; private set; }
    public bool CanSignIn => admin.Authority.Length > 0;

    public void OnGet(string? @out) => SignedOut = @out == "1";

    /// <summary>이 서버의 로그인만 푼다 (Authentik 로그인은 그대로 — 다시 누르면 바로 들어온다).</summary>
    public async Task<IActionResult> OnPostSignOutAsync()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Redirect("/admin/login?out=1");
    }
}
