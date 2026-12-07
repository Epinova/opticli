using System.CommandLine;
using OptiCli.Core;
using OptiCli.Core.Configuration;
using OptiCli.Core.Content;
using OptiCli.Core.Data;
using OptiCli.Core.Discovery;
using OptiCli.Core.Drift;
using OptiCli.Core.Errors;
using OptiCli.Core.Output;
using OptiCli.Core.Safety;
using OptiCli.Core.Serve;
using OptiCli.Core.Writes;

namespace OptiCli.Cli;

/// <summary>
/// Per-invocation state: the parsed global options plus lazily resolved project and connection,
/// so commands that don't need the database never touch it.
/// </summary>
internal sealed class CliContext(ParseResult parse, GlobalOptions options, OptiCliEnvironment environment)
{
    private (ProjectInfo? Project, OptiCliException? Error)? _project;
    private AgentClient? _agent;
    private ConnectionResolution? _connection;
    private bool _databaseUsed;

    public ParseResult Parse { get; } = parse;

    /// <summary>The global options, to read one that a command treats specially (the sealed apply's <c>--db</c>, <c>--connection</c>).</summary>
    public GlobalOptions Options { get; } = options;

    public OptiCliEnvironment Environment { get; } = environment;

    public ConnectionRequest ConnectionRequest { get; } = new(
        parse.GetValue(options.ConnectionName) ?? ConnectionRequest.DefaultName,
        parse.GetValue(options.Connection),
        parse.GetValue(options.Profile),
        parse.GetValue(options.Database));

    /// <exception cref="OptiCliException">No unique CMS project could be found.</exception>
    public ProjectInfo Project => TryGetProject(out var error) ?? throw error!;

    public ProjectInfo? TryGetProject(out OptiCliException? error)
    {
        _project ??= LocateProject();
        error = _project.Value.Error;
        return _project.Value.Project;
    }

    public ConnectionResolution ResolveConnection() =>
        _connection ??= ConnectionResolver.Resolve(ConnectionRequest, TryGetProject(out _), Environment);

    /// <summary>
    /// The connection this command works with. Marks it used, so the response carries <c>meta.database</c> and
    /// warnings when it is remote.
    /// </summary>
    public VerifiedConnectionString UseConnection()
    {
        var resolution = ResolveConnection();
        if (resolution.Chosen is null && resolution.Failure is NotFoundException && TryGetProject(out var projectError) is null)
        {
            // "No connection string" is a symptom; the missing project is the cause worth reporting.
            throw projectError!;
        }
        var connection = resolution.Require();
        _databaseUsed = true;
        return connection;
    }

    public async Task<CmsDatabase> OpenDatabaseAsync(CancellationToken cancellationToken) =>
        await CmsDatabase.OpenAsync(UseConnection(), cancellationToken);

    /// <summary>Warnings about the command's input that any command can raise (an ambiguous URL ref); added to <c>meta.warnings</c>.</summary>
    public List<string> Warnings { get; } = [];

    /// <summary>Warnings about the database used: a production database, or a remote one that isn't the development database.</summary>
    public IReadOnlyList<string> DatabaseWarnings => _databaseUsed ? ResolveConnection().Warnings() : [];

    /// <summary><c>meta.database</c>: set when the database used is remote, or has a role other than <c>local</c>.</summary>
    public DatabaseMeta? DatabaseMeta =>
        _databaseUsed && ResolveConnection() is { Chosen: { } chosen } resolution && (chosen.IsLocal == false || chosen.Role is not (null or DatabaseRole.Local))
            ? new DatabaseMeta(chosen.Server, chosen.Database, chosen.IsLocal == true, resolution.IsDevelopment, chosen.Role)
            : null;

    /// <summary>
    /// Refuses a production database for a write, before anything is read or asked. Every write passes here: marked
    /// write commands before they run (<see cref="WriteCommands"/>), and <see cref="Writes"/>; the site's agent isn't
    /// reached for a production database either (<see cref="AgentProbe.ConnectAsync"/>). A development database that
    /// is production was refused when it was resolved: that refusal comes here too. Other resolution failures are left
    /// to the command.
    /// </summary>
    /// <exception cref="RefusedException">The database is production (<c>details.reason</c>: <c>prodDatabase</c>).</exception>
    public void RequireWritable()
    {
        var resolution = ResolveConnection();
        if (resolution.Chosen is { Role: DatabaseRole.Prod } production)
        {
            throw ProductionDatabase.Refusal("write to", production.Server, production.Database);
        }
        if (resolution.Chosen is null && resolution.Failure is RefusedException refused)
        {
            throw refused;
        }
    }

    /// <summary>Opens the database and loads the content model; disposing the session closes the connection.</summary>
    public async Task<ContentSession> OpenContentAsync(CancellationToken cancellationToken)
    {
        var db = await OpenDatabaseAsync(cancellationToken);
        try
        {
            return await ContentSession.OpenAsync(db, cancellationToken);
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }

    /// <summary>Where <c>serve</c> keeps this project's state and log.</summary>
    public StateStore StateStore => StateStore.For(Environment, Project.Directory);

    /// <summary>The project's running agent, verified to use the database opticli reads; connected once per invocation.</summary>
    /// <exception cref="UnreachableException">No agent runs (exit 4).</exception>
    /// <exception cref="RefusedException">The database is production (<see cref="AgentProbe.ConnectAsync"/> refuses it).</exception>
    public async Task<AgentClient> ConnectAgentAsync(CancellationToken cancellationToken) =>
        _agent ??= await AgentProbe.ConnectAsync(StateStore, UseConnection(), cancellationToken);

    /// <summary>Runs write operations against <paramref name="session"/>'s database and the project's agent.</summary>
    /// <param name="ask">
    /// On a terminal, ask whether a publish may include someone else's unpublished changes (and the like). Drift is
    /// asked about either way: once, before anything is written.
    /// </param>
    /// <exception cref="RefusedException">The database is production.</exception>
    public WriteExecutor Writes(ContentSession session, string? site = null, bool updateExisting = false, bool ask = true)
    {
        RequireWritable();
        return new(session, ConnectAgentAsync, site, TryGetProject(out _)?.Directory, updateExisting,
            ask && DatabasePrompt.CanAsk ? PendingDraftPrompt.Ask : null,
            ask && DatabasePrompt.CanAsk ? ReferencesPrompt.Ask : null,
            ask && DatabasePrompt.CanAsk ? ConfirmPrompt.Ask : null,
            AcceptedDrift,
            DatabasePrompt.CanAsk ? DriftPrompt.Ask : null);
    }

    /// <summary>The command's <c>--accept-drift</c>, on the write commands that have it.</summary>
    private string? AcceptedDrift =>
        Parse.CommandResult.Command.Options.FirstOrDefault(o => o.Name == WriteOptions.AcceptDriftName) is Option<string?> option ? Parse.GetValue(option) : null;

    /// <summary>
    /// Against a shared database: what <c>serve</c> found differs between the site's code and the database, as one short
    /// warning for every response, reads included.
    /// </summary>
    public IReadOnlyList<string> DriftWarnings
    {
        get
        {
            if (!_databaseUsed || ResolveConnection().Chosen is not { IsLocal: false } chosen || TryGetProject(out _) is null)
            {
                return [];
            }
            try
            {
                return StateStore.Read() is { Drift: { Fingerprint: not null } drift } state
                    && string.Equals(state.DbServer?.Trim(), chosen.Server?.Trim(), StringComparison.OrdinalIgnoreCase)
                    && string.Equals(state.DbName?.Trim(), chosen.Database?.Trim(), StringComparison.OrdinalIgnoreCase)
                        ? [DriftText.Warning(drift)]
                        : [];
            }
            catch (CorruptStateException)
            {
                return [];
            }
        }
    }

    private (ProjectInfo?, OptiCliException?) LocateProject()
    {
        try
        {
            return (ProjectLocator.Locate(Parse.GetValue(Options.Project), Environment.CurrentDirectory), null);
        }
        catch (OptiCliException ex)
        {
            return (null, ex);
        }
    }
}
