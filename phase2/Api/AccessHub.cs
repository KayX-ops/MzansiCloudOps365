using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using CloudOps.Domain;
using CloudOps.Infrastructure;
using System.Security.Claims;

internal static class AccessHub
{
    internal sealed record Setup(string? Password, string? Code);
    internal sealed record MemberInput(string? Username, string? Password, string? Role, Guid? Id);
    internal static async Task<Microsoft.AspNetCore.Identity.SignInResult> SecondFactor(
        UserManager<Account> users, Account user, string code, bool recovery)
    {
        var valid = recovery
            ? (await users.RedeemTwoFactorRecoveryCodeAsync(user, code)).Succeeded
            : await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, code);
        if (!valid)
        {
            await users.AccessFailedAsync(user);
            return await users.IsLockedOutAsync(user) ? Microsoft.AspNetCore.Identity.SignInResult.LockedOut
                : Microsoft.AspNetCore.Identity.SignInResult.Failed;
        }
        return (await users.ResetAccessFailedCountAsync(user)).Succeeded
            ? Microsoft.AspNetCore.Identity.SignInResult.Success : Microsoft.AspNetCore.Identity.SignInResult.Failed;
    }

    static void Record(FoundationDb db, Guid userId, Guid? org, string outcome)
    {
        var entry = db.AuthenticationEvents.Add(new AuthenticationEvent {
            UserId = userId, Outcome = outcome, OccurredAt = DateTimeOffset.UtcNow });
        entry.Property("SocAttributed").CurrentValue = true;
        entry.Property("SocTenantId").CurrentValue = org;
    }

    static Guid Id(ClaimsPrincipal p) => Guid.Parse(p.FindFirstValue(ClaimTypes.NameIdentifier)!);
    static Task<bool> Admin(FoundationDb db, Guid org, Guid actor) =>
        db.Memberships.AnyAsync(m => m.UserId == actor && m.TenantId == org &&
            m.Organization.Active && m.Role == WorkspaceRole.TenantAdministrator);

    internal static void Map(WebApplication app)
    {
        var routes = app.MapGroup("/api/access").RequireAuthorization();
        routes.MapGet("/me", async (ClaimsPrincipal p, FoundationDb db) =>
        {
            var id = Id(p);
            var enabled = await db.Users.Where(u => u.Id == id).Select(u => u.TwoFactorEnabled).SingleAsync();
            var events = await db.AuthenticationEvents.Where(e => e.UserId == id)
                .OrderByDescending(e => e.Id).Take(20).Select(e => new { e.OccurredAt, e.Outcome }).ToListAsync();
            return Results.Ok(new { enabled, events });
        });
        routes.MapPost("/factor", async (Setup input, ClaimsPrincipal p, UserManager<Account> users,
            SignInManager<Account> sign, FoundationDb db) =>
        {
            var user = await users.GetUserAsync(p);
            if (user == null || user.TwoFactorEnabled) return Results.Conflict();
            if (string.IsNullOrEmpty(input.Password) || input.Password.Length > 256 ||
                !(await sign.CheckPasswordSignInAsync(user, input.Password, true)).Succeeded)
                return Results.BadRequest(new { error = "Check your password or account lockout." });
            await using var tx = await db.Database.BeginTransactionAsync();
            if (input.Code is null)
            {
                // Keep setup separate from activation. Supersede any unfinished setup.
                if (!(await users.ResetAuthenticatorKeyAsync(user)).Succeeded) return Results.Conflict();
                var key = await users.GetAuthenticatorKeyAsync(user);
                if (key == null) return Results.Conflict();
                await tx.CommitAsync();
                await sign.RefreshSignInAsync(user);
                return Results.Ok(new { key });
            }
            if (input.Code.Length != 6 || !await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, input.Code))
                return Results.BadRequest(new { error = "Enter the current six digits from your authenticator." });
            if (!(await users.SetTwoFactorEnabledAsync(user, true)).Succeeded) return Results.Conflict();
            var codes = (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 8))?.ToArray();
            if (codes == null || codes.Length != 8) return Results.Conflict();
            Record(db, user.Id, null, "MfaEnabled");
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            await sign.RefreshSignInAsync(user);
            return Results.Ok(new { codes });
        }).RequireRateLimiting("login");

        routes.MapGet("/{org:guid}/team", async (Guid org, ClaimsPrincipal p, FoundationDb db) =>
        {
            var actor = Id(p);
            if (!await Admin(db,org,actor)) return Results.NotFound();
            var members = await (from m in db.Memberships join u in db.Users on m.UserId equals u.Id
                where m.TenantId == org orderby u.UserName select new {
                    u.Id, u.UserName, m.Role, u.TwoFactorEnabled, self = u.Id == actor }).ToListAsync();
            var events = await db.AuthenticationEvents.Where(e => EF.Property<Guid?>(e,"SocTenantId") == org)
                .OrderByDescending(e => e.Id).Take(40).Select(e => new { e.OccurredAt, e.Outcome,
                    name = db.Users.Where(u => u.Id == e.UserId).Select(u => u.UserName).FirstOrDefault() }).ToListAsync();
            return Results.Ok(new { members, events });
        });

        routes.MapPost("/{org:guid}/team", async (Guid org, MemberInput input, ClaimsPrincipal p,
            FoundationDb db, UserManager<Account> users) =>
        {
            var actor = Id(p);
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            if (!await Admin(db,org,actor)) return Results.NotFound();
            if (input.Role is not ("Employee" or "SecurityAnalyst" or "NetworkEngineer" or "HelpDeskTechnician" or "ITAdministrator"))
                return Results.BadRequest();
            var role = Enum.Parse<WorkspaceRole>(input.Role);
            if (input.Id is Guid target)
            {
                var member = await db.Memberships.SingleOrDefaultAsync(m => m.TenantId == org && m.UserId == target);
                if (member == null || target == actor || member.Role == WorkspaceRole.TenantAdministrator)
                    return Results.NotFound();
                member.Role = role;
                var account = await users.FindByIdAsync(target.ToString());
                if (account == null || !(await users.UpdateSecurityStampAsync(account)).Succeeded) return Results.Conflict();
                Record(db, actor, org, "RoleChanged");
            }
            else
            {
                if (string.IsNullOrWhiteSpace(input.Username) || input.Username.Length > 60 ||
                    string.IsNullOrEmpty(input.Password) || input.Password.Length > 256) return Results.BadRequest();
                var account = new Account { Id = Guid.NewGuid(), UserName = input.Username.Trim() };
                if (!(await users.CreateAsync(account,input.Password)).Succeeded)
                    return Results.BadRequest(new { error = "Choose an unused username and a stronger password." });
                db.Memberships.Add(new Membership { TenantId = org, UserId = account.Id, Role = role });
                Record(db, actor, org, "UserCreated");
            }
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Results.NoContent();
        }).RequireRateLimiting("login");
    }
}
