using OptiCli.Core.Content;

namespace OptiCli.Integration;

/// <summary>
/// Content of the edge-case site (tests/fixtures/edge-cases) that tests use by GUID: the same GUIDs as in its plan and
/// EdgeCasesFixture.cs. Tests that need it return early on a site without it.
/// </summary>
internal static class EdgeFixture
{
    /// <summary>A page with an approval sequence (one step, role WebAdmins) that its descendants inherit.</summary>
    public static readonly Guid ApprovalRoot = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e02");

    /// <summary>The start page of the second site, which is below the first site's start page.</summary>
    public static readonly Guid NestedStart = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e01");

    /// <summary>A page with language settings: Swedish falls back to English below it.</summary>
    public static readonly Guid LanguageRoot = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e03");

    /// <summary>
    /// Two sites whose hosts the site host tests change and restore: <see cref="HostsSiteA"/> has a primary host, a
    /// Swedish primary host on a production-like name and an Edit host; <see cref="HostsSiteB"/> one primary host. On
    /// CMS 13 they are applications with these display names (Cms13Fixture.cs), with start pages below the root.
    /// </summary>
    public const string HostsSiteA = "Edge hosts A";

    public const string HostsSiteB = "Edge hosts B";

    /// <summary>A site whose hosts are all for English (hosts-c.localhost primary, alt.hosts-c.localhost undefined, https), no primary for every language.</summary>
    public const string HostsSiteC = "Edge hosts C";

    /// <summary>
    /// AreaAccessFixture.cs: "Area editors", where <see cref="AreaRole"/> may read, create, edit and publish (CmsEditors read,
    /// create and edit), copied onto every page below it; "Off limits" below it takes the role away and gives Creator levels.
    /// </summary>
    public static readonly Guid AreaRoot = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e40");

    public static readonly Guid AreaOffLimits = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e44");

    /// <summary>A block in "Area editors"' "For this page" folder.</summary>
    public static readonly Guid AreaBlock = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e46");

    public const string AreaRole = "EdgeAreaEditors";

    /// <summary>BrokenLinksFixture.cs: "Broken links", a published page with a link of each kind that breaks.</summary>
    public static readonly Guid BrokenLinksPage = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e50");

    /// <summary>A block on "Broken links" whose own ContentArea links to a page in the recycle bin.</summary>
    public static readonly Guid BrokenLinksBlock = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e59");

    /// <summary>The page "Broken links" links to that is in the recycle bin, and the working one.</summary>
    public static readonly Guid TrashedLinkTarget = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e51");

    public static readonly Guid WorkingLinkTarget = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e57");

    /// <summary>The block in the recycle bin "Broken links" links to: not broken, as a block isn't routable.</summary>
    public static readonly Guid TrashedLinkBlock = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e55");

    /// <summary>The external link on "Broken links", to a host that doesn't resolve.</summary>
    public const string UnreachableUrl = "https://alloy-broken.invalid/";

    /// <summary>The visitor group the personalized page's ContentArea uses ("Edge visitors").</summary>
    public static readonly Guid VisitorGroup = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e10");

    /// <summary>
    /// Whether the site can take a PDF upload: the edge-case fixture's EdgeDocument, since Alloy (CMS 12's and CMS 13's
    /// template alike) has no media type for .pdf.
    /// </summary>
    public static bool TakesPdf(SiteUnderTest site) => site.Session.Model.Types.Any(t => t.Name == "EdgeDocument");

    /// <returns>The content id, or null when the site has no such content (not the edge-case site).</returns>
    public static async Task<ContentHeader?> FindAsync(SiteUnderTest site, Guid guid, CancellationToken cancellationToken)
    {
        var ids = await ContentHeaderReader.IdsByGuidsAsync(site.Session.Db, [guid], cancellationToken);
        return ids.TryGetValue(guid, out var id) ? await ContentHeaderReader.ByIdAsync(site.Session.Db, id, cancellationToken) : null;
    }
}
