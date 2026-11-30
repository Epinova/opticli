using System.Text.RegularExpressions;
using OptiCli.Cms;
using OptiCli.Protocol;

namespace OptiCli.Agent.Http;

internal enum AgentEndpoint
{
    Ping,
    Shutdown,
    Type,
    TypesWithoutCode,
    TypesAccess,
    RoleMatch,
    TypesRemove,
    Create,
    Upload,
    Draft,
    Languages,
    Publish,
    Move,
    Restore,
    RestoreParents,
    Access,
    Delete,
    Read,
    Unpublish,
    Discard,
    RemoveLanguage,
    Drift,
    SiteHosts,
    SiteAdd,
    LanguageBranches,
    JobRun,
    JobStop,
    JobSet,
    UserAdd,
    UserRemove,
    UserRoles,
    Sealed,
    SealedEventsFlush,
    ProjectCreate,
    ProjectReady,
    ProjectRemove,
    ProjectPublish,
    ProjectReactivate,
    ProjectDelete,

    /// <summary>A route of a loaded extension (<see cref="Extensions.AgentExtension"/>): /commerce/... on a Commerce site.</summary>
    Extension,
}

/// <param name="Argument">The <c>{name}</c> or <c>{ref}</c> segment, when the route has one.</param>
/// <param name="Extension">For <see cref="AgentEndpoint.Extension"/>: the extension's endpoint.</param>
internal sealed record RouteMatch(AgentEndpoint Endpoint, string? Argument = null, Extensions.ExtensionRoute? Extension = null);

/// <summary>
/// Maps a method and a path below <see cref="AgentProtocol.BasePath"/> to an endpoint. Hand-rolled
/// rather than endpoint routing, so the agent works whatever the site did to its routing.
/// </summary>
internal static partial class AgentRouter
{
    private static readonly string VersionSegment = AgentRoutes.Prefix.TrimStart('/');

    private static readonly string RouteList =
        $"GET {AgentRoutes.Prefix}/ping, POST {AgentRoutes.Prefix}/shutdown, GET {AgentRoutes.Prefix}/drift, GET {AgentRoutes.Prefix}/restore-parents, GET {AgentRoutes.Prefix}/types/{{name}}, GET {AgentRoutes.Prefix}/types-without-code, GET {AgentRoutes.Prefix}/types-access, GET {AgentRoutes.Prefix}/role-match, POST {AgentRoutes.Prefix}/types/remove, POST {AgentRoutes.Prefix}/content, POST {AgentRoutes.Prefix}/media, " +
        $"POST {AgentRoutes.Prefix}/content/{{ref}}/draft|languages|remove-language|publish|unpublish|discard|move|restore|access, GET|DELETE {AgentRoutes.Prefix}/content/{{ref}}, POST {AgentRoutes.Prefix}/sites/hosts|add, POST {AgentRoutes.Prefix}/languages, POST {AgentRoutes.Prefix}/jobs/run|stop|set, POST {AgentRoutes.Prefix}/users/add|remove, GET {AgentRoutes.Prefix}/users/roles, GET {AgentRoutes.Prefix}/sealed, POST {AgentRoutes.Prefix}/sealed/events/flush, " +
        $"POST {AgentRoutes.Prefix}/projects, POST {AgentRoutes.Prefix}/projects/{{project}}/ready|remove|publish|reactivate, DELETE {AgentRoutes.Prefix}/projects/{{project}}";

    /// <exception cref="AgentException">No route matches, or it belongs to another protocol version.</exception>
    public static RouteMatch Match(string method, string? path)
    {
        var segments = (path ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);
        var route = $"{AgentProtocol.BasePath}/{string.Join('/', segments)}";
        var shown = $"{method} {route}";

        if (segments.Length == 0 || !string.Equals(segments[0], VersionSegment, StringComparison.Ordinal))
        {
            if (segments.Length > 0 && VersionPattern().IsMatch(segments[0]))
            {
                throw new AgentException(
                    AgentErrorCodes.UnsupportedProtocol,
                    $"This agent speaks opticli protocol v{AgentProtocol.Version}, but the request was for {segments[0]}.",
                    "The CLI and the agent injected into the site are different versions. Restart the site with the same opticli version (opticli serve --stop, then serve).");
            }
            throw NotFound(shown);
        }

        if (segments.Length > 1 && Extensions.AgentExtensions.Find(segments[1]) is { } extension)
        {
            return extension.Route(method, segments[2..]) is { } found
                ? new RouteMatch(AgentEndpoint.Extension, found.Argument, found)
                : throw AgentException.NotFound($"No agent route for {shown}. This agent speaks opticli protocol v{AgentProtocol.Version}.", $"Routes: {extension.RouteList}.");
        }

        var (endpoint, argument) = segments[1..] switch
        {
            ["ping"] => (AgentEndpoint.Ping, (string?)null),
            ["shutdown"] => (AgentEndpoint.Shutdown, (string?)null),
            ["drift"] => (AgentEndpoint.Drift, (string?)null),
            ["restore-parents"] => (AgentEndpoint.RestoreParents, (string?)null),
            ["sealed"] => (AgentEndpoint.Sealed, (string?)null),
            ["sealed", "events", "flush"] => (AgentEndpoint.SealedEventsFlush, (string?)null),
            // Before types/{name}: a type can't be read by the name "remove" with POST, nor removed with GET.
            ["types", "remove"] when IsMethod(method, "POST") => (AgentEndpoint.TypesRemove, (string?)null),
            ["types", var name] => (AgentEndpoint.Type, name),
            ["types-without-code"] => (AgentEndpoint.TypesWithoutCode, (string?)null),
            ["types-access"] => (AgentEndpoint.TypesAccess, (string?)null),
            ["role-match"] => (AgentEndpoint.RoleMatch, (string?)null),
            ["content"] => (AgentEndpoint.Create, (string?)null),
            ["media"] => (AgentEndpoint.Upload, (string?)null),
            ["sites", "hosts"] => (AgentEndpoint.SiteHosts, (string?)null),
            ["sites", "add"] => (AgentEndpoint.SiteAdd, (string?)null),
            ["languages"] => (AgentEndpoint.LanguageBranches, (string?)null),
            ["jobs", "run"] => (AgentEndpoint.JobRun, (string?)null),
            ["jobs", "stop"] => (AgentEndpoint.JobStop, (string?)null),
            ["jobs", "set"] => (AgentEndpoint.JobSet, (string?)null),
            ["users", "add"] => (AgentEndpoint.UserAdd, (string?)null),
            ["users", "remove"] => (AgentEndpoint.UserRemove, (string?)null),
            ["users", "roles"] => (AgentEndpoint.UserRoles, (string?)null),
            ["content", var reference] when IsMethod(method, "GET") => (AgentEndpoint.Read, reference),
            ["content", var reference] => (AgentEndpoint.Delete, reference),
            ["content", var reference, "draft"] => (AgentEndpoint.Draft, reference),
            ["content", var reference, "languages"] => (AgentEndpoint.Languages, reference),
            ["content", var reference, "publish"] => (AgentEndpoint.Publish, reference),
            ["content", var reference, "remove-language"] => (AgentEndpoint.RemoveLanguage, reference),
            ["content", var reference, "unpublish"] => (AgentEndpoint.Unpublish, reference),
            ["content", var reference, "discard"] => (AgentEndpoint.Discard, reference),
            ["content", var reference, "move"] => (AgentEndpoint.Move, reference),
            ["content", var reference, "restore"] => (AgentEndpoint.Restore, reference),
            ["content", var reference, "access"] => (AgentEndpoint.Access, reference),
            ["projects"] => (AgentEndpoint.ProjectCreate, (string?)null),
            ["projects", var project] => (AgentEndpoint.ProjectDelete, project),
            ["projects", var project, "ready"] => (AgentEndpoint.ProjectReady, project),
            ["projects", var project, "remove"] => (AgentEndpoint.ProjectRemove, project),
            ["projects", var project, "publish"] => (AgentEndpoint.ProjectPublish, project),
            ["projects", var project, "reactivate"] => (AgentEndpoint.ProjectReactivate, project),
            _ => throw NotFound(shown),
        };
        var allowed = Methods[endpoint];

        if (!IsMethod(method, allowed))
        {
            var accepted = endpoint == AgentEndpoint.Delete ? "GET or DELETE" : allowed;
            throw AgentException.Usage($"{route} does not accept {method}; use {accepted}.", $"Routes: {RouteList}.");
        }

        // ASP.NET Core has already percent-decoded the path.
        return new RouteMatch(endpoint, argument);
    }

    /// <summary>The HTTP method each endpoint takes.</summary>
    internal static readonly IReadOnlyDictionary<AgentEndpoint, string> Methods = new Dictionary<AgentEndpoint, string>
    {
        [AgentEndpoint.Ping] = "GET",
        [AgentEndpoint.Sealed] = "GET",
        [AgentEndpoint.SealedEventsFlush] = "POST",
        [AgentEndpoint.Shutdown] = "POST",
        [AgentEndpoint.Drift] = "GET",
        [AgentEndpoint.Type] = "GET",
        [AgentEndpoint.TypesWithoutCode] = "GET",
        [AgentEndpoint.TypesAccess] = "GET",
        [AgentEndpoint.RoleMatch] = "GET",
        [AgentEndpoint.TypesRemove] = "POST",
        [AgentEndpoint.Create] = "POST",
        [AgentEndpoint.Upload] = "POST",
        [AgentEndpoint.Read] = "GET",
        [AgentEndpoint.Delete] = "DELETE",
        [AgentEndpoint.Draft] = "POST",
        [AgentEndpoint.Languages] = "POST",
        [AgentEndpoint.Publish] = "POST",
        [AgentEndpoint.RemoveLanguage] = "POST",
        [AgentEndpoint.Unpublish] = "POST",
        [AgentEndpoint.Discard] = "POST",
        [AgentEndpoint.Move] = "POST",
        [AgentEndpoint.Restore] = "POST",
        [AgentEndpoint.RestoreParents] = "GET",
        [AgentEndpoint.Access] = "POST",
        [AgentEndpoint.SiteHosts] = "POST",
        [AgentEndpoint.SiteAdd] = "POST",
        [AgentEndpoint.LanguageBranches] = "POST",
        [AgentEndpoint.JobRun] = "POST",
        [AgentEndpoint.JobStop] = "POST",
        [AgentEndpoint.JobSet] = "POST",
        [AgentEndpoint.UserAdd] = "POST",
        [AgentEndpoint.UserRemove] = "POST",
        [AgentEndpoint.UserRoles] = "GET",
        [AgentEndpoint.ProjectCreate] = "POST",
        [AgentEndpoint.ProjectReady] = "POST",
        [AgentEndpoint.ProjectRemove] = "POST",
        [AgentEndpoint.ProjectPublish] = "POST",
        [AgentEndpoint.ProjectReactivate] = "POST",
        [AgentEndpoint.ProjectDelete] = "DELETE",
    };

    private static bool IsMethod(string method, string expected) => string.Equals(method, expected, StringComparison.OrdinalIgnoreCase);

    private static AgentException NotFound(string shown) => AgentException.NotFound(
        $"No agent route for {shown}. This agent speaks opticli protocol v{AgentProtocol.Version}.",
        $"Routes: {RouteList}.");

    [GeneratedRegex("^v[0-9]+$")]
    private static partial Regex VersionPattern();
}
