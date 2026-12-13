using System.Net;
using System.Net.Mail;
using System.Threading.RateLimiting;
using AskPearlsCS_LAUNCH.Models;
using AskPearlsCS_LAUNCH.Services;
using Microsoft.AspNetCore.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<EarlyAccessStore>();
builder.Services.AddSingleton<SubscriberNotifier>();
builder.Services.AddHttpClient<CountryLookupService>(client => client.Timeout = TimeSpan.FromSeconds(4));
builder.Services.AddRateLimiter(options => {
    options.RejectionStatusCode = 429;
    options.AddPolicy("early-access-submit", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions {
            PermitLimit = 5, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
        }));
    options.AddPolicy("early-access-count", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions {
            PermitLimit = 120, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
        }));
});
var app = builder.Build();
if (!app.Environment.IsDevelopment()) app.UseHsts();
app.UseHttpsRedirection();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.MapGet("/api/early-access/count", async (EarlyAccessStore store, IConfiguration config, HttpContext context, CancellationToken ct) => {
    context.Response.Headers.CacheControl = "no-store";
    var actual = await store.CountAsync(ct);
    var capacity = Math.Max(0, config.GetValue<int>("EarlyAccess:FoundingCapacity", 100));
    return Results.Ok(new { actualCount = actual, capacity, remaining = Math.Max(0, capacity - actual) });
}).RequireRateLimiting("early-access-count");
app.MapPost("/api/early-access", async (EarlyAccessRequest request, HttpContext context,
    EarlyAccessStore store, CountryLookupService countries, ILoggerFactory logs, SubscriberNotifier notifier, IConfiguration config, CancellationToken ct) => {
    context.Response.Headers.CacheControl = "no-store";
    var email = request.Email?.Trim();
    if (email is null || email.Length > 254 || !MailAddress.TryCreate(email, out var parsed) || parsed.Address != email)
        return Results.BadRequest(new { message = "Please enter a valid email address." });
    if (!request.Consent) return Results.BadRequest(new { message = "Please confirm your consent to receive updates." });
    try {
        var ip = context.Connection.RemoteIpAddress;
        if (ip?.IsIPv4MappedToIPv6 == true) ip = ip.MapToIPv4();
        var country = await countries.LookupAsync(ip, ct);
        var subscriber = new EarlyAccessSubscriber(Guid.NewGuid(), email, country.Name, country.Code,
            ip?.ToString(), DateTimeOffset.UtcNow, true, "coming-soon");
        var result = await store.AddAsync(subscriber, ct);
        var capacity = Math.Max(0, config.GetValue<int>("EarlyAccess:FoundingCapacity", 100));
        if (result.Added) await notifier.NotifyAsync(subscriber, result.Count, capacity);
        return Results.Ok(new { message = "Thank you! Your early access request has been received.", actualCount = result.Count, capacity, remaining = Math.Max(0, capacity - result.Count) });
    } catch (Exception ex) when (ex is not OperationCanceledException) {
        logs.CreateLogger("EarlyAccess").LogError(ex, "Unable to persist early access registration.");
        return Results.Json(new { message = "Unable to register right now. Please try again." }, statusCode: 500);
    }
}).RequireRateLimiting("early-access-submit").WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(8192));


// AskPearls Public Website Pages

foreach (var slug in new[]
{
    "pricing",
    "terms",
    "privacy",
    "refunds",
    "about",
    "contact"
})
{
    var file = Path.Combine(
        app.Environment.WebRootPath,
        slug + ".html"
    );

    app.MapGet(
        "/" + slug,
        () => Results.File(
            file,
            "text/html; charset=utf-8"
        )
    );
}

app.Run(); 