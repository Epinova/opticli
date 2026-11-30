using System.Security.Claims;
using EPiServer.Security;

namespace OptiCli.Agent.Endpoints;

/// <summary>
/// How the running site resolves a role an access control list names for a user in one role: the role itself, or a
/// virtual role the user is in (Everyone, Authenticated, a mapped role such as CmsEditors). Shared by
/// <see cref="TypesAccessEndpoint"/> and <see cref="RoleMatchEndpoint"/>.
/// </summary>
internal static class RoleProbe
{
    /// <summary>A signed-in user in <paramref name="role"/> and no other role, to ask the site's virtual roles about.</summary>
    public static ClaimsPrincipal For(string role) => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.Name, "opticli-role-probe"), new Claim(ClaimTypes.Role, role)], "opticli", ClaimTypes.Name, ClaimTypes.Role));

    /// <summary>The entry <paramref name="name"/> is <paramref name="role"/> itself, or a virtual role the probe is in.</summary>
    public static bool Matches(string name, string role, ClaimsPrincipal probe, IVirtualRoleRepository virtualRoles) =>
        string.Equals(name, role, StringComparison.OrdinalIgnoreCase) || InVirtualRole(name, probe, virtualRoles);

    /// <summary>The site's Creator virtual role: a user is in it only on content they created.</summary>
    public static bool IsCreator(string name, IVirtualRoleRepository virtualRoles)
    {
        try
        {
            return virtualRoles.TryGetRole(name, out var virtualRole) && virtualRole is CreatorRole;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            return false;
        }
    }

    private static bool InVirtualRole(string name, ClaimsPrincipal probe, IVirtualRoleRepository virtualRoles)
    {
        try
        {
            return virtualRoles.TryGetRole(name, out var virtualRole) && virtualRole.IsInVirtualRole(probe, null);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NullReferenceException or NotSupportedException)
        {
            // A virtual role that needs a context (Creator) or a request isn't one a role is in.
            return false;
        }
    }
}
