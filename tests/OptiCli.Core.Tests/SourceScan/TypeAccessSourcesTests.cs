using OptiCli.Core.SourceScan;
using OptiCli.Protocol;

namespace OptiCli.Core.Tests.SourceScan;

public sealed class TypeAccessSourcesTests : IDisposable
{
    private readonly TempDirectory _root = new();

    public void Dispose() => _root.Dispose();

    private ClassDeclaration Class(string name, out CSharpSourceIndex index)
    {
        index = CSharpSourceIndex.Build(_root.Path);
        return index.Classes.Single(c => c.Name == name);
    }

    private static IEnumerable<(string Name, string Kind)> Entries(AccessDeclaration? access) => access!.Entries.Select(e => (e.Name, e.Kind));

    [Fact]
    public void Access_roles_are_split_on_commas_and_trimmed()
    {
        _root.Write("Models/ArticlePage.cs", """
            namespace Alloy.Models;

            [ContentType(GUID = "0e1b2c3d-0000-4000-8000-000000000001")]
            [Access(Roles = "WebEditors, WebAdmins ,  ")]
            public class ArticlePage : PageData
            {
            }
            """);
        var article = Class("ArticlePage", out var index);

        var access = TypeAccessSources.Access(index, article);

        Assert.Equal([("WebAdmins", AccessKinds.Role), ("WebEditors", AccessKinds.Role)], Entries(access));
        Assert.Equal(4, access!.Line);
        Assert.Empty(access.Unresolved);
    }

    [Fact]
    public void Access_reads_users_visitor_groups_applications_a_separator_and_constants()
    {
        _root.Write("Models/Roles.cs", """
            namespace Alloy.Models;

            public static class Roles
            {
                public const string Editors = "WebEditors";
            }
            """);
        _root.Write("Models/NewsPage.cs", """
            namespace Alloy.Models;

            [ContentType(GUID = "0e1b2c3d-0000-4000-8000-000000000002")]
            [Access(Roles = Roles.Editors + ";Reviewers", Users = "alice@alloy.example.com", VisitorGroups = "Partners", Applications = "Importer", NameSeparator = ";")]
            public sealed class NewsPage : PageData
            {
            }
            """);
        var news = Class("NewsPage", out var index);

        var access = TypeAccessSources.Access(index, news);

        Assert.Equal(
            [("alice@alloy.example.com", AccessKinds.User), ("Importer", AccessKinds.Application), ("Partners", AccessKinds.VisitorGroup), ("Reviewers", AccessKinds.Role), ("WebEditors", AccessKinds.Role)],
            Entries(access));
    }

    [Fact]
    public void An_access_argument_the_scan_cant_read_is_reported()
    {
        _root.Write("Models/ProductPage.cs", """
            namespace Alloy.Models;

            [Access(Roles = RoleNames.Get("products"), Users = "bob")]
            public class ProductPage : PageData
            {
            }
            """);
        var product = Class("ProductPage", out var index);

        var access = TypeAccessSources.Access(index, product)!;

        Assert.Equal([("bob", AccessKinds.User)], Entries(access));
        Assert.Equal(["Roles = RoleNames.Get(\"products\")"], access.Unresolved);
    }

    [Fact]
    public void Access_with_nobody_named_gives_no_entries_and_access_isnt_inherited()
    {
        _root.Write("Models/Pages.cs", """
            namespace Alloy.Models;

            [Access]
            public abstract class LockedPage : PageData
            {
            }

            public class ArchivePage : LockedPage
            {
            }

            public class ContactPage : PageData
            {
            }
            """);
        var index = CSharpSourceIndex.Build(_root.Path);

        Assert.Empty(TypeAccessSources.Access(index, index.Classes.Single(c => c.Name == "LockedPage"))!.Entries);
        // The CMS reads [Access] without inheritance.
        Assert.Null(TypeAccessSources.Access(index, index.Classes.Single(c => c.Name == "ArchivePage")));
        Assert.Null(TypeAccessSources.Access(index, index.Classes.Single(c => c.Name == "ContactPage")));
    }

    [Theory]
    [InlineData("[ContentType(GUID = \"0e1b2c3d-0000-4000-8000-000000000003\", AvailableInEditMode = false)]", false)]
    [InlineData("[SiteContentType(GroupName = \"Teasers\", AvailableInEditMode = true)]", true)]
    [InlineData("[ContentType(DisplayName = \"Teaser\")]", null)]
    [InlineData("", null)]
    public void Available_in_edit_mode_comes_from_a_content_type_attribute(string attribute, bool? expected)
    {
        _root.Write("Models/TeaserBlock.cs", $$"""
            namespace Alloy.Models;

            {{attribute}}
            public class TeaserBlock : BlockData
            {
            }
            """);
        var teaser = Class("TeaserBlock", out var index);

        Assert.Equal(expected, TypeAccessSources.AvailableInEditMode(index, teaser));
    }

    [Fact]
    public void Available_content_types_are_read_with_comments_and_collection_expressions()
    {
        _root.Write("Models/StartPage.cs", """
            namespace Alloy.Models;

            [ContentType(GUID = "0e1b2c3d-0000-4000-8000-000000000004")]
            [AvailableContentTypes(
                Availability.Specific,
                Include =
                [
                    typeof(ContainerPage),
                    typeof(ISearchPage),
                    typeof(ContentFolder)
                ], // Pages we can create under the start page...
                ExcludeOn =
                [
                    typeof(ContainerPage),
                    typeof(StandardPage)
                ])] // ...and underneath those we can't create additional start pages
            public class StartPage : SitePageData
            {
            }
            """);
        var start = Class("StartPage", out var index);

        var declared = TypeAccessSources.ChildTypes(index, start)!;

        Assert.Equal("Specific", declared.Availability);
        Assert.Equal(["ContainerPage", "ISearchPage", "ContentFolder"], declared.Include);
        Assert.Equal(["ContainerPage", "StandardPage"], declared.ExcludeOn);
        Assert.Empty(declared.Exclude);
        Assert.Empty(declared.IncludeOn);
    }

    [Fact]
    public void Available_content_types_are_inherited_from_the_nearest_base_class_and_named_arguments_count()
    {
        _root.Write("Models/Pages.cs", """
            namespace Alloy.Models;

            [AvailableContentTypes(Availability = Availability.None)]
            public abstract class LeafPage : PageData
            {
            }

            [AvailableContentTypes(Availability = Availability.Specific, IncludeOn = new[] { typeof(StartPage) }, Exclude = new Type[] { typeof(NewsPage) })]
            public class ProductPage : LeafPage
            {
            }

            public class ArticlePage : LeafPage
            {
            }

            public class ContactPage : PageData
            {
            }
            """);
        var index = CSharpSourceIndex.Build(_root.Path);

        var product = TypeAccessSources.ChildTypes(index, index.Classes.Single(c => c.Name == "ProductPage"))!;
        Assert.Equal("Specific", product.Availability);
        Assert.Equal(["StartPage"], product.IncludeOn);
        Assert.Equal(["NewsPage"], product.Exclude);
        Assert.Equal("None", TypeAccessSources.ChildTypes(index, index.Classes.Single(c => c.Name == "ArticlePage"))!.Availability);
        Assert.Null(TypeAccessSources.ChildTypes(index, index.Classes.Single(c => c.Name == "ContactPage")));
    }

    [Fact]
    public void An_attribute_without_an_availability_is_undefined()
    {
        _root.Write("Models/LandingPage.cs", """
            namespace Alloy.Models;

            [AvailableContentTypes(Include = new[] { typeof(StandardPage) })]
            public class LandingPage : PageData
            {
            }
            """);
        var landing = Class("LandingPage", out var index);

        var declared = TypeAccessSources.ChildTypes(index, landing)!;
        Assert.Equal("Undefined", declared.Availability);
        Assert.Equal(["StandardPage"], declared.Include);
    }

    [Fact]
    public void Attributes_of_a_class_after_another_in_the_same_file_are_its_own()
    {
        _root.Write("Models/Blocks.cs", """
            namespace Alloy.Models;

            [Access(Roles = "WebAdmins")]
            public class HeroBlock : BlockData
            {
                public virtual string Heading { get; set; }
            }

            /// <summary>Isn't restricted; the "[Access]" in this comment isn't an attribute.</summary>
            [ContentType(AvailableInEditMode = false)]
            public class TeaserBlock : BlockData
            {
            }
            """);
        var index = CSharpSourceIndex.Build(_root.Path);
        var teaser = index.Classes.Single(c => c.Name == "TeaserBlock");

        Assert.Null(TypeAccessSources.Access(index, teaser));
        Assert.False(TypeAccessSources.AvailableInEditMode(index, teaser));
        Assert.Equal([("WebAdmins", AccessKinds.Role)], Entries(TypeAccessSources.Access(index, index.Classes.Single(c => c.Name == "HeroBlock"))));
    }

    [Fact]
    public void Ancestry_follows_base_classes_and_interfaces_through_the_source()
    {
        _root.Write("Models/Pages.cs", """
            namespace Alloy.Models;

            public interface IListing : IContentData
            {
            }

            public abstract class SitePageData : PageData, IListing
            {
            }

            public class StandardPage : SitePageData
            {
            }

            public class NewsPage : StandardPage, IHasRelatedContent
            {
            }
            """);
        var news = Class("NewsPage", out var index);

        Assert.Equal(["NewsPage", "StandardPage", "IHasRelatedContent", "SitePageData", "PageData", "IListing", "IContentData"], TypeAccessSources.Ancestry(index, news));
    }
}
