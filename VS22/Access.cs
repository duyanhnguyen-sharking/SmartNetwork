using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using System.Security.Claims;
using System.Net;
using System.Text.Encodings.Web;
namespace SmartNetwork;
public static class Access
{
    public static void MapAccess(this WebApplication app)
    {
        const string path = "/login";
        app.MapGet(path, (HttpContext ctx, Store db, IAntiforgery csrf) =>
        {
            db.Init();
            var first = Empty(db);
            var title = first ? "Tạo quản trị viên đầu tiên" : "Đăng nhập";
            var token = csrf.GetAndStoreTokens(ctx);
            var error = ctx.Request.Query.ContainsKey("error") ? "<p role='alert'>Kiểm tra tài khoản, mật khẩu và quyền thiết lập trên máy chủ.</p>" : "";
            return Results.Content($"""
            <!doctype html><html lang="vi"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>{title} · Giám sát mạng nội bộ</title><link rel="icon" type="image/png" href="/academy.png"><link rel="stylesheet" href="/site.css?v=dashboard-3">
            <body class="signin portal"><header class="portal-brand"><img src="/academy.png" alt="" width="66" height="66"><strong>Giám sát mạng nội bộ</strong><span>Học viện An ninh nhân dân</span><img class="portal-campus" src="/campus.svg" alt=""></header><main class="login"><small>QUẢN LÝ MẠNG KHUÔN VIÊN</small><h1>{title}</h1><section><form method="post" action="{path}">
            <input type="hidden" name="{token.FormFieldName}" value="{HtmlEncoder.Default.Encode(token.RequestToken!)}">
            <label>Tên tài khoản<input name="user" required maxlength="80" autocomplete="username"></label>
            <label>Mật khẩu<input type="password" name="password" required autocomplete="{(first?"new-password":"current-password")}"></label>
            {(first?"<p>Thiết lập trên máy chủ với mật khẩu từ 12 ký tự.</p>":"")}{error}<button>{title}</button></form></section></main></body></html>
            ""","text/html; charset=utf-8");
        }).AllowAnonymous();
        app.MapPost(path, async (HttpContext ctx, Store db, IAntiforgery csrf) =>
        {
            if(!await csrf.IsRequestValidAsync(ctx))return Results.BadRequest();
            var form=await ctx.Request.ReadFormAsync();
            var user=form["user"].ToString().Trim();
            var password=form["password"].ToString();
            if(user.Length is 0 or >80 || password.Length is 0 or >256)return Results.Redirect(path+"?error");
            db.Init();
            var browserCookie = ctx.Request.IsHttps ? "__Host-SmartNetworkBrowser" : "SmartNetworkBrowser";
            if (!Guid.TryParseExact(ctx.Request.Cookies[browserCookie], "N", out var browserId))
                browserId = Guid.NewGuid();
            var userAgent = ctx.Request.Headers.UserAgent.ToString();
            userAgent = userAgent[..Math.Min(userAgent.Length, 512)];
            object sourceIP = (object?)ctx.Connection.RemoteIpAddress?.ToString() ?? DBNull.Value;
            void RememberBrowser() => ctx.Response.Cookies.Append(browserCookie, browserId.ToString("N"), new CookieOptions
            {
                HttpOnly = true, Secure = ctx.Request.IsHttps, SameSite = SameSiteMode.Strict,
                Path = "/", MaxAge = TimeSpan.FromDays(90)
            });
            if(Empty(db) && ctx.Connection.RemoteIpAddress is {} ip && IPAddress.IsLoopback(ip) && password.Length>=12 && (string.IsNullOrWhiteSpace(app.Configuration["SmartNetwork:ManagerUsername"]) || string.Equals(user,app.Configuration["SmartNetwork:ManagerUsername"]?.Trim(),StringComparison.OrdinalIgnoreCase)))
                db.Run("INSERT Accounts SELECT @p0,@p1,'Admin' WHERE NOT EXISTS(SELECT 1 FROM Accounts WITH(UPDLOCK,HOLDLOCK))",user,Hash(user,password));
            var account=db.Read("SELECT PasswordHash,Role FROM Accounts WHERE Username=@p0 AND Role='Admin'",r=>(Hash:r.GetString(0),Role:r.GetString(1)),user).SingleOrDefault();
            if(!IsManager(db,ctx.RequestServices.GetRequiredService<IConfiguration>(),user) || account.Hash==null || new PasswordHasher<string>().VerifyHashedPassword(user,account.Hash,password)==PasswordVerificationResult.Failed)return Results.Redirect(path+"?error");
            var identity=new ClaimsIdentity(new[]{new Claim(ClaimTypes.Name,user),new Claim(ClaimTypes.Role,account.Role)},CookieAuthenticationDefaults.AuthenticationScheme);
            db.Run("INSERT AuditLog(Username,Action,BrowserId,SourceIP,UserAgent) VALUES(@p0,N'Đăng nhập',@p1,@p2,@p3)",user,browserId,sourceIP,userAgent);
            RememberBrowser();
            await ctx.SignInAsync(new ClaimsPrincipal(identity));
            return Results.Redirect("/");
        }).AllowAnonymous().RequireRateLimiting("login");
        app.MapPost("/logout",async(HttpContext ctx,IAntiforgery csrf)=>{
            if(!await csrf.IsRequestValidAsync(ctx))return Results.BadRequest();
            await ctx.SignOutAsync();return Results.Redirect("/login");
        }).RequireAuthorization();
    }
    public static bool IsManager(Store db,IConfiguration config,string user){
        var manager=config["SmartNetwork:ManagerUsername"];
        return db.Read("SELECT CASE WHEN EXISTS(SELECT 1 FROM Accounts WHERE Username=@p0 AND Role='Admin' AND ((@p1=N'' AND (SELECT COUNT(*) FROM Accounts WHERE Role='Admin')=1) OR Username=@p1)) THEN 1 ELSE 0 END",r=>r.GetInt32(0),user,manager?.Trim()??"").Single()==1;
    }
    static bool Empty(Store db)=>db.Read("SELECT COUNT(*) FROM Accounts",r=>r.GetInt32(0)).Single()==0;
    public static string Hash(string user,string password)=>new PasswordHasher<string>().HashPassword(user,password);
}




