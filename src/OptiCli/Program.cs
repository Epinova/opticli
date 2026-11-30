using System.CommandLine;
using OptiCli.Cli;
using OptiCli.Commands;
using OptiCli.Core.Errors;
using OptiCli.Core.Refs;
using OptiCli.Core.Serve;
using OptiCli.Core.Text;

StandardStreams.UseUtf8WhenRedirected();

var options = new GlobalOptions();
var root = Program.CreateRoot(options);

// A bare `opticli` shows the overview instead of a "required command" error.
var parse = Program.Parse(root, args.Length == 0 ? ["--help"] : args);
if (parse.Errors.Count > 0)
{
    // Report parse errors in the same envelope as everything else, instead of System.CommandLine's help dump.
    var writer = CommandRunner.CreateWriter(parse, options, out _);
    var command = parse.CommandResult.Command;
    var path = new List<string>();
    for (var result = parse.CommandResult; result.Command != root; result = (System.CommandLine.Parsing.CommandResult)result.Parent!)
    {
        path.Insert(0, result.Command.Name);
    }
    var usage = string.Join(" ", ["opticli", .. path]);
    var typo = parse.UnmatchedTokens.Count > 0 && command.Subcommands.Count > 0
        ? Suggestions.DidYouMean(parse.UnmatchedTokens[0], command.Subcommands.Select(c => c.Name))
        : null;
    typo ??= Program.UnknownOptionHint(command, usage, parse.UnmatchedTokens);
    if (parse.UnmatchedTokens.Contains(options.JsonLines.Name))
    {
        return writer.Failure(ErrorCode.Usage, $"--jsonl only applies to commands that return a list, not to `{usage}`.", "Use --json for this command.");
    }
    var message = string.Join(" ", parse.Errors.Select(e => string.Join(" ", e.Message.Split((char[])['\n', '\t'], StringSplitOptions.RemoveEmptyEntries))));
    return writer.Failure(ErrorCode.Usage, message, $"{(typo is null ? "" : typo + " ")}Run `{usage} --help` for usage.");
}

// Ctrl+C (or SIGTERM) cancels the command; System.CommandLine's default of 2 s before it exits anyway would cut short
// `serve` stopping the site it started, which may take SiteLauncher.StopGrace.
return await parse.InvokeAsync(new InvocationConfiguration { ProcessTerminationTimeout = SiteLauncher.StopGrace + TimeSpan.FromSeconds(10) });

internal partial class Program
{
    /// <summary>
    /// Parses a command line the way opticli does. Response files are off: a token starting with <c>@</c> is a value
    /// (<c>opticli search @alloy</c>, a page named <c>@Home</c>), never a file whose lines System.CommandLine splices in.
    /// <c>Name=@file</c> property values are opticli's own and read the file as before.
    /// </summary>
    internal static ParseResult Parse(RootCommand root, IReadOnlyList<string> args) =>
        root.Parse(args, new ParserConfiguration { ResponseFileTokenReplacer = null });

    /// <summary>
    /// For an option the command doesn't have (<c>get 17 --properties A,B</c>): the closest of its options, and the
    /// options it has when they are few, so the right one (<c>--fields</c>) is there even when nothing is close. Null for
    /// anything else.
    /// </summary>
    internal static string? UnknownOptionHint(Command command, string usage, IReadOnlyList<string> unmatched)
    {
        if (unmatched.FirstOrDefault(t => t.StartsWith('-')) is not { } token)
        {
            return null;
        }
        var options = command.Options.Where(o => !o.Hidden && !o.Recursive).ToList();
        if (options.Count == 0)
        {
            return null;
        }
        var byName = options.SelectMany(o => o.Aliases.Prepend(o.Name)).Where(n => n.StartsWith("--", StringComparison.Ordinal))
            .Distinct().ToDictionary(n => n.TrimStart('-'), StringComparer.OrdinalIgnoreCase);
        var closest = Suggestions.Closest(token.TrimStart('-').Split('=')[0], byName.Keys).Select(n => byName[n]).ToList();
        var hint = closest.Count == 0 ? "" : $"Did you mean {string.Join(", ", closest)}?";
        if (options.Count <= MaxListedOptions)
        {
            hint += $"{(hint.Length == 0 ? "" : " ")}`{usage}` takes {string.Join(", ", options.Select(o => o.Name))}.";
        }
        return hint.Length == 0 ? null : hint;
    }

    /// <summary>How many options an unknown option's hint lists, at most.</summary>
    private const int MaxListedOptions = 16;

    /// <summary>The whole command tree, with <paramref name="options"/> on every command.</summary>
    internal static RootCommand CreateRoot(GlobalOptions options)
    {
        var root = new RootCommand($$$"""
            Inspect and change a local Optimizely CMS 12 or 13 (EPiServer) site from its repository: content, content types, URLs.
            Run it anywhere in the site's repository: the CMS project and its development database are found automatically
            (`opticli doctor` shows what was found). A local database is used as is; a remote one (e.g. a dev database in Azure)
            only once the user has chosen it with `opticli db use`: until then commands fail with needs_selection (exit 6).
            A database with the role prod (`opticli db list`) is only read, with --db: writes, serve and env are refused (exit 3).

            Refs: {{{ContentRefParser.Syntax}}}
            Reads query the database directly and need nothing running.
            Writes (set, create, area, composition, block, upload, translate, publish, unpublish, discard, move, delete, restore,
              access, apply, sync pull, sites primary, sites host, jobs run|stop|set, users add|remove, types remove|remove-property|prune) go
              through the CMS inside the running site: `opticli serve` first, `opticli serve --stop` when done. They save
              drafts unless --publish, delete only moves to the recycle bin, and every write takes --dry-run.
            Output: compact JSON {"ok": true, "data": ..., "meta": {"source", "version", "next", "warnings", "database"}} when
              stdout is redirected, tables on a terminal; --json / --text force one, --jsonl (list commands) prints one item per
              line. Lists return 50 items: pass meta.next as --cursor for more, or raise --limit.
            Errors: {"ok": false, "error": {"code", "message", "hint"}}; the hint says what to do next.
            Exit codes: 0 ok, 1 usage, 2 not found, 3 refused by a safety rule, 4 database/site unreachable (or a wait timed
              out, or the database refused the login: login_failed), 5 write conflict, validation failure or unconfirmed
              drift (a shared database that differs from this build: `opticli drift`),
              6 the user must choose the development database first (error.details lists the choices),
              7 a job `opticli jobs run` ran didn't succeed.
            Details and an example for each command: opticli <command> --help
            """);
        options.AddTo(root);
        SummaryHelpAction.Install(root);
        root.Subcommands.Add(DoctorCommand.Create(options));
        root.Subcommands.Add(DbCommand.Create(options));
        root.Subcommands.Add(SitesCommand.Create(options));
        root.Subcommands.Add(LanguagesCommand.Create(options));
        root.Subcommands.Add(TypesCommand.Create(options));
        root.Subcommands.Add(TypeCommand.Create(options));
        root.Subcommands.Add(GetCommand.Create(options));
        root.Subcommands.Add(ResolveCommand.Create(options));
        root.Subcommands.Add(UrlCommand.Create(options));
        root.Subcommands.Add(TreeCommand.Create(options));
        root.Subcommands.Add(ChildrenCommand.Create(options));
        root.Subcommands.Add(AncestorsCommand.Create(options));
        root.Subcommands.Add(FindCommand.Create(options));
        root.Subcommands.Add(SearchCommand.Create(options));
        root.Subcommands.Add(WhereUsedCommand.Create(options));
        root.Subcommands.Add(LinksCommand.Create(options));
        root.Subcommands.Add(AllowedInCommand.Create(options));
        root.Subcommands.Add(DisplayTemplatesCommand.Create(options));
        root.Subcommands.Add(VersionsCommand.Create(options));
        root.Subcommands.Add(HistoryCommand.Create(options));
        root.Subcommands.Add(DraftsCommand.Create(options));
        root.Subcommands.Add(ProjectsCommand.Create(options));
        root.Subcommands.Add(TrashCommand.Create(options));
        root.Subcommands.Add(CategoriesCommand.Create(options));
        root.Subcommands.Add(VisitorGroupsCommand.Create(options));
        root.Subcommands.Add(JobsCommand.Create(options));
        root.Subcommands.Add(BlobCommand.Create(options));
        root.Subcommands.Add(SqlCommand.Create(options));
        root.Subcommands.Add(ExportCommand.Create(options));
        root.Subcommands.Add(SyncCommand.Create(options));
        root.Subcommands.Add(ServeCommand.Create(options));
        root.Subcommands.Add(EnvCommand.Create(options));
        root.Subcommands.Add(IdeCommand.Create(options));
        root.Subcommands.Add(DriftCommand.Create(options));
        root.Subcommands.Add(SetCommand.Create(options));
        root.Subcommands.Add(CreateCommand.Create(options));
        root.Subcommands.Add(AreaCommand.Create(options));
        root.Subcommands.Add(CompositionCommand.Create(options));
        root.Subcommands.Add(BlockCommand.Create(options));
        root.Subcommands.Add(UploadCommand.Create(options));
        root.Subcommands.Add(TranslateCommand.Create(options));
        root.Subcommands.Add(PublishCommand.Create(options));
        root.Subcommands.Add(UnpublishCommand.Create(options));
        root.Subcommands.Add(DiscardCommand.Create(options));
        root.Subcommands.Add(MoveCommand.Create(options));
        root.Subcommands.Add(DeleteCommand.Create(options));
        root.Subcommands.Add(RestoreCommand.Create(options));
        root.Subcommands.Add(AccessCommand.Create(options));
        root.Subcommands.Add(UsersCommand.Create(options));
        root.Subcommands.Add(CommerceCommand.Create(options));
        root.Subcommands.Add(ApplyCommand.Create(options));
        root.Subcommands.Add(SkillCommand.Create(options));
        root.Subcommands.Add(SchemaCommand.Create(options));
        return root;
    }
}
