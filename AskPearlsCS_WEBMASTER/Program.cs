using System.Security.Claims;
using AskPearlsCS_BLL.app_Service;
using AskPearlsCS_DAL.app_Repository;
using AskPearlsCS_DOMAIN.app_Service;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

var builder=WebApplication.CreateBuilder(args);
const string scheme="WebmasterCookie";
bool IsOwner(ClaimsPrincipal? user)
{
    var subject=builder.Configuration["Webmaster:OwnerGoogleSubject"];
    return !string.IsNullOrWhiteSpace(subject) && user?.Identity?.IsAuthenticated==true &&
        string.Equals(user.FindFirstValue("webmaster_owner"),subject,StringComparison.Ordinal);
}
builder.Services.AddControllersWithViews(o=>o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
builder.Services.AddAntiforgery(o=>{o.Cookie.Name="__Host-AskPearls.Webmaster.Anti";o.Cookie.Path="/";o.Cookie.SecurePolicy=CookieSecurePolicy.Always;});
builder.Services.AddScoped<WebmasterOperations_Repository>(_=>new(
    builder.Configuration.GetConnectionString("ASKPEARLSDB") ?? throw new InvalidOperationException("Database connection not configured.")));
builder.Services.AddScoped<IWebmasterOperations,WebmasterOperations_Service>();
var auth=builder.Services.AddAuthentication(scheme).AddCookie(scheme,o=>{
    o.Cookie.Name="__Host-AskPearls.Webmaster";
    o.Cookie.Path="/";o.Cookie.HttpOnly=true;o.Cookie.SecurePolicy=CookieSecurePolicy.Always;
    o.Cookie.SameSite=SameSiteMode.Lax;o.ExpireTimeSpan=TimeSpan.FromMinutes(30);o.SlidingExpiration=false;
    o.LoginPath="/Account/Login";o.AccessDeniedPath="/Account/Login";
    o.Events.OnValidatePrincipal=async ctx=>{
        if(!IsOwner(ctx.Principal)){ctx.RejectPrincipal();await ctx.HttpContext.SignOutAsync(scheme);}
    };
});
var clientId=builder.Configuration["Authentication:Google:ClientId"];
var clientSecret=builder.Configuration["Authentication:Google:ClientSecret"];
if(!string.IsNullOrWhiteSpace(clientId)&&!string.IsNullOrWhiteSpace(clientSecret))
    auth.AddGoogle("Google",o=>{
        o.ClientId=clientId;o.ClientSecret=clientSecret;o.SignInScheme=scheme;
        o.CallbackPath="/signin-webmaster-google";o.SaveTokens=false;
        o.Events.OnCreatingTicket=ctx=>{
            var owner=builder.Configuration["Webmaster:OwnerGoogleSubject"];
            var id=ctx.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            if(string.IsNullOrWhiteSpace(owner)||!string.Equals(id,owner,StringComparison.Ordinal))
                throw new InvalidOperationException("Account is not authorized.");
            var identity=ctx.Identity ?? throw new InvalidOperationException("Missing identity.");
            identity.AddClaim(new Claim("webmaster_owner",id!));
            return Task.CompletedTask;
        };
        o.Events.OnRemoteFailure=ctx=>{ctx.HandleResponse();ctx.Response.Redirect("/Account/Login?denied=true");return Task.CompletedTask;};
    });
builder.Services.AddAuthorization(o=>o.FallbackPolicy=new AuthorizationPolicyBuilder(scheme)
    .RequireAuthenticatedUser().RequireAssertion(ctx=>IsOwner(ctx.User)).Build());
var app=builder.Build();
app.UseExceptionHandler("/Error");
if(!app.Environment.IsDevelopment())app.UseHsts();
app.UseHttpsRedirection();
app.Use(async (ctx,next)=>{
    ctx.Response.Headers["Cache-Control"]="no-store";
    ctx.Response.Headers["X-Content-Type-Options"]="nosniff";
    ctx.Response.Headers["X-Frame-Options"]="DENY";
    ctx.Response.Headers["X-Robots-Tag"]="noindex, nofollow";
    ctx.Response.Headers["Referrer-Policy"]="no-referrer";
    ctx.Response.Headers["Content-Security-Policy"]="default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self' https://accounts.google.com; object-src 'none'";
    await next();
});
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllerRoute("default","{controller=Home}/{action=Index}/{id?}");
app.Run();
