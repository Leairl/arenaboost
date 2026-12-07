using System.Security.Claims;
using ArenaBoost.Server.Data;
using ArenaBoost.Server.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ArenaBoost.Server.Services;

// the only class that reads and writes roles and role_claims (each role's permissions)
public class PermissionService(AppDbContext db, IMemoryCache cache)
{
    private const string CacheKey = "role-permissions";

    public async Task<bool> Has(IEnumerable<string> roleNames, string permission)
    {
        var map = await Map();
        foreach (var role in roleNames)
        {
            if (role == RoleNames.Admin) return true;
            if (map.TryGetValue(role, out var set) && set.Contains(permission)) return true;
        }
        return false;
    }

    public async Task<List<string>> For(IEnumerable<string> roleNames)
    {
        var names = roleNames.ToList();
        if (names.Contains(RoleNames.Admin)) return Permissions.All.Select(p => p.Name).ToList();
        var map = await Map();
        return names.SelectMany(r => map.GetValueOrDefault(r) ?? []).Distinct().Order().ToList();
    }

    public Task<List<string>> For(ClaimsPrincipal user) => For(user.FindAll(ClaimTypes.Role).Select(c => c.Value));

    public async Task<RolesDto> Describe()
    {
        var map = await Map();
        return new RolesDto
        {
            Permissions = Permissions.All
                .Select(p => new PermissionDto { Name = p.Name, Group = p.Group, Description = p.Description })
                .ToList(),
            Roles = RoleNames.All.Select(r => new RoleDto
            {
                Name = r,
                Editable = r != RoleNames.Admin,
                Permissions = r == RoleNames.Admin
                    ? Permissions.All.Select(p => p.Name).ToList()
                    : (map.GetValueOrDefault(r) ?? []).Order().ToList(),
            }).ToList(),
        };
    }

    // replaces a role's permissions; Admin's can't be changed
    public async Task Set(string roleName, IEnumerable<string> permissions)
    {
        if (roleName == RoleNames.Admin)
            throw new OrderValidationException("Admin always has every permission.");
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Name == roleName)
            ?? throw new OrderValidationException("There's no such role.");
        var wanted = permissions.Distinct().ToHashSet();
        var unknown = wanted.Where(p => !Permissions.Exists(p)).ToList();
        if (unknown.Count > 0)
            throw new OrderValidationException($"Unknown permission: {string.Join(", ", unknown)}.");

        var current = await db.RoleClaims
            .Where(c => c.RoleId == role.Id && c.ClaimType == Permissions.ClaimType)
            .ToListAsync();
        db.RoleClaims.RemoveRange(current.Where(c => !wanted.Contains(c.ClaimValue!)));
        db.RoleClaims.AddRange(wanted
            .Where(p => current.All(c => c.ClaimValue != p))
            .Select(p => new IdentityRoleClaim<long> { RoleId = role.Id, ClaimType = Permissions.ClaimType, ClaimValue = p }));
        await db.SaveChangesAsync();
        cache.Remove(CacheKey);
    }

    // role name -> its permissions, cached; Set clears it
    private async Task<Dictionary<string, HashSet<string>>> Map() =>
        (await cache.GetOrCreateAsync(CacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
            var rows = await db.RoleClaims.AsNoTracking()
                .Where(c => c.ClaimType == Permissions.ClaimType)
                .Join(db.Roles, c => c.RoleId, r => r.Id, (c, r) => new { Role = r.Name!, Permission = c.ClaimValue! })
                .ToListAsync();
            return rows.GroupBy(x => x.Role).ToDictionary(g => g.Key, g => g.Select(x => x.Permission).ToHashSet());
        }))!;
}
