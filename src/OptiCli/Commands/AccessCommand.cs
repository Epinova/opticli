using System.CommandLine;
using OptiCli.Cli;
using OptiCli.Core.Errors;
using OptiCli.Core.Serve;
using OptiCli.Core.Queries;
using OptiCli.Core.Writes;
using OptiCli.Protocol;

namespace OptiCli.Commands;

internal static class AccessCommand
{
    /// <param name="AssetsOf">The content whose "For this page" folder this is, or holds this item: its access rights apply.</param>
    /// <param name="Approval">The content approval sequence publishing goes through, when one applies.</param>
    private sealed record AccessView(string Ref, Guid Guid, string? Type, string? Name, bool Inherited, string? From, string? AssetsOf, IReadOnlyList<AccessEntry> Entries, ApprovalSequence? Approval);

    public static Command Create(GlobalOptions options)
    {
        var content = new ContentOptions();
        var grant = new Option<string[]>("--grant")
        {
            Description = $"Give a role exactly these levels: Role=Levels, levels {AccessLevels.Syntax}. Repeatable.",
            HelpName = "role=levels",
            AllowMultipleArgumentsPerToken = false,
        };
        var user = new Option<string[]>("--user")
        {
            Description = "Give a user exactly these levels: Name=Levels. Repeatable.",
            HelpName = "name=levels",
            AllowMultipleArgumentsPerToken = false,
        };
        var revoke = new Option<string[]>("--revoke")
        {
            Description = "Remove the entry for this role or user (an item has one per name). Repeatable; applied before the grants.",
            HelpName = "name",
            AllowMultipleArgumentsPerToken = false,
        };
        var breakInheritance = new Option<bool>("--break-inheritance")
        {
            Description = "Give an item that inherits its own access rights, starting from the inherited entries (like unticking \"Inherit settings from parent item\").",
        };
        var inherit = new Option<bool>("--inherit") { Description = "Drop the item's own entries so it inherits from its parent again." };
        var allowUnknown = new Option<bool>("--allow-unknown-role")
        {
            Description = "Accept a role the site doesn't know yet, e.g. one an identity provider creates on first sign-in.",
        };
        var role = new Option<string?>("--role")
        {
            Description = "Instead of one item: where this role's effective levels change across the tree (levels, via: the entries that give them, items below). Without `opticli serve` the role itself, Everyone and Authenticated match by name; the running site also resolves mapped virtual roles (CmsEditors, CmsAdmins).",
            HelpName = "name",
        };
        var under = new Option<string?>("--under")
        {
            Description = "With --role, --boundaries or --explicit: only this item and what is below it (default: the whole tree but the recycle bin).",
            HelpName = "ref",
        };
        var level = new Option<string?>("--level")
        {
            Description = $"With --role: only rows where the role has at least these levels ({AccessLevels.Syntax}).",
            HelpName = "levels",
        };
        var boundaries = new Option<bool>("--boundaries")
        {
            Description = "Instead of one item: every item whose effective access rights differ from its parent's, with its entries and the items below it, and roles: every name they use.",
        };
        var explicitEntries = new Option<bool>("--explicit")
        {
            Description = "Like --boundaries, but every item with entries of its own (what admin mode shows as not inherited), sameAsParent marking those equal to the parent's (copied by \"Apply settings for all subitems\").",
        };
        var list = new ListOptions(options);
        var write = new WriteOptions();
        var command = new Command("access", """
            Show or change who may read and edit a content item (its access rights, or ACL).
            Without options it shows the effective entries, read from the database: whether they are inherited, and from where.
            With options it changes them through the site (needs `opticli serve`), for this item only: children that inherit
            follow automatically, nothing is applied to descendants. An inherited ACL can only be changed with
            --break-inheritance. The root, the recycle bin, start pages and asset roots are refused (exit 3), and so is any
            change that leaves no role with Administer. Content in a "For this page" folder has its owner's access rights
            (shown as assetsOf) and is refused too, as in the edit UI: change the owner instead. Access rights aren't versioned: the output shows before and after, and
            the undo is the inverse command.
            Across the tree (read from the database in one pass, read only): --role <name> lists where that role's levels change
            from the parent's (levels, via, items below, creatorLevels for the Creator role; --level Edit keeps rows where it has
            at least Edit), --boundaries every item whose access rights differ from its parent's (entries, items below, and roles:
            every name the access rights use), --explicit every item with entries of its own. Rows are depth first by name; the
            top, start pages and asset roots are always listed (root: true); --under <ref> limits it to a subtree; the recycle
            bin is left out.
            Example: opticli access /en/members/ --break-inheritance --revoke Everyone --grant Authenticated=Read --dry-run
            Example: opticli access --role WebEditors --level Edit
            Example: opticli access --boundaries --under /en/
            """);
        content.Ref.Arity = ArgumentArity.ZeroOrOne;
        content.AddTo(command, withLang: false);
        command.Options.Add(grant);
        command.Options.Add(user);
        command.Options.Add(revoke);
        command.Options.Add(breakInheritance);
        command.Options.Add(inherit);
        command.Options.Add(allowUnknown);
        command.Options.Add(role);
        command.Options.Add(under);
        command.Options.Add(level);
        command.Options.Add(boundaries);
        command.Options.Add(explicitEntries);
        list.AddTo(command);
        write.AddCommon(command, publish: false);
        // With any of these it changes the rights (a write); without them it only shows them.
        var changes = ModeCondition.AnyOf(ModeCondition.Set(grant), ModeCondition.Set(user), ModeCondition.Set(revoke), ModeCondition.Set(breakInheritance), ModeCondition.Set(inherit));
        WriteCommands.MarkWhen(command, changes);

        var tree = ModeCondition.AnyOf(ModeCondition.Set(role), ModeCondition.Set(boundaries), ModeCondition.Set(explicitEntries));
        CommandRunner.SetHandler(command, options, new ResultModes()
            .Check(context =>
            {
                var parse = context.Parse;
                var treeMode = tree.Matches(parse);
                if (treeMode && parse.GetValue(content.Ref) is not null)
                {
                    throw new UsageException("--role, --boundaries and --explicit read the whole tree, not one item.", "Leave the ref out, or give it as --under <ref>.");
                }
                if (!treeMode && parse.GetValue(content.Ref) is null)
                {
                    throw new UsageException("Give a ref, or --role <name>, --boundaries or --explicit for the access rights across the tree.");
                }
                if (treeMode && changes.Matches(parse))
                {
                    throw new UsageException("--role, --boundaries and --explicit only read; change one item at a time with access <ref> --grant ...");
                }
                if (!treeMode && (parse.GetValue(under) is not null || parse.GetValue(level) is not null))
                {
                    throw new UsageException("--under and --level go with --role, --boundaries or --explicit.");
                }
                if (parse.GetValue(level) is not null && parse.GetValue(role) is null)
                {
                    throw new UsageException("--level goes with --role.");
                }
                if (parse.GetValue(role) is not null && (parse.GetValue(boundaries) || parse.GetValue(explicitEntries)))
                {
                    throw new UsageException("--role lists one role's levels; --boundaries and --explicit every entry. Give one of them.");
                }
            })
            .When(changes, async (context, cancellationToken) =>
            {
                var parse = context.Parse;
                var operation = new AccessOperation(
                    parse.GetValue(content.Ref)!,
                    Assignments(parse.GetValue(grant), "--grant"),
                    Assignments(parse.GetValue(user), "--user"),
                    parse.GetValue(revoke) is { Length: > 0 } names ? names : null,
                    parse.GetValue(breakInheritance),
                    parse.GetValue(inherit),
                    parse.GetValue(allowUnknown));
                await using var session = await context.OpenContentAsync(cancellationToken);
                return WriteOptions.Result(await context.Writes(session, parse.GetValue(content.Site)).RunAsync(operation, parse.GetValue(write.DryRun), cancellationToken));
            })
            .When(ModeCondition.Set(role), async (context, cancellationToken) =>
            {
                var parse = context.Parse;
                var name = parse.GetValue(role)!.Trim();
                if (name.Length == 0)
                {
                    throw new UsageException("--role needs a role name.");
                }
                int? atLeast = null;
                if (parse.GetValue(level) is { } levels)
                {
                    atLeast = AccessLevels.TryParse(levels, out var mask, out var error) ? mask : throw new UsageException($"--level: {error}");
                }
                await using var session = await context.OpenContentAsync(cancellationToken);
                var (accessTree, scope, top, warnings) = await ReadTreeAsync(context, session, parse.GetValue(under), parse.GetValue(content.Site), cancellationToken);
                var answer = await SiteFallback.AskAsync(context.ConnectAgentAsync,
                    agent => RoleMatchAsync(agent, name, accessTree.RoleNames(), cancellationToken), cancellationToken);
                Func<string, RoleMatchKind> match;
                if (answer.Value is { } site)
                {
                    var byName = site.Names.ToDictionary(n => n.Name, StringComparer.OrdinalIgnoreCase);
                    match = entry => byName.TryGetValue(entry, out var found)
                        ? found.Creator ? RoleMatchKind.Creator : found.Matches ? RoleMatchKind.Matches : RoleMatchKind.None
                        : entry.Equals(name, StringComparison.OrdinalIgnoreCase) ? RoleMatchKind.Matches : RoleMatchKind.None;
                }
                else
                {
                    match = AccessTree.ByName(name);
                    warnings.Add($"Matched by name ({answer.WhyNot}): '{name}' itself, Everyone and Authenticated, and Creator as the Creator role. Mapped virtual roles (EPiServer:Cms:MappedRoles, such as CmsEditors or CmsAdmins) weren't resolved: with `opticli serve` running, the site resolves them.");
                }
                var rows = AccessMap.ForRole(accessTree, scope, top, match, atLeast);
                var page = list.Apply(parse, rows);
                return new CommandResult<IReadOnlyList<RoleAccessBoundary>>(page.Items, page.Next, Warnings: warnings.Count > 0 ? warnings : null,
                    Source: answer.Value is null ? CommandResult.DbSource : Core.Writes.WriteExecutor.AgentSource);
            })
            .When(ModeCondition.AnyOf(ModeCondition.Set(boundaries), ModeCondition.Set(explicitEntries)), async (context, cancellationToken) =>
            {
                var parse = context.Parse;
                await using var session = await context.OpenContentAsync(cancellationToken);
                var (accessTree, scope, top, warnings) = await ReadTreeAsync(context, session, parse.GetValue(under), parse.GetValue(content.Site), cancellationToken);
                var map = AccessMap.Boundaries(accessTree, scope, top, parse.GetValue(explicitEntries));
                var page = list.Apply(parse, map.Boundaries);
                return new CommandResult<AccessMapResult>(map with { Boundaries = page.Items }, page.Next, Warnings: warnings.Count > 0 ? warnings : null, Lines: page.Items);
            })
            .Otherwise(async (context, cancellationToken) =>
            {
                var parse = context.Parse;
                await using var session = await context.OpenContentAsync(cancellationToken);
                if (parse.GetValue(write.DryRun) || parse.GetValue(allowUnknown))
                {
                    throw new UsageException("--dry-run and --allow-unknown-role only apply to a change.", "Give --grant, --user, --revoke, --break-inheritance or --inherit, or leave them out to show the access rights.");
                }

                var located = await content.LocateAsync(context, session, cancellationToken);
                var header = await session.HeaderAsync(located.Id, cancellationToken);
                var identity = session.Identities.Describe(header, null);
                var access = await AccessReader.ReadAsync(session.Db, header, cancellationToken);
                var approval = await ApprovalReader.ResolveAsync(session.Db, session.Model, header, cancellationToken);
                return new CommandResult<AccessView>(new AccessView(identity.Ref!, header.Guid, identity.Type, identity.Name, access.Inherited, access.From, access.AssetsOf, access.Entries, approval));
            }));
        return command;
    }

    /// <summary>
    /// How the site resolves each role name the access rights use, a few at a time: the names go in the query string, and
    /// a site with many roles would pass the server's request line limit in one request.
    /// </summary>
    private static async Task<RoleMatchResult> RoleMatchAsync(AgentClient agent, string role, IReadOnlyList<string> names, CancellationToken cancellationToken)
    {
        const int MaxQuery = 2000;
        var matches = new List<RoleMatch>();
        var batch = new List<string>();
        var length = 0;
        async Task SendAsync()
        {
            matches.AddRange((await agent.SendAsync<RoleMatchResult>(HttpMethod.Get, AgentRoutes.RoleMatchFor(role, batch), null, cancellationToken)).Names);
            batch.Clear();
            length = 0;
        }
        foreach (var name in names)
        {
            var encoded = Uri.EscapeDataString(name).Length + 6;
            if (batch.Count > 0 && length + encoded > MaxQuery)
            {
                await SendAsync();
            }
            batch.Add(name);
            length += encoded;
        }
        if (batch.Count > 0 || matches.Count == 0)
        {
            await SendAsync();
        }
        return new RoleMatchResult(matches);
    }

    /// <summary>The whole tree's access rights in one pass, and the subtree to list.</summary>
    private static async Task<(AccessTree Tree, AccessMapScope Scope, int Top, List<string> Warnings)> ReadTreeAsync(
        CliContext context, Core.Content.ContentSession session, string? under, string? site, CancellationToken cancellationToken)
    {
        var top = under is null ? 1 : (await session.LocateAsync(under, site, cancellationToken)).Id;
        var accessTree = await AccessTree.ReadAsync(session.Db, cancellationToken);
        if (accessTree.Item(top) is null)
        {
            throw new Core.Errors.NotFoundException($"No content {top} in the tree.");
        }
        var warnings = new List<string>();
        if (session.Model.Types.Any(t => t.ModelType?.StartsWith("EPiServer.Commerce.", StringComparison.Ordinal) == true))
        {
            warnings.Add("Commerce catalog content keeps its access rights in Commerce, not in the CMS's tables: it isn't in this list.");
        }
        return (accessTree, AccessMapScope.For(session.Model, accessTree, top), top, warnings);
    }

    /// <summary><c>Name=Levels</c> pairs; the last <c>=</c> separates them, since levels never contain one.</summary>
    private static IReadOnlyDictionary<string, string>? Assignments(string[]? values, string option)
    {
        if (values is not { Length: > 0 })
        {
            return null;
        }
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var value in values)
        {
            var equals = value.LastIndexOf('=');
            if (equals <= 0 || equals == value.Length - 1)
            {
                throw new UsageException($"{option} '{value}' is not Name=Levels.", $"For example {option} Authenticated=Read or {option} \"Web Editors=Read,Edit\"; levels are {AccessLevels.Syntax}.");
            }
            var name = value[..equals].Trim();
            if (!result.TryAdd(name, value[(equals + 1)..].Trim()))
            {
                throw new UsageException($"{option} names '{name}' more than once.");
            }
        }
        return result;
    }
}
