using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace AskPearlsCS_WEBMASTER.Controllers;
public sealed class AccountController(IConfiguration config,IAuthenticationSchemeProvider schemes):Controller
{
    [AllowAnonymous,HttpGet]
    public async Task<IActionResult> Login(bool denied=false)
    {
        if(User.Identity?.IsAuthenticated==true)return RedirectToAction("Index","Home");
        ViewBag.Ready=!string.IsNullOrWhiteSpace(config["Webmaster:OwnerGoogleSubject"]) && await schemes.GetSchemeAsync("Google")!=null;
        ViewBag.Denied=denied;
        return View();
    }
    [AllowAnonymous,HttpPost]
    public async Task<IActionResult> Google()
    {
        if(string.IsNullOrWhiteSpace(config["Webmaster:OwnerGoogleSubject"])||await schemes.GetSchemeAsync("Google")==null)
            return RedirectToAction(nameof(Login));
        return Challenge(new AuthenticationProperties{RedirectUri=Url.Action("Index","Home")!},"Google");
    }
    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync("WebmasterCookie");
        return RedirectToAction(nameof(Login));
    }
}
