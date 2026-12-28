using Microsoft.AspNetCore.Http;
using AskPearlsCS_PORTAL.app_Utility;

static void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException(description);
    Console.WriteLine($"PASS: {description}");
}

var context = new DefaultHttpContext();
context.Request.PathBase = "/portal";
context.Request.Path = "/Home/Index";
context.Request.Headers["Accept"] = "text/html,application/xhtml+xml";
context.TraceIdentifier = "<sensitive-looking-identifier>";
Check(PortalFriendlyErrors.IsBrowserDocument(context.Request), "HTML navigation recognized");
context.Request.Path = "/Account/Api/subscription/current";
Check(!PortalFriendlyErrors.IsBrowserDocument(context.Request), "Portal API is not HTML");
context.Request.Path = "/api/auth/me";
Check(!PortalFriendlyErrors.IsBrowserDocument(context.Request), "Root API is not HTML");
context.Request.Path = "/Home/Index";
context.Request.Headers["X-Requested-With"] = "XMLHttpRequest";
Check(!PortalFriendlyErrors.IsBrowserDocument(context.Request), "AJAX is not HTML");
context.Request.Headers.Remove("X-Requested-With");
context.Request.Headers["Accept"] = "application/json";
Check(!PortalFriendlyErrors.IsBrowserDocument(context.Request), "JSON is not HTML");
context.Request.Headers["Accept"] = "text/html";
context.Request.Headers["Sec-Fetch-Dest"] = "image";
Check(!PortalFriendlyErrors.IsBrowserDocument(context.Request), "Subresource is not HTML");
context.Request.Headers.Remove("Sec-Fetch-Dest");

var cancel = PortalFriendlyErrors.Page(context, 200, signIn: true, cancelled: true);
Check(cancel.StatusCode == 200 && cancel.Content!.Contains("Sign-in cancelled"), "Cancellation is normal");
Check(cancel.Content!.Contains("href=\"/portal/Home/GoogleLogin\""), "Retry respects PathBase");
Check(!cancel.Content.Contains("Reference:"), "Cancellation does not display an error reference");
var error = PortalFriendlyErrors.Page(context, 500);
Check(error.StatusCode == 500 && error.Content!.Contains("Something went wrong"), "500 retains status");
Check(!error.Content!.Contains("<sensitive-looking-identifier>") &&
    error.Content.Contains("&lt;sensitive-looking-identifier&gt;"), "Reference is HTML encoded");
Check(PortalFriendlyErrors.Page(context, 404).Content!.Contains("PAGE NOT FOUND"), "404 content");
Check(context.Response.Headers["Cache-Control"].ToString().Contains("no-store"), "No caching");
context.Request.QueryString = new QueryString("?ref=not-a-guid");
Check(PortalFriendlyErrors.GetSignInReference(context.Request) is null, "Invalid reference rejected");
var reference = Guid.NewGuid().ToString("N");
context.Request.QueryString = new QueryString("?ref=" + reference);
Check(PortalFriendlyErrors.GetSignInReference(context.Request) == reference, "Safe reference preserved");

context.Response.Body = new MemoryStream();
await PortalFriendlyErrors.WritePageAsync(context, 503);
Check(context.Response.StatusCode == 503 && context.Response.Body.Length > 0, "503 HTML response");
Console.WriteLine("All Portal friendly-error helper checks passed.");
