using OptiCli.Core.Cms;
using OptiCli.Core.Content;
using OptiCli.Core.Properties;
using OptiCli.Core.Refs;
using OptiCli.Core.Urls;

namespace OptiCli.Integration;

/// <summary>
/// <c>get</c>'s <c>site</c>: the site its host-relative <c>url</c> belongs to, so that <c>resolve url --site site</c> finds
/// the item again on a database with several sites (the edge-case site has four, one of them below another's start page).
/// </summary>
public sealed class GetSiteTests
{
    [SiteFact]
    public async Task A_start_page_names_its_own_site_and_its_url_resolves_on_it()
    {
        var cancellationToken = CancellationToken.None;
        await using var site = await SiteUnderTest.ConnectAsync(cancellationToken);
        var sites = await SiteReader.ListAsync(site.Session.Db, cancellationToken);
        var loader = new ContentLoader(site.Session.Db, new IdentityResolver(site.Session.Db, site.Session.Model));
        var locator = new ContentLocator(site.Session.Db, site.Session.Model);

        foreach (var each in sites)
        {
            if (SiteMap.StartPageId(each) is not { } start)
            {
                continue;
            }
            var document = await loader.GetAsync(start, VersionSelector.Published, null, new DecodeOptions(), cancellationToken);

            Assert.NotNull(document.Url);
            Assert.Equal(each.Name, document.Site);
            var resolved = await locator.LocateAsync(ContentRefParser.Parse(document.Url!), sites.Single(s => s.Name == document.Site), cancellationToken);
            Assert.Equal(start, resolved.Id);
        }
    }

    [SiteFact]
    public async Task Content_without_a_url_has_no_site()
    {
        var cancellationToken = CancellationToken.None;
        await using var site = await SiteUnderTest.ConnectAsync(cancellationToken);
        var loader = new ContentLoader(site.Session.Db, new IdentityResolver(site.Session.Db, site.Session.Model));

        // The root has no URL.
        var root = await loader.GetAsync(1, VersionSelector.Published, null, new DecodeOptions(), cancellationToken);

        Assert.Null(root.Url);
        Assert.Null(root.Site);
    }
}
