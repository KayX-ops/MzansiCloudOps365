using System.Security.Claims;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using CloudOps.Application;
using CloudOps.Domain;
using CloudOps.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, WebRootPath = Path.Combine(AppContext.BaseDirectory,"wwwroot") });
// Fail closed if an older shared runtime is selected in place of the release packs.
foreach (var assembly in new[] { typeof(WebApplication).Assembly, typeof(IdentityOptions).Assembly })
{
    var version = System.Diagnostics.FileVersionInfo.GetVersionInfo(assembly.Location).ProductVersion?.Split('+')[0];
    if (!Version.TryParse(version, out var actual) || actual < new Version(10, 0, 16))
        throw new InvalidOperationException("The release requires ASP.NET Core and Identity 10.0.16 or later.");
}
builder.Services.AddProblemDetails();
builder.Services.AddHostedService<SocAuditWorker>();
builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddDbContext<FoundationDb>(o => o.UseSqlServer(DevCatalog.Connection(builder.Environment.ContentRootPath)).ReplaceService<Microsoft.EntityFrameworkCore.Infrastructure.IModelCustomizer, OperationsModel>());
builder.Services.AddScoped<IWorkspaceAccess, WorkspaceAccess>();
builder.Services.AddIdentityCore<Account>(o =>
{
    o.Password.RequiredLength = 14;
    o.Lockout.MaxFailedAccessAttempts = 5;
    o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
}).AddEntityFrameworkStores<FoundationDb>().AddSignInManager().AddDefaultTokenProviders();
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = Environment.GetEnvironmentVariable("MZANSI_PHASE2_TEST") == "1"
        ? "__Host-CloudOpsV2QA"
        : "__Host-CloudOpsV2";
    o.Cookie.HttpOnly = true;
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.ExpireTimeSpan = TimeSpan.FromMinutes(30);
    o.SlidingExpiration = false;
    // Check every request so revoked sessions cannot wait out a validation interval.
    // Do not renew the cookie here. Preserve the absolute 30-minute lifetime.
    o.Events.OnValidatePrincipal = async context =>
    {
        var manager = context.HttpContext.RequestServices.GetRequiredService<SignInManager<Account>>();
        if (await manager.ValidateSecurityStampAsync(context.Principal) is null)
        {
            context.RejectPrincipal();
            await manager.SignOutAsync();
        }
    };
    o.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    o.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("login", (HttpContext ctx) => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();
if (args.Contains("--init")) { await DevCatalog.Initialize(app.Services); return; }
app.UseExceptionHandler();
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers.ContentSecurityPolicy = "default-src 'self'; frame-ancestors 'none'; base-uri 'none'; object-src 'none'; form-action 'self'";
    ctx.Response.Headers.XContentTypeOptions = "nosniff";
    ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
    if (ctx.Request.Path.StartsWithSegments("/api"))
    {
        ctx.Response.Headers.CacheControl = "no-store";
        if (!ctx.Request.IsHttps) { ctx.Response.StatusCode = 400; return; }
        // A cross-origin browser cannot add this header without an approved CORS preflight.
        if (HttpMethods.IsPost(ctx.Request.Method) && ctx.Request.Headers["X-CloudOps-Request"] != "1")
        { ctx.Response.StatusCode = 403; return; }
    }
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapPost("/api/session", async (Login input, UserManager<Account> users, SignInManager<Account> signIn, FoundationDb db, HttpContext http, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(input.Username) || input.Username.Length > 256 ||
        string.IsNullOrEmpty(input.Password) || input.Password.Length > 256) return Results.BadRequest();
    var user = await users.FindByNameAsync(input.Username);
    var result = user == null ? SignInResult.Failed : await signIn.CheckPasswordSignInAsync(user, input.Password, true);
    if (result.Succeeded && user!.TwoFactorEnabled)
    {
        if (string.IsNullOrWhiteSpace(input.Code)) return Results.Ok(new { requiresCode = true });
        if (input.Code.Length > 64) return Results.BadRequest();
        result = await AccessHub.SecondFactor(users, user, input.Code.Trim(), input.Recovery);
    }
    var audit = db.AuthenticationEvents.Add(new AuthenticationEvent { UserId = user?.Id, OccurredAt = DateTimeOffset.UtcNow,
        Outcome = result.Succeeded ? "Succeeded" : result.IsLockedOut ? "LockedOut" : "Failed" });
    var memberships = user == null ? [] : await db.Memberships.Where(m => m.UserId == user.Id).Select(m => m.TenantId).Take(2).ToListAsync(ct);
    audit.Property("SocAttributed").CurrentValue = true;
    audit.Property("SocTenantId").CurrentValue = memberships.Count == 1 ? memberships[0] : null;
    audit.Property("SocPeerIp").CurrentValue = http.Connection.RemoteIpAddress?.ToString();
    await db.SaveChangesAsync(ct);
    if (!result.Succeeded) return Results.Unauthorized();
    await signIn.SignInAsync(user!, false);
    return Results.NoContent();
}).RequireRateLimiting("login");

app.MapPost("/api/session/logout", async (SignInManager<Account> signIn) =>
{
    await signIn.SignOutAsync();
    return Results.NoContent();
}).RequireAuthorization();

app.MapPost("/api/session/logout-all", async (ClaimsPrincipal principal, UserManager<Account> users, SignInManager<Account> signIn) =>
{
    var account = await users.GetUserAsync(principal);
    if (account is null) return Results.Unauthorized();
    var rotation = await users.UpdateSecurityStampAsync(account);
    if (!rotation.Succeeded) return Results.Conflict();
    await signIn.SignOutAsync();
    return Results.NoContent();
}).RequireAuthorization();

static Guid CurrentUser(ClaimsPrincipal principal) => Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
app.MapGet("/api/workspaces", (ClaimsPrincipal user, IWorkspaceAccess access, CancellationToken ct) =>
    access.ListAsync(CurrentUser(user), ct)).RequireAuthorization();

app.MapGet("/api/workspaces/{tenantId:guid}", async (Guid tenantId, ClaimsPrincipal user, IWorkspaceAccess access, CancellationToken ct) =>
    await access.FindAsync(CurrentUser(user), tenantId, ct) is { } workspace ? Results.Ok(workspace) : Results.NotFound())
    .RequireAuthorization();

app.MapGet("/api/workspaces/{tenantId:guid}/admin", async (Guid tenantId, ClaimsPrincipal user, IWorkspaceAccess access, CancellationToken ct) =>
{
    var workspace = await access.FindAsync(CurrentUser(user), tenantId, ct);
    if (workspace is null) return Results.NotFound();
    return workspace.Role == WorkspaceRole.TenantAdministrator ? Results.Ok(workspace) : Results.Forbid();
}).RequireAuthorization();

AccessHub.Map(app);
Operations.Map(app);
app.MapGet("/api/profile", (ClaimsPrincipal user) => new { name = user.Identity!.Name }).RequireAuthorization();
app.Run();
public sealed record Login(string? Username, string? Password, string? Code = null, bool Recovery = false);
public partial class Program { }
