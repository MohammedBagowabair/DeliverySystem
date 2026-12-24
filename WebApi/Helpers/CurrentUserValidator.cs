using System.Security.Claims;
using Application.Services;
using Domain.Entities;
using Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace WebApi.Helpers
{
    /// <summary>
    /// A token lasts a day, but the account behind it can change. On each request the stored user is
    /// checked (cached for a few seconds): deactivated or deleted users are refused, and role and
    /// permissions always come from the database rather than from the old token.
    /// </summary>
    public static class CurrentUserValidator
    {
        private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(20);

        private sealed record AccountState(bool IsActive, string Role, string Permissions);

        public static async Task ValidateAsync(TokenValidatedContext context)
        {
            if (context.Principal?.Identity is not ClaimsIdentity identity
                || !int.TryParse(identity.FindFirst("UserId")?.Value, out var userId))
            {
                context.Fail("Token has no user.");
                return;
            }

            var services = context.HttpContext.RequestServices;
            var cache = services.GetRequiredService<IMemoryCache>();
            var key = $"account-state:{userId}";
            if (!cache.TryGetValue(key, out AccountState account))
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                account = await db.Set<User>()
                    .AsNoTracking()
                    .Where(u => u.Id == userId)
                    .Select(u => new AccountState(u.IsActive, u.Role, u.Permissions))
                    .FirstOrDefaultAsync(context.HttpContext.RequestAborted);
                cache.Set(key, account, CacheFor);
            }

            if (account is null || !account.IsActive)
            {
                context.Fail("Account is inactive.");
                return;
            }

            foreach (var claim in identity.FindAll(identity.RoleClaimType).ToList())
                identity.RemoveClaim(claim);
            identity.AddClaim(new Claim(identity.RoleClaimType, account.Role));
            foreach (var permission in UserService.EffectivePermissions(account.Role, account.Permissions))
                identity.AddClaim(new Claim(identity.RoleClaimType, permission));
        }
    }
}
