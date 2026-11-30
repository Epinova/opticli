using System.CommandLine;
using System.Globalization;
using OptiCli.Cli;
using OptiCli.Core.Errors;
using OptiCli.Core.Jobs;
using OptiCli.Core.Queries;
using OptiCli.Protocol;

namespace OptiCli.Commands;

internal static class LinksCommand
{
    /// <summary>The Link Validation job's GUID (<c>LinkValidationJob</c>'s <c>[ScheduledPlugIn]</c>).</summary>
    public static readonly Guid LinkValidationJob = Guid.Parse("6bce1827-f306-476a-b766-2b35838f6ea0");

    public static Command Create(GlobalOptions options)
    {
        var broken = new Option<bool>("--broken")
        {
            Description = "Only broken links: those the Link Validation job found broken, and links to content the database shows are (missing, in the recycle bin, unpublished or expired), also when the job hasn't run.",
        };
        var under = new Option<string?>("--under") { Description = "Only links on this content and what is below it.", HelpName = "ref" };
        var kind = new Option<string?>("--kind") { Description = "Only links of this kind: content (ContentAreas, references, links to content), external or image.", HelpName = "kind" };
        kind.AcceptOnlyFromAmong([.. LinkKinds.Filterable]);
        var since = new Option<string?>("--since") { Description = $"Only links found broken since: {JobTimes.SinceSyntax}. The database's answer has a date for deleted and expired content only.", HelpName = "date|age" };
        var pages = new Option<bool>("--pages")
        {
            Description = $"For a link in a block: also the pages (and other content) that show the block (pages, with via: the blocks in between, at most {PageUsageReader.MaxDepth} deep).",
        };
        var site = new Option<string?>("--site") { Description = "The site to resolve --under's URL or path against.", HelpName = "name" };
        var list = new ListOptions(options);

        var command = new Command("links", """
            List the links on published content, as the CMS records them (tblContentSoftlink: ContentAreas, content references,
            link and URL properties, links and images in rich text; drafts' links aren't recorded), each with its owner (ref,
            name, language, property, path), where it goes (kind content, external or image; url; target and targetName for
            content) and its status: job (unchecked, ok, broken, skipped: what the CMS's Link Validation job recorded),
            httpStatus, linkStatus (CMS 12), lastChecked, firstBroken. broken is true when the job found it broken (source: job)
            or, for a link to content, when the database shows it is (source: database): the content is missing, in the
            recycle bin, has no published version the CMS shows, or its stop-publish date has passed (reason). That check
            follows the job's own (its language, then the master branch) and needs no job run; external links are only checked
            by the job: opticli jobs run "Link Validation". Links on content in the recycle bin, and on CMS 13 on blueprints,
            are left out. Sorted by the owner's path.
            Example: opticli links --broken
            Example: opticli links --broken --under /en/about-us/ --kind content --pages
            """);
        command.Options.Add(broken);
        command.Options.Add(under);
        command.Options.Add(kind);
        command.Options.Add(since);
        command.Options.Add(pages);
        command.Options.Add(site);
        list.AddTo(command);

        CommandRunner.SetHandler<IReadOnlyList<LinkRow>>(command, options, async (context, cancellationToken) =>
        {
            var parse = context.Parse;
            var from = parse.GetValue(since) is { } text ? JobTimes.ParseSince(text, DateTime.UtcNow) : (DateTime?)null;
            if (from is not null && !parse.GetValue(broken))
            {
                throw new UsageException("--since goes with --broken: it compares when a link was found broken.");
            }
            await using var session = await context.OpenContentAsync(cancellationToken);
            int? underId = parse.GetValue(under) is { } underRef ? (await session.LocateAsync(underRef, parse.GetValue(site), cancellationToken)).Id : null;
            var reader = new LinkReader(session);
            var result = await reader.ReadAsync(new LinkQuery(underId, parse.GetValue(kind), parse.GetValue(broken), from), cancellationToken);
            var page = list.Apply(parse, result.Links);
            var items = parse.GetValue(pages) ? await reader.WithPagesAsync(page.Items, cancellationToken) : page.Items;

            var warnings = new List<string>();
            var job = await JobReader.GetAsync(session.Db, LinkValidationJob, cancellationToken);
            if (job?.LastRun is not { } lastRun)
            {
                warnings.Add("The CMS's Link Validation job has never run here, so external links aren't checked (job: unchecked); links to content are checked from the database (source: database). Run it with: opticli jobs run \"Link Validation\".");
            }
            else
            {
                warnings.Add($"Link Validation last ran {lastRun.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC ({JobStatuses.Name(job.LastStatus)}{(JobViews.OneLine(job.LastText)?.TrimEnd('.') is { Length: > 0 } message ? $": {message}" : "")}); it has checked {result.Checked} of the {result.Total} links looked at.");
            }
            if (result.InRecycleBin > 0)
            {
                warnings.Add($"{result.InRecycleBin} link(s) on content in the recycle bin left out (--under the recycle bin lists them).");
            }
            if (result.OnBlueprints > 0)
            {
                warnings.Add($"{result.OnBlueprints} link(s) on Visual Builder blueprints left out: the job doesn't check them.");
            }
            if (result.WithoutDate > 0)
            {
                warnings.Add($"{result.WithoutDate} broken link(s) without a date to compare with --since left out: the database knows when content was deleted or expired, not when it went missing or unpublished.");
            }
            return new CommandResult<IReadOnlyList<LinkRow>>(items, page.Next, Warnings: warnings);
        });
        return command;
    }
}
