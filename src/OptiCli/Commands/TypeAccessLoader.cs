using OptiCli.Cli;
using OptiCli.Core.Cms;
using OptiCli.Core.Configuration;
using OptiCli.Core.Data;
using OptiCli.Core.Discovery;
using OptiCli.Core.Drift;
using OptiCli.Core.Serve;
using OptiCli.Core.SourceScan;
using OptiCli.Protocol;

namespace OptiCli.Commands;

/// <summary>
/// Who may create each content type and where, for <c>types --access</c>, <c>types --role</c> and <c>type</c>: the
/// running site's answer when <c>opticli serve</c> runs (<see cref="AgentRoutes.TypesAccess"/>), otherwise the database
/// plus a scan of the site's sources (<see cref="TypeAccessRules"/>), as <c>types --orphaned</c> asks.
/// </summary>
internal static class TypeAccessLoader
{
    /// <param name="Facts">Per type name.</param>
    /// <param name="FromSite">The site answered (<c>meta.source: agent</c>).</param>
    /// <param name="Sources">Each type's class as the scan saw it, by type id; empty when the sources weren't scanned.</param>
    public sealed record Loaded(
        IReadOnlyDictionary<string, TypeAccessFacts> Facts,
        TypeAccessStore Store,
        bool Cms13,
        bool FromSite,
        IReadOnlyList<string> Warnings,
        IReadOnlyDictionary<int, TypeClassScan> Sources,
        string? SourceRoot,
        IReadOnlySet<string> PageTypes)
    {
        /// <summary>Without the site: the types whose class is a package's, which the scan can't read.</summary>
        public IReadOnlyList<string> NotScanned { get; init; } = [];

        /// <summary>What <c>type</c> warns about one type: only what concerns it.</summary>
        public IReadOnlyList<string> WarningsFor(ContentTypeInfo type)
        {
            var warnings = new List<string>();
            if (NotScanned.Contains(type.Name))
            {
                warnings.Add($"The class of {type.Name} isn't in the site's sources (a package's), so its [Access], AvailableInEditMode and [AvailableContentTypes] aren't seen (access and children take it as setting nothing). With `opticli serve` running this opticli, the site reads them.");
            }
            if (!FromSite && Sources.GetValueOrDefault(type.Id)?.Access is { Unresolved.Count: > 0 } access)
            {
                warnings.Add($"[Access] arguments the scan can't read (not a literal or a known constant), left out: {string.Join("; ", access.Unresolved)}.");
            }
            return warnings;
        }

        public TypeAccessView View(ContentTypeInfo type) =>
            TypeAccessRules.View(Facts[type.Name], Store.For(type.Id), Cms13,
                Sources.GetValueOrDefault(type.Id)?.Access is { } access && SourceRoot is not null ? $"{Path.GetRelativePath(SourceRoot, access.File)}:{access.Line}" : null);

        public ChildTypesView? Children(ContentTypeInfo type) =>
            TypeAccessRules.Children(Facts[type.Name], Store.HasChildRows(type.Id), Cms13, PageTypes);
    }

    /// <returns>Loaded is null when neither the site nor the sources can be asked (no project); WhyNot then says why.</returns>
    public static async Task<(Loaded? Loaded, string? WhyNot)> LoadAsync(CliContext context, CmsDatabase db, IReadOnlyList<ContentTypeInfo> types, string? role, CancellationToken cancellationToken)
    {
        var store = await TypeAccessStore.ReadAsync(db, cancellationToken);
        var cms13 = (await db.SchemaAsync(cancellationToken)).Major >= 13;
        // The root and the recycle bin are page types nobody creates.
        var pageTypes = types.Where(t => t.Kind.IsPage() && !OrphanRemoval.SystemTypes.Contains(t.Name, StringComparer.Ordinal)).Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        var answer = await SiteFallback.AskAsync(context.ConnectAgentAsync,
            agent => agent.SendAsync<TypesAccessResult>(HttpMethod.Get, role is null ? AgentRoutes.TypesAccess : AgentRoutes.TypesAccessFor(role), null, cancellationToken), cancellationToken);
        var project = context.TryGetProject(out var projectError);
        var warnings = new List<string>();

        IReadOnlyDictionary<int, TypeClassScan> sources = new Dictionary<int, TypeClassScan>();
        IReadOnlyList<string> notScanned = [];
        if (project is not null)
        {
            var index = CSharpSourceIndex.Build(project.SourceRoot);
            (sources, notScanned) = TypeAccessRules.ScanClasses(types, index, ScheduledJobSources.Assemblies(project.SourceRoot),
                answer.Value is null && cms13 ? BuildGuids(context, project) : null);
        }

        if (answer.Value is { } site)
        {
            var facts = site.Types.ToDictionary(t => t.Name, StringComparer.Ordinal);
            // A type made after the site started isn't in its repository yet: the database's view stands in for it.
            var missing = types.Where(t => !facts.ContainsKey(t.Name)).ToList();
            if (missing.Count > 0)
            {
                var fromDb = TypeAccessRules.FromDatabase(types, store, ScanOrEmpty(types, sources), cms13, role);
                foreach (var type in missing)
                {
                    facts[type.Name] = fromDb.Types.Single(t => t.Name == type.Name);
                }
                warnings.Add($"Not in the running site's content types (made since it started?), read from the database instead: {string.Join(", ", missing.Select(t => t.Name))}.");
            }
            return (new Loaded(facts, store, cms13, true, warnings, sources, project?.SourceRoot, pageTypes), null);
        }

        if (project is null)
        {
            return (null, $"{answer.WhyNot}, and the site's sources can't be scanned: {projectError?.Message}");
        }
        var result = TypeAccessRules.FromDatabase(types, store, sources, cms13, role);
        warnings.Add($"Read from the database and the site's sources ({answer.WhyNot}): [Access], AvailableInEditMode and [AvailableContentTypes] as the scan finds them on the classes of the site's own code. With `opticli serve` running this opticli, the site answers, packages' classes included.");
        if (notScanned.Count > 0)
        {
            warnings.Add($"Their classes aren't in the site's sources (a package's), so what they set in code isn't seen (taken as nothing): {string.Join(", ", notScanned)}.");
        }
        var unresolved = sources.Values.Where(s => s.Access is { Unresolved.Count: > 0 }).Select(s => $"{s.Class!.Name} ({string.Join("; ", s.Access!.Unresolved)})").ToList();
        if (unresolved.Count > 0)
        {
            warnings.Add($"[Access] arguments the scan can't read (not a literal or a known constant), left out: {string.Join(", ", unresolved)}.");
        }
        if (role is not null)
        {
            warnings.Add($"Matched by name: '{role}' itself, Everyone and Authenticated. Mapped virtual roles (EPiServer:Cms:MappedRoles, such as CmsEditors or CmsAdmins) weren't resolved: with `opticli serve` running, the site resolves them.");
        }
        return (new Loaded(result.Types.ToDictionary(t => t.Name, StringComparer.Ordinal), store, cms13, false, warnings, sources, project.SourceRoot, pageTypes)
        {
            NotScanned = notScanned,
        }, null);
    }

    /// <summary>The facts as the database alone has them, for a type the site doesn't know yet.</summary>
    private static IReadOnlyDictionary<int, TypeClassScan> ScanOrEmpty(IReadOnlyList<ContentTypeInfo> types, IReadOnlyDictionary<int, TypeClassScan> sources) =>
        types.ToDictionary(t => t.Id, t => sources.GetValueOrDefault(t.Id) ?? new TypeClassScan(null, t.ModelType is not null, null, null, null, []));

    /// <summary>CMS 13: the GUIDs of the build output's content type classes, to tell a package's class from none; null without a build.</summary>
    private static IReadOnlySet<Guid>? BuildGuids(CliContext context, ProjectInfo project)
    {
        try
        {
            var settings = UserConfig.ForProject(context.Environment.UserConfigFile, project.Directory);
            var output = Path.GetDirectoryName(OutputLocator.Locate(project, null, settings?.Output, context.Environment.CurrentDirectory).Dll);
            return output is null ? null : BuildScanner.ContentTypeGuids(output);
        }
        catch (Core.Errors.NotFoundException)
        {
            return null;
        }
    }
}
