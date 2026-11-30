using OptiCli.Core.Cms;
using OptiCli.Core.SourceScan;
using OptiCli.Protocol;

namespace OptiCli.Core.Tests.Cms;

public sealed class TypeAccessRulesTests : IDisposable
{
    private const string EveryoneXml = """<?xml version="1.0" encoding="utf-16"?><AccessControlList><entries changedBy="0"><entry access="Create" entityType="Role" name="Everyone" /></entries></AccessControlList>""";

    private const string EditorsXml = """<AccessControlList><entries changedBy="1"><entry access="Create" entityType="Role" name="WebEditors" /></entries></AccessControlList>""";

    private const string AdminsXml = """<AccessControlList><entries changedBy="2"><entry access="Create" entityType="Role" name="WebAdmins" /></entries></AccessControlList>""";

    private static readonly IReadOnlyList<TypeAccessEntry> Admins = [new("WebAdmins", AccessKinds.Role)];

    private readonly TempDirectory _root = new();

    private static (string Create, string From) Shown(TypeAccessView view) =>
        (string.Join(", ", view.Create.Select(e => $"{e.Name} ({e.Kind})")), view.CreateFrom);

    public void Dispose() => _root.Dispose();

    private static ContentTypeInfo Type(int id, string name, ContentKind kind = ContentKind.Page, string? modelType = null) =>
        new(id, Guid.NewGuid(), name, null, null, kind, kind == ContentKind.Block ? "Block" : "Page", modelType, 0);

    private static TypeClassScan Scanned(IReadOnlyList<TypeAccessEntry>? access = null, bool? available = null) =>
        new(null, true, access is null ? null : new AccessDeclaration(access, "Models/X.cs", 3, []), available, null, []);

    private static readonly TypeClassScan NoClass = new(null, false, null, null, null, []);

    /// <summary>The database's answer for one type, shown as the commands show it.</summary>
    private static (TypeAccessFacts Facts, TypeAccessView View) One(string? acl, TypeClassScan scan, bool cms13, bool? available = null)
    {
        var type = Type(1, "ArticlePage");
        var store = new TypeAccessStore(new Dictionary<int, StoredTypeAccess> { [1] = new(acl, available) }, []);
        var facts = TypeAccessRules.FromDatabase([type], store, new Dictionary<int, TypeClassScan> { [1] = scan }, cms13, role: null).Types.Single();
        return (facts, TypeAccessRules.View(facts, store.For(1), cms13, "Models/X.cs:3"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Nothing_stored_and_nothing_in_code_is_everyone_by_default(bool cms13)
    {
        var (facts, view) = One(null, Scanned(), cms13);

        Assert.Equal(ContentTypeAcl.Everyone, facts.Create);
        Assert.Equal(("Everyone (role)", TypeAccessOrigins.Default), Shown(view));
        Assert.Equal(((string?)null, true), (view.CreateSource, view.AvailableInEditMode));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Access_in_code_decides_when_nothing_is_stored(bool cms13)
    {
        var (_, view) = One(null, Scanned(Admins), cms13);

        Assert.Equal(Admins, view.Create);
        Assert.Equal((TypeAccessOrigins.Code, "Models/X.cs:3"), (view.CreateFrom, view.CreateSource));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_stored_acl_from_admin_mode_wins_over_the_code(bool cms13)
    {
        var (_, view) = One(EditorsXml, Scanned(Admins), cms13);

        Assert.Equal(("WebEditors (role)", TypeAccessOrigins.Stored), Shown(view));
        Assert.Null(view.CreateSource);
    }

    [Fact]
    public void On_cms_12_a_stored_everyone_wins_over_the_code()
    {
        var (_, view) = One(EveryoneXml, Scanned(Admins), cms13: false);

        Assert.Equal(("Everyone (role)", TypeAccessOrigins.Stored), Shown(view));
    }

    [Fact]
    public void On_cms_13_a_stored_everyone_gives_way_to_the_code()
    {
        var (_, view) = One(EveryoneXml, Scanned(Admins), cms13: true);

        Assert.Equal(("WebAdmins (role)", TypeAccessOrigins.Code), Shown(view));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_stored_copy_of_what_the_code_or_the_default_gives_is_the_codes_or_the_defaults(bool cms13)
    {
        // CMS 13's model sync stores the ACL of a type it makes; the same entries aren't admin mode's change.
        Assert.Equal(TypeAccessOrigins.Code, One(AdminsXml, Scanned(Admins), cms13).View.CreateFrom);
        Assert.Equal(TypeAccessOrigins.Default, One(EveryoneXml, Scanned(), cms13).View.CreateFrom);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_type_without_a_class_has_its_stored_acl_or_none(bool cms13)
    {
        var (stored, storedView) = One(EditorsXml, NoClass, cms13);
        var (none, noneView) = One(null, NoClass, cms13);

        Assert.Equal(("WebEditors (role)", TypeAccessOrigins.Stored), Shown(storedView));
        // No ACL at all: the edit UI offers it to everyone.
        Assert.Null(none.Create);
        Assert.Equal(("Everyone (role)", TypeAccessOrigins.Default), Shown(noneView));
        Assert.False(stored.HasClass);
    }

    [Fact]
    public void Available_in_edit_mode_is_the_stored_value_else_the_codes_else_true()
    {
        Assert.False(One(null, Scanned(available: false), cms13: false).View.AvailableInEditMode);
        Assert.True(One(null, Scanned(available: false), cms13: false, available: true).View.AvailableInEditMode);
        Assert.False(One(null, Scanned(), cms13: false, available: false).View.AvailableInEditMode);
        Assert.True(One(null, NoClass, cms13: false).View.AvailableInEditMode);
    }

    [Fact]
    public void Without_the_site_a_role_matches_its_own_entry_everyone_and_authenticated()
    {
        IReadOnlyList<TypeAccessEntry> acl = [new("Authenticated", AccessKinds.Role), new("CmsEditors", AccessKinds.Role), new("webeditors", AccessKinds.Role), new("WebEditors", AccessKinds.User)];

        Assert.Equal(["Authenticated", "webeditors"], TypeAccessRules.Via(acl, "WebEditors"));
        Assert.Equal(["Everyone"], TypeAccessRules.Via(null, "WebEditors"));
        Assert.Empty(TypeAccessRules.Via(Admins, "WebEditors"));
    }

    [Fact]
    public void Scanning_classes_tells_own_classes_packages_and_types_without_a_class_apart()
    {
        _root.Write("Web/Example.Web.csproj", """<Project Sdk="Microsoft.NET.Sdk.Web"><PropertyGroup><AssemblyName>Example.Web</AssemblyName></PropertyGroup></Project>""");
        _root.Write("Web/Models/ArticlePage.cs", """
            namespace Example.Web.Models;

            [ContentType(GUID = "7d0e8f4a-1b2c-4d3e-8f9a-0b1c2d3e4f01")]
            [Access(Roles = "WebAdmins")]
            public class ArticlePage : SitePageData
            {
            }
            """);
        var article = new ContentTypeInfo(1, Guid.Parse("7d0e8f4a-1b2c-4d3e-8f9a-0b1c2d3e4f01"), "ArticlePage", null, null, ContentKind.Page, "Page", "Example.Web.Models.ArticlePage, Example.Web", 0);
        IReadOnlyList<ContentTypeInfo> types =
        [
            article,
            Type(2, "FormContainerBlock", ContentKind.Block, "Vendor.Forms.FormContainerBlock, Vendor.Forms"),
            Type(3, "SysContentFolder", ContentKind.Folder, "EPiServer.Core.ContentFolder,EPiServer"),
            Type(4, "AdminMadePage"),
            Type(5, "RemovedPage", modelType: "Example.Web.Models.RemovedPage, Example.Web"),
            Type(6, "PackagedPage"),
        ];
        var packaged = types[5].Guid;

        var (classes, notScanned) = TypeAccessRules.ScanClasses(types, CSharpSourceIndex.Build(_root.Path), ScheduledJobSources.Assemblies(_root.Path), new HashSet<Guid> { packaged });

        Assert.Equal(Admins, classes[1].Access!.Entries);
        Assert.Equal(["ArticlePage", "SitePageData", "IContentData", "ContentData", "IContent", "PageData"], classes[1].Ancestry);
        Assert.Equal([true, true, true, false, false, true], types.Select(t => classes[t.Id].HasClass));
        // The CMS's own folder sets nothing; a package's class (by its assembly, or on CMS 13 by a GUID in the build) can't be read.
        Assert.Equal(["FormContainerBlock", "PackagedPage"], notScanned);
    }
}
