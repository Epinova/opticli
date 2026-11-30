using System.Globalization;
using System.Net;
using Microsoft.Data.SqlClient;
using OptiCli.Core.Cms;
using OptiCli.Core.Content;
using OptiCli.Core.Data;
using OptiCli.Core.Properties;
using OptiCli.Protocol;

namespace OptiCli.Core.Queries;

/// <summary>Link kinds, from <c>tblContentSoftlink.LinkType</c> (<c>ReferenceType</c>).</summary>
[ValueSetName("LinkKind")]
public static class LinkKinds
{
    /// <summary><c>PageLinkReference</c> (1): ContentAreas, content references, and links to content in rich text and link properties.</summary>
    public const string Content = "content";

    /// <summary><c>ExternalReference</c> (2): a URL that isn't a permanent link to content.</summary>
    public const string External = "external";

    /// <summary><c>ImageReference</c> (5): an image in rich text.</summary>
    public const string Image = "image";

    public const string Other = "other";

    public static readonly IReadOnlyList<string> Filterable = [Content, External, Image];

    public static string From(int? linkType) => linkType switch
    {
        1 => Content,
        2 => External,
        5 => Image,
        _ => Other,
    };
}

/// <summary>What the CMS's Link Validation job recorded for a link.</summary>
[ValueSetName("LinkJobState")]
public static class LinkJobStates
{
    /// <summary>Never checked: the job hasn't run since the link was saved, or never checks it (a link that isn't http(s), such as <c>mailto:</c>; on CMS 13 one on a blueprint).</summary>
    public const string Unchecked = "unchecked";

    /// <summary>Checked and working.</summary>
    public const string Ok = "ok";

    /// <summary>Checked and broken: the CMS's own broken-links report lists it.</summary>
    public const string Broken = "broken";

    /// <summary>Checked with no status: an exclude pattern, a robots.txt that forbids it, or internal links turned off (on CMS 13 before <c>EPiServer.LinkAnalyzer</c> 13.5 also a host it couldn't reach).</summary>
    public const string Skipped = "skipped";
}

/// <summary>Why a link is broken.</summary>
[ValueSetName("LinkReason")]
public static class LinkReasons
{
    /// <summary>The linked content doesn't exist (deleted for good, or never in this database).</summary>
    public const string Missing = "missing";

    /// <summary>The linked page, media or folder is in the recycle bin.</summary>
    public const string Deleted = "deleted";

    /// <summary>The linked page or media has no published version the CMS would show (or one scheduled for later).</summary>
    public const string Unpublished = "unpublished";

    /// <summary>The linked page or media's stop-publish date has passed.</summary>
    public const string Expired = "expired";

    /// <summary>The job got an HTTP status other than success (on CMS 13 also its own: 503 when the host couldn't be reached, 408 on a timeout, 400 for a bad URL).</summary>
    public const string Http = "http";

    /// <summary>CMS 12: the job got no HTTP status (the host's name didn't resolve, no connection, a bad URL), only <c>linkStatus</c>.</summary>
    public const string Unreachable = "unreachable";

    /// <summary>The reasons the database alone can tell, for links to content.</summary>
    public static readonly IReadOnlyList<string> FromDatabase = [Missing, Deleted, Unpublished, Expired];
}

/// <summary>One link of <c>opticli links</c>: where it is (the owner), where it goes, and whether it is broken.</summary>
/// <param name="Ref">The content the link is on (its published version holds it).</param>
/// <param name="Language">The owner's language branch the link is in.</param>
/// <param name="Property">The owner's property (top level), when the CMS recorded it.</param>
/// <param name="Path">The owner's names from below the root, joined with <c> / </c>.</param>
/// <param name="Kind">One of <see cref="LinkKinds"/>.</param>
/// <param name="Url">The link as stored: a permanent link (<c>~/link/&lt;guid&gt;.aspx</c>) for content, else the URL.</param>
/// <param name="Target">For a link to content: the linked content's ref, when it exists.</param>
/// <param name="TargetName">The linked content's name (master branch).</param>
/// <param name="Broken">The job found it broken, or the database shows a link to content is.</param>
/// <param name="Source">Where <paramref name="Broken"/> comes from: <c>job</c> (its status) or <c>database</c> (opticli's check of links to content, also when the job hasn't run).</param>
/// <param name="Reason">One of <see cref="LinkReasons"/>.</param>
/// <param name="Job">One of <see cref="LinkJobStates"/>.</param>
/// <param name="HttpStatus">The HTTP status the job recorded.</param>
/// <param name="LinkStatus">CMS 12: the <c>WebExceptionStatus</c> the job recorded, by name (<c>ProtocolError</c>, <c>UnknownError</c>).</param>
/// <param name="FirstBroken">When the job first found it broken; for the database's answer, when the content was deleted or expired, where known (UTC).</param>
/// <param name="LastChecked">When the job last checked it (UTC).</param>
public sealed record LinkRow(
    string Ref, string? Name, string? Type, string? Language, string? Property, string Path,
    [property: OutputValues(typeof(LinkKinds))] string Kind, string Url, string? Target, string? TargetName,
    bool Broken, string? Source, [property: OutputValues(typeof(LinkReasons))] string? Reason,
    [property: OutputValues(typeof(LinkJobStates))] string Job, int? HttpStatus, string? LinkStatus, DateTime? FirstBroken, DateTime? LastChecked)
{
    /// <summary>With <c>--pages</c>, for a link in a block: the pages (and other content) that show the block.</summary>
    public IReadOnlyList<LinkPage>? Pages { get; init; }
}

/// <summary>Content that shows a block a link is in (<c>where-used --pages</c>).</summary>
/// <param name="Via">The blocks in between, from the page down; left out when the page uses the block directly.</param>
public sealed record LinkPage(string Ref, string? Name, string? Language, string? Url, IReadOnlyList<string>? Via);

/// <summary>One language branch of linked content, as the database check reads it.</summary>
/// <param name="FetchData">A page that fetches its data from another: the CMS checks that page too.</param>
public sealed record LinkedBranch(int LanguageId, VersionStatus Status, DateTime? StartPublish, DateTime? StopPublish, Guid? FetchData);

/// <summary>Linked content, as the database check reads it.</summary>
/// <param name="Routable">Pages, media and folders (<c>IRoutable</c>): only these are broken by being deleted or unpublished.</param>
/// <param name="Versionable">Pages and media (<c>IVersionable</c>): folders have no status or dates.</param>
/// <param name="AncestorIds">Root first, for the language settings.</param>
public sealed record LinkedContent(
    int Id, Guid Guid, string? Name, bool Routable, bool Versionable, bool Deleted, DateTime? DeletedDate,
    int MasterLanguageId, IReadOnlyList<int> AncestorIds, IReadOnlyDictionary<int, LinkedBranch> Branches);

/// <summary>
/// The CMS's check of a link to content (<c>LinkValidationRunner</c>, <c>InternalLinkValidation = Api</c>, the default), from
/// the database: <c>IContentLoader.Get(guid)</c> in the job's language (the first enabled language branch, with the
/// language settings' replacement and fallbacks, then the master branch), then broken when the content is missing, or is
/// routable and not published (<c>IPublishedStateAssessor.IsPublished</c>: in the recycle bin, no published version,
/// a start-publish date ahead, a stop-publish date passed, or a fetch-data page whose source is any of these).
/// </summary>
public static class LinkCheck
{
    /// <summary>The GUID of a permanent link as the CMS parses one (<c>PermanentLinkUtility.GetGuid</c>): <c>~/link/&lt;32 hex&gt;[.ext][?...]</c>, or <c>/link/...</c>, also inside an absolute URL.</summary>
    public static Guid? PermanentLinkGuid(string? url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return null;
        }
        var path = url;
        if (Uri.TryCreate(url, UriKind.Absolute, out var absolute) && absolute.Scheme is "http" or "https")
        {
            path = absolute.PathAndQuery;
        }
        var prefix = path.StartsWith("~/link/", StringComparison.OrdinalIgnoreCase) ? 7 : path.StartsWith("/link/", StringComparison.OrdinalIgnoreCase) ? 6 : -1;
        if (prefix < 0)
        {
            return null;
        }
        var rest = path.AsSpan(prefix);
        if (rest.IndexOf('?') is var query and > -1)
        {
            rest = rest[..query];
        }
        if (rest.Length < 32 || (rest.Length > 32 && rest[32] != '.') || rest[32..].Contains('/'))
        {
            return null;
        }
        return Guid.TryParseExact(rest[..32], "N", out var guid) ? guid : null;
    }

    /// <summary>Why the CMS would call a link to <paramref name="guid"/> broken, and since when where known; null when it wouldn't.</summary>
    /// <param name="find">The linked content by GUID; null when it doesn't exist.</param>
    /// <param name="jobLanguage">The language the job loads content in: the first enabled language branch.</param>
    public static (string Reason, DateTime? Since)? Check(Guid guid, Func<Guid, LinkedContent?> find, int jobLanguage, LanguageSettings settings, Func<string, LanguageBranch?> byCode, DateTime now)
    {
        if (find(guid) is not { } target)
        {
            return (LinkReasons.Missing, null);
        }
        return target.Routable ? Unpublished(target, find, jobLanguage, settings, byCode, now, []) : null;
    }

    private static (string Reason, DateTime? Since)? Unpublished(LinkedContent target, Func<Guid, LinkedContent?> find, int jobLanguage, LanguageSettings settings, Func<string, LanguageBranch?> byCode, DateTime now, HashSet<Guid> checkedContent)
    {
        checkedContent.Add(target.Guid);
        if (target.Deleted)
        {
            return (LinkReasons.Deleted, target.DeletedDate);
        }
        if (!target.Versionable)
        {
            return null;
        }
        if (Shown(target, jobLanguage, settings, byCode) is not { } branch || branch.StartPublish > now)
        {
            return (LinkReasons.Unpublished, null);
        }
        if (branch.StopPublish < now)
        {
            return (LinkReasons.Expired, branch.StopPublish);
        }
        if (branch.FetchData is { } source && source != Guid.Empty && !checkedContent.Contains(source) && find(source) is { } fetched)
        {
            return Unpublished(fetched with { Routable = true }, find, jobLanguage, settings, byCode, now, checkedContent);
        }
        return null;
    }

    /// <summary>
    /// The branch the loader gives the job: the first published one of the job's language (or its replacement), its
    /// fallback languages and the master branch (<c>LanguagePipeline</c> with <c>FallbackWithMaster</c>); null when none is.
    /// </summary>
    public static LinkedBranch? Shown(LinkedContent target, int jobLanguage, LanguageSettings settings, Func<string, LanguageBranch?> byCode)
    {
        var candidates = new List<int>();
        var requested = jobLanguage;
        var rows = settings.Nearest(target.Id, target.AncestorIds)?.Rows ?? [];
        if (rows.FirstOrDefault(r => r.LanguageId == requested)?.ReplacementId is { } replacement && replacement != requested)
        {
            requested = replacement;
        }
        candidates.Add(requested);
        foreach (var code in rows.FirstOrDefault(r => r.LanguageId == requested)?.Fallback ?? [])
        {
            if (byCode(code) is { } fallback)
            {
                candidates.Add(fallback.Id);
            }
        }
        candidates.Add(target.MasterLanguageId);
        return candidates.Select(id => target.Branches.GetValueOrDefault(id)).FirstOrDefault(b => b is { Status: VersionStatus.Published });
    }

    /// <summary>What the job recorded: CMS 12 by <c>LinkStatus</c> (0 success), CMS 13 by <c>HttpStatusCode</c> (200 success), as each one's broken-links report reads it.</summary>
    public static string JobState(DateTime? lastChecked, int? httpStatus, int? linkStatus, bool cms13) =>
        lastChecked is null ? LinkJobStates.Unchecked
        : cms13 ? httpStatus switch { null => LinkJobStates.Skipped, 200 => LinkJobStates.Ok, _ => LinkJobStates.Broken }
        : linkStatus switch { null => LinkJobStates.Skipped, 0 => LinkJobStates.Ok, _ => LinkJobStates.Broken };

    /// <summary>A <c>WebExceptionStatus</c> by name.</summary>
    public static string? LinkStatusName(int? value) =>
        value is { } status ? Enum.IsDefined(typeof(WebExceptionStatus), status) ? ((WebExceptionStatus)status).ToString() : status.ToString(CultureInfo.InvariantCulture) : null;
}

/// <summary>What <see cref="LinkReader.ReadAsync"/> selects.</summary>
/// <param name="Under">Only links on this content and what is below it.</param>
/// <param name="Kind">One of <see cref="LinkKinds.Filterable"/>.</param>
/// <param name="Since">Only links found broken on or after this (UTC).</param>
public sealed record LinkQuery(int? Under = null, string? Kind = null, bool BrokenOnly = false, DateTime? Since = null);

/// <summary>The links and what was left out.</summary>
/// <param name="InRecycleBin">Broken links (or links, without <c>--broken</c>) on content in the recycle bin, left out.</param>
/// <param name="OnBlueprints">CMS 13: on Visual Builder blueprints, which the job never checks, left out.</param>
/// <param name="WithoutDate">With <c>--since</c>: broken links with no date to compare (the database's answer for missing or unpublished content), left out.</param>
public sealed record LinkReadResult(IReadOnlyList<LinkRow> Links, int Total, int Checked, int InRecycleBin, int OnBlueprints, int WithoutDate);

/// <summary>
/// <c>opticli links</c>: the links the CMS records for published content (<c>tblContentSoftlink</c>, one row per link in a
/// published version, replaced on each publish) with the Link Validation job's status, and opticli's own check of links
/// to content from the database (<see cref="LinkCheck"/>).
/// </summary>
public sealed class LinkReader(ContentSession session)
{
    private sealed record Stored(long Id, int Owner, int? Language, int? Definition, string Url, int? LinkType, DateTime? LastChecked, DateTime? FirstBroken, int? HttpStatus, int? LinkStatus);

    private static string LinksSql(bool linkStatus, bool under) => $"""
        SELECT s.pkID, s.fkOwnerContentID, s.OwnerLanguageID, s.fkOwnerPropertyDefinitionID, ISNULL(s.LinkURL, '') AS LinkURL, s.LinkType,
               s.LastCheckedDate, s.FirstDateBroken, s.HttpStatusCode, {(linkStatus ? "s.LinkStatus" : "CAST(NULL AS int)")} AS LinkStatus
        FROM tblContentSoftlink s
        {(under ? "JOIN tblContent o ON o.pkID = s.fkOwnerContentID WHERE (o.pkID = @under OR o.ContentPath LIKE @prefix)" : "")}
        """;

    private const string TargetsSql = """
        SELECT c.pkID, c.ContentGUID, c.fkContentTypeID, c.Deleted, c.DeletedDate, ISNULL(c.fkMasterLanguageBranchID, 0) AS Master,
               ISNULL(c.ContentPath, '') AS ContentPath, m.Name,
               cl.fkLanguageBranchID, cl.Status, cl.StartPublish, cl.StopPublish, cl.FetchData, cl.ContentLinkGUID
        FROM tblContent c
        LEFT JOIN tblContentLanguage cl ON cl.fkContentID = c.pkID
        LEFT JOIN tblContentLanguage m ON m.fkContentID = c.pkID AND m.fkLanguageBranchID = c.fkMasterLanguageBranchID
        WHERE c.ContentGUID IN ({0})
        """;

    public async Task<LinkReadResult> ReadAsync(LinkQuery query, CancellationToken cancellationToken)
    {
        var schema = session.Model.Schema;
        var cms13 = schema.Major >= 13;
        var hasLinkStatus = await HasColumnAsync("LinkStatus", cancellationToken);
        var parameters = new List<SqlParameter>();
        if (query.Under is { } under)
        {
            var header = await session.HeaderAsync(under, cancellationToken);
            parameters.Add(new SqlParameter("@under", under));
            parameters.Add(new SqlParameter("@prefix", $"{(header.ContentPath.Length == 0 ? "." : header.ContentPath)}{under.ToString(CultureInfo.InvariantCulture)}.%"));
        }
        var stored = await session.Db.QueryAsync(LinksSql(hasLinkStatus, query.Under is not null), r => new Stored(
            r.GetInt64(0), r.GetInt32(1), r.GetInt32OrNull("OwnerLanguageID"), r.GetInt32OrNull("fkOwnerPropertyDefinitionID"), r.GetString(4),
            r.GetInt32OrNull("LinkType"), r.GetDateTimeOrNull("LastCheckedDate"), r.GetDateTimeOrNull("FirstDateBroken"),
            r.GetInt32OrNull("HttpStatusCode"), r.GetInt32OrNull("LinkStatus")), cancellationToken, [.. parameters]);
        if (query.Kind is { } kind)
        {
            stored = stored.Where(s => LinkKinds.From(s.LinkType) == kind).ToList();
        }

        // The database's check of every link to content: the targets in one pass, fetch-data sources after them.
        var guids = stored.Select(s => LinkCheck.PermanentLinkGuid(s.Url)).OfType<Guid>().Distinct().ToList();
        var targets = await TargetsAsync(guids, cancellationToken);
        var jobLanguage = session.Model.Languages.FirstOrDefault(l => l.Enabled && !l.IsInvariant)?.Id ?? 0;
        var now = DateTime.UtcNow;
        var checks = guids.ToDictionary(g => g, g => LinkCheck.Check(g, targets.GetValueOrDefault, jobLanguage, session.Model.LanguageSettings, session.Model.LanguageByCode, now));

        var candidates = new List<(Stored Link, string Job, (string Reason, DateTime? Since)? Database)>();
        foreach (var link in stored)
        {
            var job = LinkCheck.JobState(link.LastChecked, link.HttpStatus, link.LinkStatus, cms13);
            var database = LinkCheck.PermanentLinkGuid(link.Url) is { } guid ? checks[guid] : null;
            if (query.BrokenOnly && job != LinkJobStates.Broken && database is null)
            {
                continue;
            }
            candidates.Add((link, job, database));
        }

        await session.Identities.LoadAsync(candidates.Select(c => c.Link.Owner).Distinct(), [], cancellationToken);
        var owners = candidates.Select(c => session.Identities.Header(c.Link.Owner)).OfType<ContentHeader>().ToList();
        await session.Identities.LoadAsync(owners.SelectMany(o => o.AncestorIds).Distinct(), [], cancellationToken);

        int inBin = 0, blueprints = 0, withoutDate = 0;
        var rows = new List<LinkRow>();
        foreach (var (link, job, database) in candidates)
        {
            var owner = session.Identities.Header(link.Owner);
            if (owner is { Deleted: true } && query.Under is null)
            {
                inBin++;
                continue;
            }
            if (owner is { Blueprint: true })
            {
                blueprints++;
                continue;
            }
            var broken = job == LinkJobStates.Broken || database is not null;
            var firstBroken = link.FirstBroken ?? database?.Since;
            if (query.Since is { } since && broken)
            {
                if (firstBroken is null)
                {
                    withoutDate++;
                    continue;
                }
                if (firstBroken < since)
                {
                    continue;
                }
            }
            else if (query.Since is not null)
            {
                continue;
            }
            var language = link.Language is { } languageId ? session.Model.Language(languageId) : null;
            var identity = owner is null ? ContentIdentity.MissingId(link.Owner) : session.Identities.Describe(owner, language);
            var target = LinkCheck.PermanentLinkGuid(link.Url) is { } targetGuid ? targets.GetValueOrDefault(targetGuid) : null;
            rows.Add(new LinkRow(
                identity.Ref!, identity.Name, identity.Type, language?.DisplayCode,
                link.Definition is { } definition and > 0 ? PropertyPaths.Describe(session.Model, definition, null) : null,
                owner is null ? "" : PathOf(owner),
                LinkKinds.From(link.LinkType), link.Url, target?.Id.ToString(CultureInfo.InvariantCulture), target?.Name,
                broken,
                database is not null ? "database" : job == LinkJobStates.Broken ? "job" : null,
                database?.Reason ?? (job == LinkJobStates.Broken ? (link.HttpStatus is null ? LinkReasons.Unreachable : LinkReasons.Http) : null),
                job, link.HttpStatus, cms13 ? null : LinkCheck.LinkStatusName(link.LinkStatus), firstBroken, link.LastChecked));
        }
        var ordered = rows
            .OrderBy(r => r.Path, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Ref, StringComparer.Ordinal)
            .ThenBy(r => r.Language, StringComparer.Ordinal)
            .ThenBy(r => r.Property, StringComparer.Ordinal)
            .ThenBy(r => r.Url, StringComparer.Ordinal)
            .ToList();
        return new LinkReadResult(ordered, stored.Count, stored.Count(s => s.LastChecked is not null), inBin, blueprints, withoutDate);
    }

    /// <summary>With <c>--pages</c>: the content that shows each block a link is on.</summary>
    public async Task<IReadOnlyList<LinkRow>> WithPagesAsync(IReadOnlyList<LinkRow> rows, CancellationToken cancellationToken)
    {
        var pages = new Dictionary<string, IReadOnlyList<LinkPage>>();
        var reader = new PageUsageReader(session);
        foreach (var owner in rows.Select(r => r.Ref).Distinct())
        {
            if (!int.TryParse(owner, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || session.Identities.Header(id) is not { } header
                || !session.Model.Kind(header.TypeId).IsBlock())
            {
                continue;
            }
            pages[owner] = (await reader.FindAsync(header, cancellationToken))
                .Select(p => new LinkPage(p.Usage.Ref, p.Usage.Name, p.Usage.Language, p.Usage.Url, p.Via.Count > 0 ? p.Via : null))
                .DistinctBy(p => (p.Ref, p.Language))
                .ToList();
        }
        return rows.Select(r => pages.TryGetValue(r.Ref, out var found) ? r with { Pages = found } : r).ToList();
    }

    private string PathOf(ContentHeader header)
    {
        var names = header.AncestorIds.Skip(1).Append(header.Id)
            .Select(id => session.Identities.Header(id) is { } h ? h.LanguageRow(null)?.Name ?? $"#{id}" : $"#{id}");
        return string.Join(" / ", names);
    }

    private async Task<bool> HasColumnAsync(string column, CancellationToken cancellationToken) =>
        (await session.Db.QueryAsync("SELECT COUNT(*) FROM sys.columns WHERE object_id = OBJECT_ID(N'tblContentSoftlink') AND name = @column",
            r => r.GetInt32(0), cancellationToken, new SqlParameter("@column", column))).Single() > 0;

    /// <summary>The linked content, and the content fetch-data pages among it fetch from, by GUID.</summary>
    private async Task<Dictionary<Guid, LinkedContent>> TargetsAsync(IReadOnlyList<Guid> guids, CancellationToken cancellationToken)
    {
        var found = new Dictionary<Guid, LinkedContent>();
        var asked = new HashSet<Guid>();
        var next = guids.ToList();
        while (next.Count > 0)
        {
            asked.UnionWith(next);
            foreach (var list in SqlLists.Guids(next))
            {
                var rows = await session.Db.QueryAsync(string.Format(CultureInfo.InvariantCulture, TargetsSql, list), r => (
                    Id: r.GetInt32(0), Guid: r.GetGuid(1), TypeId: r.GetInt32(2), Deleted: r.GetBoolean(3), DeletedDate: r.GetDateTimeOrNull("DeletedDate"),
                    Master: r.GetInt32("Master"), Path: r.GetString(6), Name: r.GetStringOrNull("Name"),
                    Branch: r.GetInt32OrNull("fkLanguageBranchID") is { } language
                        ? new LinkedBranch(language, VersionStatuses.From(r.GetInt32OrNull("Status")), r.GetDateTimeOrNull("StartPublish"), r.GetDateTimeOrNull("StopPublish"),
                            r.GetBooleanOrNull("FetchData") == true ? r.GetGuidOrNull("ContentLinkGUID") : null)
                        : null), cancellationToken);
                foreach (var group in rows.GroupBy(r => r.Id))
                {
                    var first = group.First();
                    var kind = session.Model.Kind(first.TypeId);
                    found[first.Guid] = new LinkedContent(first.Id, first.Guid, first.Name,
                        Routable: kind.IsPage() || kind is ContentKind.Media or ContentKind.Folder,
                        Versionable: kind.IsPage() || kind is ContentKind.Media,
                        first.Deleted, first.DeletedDate, first.Master, ContentPaths.Parse(first.Path),
                        group.Where(r => r.Branch is not null).ToDictionary(r => r.Branch!.LanguageId, r => r.Branch!));
                }
            }
            next = found.Values.SelectMany(t => t.Branches.Values).Select(b => b.FetchData).OfType<Guid>().Where(g => g != Guid.Empty && !asked.Contains(g)).Distinct().ToList();
        }
        return found;
    }
}
