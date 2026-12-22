using AskPearlsCS_DOMAIN.app_Service;
using AskPearlsCS_BLL.app_Service;
using AskPearlsCS_DAL.app_Repository;
using AskPearlsCS_Maintenance;
var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Database-controlled maintenance mode (read-only status lookup).
builder.Services.AddScoped<IPortalStatus_Repository>(_ =>
    new PortalStatus_Repository(builder.Configuration.GetConnectionString("ASKPEARLSDB")));
builder.Services.AddScoped<IPortalStatus_Service, PortalStatus_Service>();

builder.Services.AddControllersWithViews();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

// Gate MVC requests, while leaving mapped static assets available.
app.UseMiddleware<PortalMaintenanceMiddleware>();

app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();

