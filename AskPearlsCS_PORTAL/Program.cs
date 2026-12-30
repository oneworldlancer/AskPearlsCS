using AskPearlsCS_Maintenance;

using AskPearlsCS_DOMAIN.app_Identity;

using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;

using AskPearlsCS_PORTAL.app_Utility;
using AskPearlsCS_DOMAIN.app_Service;
using AskPearlsCS_BLL.app_Service;
using AskPearlsCS_DAL.app_Repository;
using AskPearlsCS_DAL.DBContext;

var builder = WebApplication.CreateBuilder(args);


// ============================================================
// 1. DATABASE CONTEXTS
// ============================================================

// Application database for DAL repositories
builder.Services.AddDbContext<DBContextModel>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("ASKPEARLSDB")
    )
);

// Identity database
builder.Services.AddDbContext<AppCore_DBContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("ASKPEARLSDB")
    )
);


// ============================================================
// 2. ASP.NET CORE IDENTITY
// ============================================================

builder.Services
    .AddIdentity<AppCore_IdentityUser, AppCore_IdentityRole>(
        options =>
        {
            options.User.RequireUniqueEmail = true;
        })
    .AddEntityFrameworkStores<AppCore_DBContext>()
    .AddDefaultTokenProviders();


// ============================================================
// 3. AUTHENTICATION COOKIE
// ============================================================

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = ".AskPearls.Portal.Auth";

    // Authentication ticket lifetime: 10 hours
    options.ExpireTimeSpan = TimeSpan.FromHours(10);

    // Renew the authentication ticket during eligible requests
    options.SlidingExpiration = true;

    // Authentication routes
    options.LoginPath = "/Home/Index";

    // Secure cookie configuration
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
});


// ============================================================
// 4. GOOGLE OAUTH AUTHENTICATION
// ============================================================

builder.Services
    .AddAuthentication()
    .AddGoogle(options =>
    {
        options.ClientId =
            builder.Configuration["GoogleOAuth:ClientId"]!;

        options.ClientSecret =
            builder.Configuration["GoogleOAuth:ClientSecret"]!;

        options.SignInScheme = IdentityConstants.ExternalScheme;

        options.SaveTokens = true;

        // A declined Google consent screen is an expected outcome, not a crash.
        options.Events.OnAccessDenied = context =>
        {
            context.HandleResponse();
            context.Response.Headers["Cache-Control"] = "no-store";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            context.Response.Redirect(context.Request.PathBase
                .Add(new PathString(PortalFriendlyErrors.CancelledPath)).ToUriComponent());
            return Task.CompletedTask;
        };

        // Correlation failures and other remote authentication failures are distinct.
        options.Events.OnRemoteFailure = context =>
        {
            context.HandleResponse();
            var reference = Guid.NewGuid().ToString("N");
            // Classify provider failures without logging raw exception messages,
            // OAuth response bodies, authorization codes, cookies or tokens.
            var failureReason = "Unknown";

            for (var error = context.Failure;
                 error is not null;
                 error = error.InnerException)
            {
                var message = error.Message.ToLowerInvariant();

                failureReason = message switch
                {
                    var m when m.Contains("invalid_client")
                        => "InvalidClient",
                    var m when m.Contains("invalid_grant")
                        => "InvalidGrant",
                    var m when m.Contains("redirect_uri_mismatch")
                        => "RedirectUriMismatch",
                    var m when m.Contains("unauthorized_client")
                        => "UnauthorizedClient",
                    var m when m.Contains("invalid_request")
                        => "InvalidRequest",
                    var m when m.Contains("correlation")
                        => "CorrelationFailure",
                    var m when m.Contains("oauth state") ||
                               m.Contains("unprotect")
                        => "StateOrDataProtectionFailure",
                    var m when m.Contains("code was not found") ||
                               m.Contains("authorization code is missing")
                        => "MissingAuthorizationCode",
                    var m when m.Contains("token endpoint")
                        => "TokenEndpointFailure",
                    var m when m.Contains("user information") ||
                               m.Contains("userinfo")
                        => "UserInfoEndpointFailure",
                    _ when error is System.Security.Authentication.AuthenticationException
                        => "TlsAuthenticationFailure",
                    _ when error is System.Net.Http.HttpRequestException
                        => "HttpRequestFailure",
                    _ when error is System.OperationCanceledException
                        => "RequestCancelledOrTimedOut",
                    _ => "Unknown"
                };

                if (failureReason != "Unknown")
                    break;
            }

            context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                .CreateLogger("AskPearls.GoogleSignIn")
                .LogWarning(
                    "Google remote sign-in failed. Reason: {Reason}; " +
                    "ExceptionType: {ExceptionType}; Reference: {Reference}; Trace: {TraceId}",
                    failureReason,
                    context.Failure?.GetType().Name ?? "None",
                    reference,
                    context.HttpContext.TraceIdentifier);
            context.Response.Headers["Cache-Control"] = "no-store";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            context.Response.Redirect(context.Request.PathBase
                .Add(new PathString(PortalFriendlyErrors.FailedPath)).ToUriComponent() +
                "?ref=" + reference);
            return Task.CompletedTask;
        };

        options.Events.OnCreatingTicket = context =>
        {
            var response = context.TokenResponse.Response;

            if (response is not null &&
                response.RootElement.TryGetProperty(
                    "id_token",
                    out var tokenElement))
            {
                var idToken = tokenElement.GetString();

                if (!string.IsNullOrWhiteSpace(idToken))
                {
                    var tokens = context.Properties
                        .GetTokens()
                        .ToList();

                    tokens.RemoveAll(
                        token => token.Name == "id_token"
                    );

                    tokens.Add(new AuthenticationToken
                    {
                        Name = "id_token",
                        Value = idToken
                    });

                    context.Properties.StoreTokens(tokens);
                }
            }

            return Task.CompletedTask;
        };
    });


// ============================================================
// 5. USER CONTEXT AND APPLICATION SERVICES
// ============================================================

builder.Services.AddHttpContextAccessor();

builder.Services.AddScoped<
    ICurrentUserContext_Service,
    CurrentUserContext_Service>();

builder.Services.AddScoped<
    ICurrentUser_Service,
    CurrentUser_Service>();

builder.Services.AddScoped<
    ICurrentUser_Repository,
    CurrentUser_Repository>();

builder.Services.AddScoped<
    IApiJwtToken_Service,
    ApiJwtToken_Service>();

builder.Services.AddScoped<ApiAccessTokenService>();
// The trusted Portal authentication callback creates sign-in notifications.
builder.Services.AddScoped<INotification_Repository, Notification_Repository>();
builder.Services.AddScoped<INotification_Service, Notification_Service>();


// ============================================================
// 6. ANTIFORGERY
// ============================================================

builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "RequestVerificationToken";
});


// ============================================================
// 7. HTTP CLIENT FOR ASKPEARLS API
// ============================================================

builder.Services
    .AddHttpClient("AskPearlsWidgetApi", client =>
    {
        client.Timeout = TimeSpan.FromSeconds(60);
    })
    .ConfigurePrimaryHttpMessageHandler(() =>
        new HttpClientHandler
        {
            AllowAutoRedirect = false
        });


// ============================================================
// 8. MVC
// ============================================================

// Database-controlled maintenance mode (read-only status lookup).
builder.Services.AddScoped<IPortalStatus_Repository>(_ =>
    new PortalStatus_Repository(builder.Configuration.GetConnectionString("ASKPEARLSDB")));
builder.Services.AddScoped<IPortalStatus_Service, PortalStatus_Service>();

builder.Services.AddControllersWithViews();


// ============================================================
// 9. SESSION SUPPORT FOR iOwnerModel
// ============================================================

// In-memory session storage
builder.Services.AddDistributedMemoryCache();

builder.Services.AddSession(options =>
{
    // Session idle timeout: 10 hours
    options.IdleTimeout = TimeSpan.FromHours(10);

    options.Cookie.Name = ".AskPearls.Portal.Session";

    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;

    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
});


// ============================================================
// 10. BUILD APPLICATION
// ============================================================

var app = builder.Build();


// ============================================================
// 11. ERROR HANDLING AND HTTPS
// ============================================================

// Handle unexpected exceptions even in LOCAL QA. Keep technical details in logs.
// The standalone handler does not re-enter MVC or the maintenance middleware.
app.UseExceptionHandler(errorApp =>
    errorApp.Run(PortalFriendlyErrors.WriteUnhandledAsync));

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();

// Decorate only empty HTTP errors for browser documents; do not rewrite
// existing JSON, API responses, maintenance pages or static asset failures.
app.UseStatusCodePages(async statusContext =>
{
    var context = statusContext.HttpContext;
    if (PortalFriendlyErrors.IsBrowserDocument(context.Request))
        await PortalFriendlyErrors.WritePageAsync(context, context.Response.StatusCode);
});


// ============================================================
// 12. REQUEST PIPELINE
// ============================================================

app.UseRouting();

// Gate MVC requests, while leaving mapped static assets available.
app.UseMiddleware<PortalMaintenanceMiddleware>();

// Load ASP.NET Core Session
app.UseSession();

// Authenticate the logged-in user
app.UseAuthentication();

// Apply authorization
app.UseAuthorization();


// ============================================================
// 13. STATIC FILES
// ============================================================

app.MapStaticAssets();

// Clean URLs: never render the OAuth callback query or its protected state.
app.MapGet(PortalFriendlyErrors.CancelledPath, (HttpContext context) =>
    PortalFriendlyErrors.WritePageAsync(context, StatusCodes.Status200OK,
        signIn: true, cancelled: true)).AllowAnonymous();

app.MapGet(PortalFriendlyErrors.FailedPath, (HttpContext context) =>
    PortalFriendlyErrors.WritePageAsync(context, StatusCodes.Status400BadRequest,
        signIn: true,
        referenceId: PortalFriendlyErrors.GetSignInReference(context.Request))).AllowAnonymous();


// ============================================================
// 14. MVC ROUTES
// ============================================================

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();


// ============================================================
// 15. START APPLICATION
// ============================================================

app.Run();

