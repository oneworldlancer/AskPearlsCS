using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace AskPearlsCS_WEBMASTER.Controllers;
public sealed class ErrorController:Controller
{
    [AllowAnonymous] public IActionResult Index()=>View("~/Views/Home/Error.cshtml");
}
