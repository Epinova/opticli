using OptiCli.Core.Cms;
using OptiCli.Core.Queries;
using OptiCli.Protocol;

namespace OptiCli.Core.Tests.Queries;

public class AccessTreeTests
{
    private const int Read = AccessLevels.Read;
    private const int Edit = AccessLevels.Read | AccessLevels.Create | AccessLevels.Edit;
    private const int Publish = Edit | AccessLevels.Publish;

    private static AccessEntry Role(string name, int mask) => new(name, AccessKinds.Role, AccessLevels.Describe(mask), mask);

    private static AccessEntry User(string name, int mask) => new(name, AccessKinds.User, AccessLevels.Describe(mask), mask);

    private static ILookup<int, AccessEntry> Stored(params (int Id, AccessEntry Entry)[] rows) => rows.ToLookup(r => r.Id, r => r.Entry);

    private static AccessTreeItem Page(int id, int? parent, string name) => new(id, parent, 10, name);

    // 1 Root > 2 recycle bin (> 20 trashed), 3 global assets, 4 content assets (> 40 "For this page" folder of 110 > 41 block),
    // 100 Start > 110 Area (> 111 Child, 112 Copied child > 113 Grandchild, 114 Off limits > 115 Below off limits), 120 News.
    private static readonly AccessTreeItem[] Items =
    [
        new(1, null, 1, "Root"),
        new(2, 1, 2, "Recycle Bin"),
        Page(20, 2, "Trashed"),
        new(3, 1, 3, "SysGlobalAssets"),
        new(4, 1, 3, "SysContentAssets"),
        new(40, 4, 4, "Area", AssetFolder: true, OwnerId: 110),
        new(41, 40, 5, "Teaser"),
        Page(100, 1, "Start"),
        Page(110, 100, "Area"),
        Page(111, 110, "Child"),
        Page(112, 110, "Copied child"),
        Page(113, 112, "Grandchild"),
        Page(114, 110, "Off limits"),
        Page(115, 114, "Below off limits"),
        Page(120, 100, "News"),
    ];

    private static readonly (int, AccessEntry)[] RootEntries = [(1, Role("Everyone", Read)), (1, Role("WebAdmins", AccessLevels.FullAccess))];

    private static (int, AccessEntry)[] AreaEntries(int id) =>
        [(id, Role("Everyone", Read)), (id, Role("WebAdmins", AccessLevels.FullAccess)), (id, Role("AreaEditors", Publish))];

    /// <summary>The area editors get Publish on 110; "Apply settings for all subitems" copied it onto 112 and 113; 114 takes it away.</summary>
    private static AccessTree Tree() => new(Items, Stored([
        .. RootEntries,
        .. AreaEntries(110),
        .. AreaEntries(112),
        .. AreaEntries(113),
        (114, Role("Everyone", Read)), (114, Role("WebAdmins", AccessLevels.FullAccess)),
        // A "For this page" folder's own entries never apply.
        (40, Role("Everyone", AccessLevels.FullAccess)),
    ]));

    private static AccessMapScope Scope(AccessTree tree, int top = 1) => new(
        id => id switch { 1 => "SysRoot", 2 => TrashReader.RecycleBinType, 3 => "SysContentFolder", 4 => "SysContentAssetFolder", 5 => "TeaserBlock", _ => "StandardPage" },
        id => id switch { 3 or 4 => ContentKind.Folder, 5 => ContentKind.Block, _ => ContentKind.Page },
        new HashSet<int> { 3, 4, 100 },
        tree.SelfAndAncestors(top).Contains(2) ? new HashSet<int>() : new HashSet<int> { 2 });

    [Fact]
    public async Task Every_item_reads_as_access_ref_reads_it()
    {
        var stored = Stored([.. RootEntries, .. AreaEntries(110), (114, Role("Everyone", Read)), (40, Role("Folder", 63)), (41, Role("Own", 1))]);
        var tree = new AccessTree(Items, stored);
        foreach (var item in Items)
        {
            var ancestors = tree.SelfAndAncestors(item.Id).Skip(1).Reverse().ToList();
            var chain = await AccessReader.ChainAsync(item.Id, ancestors, ids => Task.FromResult<IReadOnlyDictionary<int, AccessReader.AssetFolder>>(
                Items.Where(i => i.AssetFolder && ids.Contains(i.Id)).ToDictionary(i => i.Id, i => new AccessReader.AssetFolder(i.Id, i.OwnerId,
                    i.OwnerId is { } owner ? tree.SelfAndAncestors(owner).Skip(1).Reverse().ToList() : []))));
            var expected = AccessReader.Effective(item.Id, chain, stored);
            var actual = tree.AccessList(item.Id);

            Assert.Equal((expected.Inherited, expected.From, expected.AssetsOf), (actual.Inherited, actual.From, actual.AssetsOf));
            Assert.Equal(expected.Entries, actual.Entries);
        }
    }

    [Fact]
    public void Copied_entries_equal_to_the_parents_are_not_boundaries()
    {
        var tree = Tree();
        var map = AccessMap.Boundaries(tree, Scope(tree), 1, explicitEntries: false);

        Assert.Equal(["1", "100", "110", "114", "4", "40", "3"], map.Boundaries.Select(b => b.Ref));
        var area = map.Boundaries.Single(b => b.Ref == "110");
        Assert.Equal((false, "110", 3), (area.Inherited, area.From, area.Items));
        Assert.Null(area.Root);
        Assert.Equal("Start / Area", area.Path);
        // The recycle bin is left out; the top and the anchors are rows.
        Assert.True(map.Boundaries.Single(b => b.Ref == "100").Root);
        Assert.Equal(1, map.Boundaries.Single(b => b.Ref == "100").Items);
    }

    [Fact]
    public void A_for_this_page_folder_follows_its_owner()
    {
        var tree = Tree();
        var folder = AccessMap.Boundaries(tree, Scope(tree), 1, explicitEntries: false).Boundaries.Single(b => b.Ref == "40");

        Assert.Equal((true, "110", "110", 1), (folder.Inherited, folder.From, folder.AssetsOf, folder.Items));
        Assert.Contains(folder.Entries, e => e.Name == "AreaEditors");
        Assert.Equal("110", tree.AccessList(41).AssetsOf);
    }

    [Fact]
    public void Explicit_lists_every_item_with_entries_and_marks_the_copies()
    {
        var tree = Tree();
        var map = AccessMap.Boundaries(tree, Scope(tree), 100, explicitEntries: true);

        Assert.Equal(["100", "110", "112", "113", "114"], map.Boundaries.Select(b => b.Ref));
        Assert.Equal([null, false, true, true, false], map.Boundaries.Select(b => b.SameAsParent));
        Assert.True(map.Boundaries[0].Root);
    }

    [Fact]
    public void Roles_count_the_rows_and_items_that_name_them()
    {
        var tree = Tree();
        var map = AccessMap.Boundaries(tree, Scope(tree, 100), 100, explicitEntries: false);

        var editors = map.Roles.Single(r => r.Name == "AreaEditors");
        // 110 (with 111, 112, 113 below it).
        Assert.Equal((AccessKinds.Role, 1, 4), (editors.Kind, editors.Boundaries, editors.Items));
        Assert.Equal(8, map.Roles.Single(r => r.Name == "Everyone").Items);
    }

    [Fact]
    public void A_role_has_boundaries_where_its_levels_change()
    {
        var tree = Tree();
        var rows = AccessMap.ForRole(tree, Scope(tree), 100, AccessTree.ByName("AreaEditors"), atLeast: null);

        Assert.Equal(["100", "110", "114"], rows.Select(r => r.Ref));
        Assert.Equal(["Read"], rows[0].Levels);
        Assert.Equal(["Read", "Create", "Edit", "Publish"], rows[1].Levels);
        Assert.Equal(["AreaEditors", "Everyone"], rows[1].Via.Select(v => v.Name).Order());
        Assert.Equal(3, rows[1].Items);
        Assert.Equal(["Read"], rows[2].Levels);
    }

    [Fact]
    public void Level_keeps_the_rows_where_the_role_has_at_least_it()
    {
        var tree = Tree();
        var rows = AccessMap.ForRole(tree, Scope(tree), 1, AccessTree.ByName("AreaEditors"), atLeast: AccessLevels.Edit);

        // The area, and its "For this page" folder, which has its access rights.
        Assert.Equal(["110", "40"], rows.Select(r => r.Ref));
    }

    [Fact]
    public void A_role_that_loses_everything_has_no_levels()
    {
        var tree = new AccessTree(Items, Stored([.. RootEntries, .. AreaEntries(110), (114, Role("WebAdmins", AccessLevels.FullAccess))]));
        var rows = AccessMap.ForRole(tree, Scope(tree), 110, AccessTree.ByName("AreaEditors"), atLeast: null);

        Assert.Equal(["110", "114"], rows.Select(r => r.Ref));
        Assert.Empty(rows[1].Levels);
        Assert.Empty(rows[1].Via);
    }

    [Fact]
    public void By_name_matches_the_role_everyone_and_authenticated_and_marks_creator()
    {
        var match = AccessTree.ByName("WebEditors");
        var levels = AccessTree.LevelsOf(
            [Role("Authenticated", Read), Role("CmsEditors", Publish), Role("Creator", AccessLevels.FullAccess), Role("webeditors", Edit), User("WebEditors", AccessLevels.FullAccess)],
            match);

        Assert.Equal(Edit, levels.Mask);
        Assert.Equal(AccessLevels.FullAccess & ~Edit, levels.CreatorMask);
        Assert.Equal(["Authenticated", "Creator", "webeditors"], levels.Via.Select(v => v.Name));
        Assert.Equal(RoleMatchKind.None, match("CmsEditors"));
    }

    [Fact]
    public void The_site_s_answer_resolves_mapped_roles()
    {
        var tree = new AccessTree(Items, Stored([.. RootEntries, (110, Role("CmsEditors", Edit)), (110, Role("Everyone", Read))]));
        Func<string, RoleMatchKind> site = name => name is "CmsEditors" or "Everyone" or "WebEditors" ? RoleMatchKind.Matches : RoleMatchKind.None;
        var rows = AccessMap.ForRole(tree, Scope(tree), 100, site, atLeast: AccessLevels.Edit);

        Assert.Equal("110", Assert.Single(rows).Ref);
        Assert.Contains(rows[0].Via, v => v.Name == "CmsEditors");
    }

    [Fact]
    public void The_recycle_bin_is_listed_only_when_the_top_is_in_it()
    {
        var tree = Tree();

        Assert.DoesNotContain(AccessMap.Boundaries(tree, Scope(tree), 1, false).Boundaries, b => b.Ref is "2" or "20");
        Assert.Equal(["2"], AccessMap.Boundaries(tree, Scope(tree, 2), 2, false).Boundaries.Select(b => b.Ref));
    }

    [Fact]
    public void Role_names_are_every_stored_role_entry()
    {
        var tree = new AccessTree(Items, Stored([.. RootEntries, (110, User("someone", Read)), (110, Role("everyone", Read))]));

        Assert.Equal(["Everyone", "WebAdmins"], tree.RoleNames());
    }

    [Fact]
    public void A_folder_whose_owner_is_gone_falls_back_to_its_parent()
    {
        var items = Items.Select(i => i.Id == 40 ? i with { OwnerId = null } : i).ToList();
        var tree = new AccessTree(items, Stored([.. RootEntries, (40, Role("Own", 63)), (4, Role("Assets", 63))]));

        Assert.Equal((true, "4", (string?)null), (tree.AccessList(40).Inherited, tree.AccessList(40).From, tree.AccessList(40).AssetsOf));
    }

    [Fact]
    public void A_cycle_of_folder_owners_ends()
    {
        // 40 is owned by 41, which is in it.
        var items = Items.Select(i => i.Id == 40 ? i with { OwnerId = 41 } : i).ToList();
        var tree = new AccessTree(items, Stored([.. RootEntries]));

        Assert.True(tree.AccessList(41).Inherited);
    }
}
