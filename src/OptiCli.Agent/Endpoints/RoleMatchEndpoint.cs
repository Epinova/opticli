using EPiServer.Security;
using OptiCli.Agent.Http;
using OptiCli.Cms;
using OptiCli.Protocol;

namespace OptiCli.Agent.Endpoints;

/// <summary>
/// <c>GET /v1/role-match?role=name&amp;name=a&amp;name=b</c>: which of the role names access control lists use a user in
/// <c>role</c> is in, as the running site resolves virtual roles (mapped roles included), and which is the Creator role.
/// For <c>opticli access --role</c>, which reads the access rights themselves from the database.
/// </summary>
/// <remarks>The agent's own: the MCP module has no such tool.</remarks>
internal static class RoleMatchEndpoint
{
    public static RoleMatchResult Handle(AgentRequest request)
    {
        var query = request.Context.Request.Query;
        var role = query["role"].ToString().Trim();
        if (role.Length == 0)
        {
            throw AgentException.Usage("role-match needs ?role=<name>.");
        }
        var probe = RoleProbe.For(role);
        var virtualRoles = request.Service<IVirtualRoleRepository>();
        var names = query["name"].Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase);
        return new RoleMatchResult(names
            .Select(name => RoleProbe.IsCreator(name, virtualRoles)
                ? new RoleMatch(name, false, true)
                : new RoleMatch(name, RoleProbe.Matches(name, role, probe, virtualRoles), false))
            .ToList());
    }
}
