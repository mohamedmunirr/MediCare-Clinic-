using MediCare.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MediCare.Web.Controllers;

// Development only: /Dev/Role?role=Doctor switches the current role.
[AllowAnonymous]
public class DevController : Controller
{
    private readonly IWebHostEnvironment _env;
    public DevController(IWebHostEnvironment env) => _env = env;

    // Owner: Natalie. Living reference of every UI kit component. Development only: other environments get a 404.
    [HttpGet("/dev/ui-kit")]
    public IActionResult UiKit() => _env.IsDevelopment() ? View() : NotFound();

    public IActionResult Role(string? role, string? returnUrl)
    {
        if (!_env.IsDevelopment()) return NotFound();
        if (role is not null && DevRole.Users.ContainsKey(role))
        {
            Response.Cookies.Delete(DevRole.UserCookieName);
            Response.Cookies.Append(DevRole.CookieName, role, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Lax,
                IsEssential = true
            });
        }
        else if (role == "None")
        {
            Response.Cookies.Delete(DevRole.CookieName);
            Response.Cookies.Delete(DevRole.UserCookieName);
        }
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/");
    }
}
