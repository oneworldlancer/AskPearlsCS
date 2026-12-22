using System.Security.Claims;
using AskPearlsCS_BLL.app_Service;
using AskPearlsCS_DOMAIN.app_Service;
using AskPearlsCS_WEBMASTER.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace AskPearlsCS_WEBMASTER.Controllers;
public sealed class HomeController(IWebmasterOperations service):Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(int page=1,CancellationToken ct=default)
    {
        page=Math.Clamp(page,1,1000000);
        var value=await service.GetStatusAsync(ct);
        return View(new StatusPage(value,new StatusEdit{Code=value.Code,Title=value.Title,Message=value.Message,EndUtc=value.EndUtc,Version=WebmasterOperations_Service.Version(value)},page,await service.GetAuditAsync(page,ct)));
    }
    [HttpPost]
    public async Task<IActionResult> Update([Bind(Prefix="Edit")]StatusEdit edit,CancellationToken ct)
    {
        if(!edit.Confirm)ModelState.AddModelError("Edit.Confirm","Confirm the global change.");
        if(edit.Code=="maintenance"&&edit.EndUtc.HasValue&&edit.EndUtc.Value<=DateTime.UtcNow)
            ModelState.AddModelError("Edit.EndUtc","Estimated end must be in the future (UTC).");
        if(ModelState.IsValid)
        {
            var actor=User.FindFirstValue("webmaster_owner")!;
            if(await service.ChangeStatusAsync(new(edit.Code,edit.Title,edit.Message,edit.EndUtc,edit.Version),actor,ct))
            {TempData["Success"]="Portal status updated.";return RedirectToAction(nameof(Index));}
            TempData["Error"]="Status changed since you opened the form. Review the current state and try again.";
            return RedirectToAction(nameof(Index));
        }
        return View("Index",new StatusPage(await service.GetStatusAsync(ct),edit,1,await service.GetAuditAsync(1,ct)));
    }
    [HttpGet]
    public async Task<IActionResult> Users(string? search,int page=1,CancellationToken ct=default)
    {
        search=(search??"").Trim();if(search.Length>256)search=search[..256];page=Math.Clamp(page,1,1000000);
        return View(new UsersPage(search,page,await service.GetUsersAsync(search,page,ct)));
    }
    [HttpGet] public IActionResult Modules()=>View();
    [HttpGet]
    public async Task<IActionResult> Sessions(long id,int page=1,CancellationToken ct=default)
    {
        if(id<=0)return NotFound();
        page=Math.Clamp(page,1,1000000);
        return View(new SessionsPage(id,page,await service.GetSessionsAsync(id,page,ct)));
    }
    [HttpGet]
    public async Task<IActionResult> Drafts(int page=1,CancellationToken ct=default)
    {
        page=Math.Clamp(page,1,1000000);
        return View(new DraftsPage(new(),page,await service.GetDraftsAsync(page,ct)));
    }
    [HttpPost]
    public async Task<IActionResult> SaveDraft([Bind(Prefix="Edit")]DraftEdit edit,CancellationToken ct)
    {
        if(!ModelState.IsValid)return View("Drafts",new DraftsPage(edit,1,await service.GetDraftsAsync(1,ct)));
        await service.CreateDraftAsync(edit.Channel,edit.Subject.Trim(),edit.Body.Trim(),User.FindFirstValue("webmaster_owner")!,ct);
        TempData["Success"]="Draft saved. Nothing was sent.";
        return RedirectToAction(nameof(Drafts));
    }
}
