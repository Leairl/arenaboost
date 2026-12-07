using System.Security.Claims;
using ArenaBoost.Server.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace ArenaBoost.Server.Authorization;

// [HasPermission(Permissions.TicketsRequest)] lets in signed-in users whose role has that permission
public class HasPermissionAttribute(string permission) : AuthorizeAttribute(PolicyPrefix + permission)
{
    public const string PolicyPrefix = "perm:";
}

public record PermissionRequirement(string Permission) : IAuthorizationRequirement;

// builds a policy for any "perm:<name>" on demand, so each permission doesn't need registering
public class PermissionPolicyProvider(IOptions<AuthorizationOptions> options) : DefaultAuthorizationPolicyProvider(options)
{
    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (!policyName.StartsWith(HasPermissionAttribute.PolicyPrefix, StringComparison.Ordinal))
            return await base.GetPolicyAsync(policyName);

        return new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .AddRequirements(new PermissionRequirement(policyName[HasPermissionAttribute.PolicyPrefix.Length..]))
            .Build();
    }
}

// the user's roles come from the cookie (refreshed within a minute of a change); their permissions
// come from the database, cached, so edits on the Roles tab apply right away
public class PermissionHandler(PermissionService permissions) : AuthorizationHandler<PermissionRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        var roles = context.User.FindAll(ClaimTypes.Role).Select(c => c.Value);
        if (await permissions.Has(roles, requirement.Permission))
            context.Succeed(requirement);
    }
}
