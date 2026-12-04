using Microsoft.AspNetCore.RateLimiting;
using SmartNetwork;
var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true).AddEnvironmentVariables().AddCommandLine(args);
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddSingleton<Store>();
builder.Services.AddAuthentication("Cookies").AddCookie("Cookies",o=>{
 o.Events.OnValidatePrincipal=context=>{
     var name=context.Principal?.Identity?.Name;
     if(name==null || !Access.IsManager(context.HttpContext.RequestServices.GetRequiredService<Store>(),builder.Configuration,name))context.RejectPrincipal();
     return Task.CompletedTask;
 };
 o.LoginPath="/login";o.Cookie.HttpOnly=true;o.Cookie.SameSite=SameSiteMode.Strict;o.ExpireTimeSpan=TimeSpan.FromHours(4);
});
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddRateLimiter(o=>o.AddFixedWindowLimiter("login",l=>{l.PermitLimit=20;l.Window=TimeSpan.FromMinutes(1);}));
builder.Services.AddHostedService<MonitorService>();
builder.Services.AddHostedService<HotspotDiscovery>();
builder.Services.AddHostedService<HostSecurity>();
builder.Services.AddHostedService<OperationsWorker>();
builder.Services.AddSingleton<HostMetrics>();
builder.Services.AddHostedService<HostMetrics>(s=>s.GetRequiredService<HostMetrics>());
var app = builder.Build();
app.UseStaticFiles();
app.Use(async (context,next) =>
{
    await next();
    var address=context.Connection.RemoteIpAddress;
    if(address is null || !HttpMethods.IsGet(context.Request.Method) ||
       context.Response.StatusCode!=200 ||
       context.Response.ContentType?.StartsWith("text/html",StringComparison.OrdinalIgnoreCase)!=true)
        return;

    if(address.IsIPv4MappedToIPv6) address=address.MapToIPv4();
    if(System.Net.IPAddress.IsLoopback(address)) return;
    try
    {
        var store=context.RequestServices.GetRequiredService<Store>();
        await ClientVisit.Record(store,address,context.Request.Headers.UserAgent.ToString());
    }
    catch(Microsoft.Data.SqlClient.SqlException ex)
    {
        app.Logger.LogWarning(ex,"Không thể ghi nhận lượt truy cập SmartNetwork.");
    }
});
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.UseAntiforgery();
app.MapAccess();
app.MapRazorComponents<App>()
   .AddInteractiveServerRenderMode()
   .RequireAuthorization(policy => policy.RequireRole("Admin"));
app.Run();
