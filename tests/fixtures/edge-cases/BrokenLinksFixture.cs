// Copied into the edge-case site by setup.sh, for opticli's `links` tests: a published page with a link of each kind that
// breaks, made once at the start after the plan's content exists, through the CMS's API (the CMS records a published
// version's links in tblContentSoftlink as it saves it). "Broken links" below "Edge cases" has:
// - in MainContentArea: a page now in the recycle bin, a page deleted for good (a missing GUID), a block now in the
//   recycle bin (not broken: a block isn't routable), a working page, and a block whose own ContentArea links to the
//   page in the recycle bin (for `links --pages`);
// - in MainBody: links to a page whose stop-publish date has passed, a page that was never published and the page deleted
//   for good, an external link to a host that doesn't resolve (alloy-broken.invalid), and an image now in the recycle bin.
// GET /opticli-fixture/broken-links (loopback only) answers the CMS's own list of broken links
// (IContentSoftLinkStatusService.GetBrokenLinks below the root, what the Link Status report shows), as JSON, for the tests
// to compare with `opticli links --broken` once they have run the Link Validation job.
#nullable enable
using System.Net;
using EPiServer.DataAbstraction;
using EPiServer.DataAccess;
using EPiServer.Framework;
using EPiServer.Framework.Blobs;
using EPiServer.Framework.Initialization;
using EPiServer.Security;
using EPiServer.ServiceLocation;
using EPiServer.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace OptiCliEdgeCases;

[InitializableModule]
[ModuleDependency(typeof(EPiServer.Web.InitializationModule))]
public class OptiCliBrokenLinksFixture : IConfigurableModule
{
    public const string Path = "/opticli-fixture/broken-links";

    public const string UnreachableUrl = "https://alloy-broken.invalid/";

    public static readonly Guid LinksPage = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e50");
    public static readonly Guid TrashedTarget = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e51");
    public static readonly Guid ExpiredTarget = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e52");
    public static readonly Guid UnpublishedTarget = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e53");
    public static readonly Guid GoneTarget = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e54");
    public static readonly Guid TrashedBlock = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e55");
    public static readonly Guid TrashedImage = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e56");
    public static readonly Guid WorkingTarget = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e57");
    public static readonly Guid Targets = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e58");
    public static readonly Guid LinksBlock = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e59");

    private static readonly Guid LanguageRoot = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e03");

    /// <summary>A one-pixel PNG.</summary>
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=";

    public void ConfigureContainer(ServiceConfigurationContext context) =>
        context.Services.AddTransient<IStartupFilter, Endpoint>();

    public void Initialize(InitializationEngine context)
    {
        var locate = context.Locate.Advanced;
        try
        {
            var content = locate.GetInstance<IContentRepository>();
            if (!content.TryGet<IContent>(LanguageRoot, out var languages))
            {
                return;
            }
            if (content.TryGet<PageData>(LinksPage, out var existing) && existing.Status == VersionStatus.Published && !content.TryGet<IContent>(GoneTarget, out _)
                && content.TryGet<IContent>(LinksBlock, out _))
            {
                return;
            }
            // Left half made by an earlier start that failed: made again (with the "For this page" folders the CMS leaves).
            var assets = locate.GetInstance<ContentAssetHelper>();
            foreach (var guid in new[] { TrashedTarget, ExpiredTarget, UnpublishedTarget, GoneTarget, WorkingTarget, Targets, LinksPage, TrashedBlock, TrashedImage, LinksBlock })
            {
                if (content.TryGet<IContent>(guid, out var made))
                {
                    if (assets.GetAssetFolder(made.ContentLink) is { } madeAssets)
                    {
                        content.Delete(madeAssets.ContentLink, forceDelete: true, AccessLevel.NoAccess);
                    }
                    content.Delete(made.ContentLink.ToReferenceWithoutVersion(), forceDelete: true, AccessLevel.NoAccess);
                }
            }
            var types = locate.GetInstance<IContentTypeRepository>();
            var standard = types.Load("StandardPage").ID;
            var parent = languages.ParentLink;
            var targets = Page(content, parent, standard, Targets, "Link targets", SaveAction.Publish);
            var trashed = Page(content, targets, standard, TrashedTarget, "Link target in the recycle bin", SaveAction.Publish);
            var gone = Page(content, targets, standard, GoneTarget, "Link target deleted for good", SaveAction.Publish);
            Page(content, targets, standard, UnpublishedTarget, "Link target never published", SaveAction.Save);
            var working = Page(content, targets, standard, WorkingTarget, "Working link target", SaveAction.Publish);
            var expired = content.GetDefault<PageData>(targets, standard);
            expired.ContentGuid = ExpiredTarget;
            expired.Name = "Expired link target";
            expired.StartPublish = DateTime.Now.AddDays(-2);
            expired.StopPublish = DateTime.Now.AddDays(-1);
            content.Save(expired, SaveAction.Publish, AccessLevel.NoAccess);

            // The page, then a block and an image in its "For this page" folder, then its links, published.
            var page = content.GetDefault<PageData>(parent, standard);
            page.ContentGuid = LinksPage;
            page.Name = "Broken links";
            var pageLink = content.Save(page, SaveAction.Save, AccessLevel.NoAccess).ToReferenceWithoutVersion();
            var folder = assets.GetOrCreateAssetFolder(pageLink).ContentLink;
            var block = content.GetDefault<BlockData>(folder, types.Load("EdgeContainerBlock").ID);
            ((IContent)block).ContentGuid = TrashedBlock;
            ((IContent)block).Name = "Link target block in the recycle bin";
            block["Heading"] = "A block in the recycle bin";
            var blockLink = content.Save((IContent)block, SaveAction.Publish, AccessLevel.NoAccess).ToReferenceWithoutVersion();
            // A shared block with a broken link of its own, shown on the page: `links --pages` names the page.
            var linksBlock = content.GetDefault<BlockData>(folder, types.Load("EdgeContainerBlock").ID);
            ((IContent)linksBlock).ContentGuid = LinksBlock;
            ((IContent)linksBlock).Name = "Block with a broken link";
            linksBlock["Heading"] = "A block that links to a page in the recycle bin";
            var blockArea = new ContentArea();
            blockArea.Items.Add(new ContentAreaItem { ContentLink = trashed });
            linksBlock["Items"] = blockArea;
            var linksBlockLink = content.Save((IContent)linksBlock, SaveAction.Publish, AccessLevel.NoAccess).ToReferenceWithoutVersion();
            var image = content.GetDefault<MediaData>(folder, types.Load("ImageFile").ID);
            image.ContentGuid = TrashedImage;
            image.Name = "broken-image.png";
            var blob = locate.GetInstance<IBlobFactory>().CreateBlob(image.BinaryDataContainer, ".png");
            using (var stream = blob.OpenWrite())
            {
                stream.Write(Convert.FromBase64String(Png));
            }
            image.BinaryData = blob;
            var imageLink = content.Save(image, SaveAction.Publish, AccessLevel.NoAccess).ToReferenceWithoutVersion();

            var writable = (PageData)content.Get<PageData>(pageLink).CreateWritableClone();
            var area = new ContentArea();
            foreach (var item in new[] { trashed, gone, blockLink, working, linksBlockLink })
            {
                area.Items.Add(new ContentAreaItem { ContentLink = item });
            }
            writable["MainContentArea"] = area;
            writable["MainBody"] = new XhtmlString(
                $"<p>An <a href=\"~/link/{ExpiredTarget:N}.aspx\">expired page</a>, a <a href=\"~/link/{UnpublishedTarget:N}.aspx\">page never published</a>, " +
                $"a <a href=\"~/link/{GoneTarget:N}.aspx\">page deleted for good</a> and <a href=\"{UnreachableUrl}\">a host that doesn't resolve</a>.</p>" +
                $"<p><img src=\"~/link/{TrashedImage:N}.png\" alt=\"An image in the recycle bin\" /></p>");
            content.Save(writable, SaveAction.Publish, AccessLevel.NoAccess);

            foreach (var item in new[] { trashed, blockLink, imageLink })
            {
                content.Move(item, ContentReference.WasteBasket, AccessLevel.NoAccess, AccessLevel.NoAccess);
            }
            content.Delete(gone, forceDelete: true, AccessLevel.NoAccess);
            Console.Error.WriteLine($"[edge-cases] created the broken links page {pageLink}");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[edge-cases] setup failed: {ex}");
        }
    }

    public void Uninitialize(InitializationEngine context)
    {
    }

    private static ContentReference Page(IContentRepository content, ContentReference parent, int type, Guid guid, string name, SaveAction action)
    {
        var page = content.GetDefault<PageData>(parent, type);
        page.ContentGuid = guid;
        page.Name = name;
        return content.Save(page, action, AccessLevel.NoAccess).ToReferenceWithoutVersion();
    }

    /// <summary>One broken link as the CMS lists it.</summary>
    public sealed record BrokenLink(long Id, string Owner, string? Language, string Url, int Kind, int? HttpStatus, DateTime? FirstBroken, DateTime? LastChecked);

    private sealed class Endpoint : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                if (!context.Request.Path.Equals(Path, StringComparison.OrdinalIgnoreCase))
                {
                    await nextMiddleware();
                    return;
                }
                if (context.Connection.RemoteIpAddress is not { } from || !IPAddress.IsLoopback(from))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
                var status = context.RequestServices.GetRequiredService<IContentSoftLinkStatusService>();
                var links = status.GetBrokenLinks(ContentReference.RootPage, 0, 100_000)
                    .Select(l => new BrokenLink(l.Id, l.OwnerContentLink.ToReferenceWithoutVersion().ToString(), l.OwnerLanguage?.Name, l.Url,
                        (int)l.SoftLinkType, (int?)l.HttpStatusCode, l.FirstDateBroken, l.LastCheckedDate))
                    .ToList();
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(System.Text.Json.JsonSerializer.Serialize(links));
            });
            next(app);
        };
    }
}
