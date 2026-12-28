using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace AskPearlsCS_PORTAL.app_Utility;

// Self-contained fallback: no Razor layout, database, session, or API dependencies.
internal static class PortalFriendlyErrors
{
    internal const string CancelledPath = "/status/sign-in-cancelled";
    internal const string FailedPath = "/status/sign-in-failed";

    internal static bool IsBrowserDocument(HttpRequest request)
    {
        var path = request.Path.Value ?? "";
        if (path.Split('/', StringSplitOptions.RemoveEmptyEntries)
                .Any(segment => segment.Equals("api", StringComparison.OrdinalIgnoreCase)))
            return false;

        if (string.Equals(request.Headers["X-Requested-With"].ToString(),
                "XMLHttpRequest", StringComparison.OrdinalIgnoreCase))
            return false;

        var destination = request.Headers["Sec-Fetch-Dest"].ToString();
        if (!string.IsNullOrEmpty(destination) &&
            !destination.Equals("document", StringComparison.OrdinalIgnoreCase) &&
            !destination.Equals("iframe", StringComparison.OrdinalIgnoreCase))
            return false;

        var accept = request.Headers["Accept"].ToString();
        return !accept.Contains("json", StringComparison.OrdinalIgnoreCase) &&
            (accept.Contains("text/html", StringComparison.OrdinalIgnoreCase) ||
             accept.Contains("application/xhtml+xml", StringComparison.OrdinalIgnoreCase));
    }

    internal static async Task WriteUnhandledAsync(HttpContext context)
    {
        var status = StatusCodes.Status500InternalServerError;
        if (IsBrowserDocument(context.Request))
        {
            await WritePageAsync(context, status);
            return;
        }

        context.Response.Headers["Cache-Control"] = "no-store";
        context.Response.StatusCode = status;
        if (HttpMethods.IsHead(context.Request.Method))
            return;

        // No exception details or provider tokens in the client response.
        await Results.Problem(
            title: "An unexpected error occurred.",
            statusCode: status,
            extensions: new Dictionary<string, object?>
            {
                ["traceId"] = context.TraceIdentifier
            }).ExecuteAsync(context);
    }

    internal static string? GetSignInReference(HttpRequest request) =>
        Guid.TryParseExact(request.Query["ref"].ToString(), "N", out var reference)
            ? reference.ToString("N")
            : null;

    internal static async Task WritePageAsync(HttpContext context, int status,
        bool signIn = false, bool cancelled = false, string? referenceId = null)
    {
        var page = Page(context, status, signIn, cancelled, referenceId);
        context.Response.StatusCode = status;
        context.Response.ContentType = page.ContentType;
        context.Response.ContentLength = null;
        if (!HttpMethods.IsHead(context.Request.Method))
            await context.Response.WriteAsync(page.Content!, context.RequestAborted);
    }

    internal static ContentResult Page(HttpContext context, int status,
        bool signIn = false, bool cancelled = false, string? referenceId = null)
    {
        context.Response.Headers["Cache-Control"] = "no-store, no-cache, max-age=0";
        context.Response.Headers["Pragma"] = "no-cache";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers["Content-Security-Policy"] =
            "default-src 'none'; style-src 'self' 'unsafe-inline'; img-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

        (string label, string title, string message) = cancelled
            ? ("SIGN-IN CANCELLED", "Sign-in cancelled",
                "You can sign in with Google again whenever you're ready.")
            : signIn
                ? ("SIGN-IN UNAVAILABLE", "We couldn't sign you in",
                    "Please try signing in again. If the problem continues, try again later.")
                : status switch
                {
                    401 => ("SIGN-IN REQUIRED", "Please sign in",
                        "You need to sign in to access this page."),
                    403 => ("ACCESS RESTRICTED", "You don't have access to this page",
                        "Return to AskPearls to continue."),
                    404 => ("PAGE NOT FOUND", "We couldn't find that page",
                        "The page may have moved or the address may be incorrect."),
                    429 => ("TOO MANY REQUESTS", "Please wait a moment",
                        "Give us a little time, then try again."),
                    503 => ("TEMPORARILY UNAVAILABLE", "We'll be back shortly",
                        "AskPearls is temporarily unavailable. Please try again in a few minutes."),
                    >= 500 => ("TEMPORARY ERROR", "Something went wrong",
                        "We couldn't complete your request right now. Please try again later."),
                    _ => ("REQUEST UNSUCCESSFUL", "We couldn't complete your request",
                        "Return to AskPearls or try again later.")
                };

        var encode = HtmlEncoder.Default;
        var home = encode.Encode(context.Request.PathBase.Add(new PathString("/")).ToUriComponent());
        var google = encode.Encode(context.Request.PathBase.Add(new PathString("/Home/GoogleLogin")).ToUriComponent());
        // Use the existing shared AskPearls brand assets, including IIS virtual directories.
        string Asset(string path) =>
            encode.Encode(context.Request.PathBase.Add(new PathString(path)).ToUriComponent());

        var logo = Asset("/app_img/img_logo_color.png");
        var uniformExact = Asset("/app_page_css/askpearls_uniform_exact.css");
        var uniformBrand = Asset("/app_page_css/askpearls_uniform_brand.css");
        var primaryUrl = signIn || status == 401 ? google : home;
        var primaryLabel = signIn || status == 401 ? "Sign in with Google" : "Back to AskPearls";
        var secondary = signIn || status == 401
            ? $"""<a class="secondary" href="{home}">Back to AskPearls</a>"""
            : "";
        var reference = cancelled ? "" :
            $"""<p class="reference">Reference: {encode.Encode(referenceId ?? context.TraceIdentifier)}</p>""";

        var html = $$"""
            <!DOCTYPE html>
            <html lang="en" data-theme="dark">
            <head>
                <meta charset="utf-8">
                <meta name="viewport" content="width=device-width, initial-scale=1">
                <meta name="robots" content="noindex, nofollow">
                <title>{{encode.Encode(title)}} | AskPearls</title>
                <style>
                    * { box-sizing: border-box; }
                    html { color-scheme: dark; }
                    body { margin: 0; min-height: 100vh; display: flex; flex-direction: column;
                        background: radial-gradient(ellipse at 50% 25%, #12372f 0%, #091713 64%);
                        color: #edf9f4; font: 16px/1.55 system-ui, -apple-system, "Segoe UI", sans-serif; }
                    /* Inline fallback matches the shared brand if a stylesheet is unavailable. */
                    header.atelier-header { width: 100%; height: 76px; min-height: 76px;
                        flex: 0 0 76px; padding: 0 20px; display: flex; align-items: center;
                        background: #071713; border-bottom: 1px solid #24434a; }
                    .ap-uniform-brand { display: inline-flex; flex: 0 0 auto; align-items: center;
                        gap: 10px; margin: 0; padding: 0; text-decoration: none; white-space: nowrap;
                        font-family: "Segoe UI", Arial, sans-serif; }
                    .ap-uniform-brand > img { display: block; width: 49px; height: 49px;
                        min-width: 49px; max-width: 49px; flex: 0 0 49px;
                        margin: 0; padding: 0; object-fit: contain; }
                    .ap-uniform-copy { display: flex; flex-direction: column; justify-content: center;
                        align-items: flex-start; gap: 3px; margin: 0; padding: 0; }
                    .ap-uniform-name { display: block; margin: 0; padding: 0;
                        font-family: "Segoe UI", Arial, sans-serif; font-size: 25px;
                        font-weight: 700; letter-spacing: -1px; line-height: 1.05; color: #f4faf7; }
                    .ap-uniform-name .ap-uniform-accent { color: #16866F; }
                    .ap-uniform-slogan { display: block; margin: 0; padding: 0;
                        font-family: "Segoe UI", Arial, sans-serif; font-size: 10px;
                        font-weight: 500; line-height: 1.2; letter-spacing: 0; color: #b4c9c0; }
                    main { flex: 1; display: grid; place-items: center; padding: 24px 20px 48px; }
                    .panel { width: min(100%, 600px); background: #10241e; border: 1px solid #2d4a40;
                        border-radius: 24px; padding: clamp(28px, 7vw, 56px);
                        box-shadow: 0 22px 80px #0005; }
                    .symbol { width: 54px; height: 54px; border: 1px solid #287b63; border-radius: 16px;
                        display: grid; place-items: center; margin-bottom: 24px; background: #123c31;
                        color: #6ee7b7; font-size: 28px; font-weight: 700; }
                    .label { color: #70dcb9; font-size: 12px; font-weight: 750; letter-spacing: .09em; }
                    h1 { font-size: clamp(27px, 6vw, 40px); line-height: 1.12; margin: 12px 0 16px;
                        letter-spacing: -.045em; }
                    .message { color: #b9d1c8; margin: 0 0 30px; }
                    .actions { display: flex; flex-wrap: wrap; gap: 12px; }
                    .actions a { display: inline-flex; justify-content: center; align-items: center;
                        padding: 12px 18px; border-radius: 10px; font-weight: 700; text-decoration: none;
                        min-height: 46px; text-align: center; }
                    .primary { background: #2dd4a8; color: #05291d; }
                    .primary:hover { background: #69e8c6; }
                    .secondary { border: 1px solid #41695b; color: #d8eee6; }
                    .secondary:hover { background: #19382d; }
                    a:focus-visible { outline: 3px solid #9cfce0; outline-offset: 4px; }
                    .reference { color: #9bb6ac; font-size: 12px; overflow-wrap: anywhere;
                        margin: 28px 0 0; }
                    footer { text-align: center; color: #9bb6ac; font-size: 13px; padding: 20px; }
                    @media (max-width: 430px) { .actions { flex-direction: column; } .actions a { width: 100%; } }
                </style>
                <link rel="stylesheet" href="{{uniformExact}}">
                <link rel="stylesheet" href="{{uniformBrand}}">
            </head>
            <body>
                <header class="atelier-header">
                    <a class="atelier-brand ap-uniform-brand" href="{{home}}" aria-label="AskPearls home">
                        <img src="{{logo}}" alt="" width="49" height="49">
                        <span class="ap-uniform-copy">
                            <strong class="ap-uniform-name">Ask<span class="ap-uniform-accent">Pearls</span></strong>
                            <small class="ap-uniform-slogan">Capture. Engage. Convert.</small>
                        </span>
                    </a>
                </header>
                <main>
                    <section class="panel" aria-labelledby="page-title">
                        <div class="symbol" aria-hidden="true">{{(cancelled ? "↶" : "!")}}</div>
                        <div class="label">{{encode.Encode(label)}}</div>
                        <h1 id="page-title">{{encode.Encode(title)}}</h1>
                        <p class="message">{{encode.Encode(message)}}</p>
                        <div class="actions">
                            <a class="primary" href="{{primaryUrl}}">{{primaryLabel}}</a>
                            {{secondary}}
                        </div>
                        {{reference}}
                    </section>
                </main>
                <footer>AskPearls™ · Capture. Engage. Convert.</footer>
            </body>
            </html>
            """;

        return new ContentResult
        {
            Content = html,
            ContentType = "text/html; charset=utf-8",
            StatusCode = status
        };
    }
}
