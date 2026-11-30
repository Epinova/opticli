using System.Globalization;
using System.Net.Http.Json;
using OptiCli.Core.Jobs;
using OptiCli.Core.Queries;

namespace OptiCli.Integration;

/// <summary>
/// <c>links</c>: after the CMS's Link Validation job has run, the links opticli calls broken by the job's status must be
/// the CMS's own list of broken links (<c>IContentSoftLinkStatusService.GetBrokenLinks</c>, through the edge-case
/// fixture's <c>GET /opticli-fixture/broken-links</c>), and the database's check of links to content must say what the job
/// says. On the edge-case site, BrokenLinksFixture.cs adds a page with a link of each kind that breaks.
/// </summary>
public sealed class LinksTests
{
    private static readonly Guid LinkValidation = Guid.Parse("6bce1827-f306-476a-b766-2b35838f6ea0");

    private sealed record CmsBrokenLink(long Id, string Owner, string? Language, string Url, int Kind, int? HttpStatus, DateTime? FirstBroken, DateTime? LastChecked);

    [SiteFact]
    public async Task After_the_job_the_broken_links_are_the_cms_s_and_the_database_check_agrees_with_the_job()
    {
        var cancellationToken = CancellationToken.None;
        await using var site = await SiteUnderTest.ConnectAsync(cancellationToken);
        if (await JobReader.GetAsync(site.Session.Db, LinkValidation, cancellationToken) is not { } job)
        {
            // A site without EPiServer.LinkAnalyzer.
            return;
        }
        var (run, _) = await JobRunner.RunAsync(site.Agent, site.Session.Db, job, sharedDatabase: false, new JobRunOptions(Timeout: TimeSpan.FromMinutes(15)), cancellationToken);
        Assert.Equal(Protocol.JobStatuses.Succeeded, run.Status);

        var reader = new LinkReader(site.Session);
        var all = await reader.ReadAsync(new LinkQuery(), cancellationToken);
        // Every link shown was checked (CMS 13's job skips blueprints' links, which aren't shown).
        Assert.DoesNotContain(all.Links, l => l.Job == LinkJobStates.Unchecked);

        // The database's answer for links to content is the job's.
        var disagree = all.Links
            .Where(l => LinkCheck.PermanentLinkGuid(l.Url) is not null && l.Job is LinkJobStates.Ok or LinkJobStates.Broken)
            .Where(l => (l.Reason is { } reason && LinkReasons.FromDatabase.Contains(reason)) != (l.Job == LinkJobStates.Broken))
            .Select(l => $"{l.Ref} {l.Language} {l.Property} {l.Url}: job {l.Job} ({l.HttpStatus}), database {l.Reason ?? "fine"}")
            .ToList();
        Assert.True(disagree.Count == 0, string.Join(Environment.NewLine, disagree));

        // The links the job found broken are the CMS's list, less those on content in the recycle bin (and blueprints).
        if (site.SiteUrl is not { } url)
        {
            return;
        }
        using var http = new HttpClient { BaseAddress = url };
        using var response = await http.GetAsync("opticli-fixture/broken-links", cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return;
        }
        var cms = (await response.Content.ReadFromJsonAsync<List<CmsBrokenLink>>(cancellationToken))!;
        await site.Session.Identities.LoadAsync(cms.Select(l => int.Parse(l.Owner.Split('_')[0], CultureInfo.InvariantCulture)), [], cancellationToken);
        var shown = cms
            .Where(l => site.Session.Identities.Header(int.Parse(l.Owner.Split('_')[0], CultureInfo.InvariantCulture)) is { Deleted: false, Blueprint: false })
            .Select(l => Key(l.Owner, l.Language, l.Url))
            .Order(StringComparer.Ordinal)
            .ToList();
        var ours = all.Links.Where(l => l.Job == LinkJobStates.Broken).Select(l => Key(l.Ref, l.Language, l.Url)).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(shown, ours);

        // --broken is every broken row.
        var broken = await reader.ReadAsync(new LinkQuery(BrokenOnly: true), cancellationToken);
        Assert.Equal(all.Links.Where(l => l.Broken).Select(l => Key(l.Ref, l.Language, l.Url)), broken.Links.Select(l => Key(l.Ref, l.Language, l.Url)));
        Assert.All(broken.Links.Where(l => l.Source == "job"), l => Assert.Equal(LinkJobStates.Broken, l.Job));

        if (await EdgeFixture.FindAsync(site, EdgeFixture.BrokenLinksPage, cancellationToken) is { } page)
        {
            var external = Assert.Single(all.Links, l => l.Ref == Ref(page.Id) && l.Url == EdgeFixture.UnreachableUrl);
            Assert.Equal(LinkKinds.External, external.Kind);
            if (site.Session.Model.Schema.Major < 13)
            {
                // CMS 12 records no HTTP status for a host that doesn't resolve, only the WebExceptionStatus.
                Assert.Equal((true, "job", LinkReasons.Unreachable, (int?)null, "UnknownError"), (external.Broken, external.Source, external.Reason, external.HttpStatus, external.LinkStatus));
            }
            else if (external.Job == LinkJobStates.Broken)
            {
                // EPiServer.LinkAnalyzer 13.5 and later record 503 for it.
                Assert.Equal(("job", LinkReasons.Http, (int?)503), (external.Source, external.Reason, external.HttpStatus));
            }
            else
            {
                // Before 13.5 no status at all: the CMS doesn't list it as broken either.
                Assert.Equal((false, LinkJobStates.Skipped), (external.Broken, external.Job));
            }
        }
    }

    [SiteFact]
    public async Task The_database_finds_each_kind_of_broken_link_to_content_without_the_job()
    {
        var cancellationToken = CancellationToken.None;
        await using var site = await SiteUnderTest.ConnectAsync(cancellationToken);
        if (await EdgeFixture.FindAsync(site, EdgeFixture.BrokenLinksPage, cancellationToken) is not { } page)
        {
            return;
        }
        var reader = new LinkReader(site.Session);
        var onPage = await reader.ReadAsync(new LinkQuery(Under: page.Id), cancellationToken);
        var database = onPage.Links
            .Where(l => l.Reason is { } reason && LinkReasons.FromDatabase.Contains(reason))
            .Select(l => $"{l.Property} {l.Kind} {l.Reason}")
            .Order(StringComparer.Ordinal);
        Assert.Equal(
        [
            "MainBody content expired",
            "MainBody content missing",
            "MainBody content unpublished",
            "MainBody image deleted",
            "MainContentArea content deleted",
            "MainContentArea content missing",
        ], database);
        Assert.All(onPage.Links.Where(l => l.Reason is not null), l => Assert.True(l.Broken));

        // A block in the recycle bin isn't broken (it isn't routable), and a published page isn't.
        var trashedBlock = (await EdgeFixture.FindAsync(site, EdgeFixture.TrashedLinkBlock, cancellationToken))!;
        var working = (await EdgeFixture.FindAsync(site, EdgeFixture.WorkingLinkTarget, cancellationToken))!;
        foreach (var target in new[] { trashedBlock, working })
        {
            var link = Assert.Single(onPage.Links, l => l.Url.Contains(target.Guid.ToString("N"), StringComparison.Ordinal));
            Assert.Null(link.Reason);
            Assert.Equal(Ref(target.Id), link.Target);
        }

        // --kind and --since.
        var images = await reader.ReadAsync(new LinkQuery(Under: page.Id, Kind: LinkKinds.Image, BrokenOnly: true), cancellationToken);
        Assert.Equal(LinkReasons.Deleted, Assert.Single(images.Links).Reason);
        var broken = await reader.ReadAsync(new LinkQuery(Under: page.Id, BrokenOnly: true), cancellationToken);
        var since = await reader.ReadAsync(new LinkQuery(Under: page.Id, BrokenOnly: true, Since: DateTime.UtcNow.AddYears(-50)), cancellationToken);
        Assert.Equal(broken.Links.Count, since.Links.Count + since.WithoutDate);
        Assert.Empty((await reader.ReadAsync(new LinkQuery(Under: page.Id, BrokenOnly: true, Since: DateTime.UtcNow.AddDays(1)), cancellationToken)).Links);
    }

    [SiteFact]
    public async Task Pages_names_the_page_that_shows_a_block_with_a_broken_link()
    {
        var cancellationToken = CancellationToken.None;
        await using var site = await SiteUnderTest.ConnectAsync(cancellationToken);
        if (await EdgeFixture.FindAsync(site, EdgeFixture.BrokenLinksBlock, cancellationToken) is not { } block)
        {
            return;
        }
        var page = (await EdgeFixture.FindAsync(site, EdgeFixture.BrokenLinksPage, cancellationToken))!;
        var trashed = (await EdgeFixture.FindAsync(site, EdgeFixture.TrashedLinkTarget, cancellationToken))!;
        var reader = new LinkReader(site.Session);
        var rows = (await reader.ReadAsync(new LinkQuery(Under: block.Id, BrokenOnly: true), cancellationToken)).Links;

        var row = Assert.Single(rows);
        Assert.Equal((Ref(block.Id), "Items", LinkReasons.Deleted, Ref(trashed.Id)), (row.Ref, row.Property, row.Reason, row.Target));
        var withPages = Assert.Single(await reader.WithPagesAsync(rows, cancellationToken));
        Assert.Contains(withPages.Pages!, p => p.Ref == Ref(page.Id));
    }

    private static string Key(string owner, string? language, string url) => $"{owner.Split('_')[0]} {(string.IsNullOrEmpty(language) ? "-" : language)} {url}";

    private static string Ref(int id) => id.ToString(CultureInfo.InvariantCulture);
}
