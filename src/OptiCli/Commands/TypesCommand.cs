using System.CommandLine;
using OptiCli.Cli;
using OptiCli.Core.Cms;
using OptiCli.Core.Configuration;
using OptiCli.Core.Drift;
using OptiCli.Core.Serve;
using OptiCli.Core.SourceScan;
using OptiCli.Protocol;

namespace OptiCli.Commands;

internal static class TypesCommand
{
    private sealed record TypeSummary(string Name, ContentKind Kind, int Instances, string? DisplayName, Guid Guid)
    {
        /// <summary>With --orphaned: the class the CMS has on record, which is gone.</summary>
        public string? ModelType { get; init; }

        /// <summary>With --orphaned, CMS 13: no class or model-sync version on record (made in admin mode, or a code type a content import overwrote).</summary>
        public bool? OriginUnknown { get; init; }

        /// <summary>CMS 13: the type's Visual Builder blueprints, which <see cref="Instances"/> doesn't count.</summary>
        public int? Blueprints { get; init; }

        /// <summary>CMS 13: its inline blocks in content's primary versions (sections and elements), which <see cref="Instances"/> doesn't count.</summary>
        public int? InlineUses { get; init; }

        /// <summary>CMS 13: <c>SectionEnabled</c> (it can stand in an experience's outline), <c>ElementEnabled</c> (in a section's columns).</summary>
        public IReadOnlyList<string>? CompositionBehaviors { get; init; }

        /// <summary>CMS 13: the contracts (kind contract) the type implements.</summary>
        public IReadOnlyList<string>? Contracts { get; init; }

        /// <summary>CMS 13: the external content source the type belongs to; its content isn't in this database.</summary>
        public string? Source { get; init; }

        /// <summary>With --access (or --role): the entries that may create content of the type (by name, then kind); Everyone when nothing restricts it.</summary>
        public IReadOnlyList<TypeAccessEntry>? Create { get; init; }

        /// <summary>With --access: where <see cref="Create"/> is set: <c>stored</c> (admin mode), <c>code</c> (<c>[Access]</c> on the class), <c>default</c> (neither).</summary>
        [OutputValues(typeof(TypeAccessOrigins))]
        public string? CreateFrom { get; init; }

        /// <summary>With --access, for <c>code</c>: the <c>[Access]</c> attribute's file and line in the site's sources.</summary>
        public string? CreateSource { get; init; }

        /// <summary>With --access: false when the edit UI offers the type to nobody (<c>AvailableInEditMode</c> in code, or admin mode), whatever <see cref="Create"/> says.</summary>
        public bool? AvailableInEditMode { get; init; }

        /// <summary>With --role: the entries that give the role Create: the role itself, Everyone, Authenticated, or (with `opticli serve` running) a mapped virtual role such as CmsEditors.</summary>
        public IReadOnlyList<string>? Via { get; init; }
    }

    public static Command Create(GlobalOptions options)
    {
        var kind = new Option<string?>("--kind") { Description = "Only types of this kind: page, block, media, folder or other; on CMS 13 also experience, section, element or contract (page includes experiences, block sections and elements).", HelpName = "kind" };
        kind.AcceptOnlyFromAmong(Enum.GetNames<ContentKind>().Select(n => n.ToLowerInvariant()).ToArray());
        var unused = new Option<bool>("--unused") { Description = "Only types with no (non-deleted) content items." };
        var orphaned = new Option<bool>("--orphaned")
        {
            Description = "Only types whose class is gone from the code, which the CMS keeps because content (or a property) still uses them. Asks the running site when `opticli serve` runs (every class, packages' too); otherwise scans the site's sources for the types of its own assemblies.",
        };
        var access = new Option<bool>("--access")
        {
            Description = "Also who may create each type (create, createFrom: stored, code or default, createSource) and availableInEditMode. Asks the running site when `opticli serve` runs; otherwise reads the database and scans the site's sources.",
        };
        var role = new Option<string?>("--role")
        {
            Description = "Only the types this role may create, with via: the entries that give it Create (implies --access). Without `opticli serve` the role's own entry, Everyone and Authenticated are matched by name; the running site also resolves mapped virtual roles (CmsEditors, CmsAdmins).",
            HelpName = "name",
        };
        var sort = new Option<string>("--sort") { Description = "name, or instances (most used first).", DefaultValueFactory = _ => "name", HelpName = "name|instances" };
        sort.AcceptOnlyFromAmong("name", "instances");
        var list = new ListOptions(options);

        var command = new Command("types", """
            List content types with how many (non-deleted) content items use each, by name (--sort instances: most used first).
            Kinds: page, block, media (incl. images and video), folder, other (settings, system types); on CMS 13 also
            Visual Builder's experience (a page made of sections), section, element (a block type sections can hold) and
            contract (an interface other types implement; contracts lists them on each type), with compositionBehaviors and
            blueprints (how many Visual Builder blueprints of the type there are; instances doesn't count them) and inlineUses
            (its inline blocks in content's published or primary versions, sections and elements mostly).
            --unused: types no content uses (on CMS 13 also not inline; contracts are never listed).
            --orphaned: types defined in code (the CMS has a class on record; on CMS 13 a class or a model-sync version) whose
            class is gone, with modelType; the CMS keeps such a type while content uses it. On CMS 13 also types of unknown
            origin (originUnknown: no class or version on record and no class in the build with their GUID: made in admin mode,
            or code types a content import overwrote before their class was removed). With `opticli serve` running the site
            says which classes it can't load; without it the site's sources are scanned (by GUID, then name) for the types of
            its own assemblies only (a warning says so), on CMS 13 together with the GUIDs of the build output's classes.
            `types remove`, `types remove-property` and `types prune` remove such orphans through the site (needs `opticli serve`).
            --access: who may create each type: create (the ACL's Create entries, Everyone when nothing restricts it), createFrom
            (stored: set in admin mode; code: [Access] on the class, at createSource; default: neither) and availableInEditMode
            (false: offered to nobody). --role <name>: only the types that role may create, with via (the entries that give it).
            With `opticli serve` running the site answers (packages' classes and mapped virtual roles included); without it the
            database and a scan of the site's sources do, with a warning. `opticli type <name>` adds the page types allowed below
            a page type (children).
            Example: opticli types --kind block --sort instances --limit 10
            Example: opticli types --orphaned
            Example: opticli types --kind block --unused --access
            Example: opticli types --kind page --role WebEditors
            """);
        command.Options.Add(kind);
        command.Options.Add(unused);
        command.Options.Add(orphaned);
        command.Options.Add(access);
        command.Options.Add(role);
        command.Options.Add(sort);
        list.AddTo(command);
        foreach (var subcommand in TypesRemoveCommand.Create(options))
        {
            command.Subcommands.Add(subcommand);
        }

        CommandRunner.SetHandler<IReadOnlyList<TypeSummary>>(command, options, async (context, cancellationToken) =>
        {
            await using var db = await context.OpenDatabaseAsync(cancellationToken);
            var all = await ContentTypeReader.ListAsync(db, cancellationToken, countInstances: true);
            IEnumerable<ContentTypeInfo> types = all;

            if (context.Parse.GetValue(kind) is { } wanted)
            {
                var parsed = Enum.Parse<ContentKind>(wanted, ignoreCase: true);
                types = types.Where(t => t.Kind.Matches(parsed));
            }
            if (context.Parse.GetValue(unused))
            {
                // CMS 13: a type used only inline (an element in a composition) is used; a contract never has content of its own.
                types = types.Where(t => t.Instances == 0 && t.InlineUses is null && t.Kind != ContentKind.Contract);
            }
            var warnings = new List<string>();
            var askedSite = false;
            if (context.Parse.GetValue(orphaned))
            {
                var (found, warning, fromSite) = await OrphansAsync(context, db, types.ToList(), cancellationToken);
                types = found;
                askedSite = fromSite;
                if (warning is not null)
                {
                    warnings.Add(warning);
                }
            }

            var roleName = context.Parse.GetValue(role) is { } given && given.Trim().Length > 0 ? given.Trim() : null;
            TypeAccessLoader.Loaded? accessAnswer = null;
            if (context.Parse.GetValue(access) || roleName is not null)
            {
                var (loaded, _) = await TypeAccessLoader.LoadAsync(context, db, all, roleName, cancellationToken);
                if (loaded is null)
                {
                    // Neither the site nor the sources: the error is the project's (no site to scan).
                    context.TryGetProject(out var projectError);
                    throw projectError!;
                }
                accessAnswer = loaded;
                askedSite |= loaded.FromSite;
                warnings.AddRange(loaded.Warnings);
                if (roleName is not null)
                {
                    types = types.Where(t => loaded.Facts[t.Name].Via is { Count: > 0 });
                }
            }

            if (context.Parse.GetValue(sort) == "instances")
            {
                types = types.OrderByDescending(t => t.Instances).ThenBy(t => t.Name, StringComparer.Ordinal);
            }
            var showModel = context.Parse.GetValue(orphaned);
            var summaries = types.Select(t =>
            {
                var view = accessAnswer?.View(t);
                return new TypeSummary(t.Name, t.Kind, t.Instances ?? 0, t.DisplayName, t.Guid)
                {
                    ModelType = showModel ? t.ModelType : null,
                    OriginUnknown = showModel ? t.OriginUnknown : null,
                    Blueprints = t.Blueprints,
                    InlineUses = t.InlineUses,
                    CompositionBehaviors = t.CompositionBehaviors.Count > 0 ? t.CompositionBehaviors : null,
                    Contracts = t.Contracts.Count > 0 ? t.Contracts : null,
                    Source = t.Source,
                    Create = view?.Create,
                    CreateFrom = view?.CreateFrom,
                    CreateSource = view?.CreateSource,
                    AvailableInEditMode = view?.AvailableInEditMode,
                    Via = roleName is null ? null : accessAnswer?.Facts[t.Name].Via,
                };
            }).ToList();
            var page = list.Apply(context.Parse, summaries);
            return new CommandResult<IReadOnlyList<TypeSummary>>(page.Items, page.Next, Warnings: warnings.Count > 0 ? warnings : null,
                Source: askedSite ? Core.Writes.WriteExecutor.AgentSource : CommandResult.DbSource);
        });
        return command;
    }

    /// <summary>
    /// Through the running site when <c>serve</c> runs (it knows every class it can load, packages' too); otherwise by the
    /// source scan, for the types of the solution's own assemblies only.
    /// </summary>
    /// <returns>The orphaned types, a warning when the answer is the source scan's (saying why), and whether the site answered.</returns>
    private static async Task<(IReadOnlyList<ContentTypeInfo> Types, string? Warning, bool FromSite)> OrphansAsync(CliContext context, Core.Data.CmsDatabase db, IReadOnlyList<ContentTypeInfo> types, CancellationToken cancellationToken)
    {
        var answer = await SiteFallback.AskAsync(context.ConnectAgentAsync,
            agent => agent.SendAsync<TypesWithoutCodeResult>(HttpMethod.Get, AgentRoutes.TypesWithoutCode, null, cancellationToken), cancellationToken);
        if (answer.Value is { } site)
        {
            return (OrphanedTypes.FromSite(types, site), null, true);
        }
        var project = context.TryGetProject(out var error) ?? throw error!;
        var index = CSharpSourceIndex.Build(project.SourceRoot);
        var found = OrphanedTypes.FromSource(types, index, ScheduledJobSources.Assemblies(project.SourceRoot));
        var warning = $"Checked against the site's sources ({answer.WhyNot}): only types of the solution's own assemblies whose class the scan doesn't find, by GUID or name. A type of a package that was removed isn't found this way; with `opticli serve` running this opticli, the site checks every type's class.";
        var schema = await db.SchemaAsync(cancellationToken);
        if (!schema.Compositions)
        {
            return (found, warning, false);
        }
        // CMS 13 records no class for a class with a GUID: those types are checked against the GUIDs of the build's classes.
        string? output;
        try
        {
            var settings = UserConfig.ForProject(context.Environment.UserConfigFile, project.Directory);
            output = Path.GetDirectoryName(OutputLocator.Locate(project, null, settings?.Output, context.Environment.CurrentDirectory).Dll);
        }
        catch (Core.Errors.NotFoundException)
        {
            output = null;
        }
        if (output is null)
        {
            return (found, $"{warning} CMS 13 records no class for a type whose class has a GUID, and the site has no build output to look for those GUIDs in: build it (dotnet build) to check them too.", false);
        }
        var withoutClass = OrphanedTypes.WithoutClassOnRecord(types, BuildScanner.ContentTypeGuids(output), index).ToDictionary(t => t.Id);
        var listed = found.Select(t => t.Id).ToHashSet();
        return (types.Where(t => listed.Contains(t.Id) || withoutClass.ContainsKey(t.Id)).Select(t => withoutClass.GetValueOrDefault(t.Id) ?? t).ToList(),
            $"{warning} CMS 13 records no class for a type whose class has a GUID: such types are listed when no class in the build output ({Path.GetRelativePath(project.Directory, output)}) has their GUID; originUnknown marks those without a model-sync version either (made in admin mode, or code types a content import overwrote).", false);
    }
}
