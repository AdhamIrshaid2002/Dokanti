using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.DataProtection;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);
var dataDir = Path.GetFullPath(builder.Configuration["Dokanti:DataDirectory"] ?? Path.Combine(builder.Environment.ContentRootPath, "App_Data"));
Directory.CreateDirectory(dataDir);
builder.Services.AddSingleton(new DokantiStore(dataDir, builder.Configuration["Dokanti:AdminPassword"]));
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataDir, "keys"))).SetApplicationName("DokantiAccounts");
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o => {
    o.Cookie.Name = "Dokanti.Session"; o.Cookie.HttpOnly = true; o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest; o.ExpireTimeSpan = TimeSpan.FromHours(12); o.SlidingExpiration = true;
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
    o.Events.OnValidatePrincipal = async c => {
        var store = c.HttpContext.RequestServices.GetRequiredService<DokantiStore>();
        if (store.Current(c.Principal) is null) { c.RejectPrincipal(); await c.HttpContext.SignOutAsync(); }
    };
});
builder.Services.AddAuthorization(o => { o.AddPolicy("Admin", p => p.RequireRole("Admin")); o.AddPolicy("Owner", p => p.RequireRole("Owner")); });
builder.Services.AddRateLimiter(o => {
    o.RejectionStatusCode = 429;
    o.AddPolicy("login", c => RateLimitPartition.GetFixedWindowLimiter(c.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 8, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.AddControllersWithViews();
var app = builder.Build();
app.Use(async (c, next) => {
    // HTTP is acceptable only for localhost development. Hosted deployments must use HTTPS.
    if (!c.Request.IsHttps && !(c.Request.Host.Host is "localhost" or "127.0.0.1" or "[::1]" or "::1") || !c.Request.IsHttps && (c.Connection.RemoteIpAddress is null || !System.Net.IPAddress.IsLoopback(c.Connection.RemoteIpAddress)) ) { c.Response.StatusCode = 400; await c.Response.WriteAsync("HTTPS required"); return; }
    c.Response.Headers["X-Content-Type-Options"] = "nosniff";
    c.Response.Headers["Referrer-Policy"] = "no-referrer";
    c.Response.Headers["Content-Security-Policy"] = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
    if (c.Request.Path.StartsWithSegments("/api")) {
        c.Response.Headers["Cache-Control"] = "no-store";
        // Browser cross-origin requests cannot set this header without a successful CORS preflight.
        if (!HttpMethods.IsGet(c.Request.Method) && c.Request.Headers["X-Dokanti-Request"] != "1") { c.Response.StatusCode = 403; return; }
    }
    await next();
});
app.UseDefaultFiles(); app.UseStaticFiles(new StaticFileOptions { OnPrepareResponse = c => c.Context.Response.Headers["Cache-Control"] = "no-cache" });
app.UseRouting(); app.UseRateLimiter(); app.UseAuthentication(); app.UseAuthorization();
var api = app.MapGroup("/api");
api.MapPost("/login", async (LoginRequest input, HttpContext ctx, DokantiStore store) => {
    var user = store.Authenticate(input.Username, input.Password);
    if (user is null) return Results.Json(new { error = "اسم المستخدم أو كلمة المرور غير صحيحة، أو الحساب موقوف." }, statusCode: 401);
    var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Name, user.Username), new Claim(ClaimTypes.Role, user.Role), new Claim("stamp", user.Stamp) }, CookieAuthenticationDefaults.AuthenticationScheme);
    await ctx.SignInAsync(new ClaimsPrincipal(identity)); return Results.Ok(user.Public());
}).RequireRateLimiting("login");
api.MapGet("/me", (HttpContext ctx, DokantiStore store) => store.Current(ctx.User) is { } u ? Results.Ok(u.Public()) : Results.Unauthorized()).RequireAuthorization();
api.MapPost("/logout", async (HttpContext ctx) => { await ctx.SignOutAsync(); return Results.Ok(); });
api.MapPost("/password", async (PasswordRequest input, HttpContext ctx, DokantiStore store) => {
    var result = store.ChangePassword(ctx.User, input);
    if (result is not null) return Results.BadRequest(new { error = result });
    await ctx.SignOutAsync(); return Results.Ok();
}).RequireAuthorization("Admin");
var admin = api.MapGroup("/admin").RequireAuthorization("Admin");
admin.MapGet("/shops", (HttpContext ctx, DokantiStore store) => store.IsAdmin(ctx.User) ? Results.Ok(store.ListShops()) : Results.Unauthorized());
admin.MapPost("/shops", (CreateShopRequest input, HttpContext ctx, DokantiStore store) => store.IsAdmin(ctx.User) ? store.CreateShop(input) : Results.Unauthorized());
admin.MapPost("/shops/{id:guid}/enabled", (Guid id, EnabledRequest input, HttpContext ctx, DokantiStore store) => store.IsAdmin(ctx.User) ? store.SetEnabled(id,input.Enabled) : Results.Unauthorized());
admin.MapPost("/shops/{id:guid}/password", (Guid id, ResetRequest input, HttpContext ctx, DokantiStore store) => store.IsAdmin(ctx.User) ? store.ResetPassword(id,input.Password) : Results.Unauthorized());
admin.MapGet("/shops/{id:guid}/settings", (Guid id, HttpContext ctx, DokantiStore store) => store.IsAdmin(ctx.User) ? store.GetShopSettings(id) : Results.Unauthorized());
admin.MapPost("/shops/{id:guid}/settings", (Guid id, ShopSettingsRequest input, HttpContext ctx, DokantiStore store) => store.IsAdmin(ctx.User) ? store.SetShopSettings(id,input) : Results.Unauthorized());
admin.MapPost("/shops/{id:guid}/backup", (Guid id, HttpContext ctx, DokantiStore store) => store.IsAdmin(ctx.User) ? store.BackupShop(id) : Results.Unauthorized());
var shop = api.MapGroup("/shop").RequireAuthorization("Owner");
shop.MapGet("/state", (HttpContext ctx, DokantiStore store) => store.GetState(ctx.User));
shop.MapPut("/state", (SaveRequest input, HttpContext ctx, DokantiStore store) => store.SaveState(ctx.User,input));
app.MapControllers();
app.Run();
