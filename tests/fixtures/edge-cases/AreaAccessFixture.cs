// Copied into the edge-case site by setup.sh, for opticli's `access --role`, `--boundaries` and `--explicit` tests: access
// rights across a part of the tree, as an admin sets them up for area editors (made once, at the start after the plan's
// content exists, through the CMS's security repository, as admin mode saves them):
// - "Area editors" below "Edge cases": the role EdgeAreaEditors may read, create, edit and publish, CmsEditors (a mapped
//   virtual role: WebEditors and WebAdmins in Alloy) read, create and edit, Everyone read, WebAdmins and Administrators
//   everything; saved with "Apply settings for all subitems", so every page below has the same entries of its own (copied).
// - "Off limits" below it takes EdgeAreaEditors away (applied to its subitems too), and gives Creator read, create and edit
//   (only on content a user created).
// - A block in "Area editors"' "For this page" folder, which has the page's access rights.
using EPiServer.DataAbstraction;
using EPiServer.DataAccess;
using EPiServer.Framework;
using EPiServer.Framework.Initialization;
using EPiServer.Security;
using EPiServer.ServiceLocation;

namespace OptiCliEdgeCases;

[InitializableModule]
[ModuleDependency(typeof(EPiServer.Web.InitializationModule))]
public class OptiCliAreaAccessFixture : IInitializableModule
{
    public const string Role = "EdgeAreaEditors";

    public static readonly Guid AreaRoot = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e40");
    public static readonly Guid AreaChild = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e41");
    public static readonly Guid AreaSection = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e42");
    public static readonly Guid AreaSectionPage = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e43");
    public static readonly Guid OffLimits = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e44");
    public static readonly Guid BelowOffLimits = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e45");
    public static readonly Guid AreaBlock = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e46");

    /// <summary>"Language settings root" from the plan: the area goes next to it, below "Edge cases".</summary>
    private static readonly Guid LanguageRoot = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e03");

    public void Initialize(InitializationEngine context)
    {
        var locate = context.Locate.Advanced;
        try
        {
            var content = locate.GetInstance<IContentRepository>();
            var security = locate.GetInstance<IContentSecurityRepository>();
            if (!content.TryGet<IContent>(LanguageRoot, out var languages))
            {
                return;
            }
            if (content.TryGet<IContent>(AreaRoot, out _) && content.TryGet<IContent>(AreaBlock, out _)
                && content.TryGet<IContent>(OffLimits, out var off) && security.Get(off.ContentLink).Entries.Any(e => e.Name == "Creator"))
            {
                return;
            }
            // Left half made by an earlier start that failed: made again (with the "For this page" folders the CMS leaves).
            var assets = locate.GetInstance<ContentAssetHelper>();
            foreach (var guid in new[] { AreaBlock, AreaRoot })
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
            var root = Page(content, languages.ParentLink, standard, AreaRoot, "Area editors");
            Page(content, root, standard, AreaChild, "Area news");
            var section = Page(content, root, standard, AreaSection, "Area section");
            Page(content, section, standard, AreaSectionPage, "Area section page");
            var offLimits = Page(content, root, standard, OffLimits, "Off limits");
            Page(content, offLimits, standard, BelowOffLimits, "Below off limits");

            var folder = assets.GetOrCreateAssetFolder(root).ContentLink;
            var block = content.GetDefault<BlockData>(folder, types.Load("EdgeContainerBlock").ID);
            ((IContent)block).ContentGuid = AreaBlock;
            ((IContent)block).Name = "Area teaser";
            block["Heading"] = "Area teaser";
            content.Save((IContent)block, SaveAction.Publish, AccessLevel.NoAccess);

            Save(security, root, SecuritySaveType.ReplaceChildPermissions,
                ("Everyone", AccessLevel.Read), ("WebAdmins", AccessLevel.FullAccess), ("Administrators", AccessLevel.FullAccess),
                (Role, AccessLevel.Read | AccessLevel.Create | AccessLevel.Edit | AccessLevel.Publish),
                ("CmsEditors", AccessLevel.Read | AccessLevel.Create | AccessLevel.Edit));
            Save(security, offLimits, SecuritySaveType.ReplaceChildPermissions,
                ("Everyone", AccessLevel.Read), ("WebAdmins", AccessLevel.FullAccess), ("Administrators", AccessLevel.FullAccess),
                ("Creator", AccessLevel.Read | AccessLevel.Create | AccessLevel.Edit));
            Console.Error.WriteLine($"[edge-cases] created the area editors' pages and access rights below {languages.ParentLink}");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[edge-cases] setup failed: {ex}");
        }
    }

    public void Uninitialize(InitializationEngine context)
    {
    }

    private static ContentReference Page(IContentRepository content, ContentReference parent, int type, Guid guid, string name)
    {
        var page = content.GetDefault<PageData>(parent, type);
        page.ContentGuid = guid;
        page.Name = name;
        return content.Save(page, SaveAction.Publish, AccessLevel.NoAccess).ToReferenceWithoutVersion();
    }

    /// <summary>Exactly these entries, not inherited; with ReplaceChildPermissions copied onto everything below (admin mode's "Apply settings for all subitems").</summary>
    private static void Save(IContentSecurityRepository security, ContentReference link, SecuritySaveType save, params (string Role, AccessLevel Level)[] entries)
    {
        var writable = (IContentSecurityDescriptor)security.Get(link).CreateWritableClone();
        if (writable.IsInherited)
        {
            writable.ToLocal();
        }
        writable.Clear();
        foreach (var (role, level) in entries)
        {
            writable.AddEntry(new AccessControlEntry(role, level, SecurityEntityType.Role));
        }
        // Admin mode saves the item's own (Replace), then, with "Apply settings for all subitems", copies them below it.
        security.Save(link, writable, SecuritySaveType.Replace);
        if (save == SecuritySaveType.ReplaceChildPermissions)
        {
            security.Save(link, writable, SecuritySaveType.ReplaceChildPermissions);
        }
    }
}
