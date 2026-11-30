using System.Globalization;
using OptiCli.Core.Content;
using OptiCli.Core.Queries;
using OptiCli.Protocol;

namespace OptiCli.Integration;

/// <summary>
/// <c>access --role</c>, <c>--boundaries</c> and <c>--explicit</c>: the tree read in one pass (<see cref="AccessTree"/>)
/// must say for every item what <c>access &lt;ref&gt;</c> says, from the database and from the CMS. On the edge-case
/// site, AreaAccessFixture.cs adds an area for EdgeAreaEditors (copied onto everything below it), a child that takes
/// it away and gives Creator levels, and a block in the area's "For this page" folder.
/// </summary>
public sealed class AccessTreeTests
{
    /// <summary>Items compared per row: the row and the first few below it that follow it.</summary>
    private const int PerRow = 3;

    [SiteFact]
    public async Task Sample_items_under_each_boundary_read_as_access_ref_reads_them_from_the_database_and_the_cms()
    {
        var cancellationToken = CancellationToken.None;
        await using var site = await SiteUnderTest.ConnectAsync(cancellationToken);
        var tree = await AccessTree.ReadAsync(site.Session.Db, cancellationToken);
        var scope = AccessMapScope.For(site.Session.Model, tree, 1);
        var map = AccessMap.Boundaries(tree, scope, 1, explicitEntries: false);
        var rows = map.Boundaries.Select(b => int.Parse(b.Ref, CultureInfo.InvariantCulture)).ToHashSet();

        // Each item below the root (the recycle bin left out) follows its nearest row.
        var members = new Dictionary<int, List<int>>();
        foreach (var item in tree.Items.Where(i => !tree.SelfAndAncestors(i.Id).Any(scope.LeaveOut.Contains)).OrderBy(i => i.Id))
        {
            var row = tree.SelfAndAncestors(item.Id).First(rows.Contains);
            (members.TryGetValue(row, out var list) ? list : members[row] = []).Add(item.Id);
        }

        var mismatches = new List<string>();
        var compared = 0;
        var refused = 0;
        foreach (var boundary in map.Boundaries)
        {
            var id = int.Parse(boundary.Ref, CultureInfo.InvariantCulture);
            Assert.Equal(boundary.Items + 1, members[id].Count);
            foreach (var sample in members[id].Where(m => m != id).Take(PerRow).Prepend(id))
            {
                compared++;
                var fromTree = tree.AccessList(sample);
                var header = (await ContentHeaderReader.ByIdAsync(site.Session.Db, sample, cancellationToken))!;
                var fromDb = await AccessReader.ReadAsync(site.Session.Db, header, cancellationToken);
                AccessList? fromCms;
                try
                {
                    fromCms = (await site.Agent.SendAsync<AccessResult>(HttpMethod.Post, AgentRoutes.Access(Ref(sample)), new AccessRequest { DryRun = true }, cancellationToken)).Before;
                }
                catch (Core.Errors.RefusedException)
                {
                    // The root, start pages and asset roots: the access route refuses them, even a dry run.
                    fromCms = null;
                    refused++;
                }
                foreach (var (what, other) in new[] { ("database", fromDb), ("cms", fromCms) }.Where(c => c.Item2 is not null).Select(c => (c.Item1, c.Item2!)))
                {
                    if (Shown(fromTree) != Shown(other))
                    {
                        mismatches.Add($"{sample} (row {id}): tree {Shown(fromTree)}, {what} {Shown(other)}");
                    }
                }
                // What the row says holds for everything that follows it.
                if (Entries(fromTree.Entries) != Entries(boundary.Entries))
                {
                    mismatches.Add($"{sample}: {Entries(fromTree.Entries)}, but its row {id} says {Entries(boundary.Entries)}");
                }
            }
        }
        Assert.True(mismatches.Count == 0, string.Join(Environment.NewLine, mismatches));
        Assert.True(compared > map.Boundaries.Count);
        Assert.True(refused <= map.Boundaries.Count(b => b.Root == true), $"{refused} refused");
    }

    [SiteFact]
    public async Task The_area_editors_role_has_the_levels_the_cms_gives_it()
    {
        var cancellationToken = CancellationToken.None;
        await using var site = await SiteUnderTest.ConnectAsync(cancellationToken);
        if (await EdgeFixture.FindAsync(site, EdgeFixture.AreaRoot, cancellationToken) is not { } area)
        {
            return;
        }
        var offLimits = (await EdgeFixture.FindAsync(site, EdgeFixture.AreaOffLimits, cancellationToken))!;
        var tree = await AccessTree.ReadAsync(site.Session.Db, cancellationToken);
        var scope = AccessMapScope.For(site.Session.Model, tree, area.Id);

        foreach (var role in new[] { EdgeFixture.AreaRole, "WebEditors" })
        {
            var siteMatch = await SiteMatchAsync(site, tree, role, cancellationToken);
            var fromSite = AccessMap.ForRole(tree, scope, area.Id, siteMatch, atLeast: null);
            var byName = AccessMap.ForRole(tree, scope, area.Id, AccessTree.ByName(role), atLeast: null);

            if (role == EdgeFixture.AreaRole)
            {
                // No mapped role names it: the site and the names agree.
                Assert.Equal(byName.Select(Shown), fromSite.Select(Shown));
                var root = fromSite.Single(r => r.Ref == Ref(area.Id));
                Assert.Equal(["Read", "Create", "Edit", "Publish"], root.Levels);
                Assert.Equal([EdgeFixture.AreaRole, "Everyone"], root.Via.Select(v => v.Name).Order(StringComparer.OrdinalIgnoreCase));
                // Everything below the area has the same entries copied: only Off limits changes it.
                Assert.Equal(3, root.Items);
                var off = fromSite.Single(r => r.Ref == Ref(offLimits.Id));
                Assert.Equal(["Read"], off.Levels);
                Assert.Equal(["Create", "Edit"], off.CreatorLevels);
                Assert.Equal(1, off.Items);
            }
            else
            {
                // WebEditors is in the mapped role CmsEditors, which only the site resolves.
                var root = fromSite.Single(r => r.Ref == Ref(area.Id));
                Assert.Equal(["Read", "Create", "Edit"], root.Levels);
                Assert.Contains(root.Via, v => v.Name == "CmsEditors");
                Assert.DoesNotContain(byName, r => r.Ref == Ref(area.Id) && r.Levels.Contains("Edit"));
            }

            // The levels each row claims are what the CMS's own access rights give, for the row and an item below it.
            foreach (var row in fromSite)
            {
                var id = int.Parse(row.Ref, CultureInfo.InvariantCulture);
                var below = tree.Children(id).FirstOrDefault()?.Id;
                foreach (var sample in below is { } child && !fromSite.Any(r => r.Ref == Ref(child)) ? new[] { id, child } : [id])
                {
                    var cms = (await site.Agent.SendAsync<AccessResult>(HttpMethod.Post, AgentRoutes.Access(Ref(sample)), new AccessRequest { DryRun = true }, cancellationToken)).Before;
                    Assert.Equal(row.Levels, AccessLevels.Describe(AccessTree.LevelsOf(cms.Entries, siteMatch).Mask));
                }
            }
        }
    }

    [SiteFact]
    public async Task Boundaries_leave_out_copies_and_explicit_marks_them()
    {
        var cancellationToken = CancellationToken.None;
        await using var site = await SiteUnderTest.ConnectAsync(cancellationToken);
        if (await EdgeFixture.FindAsync(site, EdgeFixture.AreaRoot, cancellationToken) is not { } area)
        {
            return;
        }
        var tree = await AccessTree.ReadAsync(site.Session.Db, cancellationToken);
        var scope = AccessMapScope.For(site.Session.Model, tree, area.Id);
        var boundaries = AccessMap.Boundaries(tree, scope, area.Id, explicitEntries: false);
        var explicitRows = AccessMap.Boundaries(tree, scope, area.Id, explicitEntries: true);

        Assert.Equal(2, boundaries.Boundaries.Count);
        Assert.Equal(6, explicitRows.Boundaries.Count);
        Assert.Equal(4, explicitRows.Boundaries.Count(b => b.SameAsParent == true));
        Assert.Contains(boundaries.Roles, r => r.Name == EdgeFixture.AreaRole && r.Boundaries == 1 && r.Items == 4);

        // The block in the area's "For this page" folder follows the area.
        var block = (await EdgeFixture.FindAsync(site, EdgeFixture.AreaBlock, cancellationToken))!;
        var folder = tree.Item(block.ParentId!.Value)!;
        var whole = AccessMap.Boundaries(tree, AccessMapScope.For(site.Session.Model, tree, 1), 1, explicitEntries: false);
        var folderRow = whole.Boundaries.Single(b => b.Ref == Ref(folder.Id));
        Assert.Equal((true, Ref(area.Id), Ref(area.Id)), (folderRow.Inherited, folderRow.From, folderRow.AssetsOf));
    }

    /// <summary>How the running site resolves each role name the access rights use, for <paramref name="role"/>.</summary>
    private static async Task<Func<string, RoleMatchKind>> SiteMatchAsync(SiteUnderTest site, AccessTree tree, string role, CancellationToken cancellationToken)
    {
        var answer = await site.Agent.SendAsync<RoleMatchResult>(HttpMethod.Get, AgentRoutes.RoleMatchFor(role, tree.RoleNames()), null, cancellationToken);
        var byName = answer.Names.ToDictionary(n => n.Name, StringComparer.OrdinalIgnoreCase);
        Assert.True(byName["Creator"].Creator);
        Assert.True(byName["Everyone"].Matches);
        return name => byName.TryGetValue(name, out var found) ? found.Creator ? RoleMatchKind.Creator : found.Matches ? RoleMatchKind.Matches : RoleMatchKind.None : RoleMatchKind.None;
    }

    private static string Ref(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static string Shown(AccessList list) => $"{(list.Inherited ? "inherited from" : "own")} {list.From} assets of {list.AssetsOf}: {Entries(list.Entries)}";

    private static string Shown(RoleAccessBoundary row) => $"{row.Ref} {string.Join(",", row.Levels)} creator {string.Join(",", row.CreatorLevels ?? [])} items {row.Items}";

    private static string Entries(IEnumerable<AccessEntry> entries) => string.Join(", ", entries.Select(e => $"{e.Name} ({e.Kind}) {e.Mask}"));
}
