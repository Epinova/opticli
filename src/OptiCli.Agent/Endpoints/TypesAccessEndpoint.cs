using System.Security.Claims;
using EPiServer.DataAbstraction;
using EPiServer.DataAbstraction.RuntimeModel;
using EPiServer.DataAnnotations;
using EPiServer.Security;
using OptiCli.Agent.Http;
using OptiCli.Protocol;

namespace OptiCli.Agent.Endpoints;

/// <summary>
/// <c>GET /v1/types-access[?role=name]</c>: who may create each content type, as the running site has it. The content
/// type repository holds the ACL the model sync merged (the stored one, else the class's <c>[Access]</c>, else
/// <c>Everyone: Create</c>), and the availability service the child rules merged from admin mode and the code, so this
/// sees what a source scan can't: packages' classes, and the CMS's own merge.
/// </summary>
/// <remarks>The agent's own: the MCP module has no such tool.</remarks>
internal static class TypesAccessEndpoint
{
    public static TypesAccessResult Handle(AgentRequest request)
    {
        var role = request.Context.Request.Query["role"].ToString();
        var probe = string.IsNullOrWhiteSpace(role) ? null : Probe(role.Trim());
        var virtualRoles = request.Service<IVirtualRoleRepository>();
        var availability = request.Service<ContentTypeAvailabilityService>();
        var models = request.Service<IAvailableModelSettingsRepository>();

        var result = new List<TypeAccessFacts>();
        foreach (var type in request.Service<IContentTypeRepository>().List().OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase))
        {
            var create = type.ACL?.Entries
                .Where(e => (e.Access & AccessLevel.Create) == AccessLevel.Create)
                .Select(e => new TypeAccessEntry(e.Name, AccessKinds.From((int)e.EntityType)))
                .ToList();
            var model = type.ModelType;
            var modelSetting = model is null ? null : models.GetRuntimeSetting(model);
            ChildTypeRules? children = null;
            if (type is PageType)
            {
                var setting = availability.GetSetting(type.Name);
                children = new ChildTypeRules(setting.Availability.ToString().ToLowerInvariant(), setting.AllowedContentTypeNames.ToList());
            }
            result.Add(new TypeAccessFacts(
                type.Name,
                type.GUID,
                create is null ? null : TypeAccessEntry.Sorted(create),
                model?.GetCustomAttributes(typeof(AccessAttribute), inherit: false).OfType<AccessAttribute>().FirstOrDefault() is { } attribute ? FromAttribute(attribute) : null,
                model is not null,
                type.IsAvailable)
            {
                Children = children,
                ChildRulesInCode = modelSetting is null ? null : SetsRules(modelSetting),
                Via = probe is null ? null : Via(type.ACL, probe, role.Trim(), virtualRoles),
            });
        }
        return new TypesAccessResult(result);
    }

    /// <summary>The entries the CMS makes of an <c>[Access]</c> attribute (<c>ContentDataAttributeScanningAssigner</c>), sorted.</summary>
    private static IReadOnlyList<TypeAccessEntry> FromAttribute(AccessAttribute attribute)
    {
        var entries = new List<TypeAccessEntry>();
        foreach (var (names, kind) in new[] { (attribute.Users, AccessKinds.User), (Applications(attribute), AccessKinds.Application), (attribute.Roles, AccessKinds.Role), (attribute.VisitorGroups, AccessKinds.VisitorGroup) })
        {
            if (string.IsNullOrWhiteSpace(names))
            {
                continue;
            }
            entries.AddRange(names.Split(attribute.NameSeparator, StringSplitOptions.RemoveEmptyEntries).Select(n => n.Trim()).Where(n => n.Length > 0).Select(n => new TypeAccessEntry(n, kind)));
        }
        return TypeAccessEntry.Sorted(entries.DistinctBy(e => e.Name));
    }

    /// <summary><c>Applications</c>, which CMS 12's first versions (the agent's build) don't have.</summary>
    private static string? Applications(AccessAttribute attribute) =>
        attribute.GetType().GetProperty("Applications")?.GetValue(attribute) as string;

    /// <summary>A signed-in user in <paramref name="role"/> and no other role, to ask the site's virtual roles about.</summary>
    private static ClaimsPrincipal Probe(string role) => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.Name, "opticli-role-probe"), new Claim(ClaimTypes.Role, role)], "opticli", ClaimTypes.Name, ClaimTypes.Role));

    /// <summary>
    /// The role entries that give <paramref name="role"/> Create: the role itself, or a virtual role it is in (Everyone,
    /// Authenticated, a mapped role). A type without an ACL is open to everyone (the edit UI's rule), as Everyone.
    /// </summary>
    private static IReadOnlyList<string> Via(AccessControlList? acl, ClaimsPrincipal probe, string role, IVirtualRoleRepository virtualRoles)
    {
        if (acl is null)
        {
            return ["Everyone"];
        }
        var via = new List<string>();
        foreach (var entry in acl.Entries.Where(e => e.EntityType == SecurityEntityType.Role && (e.Access & AccessLevel.Create) == AccessLevel.Create))
        {
            if (string.Equals(entry.Name, role, StringComparison.OrdinalIgnoreCase) || InVirtualRole(entry.Name, probe, virtualRoles))
            {
                via.Add(entry.Name);
            }
        }
        return via.Order(StringComparer.OrdinalIgnoreCase).ToList();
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

    /// <summary>The code sets an availability or names types (the CMS's default setting does neither).</summary>
    private static bool SetsRules(IContentTypeAvailableModelSetting setting) =>
        setting.Availability != Availability.Undefined || setting.Include.Any() || setting.Exclude.Any() || setting.IncludeOn.Any();
}
