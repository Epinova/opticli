using System.Data;
using Microsoft.Data.SqlClient;
using OptiCli.Core.Errors;
using OptiCli.Core.Safety;

namespace OptiCli.Core.Data;

/// <summary>
/// The only place opticli opens a SQL connection. It accepts nothing but a
/// <see cref="VerifiedConnectionString"/>, re-checks that SqlClient connects to the server that was checked, and
/// runs fixed, parameterised queries owned by the readers in this assembly.
/// </summary>
public sealed class CmsDatabase : IAsyncDisposable
{
    private readonly SqlConnection _connection;

    private CmsDatabase(SqlConnection connection, VerifiedConnectionString connectionString)
    {
        _connection = connection;
        ConnectionString = connectionString;
    }

    public VerifiedConnectionString ConnectionString { get; }

    public string Server => ConnectionString.Server;

    public string? Database => ConnectionString.Database;

    private CmsSchema? _schema;

    /// <summary>The database's CMS schema, read on first use and kept for the connection's life (one invocation).</summary>
    public async Task<CmsSchema> SchemaAsync(CancellationToken cancellationToken) =>
        _schema ??= (await QueryAsync(CmsSchema.Sql, r => new CmsSchema(
            r.GetInt32OrNull("SchemaVersion"),
            r.GetBooleanOrNull("ItemTypeID") == true,
            r.GetBooleanOrNull("Applications") == true,
            r.GetBooleanOrNull("Variations") == true,
            r.GetBooleanOrNull("Blueprints") == true,
            r.GetBooleanOrNull("Compositions") == true), cancellationToken)).Single();

    /// <param name="connectTimeoutSeconds">Overrides the string's connect timeout (a quick check that shouldn't wait long).</param>
    public static async Task<CmsDatabase> OpenAsync(VerifiedConnectionString connectionString, CancellationToken cancellationToken, int? connectTimeoutSeconds = null)
    {
        var builder = Builder(connectionString);
        if (connectTimeoutSeconds is { } seconds)
        {
            builder.ConnectTimeout = seconds;
        }

        if (ConnectionSafety.Unusable(builder.ConnectionString) is { } unusable)
        {
            throw new RefusedException(unusable, ConnectionSafety.UnusableHint);
        }
        SqlConnection connection;
        try
        {
            connection = new SqlConnection(builder.ConnectionString);
        }
        catch (ArgumentException ex)
        {
            // SqlClient checks some values only here, e.g. a database file to attach that it can't find a path for.
            throw new RefusedException($"{ConnectionSafety.UnusableHere} {ex.Message}", ConnectionSafety.UnusableHint);
        }
        catch (NotSupportedException ex)
        {
            throw new RefusedException($"{ConnectionSafety.UnusableHere} {ex.Message}", ConnectionSafety.ProtocolHint);
        }
        if (connectionString.IsLocal
            ? !ConnectionSafety.IsLocalDataSource(connection.DataSource)
            : !string.Equals(connection.DataSource, connectionString.Server, StringComparison.OrdinalIgnoreCase))
        {
            await connection.DisposeAsync();
            throw new RefusedException($"Refusing to connect: server '{connection.DataSource}' is not the one that was checked ('{connectionString.Server}').");
        }

        EntraTokenCapture.Prepare(builder.Authentication);
        try
        {
            await connection.OpenAsync(cancellationToken);
        }
        catch (NotSupportedException ex)
        {
            // A protocol SqlClient has only on Windows, e.g. a named pipe (np:): PlatformNotSupportedException.
            await connection.DisposeAsync();
            throw new RefusedException($"{ConnectionSafety.UnusableHere} {ex.Message}", ConnectionSafety.ProtocolHint);
        }
        catch (SqlException ex) when (LoginFailure.Matches(ex))
        {
            // The server answered: the network is fine, the login (or the database) is what's wrong.
            await connection.DisposeAsync();
            throw LoginFailure.Create(ex, connectionString, builder, EntraTokenCapture.LastToken);
        }
        catch (SqlException ex)
        {
            await connection.DisposeAsync();
            throw new UnreachableException(
                $"Could not connect to database '{connectionString.Database}' on '{connectionString.Server}': {ex.Message}",
                connectionString.IsLocal
                    ? "Check that the local SQL Server is running and the database exists; `opticli doctor` shows which connection string was used and where it came from."
                    : "Check the network (VPN) and the server's firewall (Azure SQL allows only listed client IPs, or none with public network access denied); for Microsoft Entra authentication, sign in with `az login` first. `opticli doctor` shows which connection string was used.",
                ex);
        }

        return new CmsDatabase(connection, connectionString);
    }

    /// <summary>The string opticli connects with: its own application name, and the read-only intent where it applies.</summary>
    internal static SqlConnectionStringBuilder Builder(VerifiedConnectionString connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString.Value) { ApplicationName = "opticli" };
        if (connectionString.IsLocal)
        {
            // A hint only (it matters for availability-group listeners); read-only is enforced by opticli running
            // fixed SELECTs, not by the server. Left off for remote servers: on Azure SQL it routes to a read
            // replica, which can lag behind the writes the site just made.
            builder.ApplicationIntent = ApplicationIntent.ReadOnly;
        }
        else if (connectionString.IsProduction && !builder.ShouldSerialize("Application Intent"))
        {
            // Production is only read, so a replica's lag doesn't matter, and the load stays off the primary. A string
            // that sets the intent itself keeps it.
            builder.ApplicationIntent = ApplicationIntent.ReadOnly;
        }
        return builder;
    }

    internal async Task<IReadOnlyList<T>> QueryAsync<T>(
        string sql,
        Func<SqlDataReader, T> map,
        CancellationToken cancellationToken,
        params SqlParameter[] parameters)
    {
        await using var command = new SqlCommand(sql, _connection) { CommandType = CommandType.Text };
        command.Parameters.AddRange(parameters);

        try
        {
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var rows = new List<T>();
            while (await reader.ReadAsync(cancellationToken))
            {
                rows.Add(map(reader));
            }
            return rows;
        }
        catch (SqlException ex) when (ex.Number is 208 or 2812)
        {
            // 208 = invalid object name, 2812 = unknown stored procedure.
            throw new NotFoundException(
                $"Database '{Database}' does not look like an Optimizely CMS database: {ex.Message}",
                "Check that the connection string points at the site's CMS database (`opticli doctor`).");
        }
        catch (SqlException ex)
        {
            throw new UnreachableException(
                $"The query on database '{Database}' failed: {ex.Message}",
                "A timeout or dropped connection usually passes on a retry; a permission error means the login can't read the CMS tables (`opticli doctor`).",
                ex);
        }
    }

    /// <summary>
    /// Runs caller-supplied SQL (already checked by <see cref="Sql.SqlStatementGuard"/>) inside a
    /// transaction that is always rolled back, so even a statement the guard missed changes nothing.
    /// </summary>
    /// <param name="maxRows">Rows returned; one more is read to tell whether the result was cut.</param>
    /// <param name="convert">Turns each non-null value into its output form.</param>
    /// <exception cref="UsageException">SQL Server rejected the query.</exception>
    /// <exception cref="InternalException">The transaction was gone before the rollback.</exception>
    internal async Task<Sql.SqlResult> QueryRolledBackAsync(string sql, int maxRows, Func<object, object?> convert, CancellationToken cancellationToken)
    {
        await using var transaction = (SqlTransaction)await _connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        Sql.SqlResult result;
        try
        {
            result = await ReadAsync();
        }
        catch (SqlException ex)
        {
            await TryRollbackAsync(transaction);
            throw new UsageException($"SQL Server rejected the query: {ex.Message}", RejectedHint(ex.Number));
        }
        catch
        {
            await TryRollbackAsync(transaction);
            throw;
        }

        // A SELECT never ends the transaction it runs in. If this one is gone, something in the statement committed or
        // rolled it back, and what it changed may have been kept: say so rather than return the rows.
        if (transaction.Connection is not null)
        {
            try
            {
                await transaction.RollbackAsync(CancellationToken.None);
                return result;
            }
            catch (Exception ex) when (ex is InvalidOperationException or SqlException)
            {
                // The server found no transaction to roll back.
            }
        }
        throw new InternalException(
            "The transaction around the query ended before opticli rolled it back, so its changes may have been kept.",
            "This should never happen for a SELECT; check the database for changes and report it as an opticli bug.");

        async Task<Sql.SqlResult> ReadAsync()
        {
            await using var command = new SqlCommand(sql, _connection, transaction) { CommandType = CommandType.Text, CommandTimeout = 60 };
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            var columns = new List<string>();
            for (var i = 0; i < reader.FieldCount; i++)
            {
                var name = string.IsNullOrEmpty(reader.GetName(i)) ? $"column{i + 1}" : reader.GetName(i);
                var unique = name;
                for (var n = 2; columns.Contains(unique, StringComparer.OrdinalIgnoreCase); n++)
                {
                    unique = $"{name}_{n}";
                }
                columns.Add(unique);
            }

            var rows = new List<Dictionary<string, object?>>();
            var truncated = false;
            while (await reader.ReadAsync(cancellationToken))
            {
                if (rows.Count == maxRows)
                {
                    // Read the rest without keeping it. Disposing the reader would read it too, but would swallow an
                    // error SQL Server sends after the cut (a recursive CTE running past MAXRECURSION) and leave the
                    // transaction ended, which then looks like a statement that committed.
                    truncated = true;
                    while (await reader.ReadAsync(cancellationToken))
                    {
                    }
                    break;
                }
                var row = new Dictionary<string, object?>(columns.Count);
                for (var i = 0; i < columns.Count; i++)
                {
                    try
                    {
                        row[columns[i]] = reader.IsDBNull(i) ? null : convert(reader.GetValue(i));
                    }
                    catch (Exception ex) when (ex is FileNotFoundException or FileLoadException && ex.Message.Contains("Microsoft.SqlServer.Types", StringComparison.Ordinal))
                    {
                        // geography, geometry and hierarchyid come back as .NET types from an assembly opticli doesn't ship.
                        throw new UsageException(
                            $"Column '{columns[i]}' is a SQL Server CLR type (geography, geometry or hierarchyid), which opticli can't read as it is.",
                            $"Select it as text instead, e.g. {columns[i]}.ToString() AS {columns[i]} (for geography and geometry also .STAsText()).");
                    }
                }
                rows.Add(row);
            }
            return new Sql.SqlResult(columns, rows, rows.Count, truncated ? true : null, RolledBack: true);
        }
    }

    /// <summary>The hint for a query SQL Server rejected, by its error number.</summary>
    internal static string RejectedHint(int number) => number switch
    {
        // The statement terminated. The maximum recursion 100 has been exhausted before statement completion.
        530 => "A recursive CTE went more than 100 levels deep (SQL Server's default limit): end the query with OPTION (MAXRECURSION 1000), or 0 for no limit, and check that the recursion can't loop.",
        _ => "Check table and column names with `opticli sql \"SELECT name FROM sys.tables\"`.",
    };

    private static async Task TryRollbackAsync(SqlTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is InvalidOperationException or SqlException)
        {
            // The query failed and the server already ended the transaction (deadlock victim, dropped connection):
            // nothing is left to roll back, and the original error is the one worth reporting.
        }
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
