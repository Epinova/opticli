using System.Globalization;
using OptiCli.Core.Cms;
using OptiCli.Core.Content;
using OptiCli.Protocol;

namespace OptiCli.Core.Queries;

/// <summary>One row of <c>access --boundaries</c> or <c>access --explicit</c>: an item and its effective access rights.</summary>
/// <param name="Path">The names from below the root down to the item, joined with <c> / </c>.</param>
/// <param name="Inherited">The item has no entries of its own that apply: they come from <paramref name="From"/>.</param>
/// <param name="From">Ref of the item the entries are stored on (as <c>access &lt;ref&gt;</c> shows it).</param>
/// <param name="AssetsOf">For a "For this page" folder and what is in it: the content that owns it, whose access rights apply.</param>
/// <param name="Items">How many items below it have the same access rights (until the next row).</param>
public sealed record AccessBoundary(
    string Ref, string? Name, string Type, ContentKind Kind, string Path,
    bool Inherited, string? From, string? AssetsOf, IReadOnlyList<AccessEntry> Entries, int Items)
{
    /// <summary>Listed as the top of the map, a start page or an asset root, not because the access rights change there.</summary>
    public bool? Root { get; init; }

    /// <summary>
    /// With <c>--explicit</c>: the item's own entries equal its parent's effective ones (copied by "Apply settings for all
    /// subitems"), so it isn't a boundary.
    /// </summary>
    public bool? SameAsParent { get; init; }
}

/// <summary>A role (or user, or visitor group) the listed access rights name.</summary>
/// <param name="Boundaries">How many rows name it.</param>
/// <param name="Items">How many items those rows' access rights cover (the rows and the items below them).</param>
public sealed record AccessRoleUse(string Name, [property: OutputValues(typeof(AccessKinds), Open = true)] string Kind, int Boundaries, int Items);

/// <summary>The result of <c>access --boundaries</c> and <c>access --explicit</c>.</summary>
/// <param name="Boundaries">The rows, depth first by name (paged).</param>
/// <param name="Roles">Every name the rows' entries use, over all rows (not only this page), the most items first.</param>
public sealed record AccessMapResult(IReadOnlyList<AccessBoundary> Boundaries, IReadOnlyList<AccessRoleUse> Roles);

/// <summary>One row of <c>access --role</c>: where a role's effective levels change from the parent's.</summary>
/// <param name="Levels">The role's levels there (<c>[]</c> where a row takes them away).</param>
/// <param name="Via">The entries that give them: the role itself, Everyone, Authenticated, a mapped role, or Creator.</param>
/// <param name="Items">How many items below it give the role the same levels (until the next row).</param>
public sealed record RoleAccessBoundary(
    string Ref, string? Name, string Type, ContentKind Kind, string Path,
    IReadOnlyList<string> Levels, IReadOnlyList<AccessEntry> Via, int Items, string? From)
{
    /// <summary>More levels the Creator role gives, on content a user in the role created only.</summary>
    public IReadOnlyList<string>? CreatorLevels { get; init; }

    /// <summary>Listed as the top of the map, a start page or an asset root, not because the levels change there.</summary>
    public bool? Root { get; init; }
}

/// <summary>What a map needs besides the tree.</summary>
/// <param name="Anchors">Always rows: start pages and asset roots.</param>
/// <param name="LeaveOut">Left out with everything below them: the recycle bin.</param>
public sealed record AccessMapScope(Func<int, string> TypeName, Func<int, ContentKind> Kind, IReadOnlySet<int> Anchors, IReadOnlySet<int> LeaveOut)
{
    /// <summary>The site's start pages and asset roots as anchors; the recycle bin left out unless <paramref name="top"/> is in it.</summary>
    public static AccessMapScope For(CmsModel model, AccessTree tree, int top)
    {
        var anchors = model.Sites.All.SelectMany(s => new[] { Urls.SiteMap.StartPageId(s), Urls.SiteMap.AssetsRootId(s) })
            .Append(model.Sites.GlobalAssetsRoot).Append(model.Sites.ContentAssetsRoot)
            .OfType<int>().ToHashSet();
        var bins = tree.Items.Where(i => model.TypeName(i.TypeId) == TrashReader.RecycleBinType).Select(i => i.Id).ToHashSet();
        var inBin = tree.SelfAndAncestors(top).Any(bins.Contains);
        return new AccessMapScope(model.TypeName, model.Kind, anchors, inBin ? new HashSet<int>() : bins);
    }
}

/// <summary>The rows of <c>access --boundaries</c>, <c>--explicit</c> and <c>--role</c>, from an <see cref="AccessTree"/>.</summary>
public static class AccessMap
{
    /// <summary>
    /// Every item in <paramref name="top"/>'s subtree whose effective access rights differ from its parent's (with
    /// <paramref name="explicitEntries"/>: every item with entries of its own instead), plus the anchors.
    /// </summary>
    public static AccessMapResult Boundaries(AccessTree tree, AccessMapScope scope, int top, bool explicitEntries)
    {
        Func<int, int, bool> row = explicitEntries
            ? (id, _) => tree.HasOwnEntries(id)
            : (id, parent) => tree.Source(id).Acl != tree.Source(parent).Acl;
        var rows = tree.Map(top, scope.Anchors, row, scope.LeaveOut);
        var boundaries = rows.Select(r =>
        {
            var source = tree.Source(r.Item.Id);
            var parentAcl = r.Item.ParentId is { } parent && tree.Item(parent) is not null ? tree.Source(parent).Acl : (int?)null;
            return new AccessBoundary(
                Ref(r.Item.Id), r.Item.Name, scope.TypeName(r.Item.TypeId), scope.Kind(r.Item.TypeId), tree.PathOf(r.Item.Id),
                source.From != r.Item.Id, Ref(source.From), Ref(source.AssetsOf), tree.Entries(source.Acl), r.Items)
            {
                Root = r.Anchor && !(explicitEntries && tree.HasOwnEntries(r.Item.Id)) ? true : null,
                SameAsParent = explicitEntries && tree.HasOwnEntries(r.Item.Id) ? parentAcl == source.Acl : null,
            };
        }).ToList();
        return new AccessMapResult(boundaries, RoleUses(boundaries));
    }

    /// <summary>
    /// Where <paramref name="match"/>'s role has different levels than on the parent, in <paramref name="top"/>'s subtree,
    /// plus the anchors; with <paramref name="atLeast"/>, only rows where it has at least those levels.
    /// </summary>
    public static IReadOnlyList<RoleAccessBoundary> ForRole(AccessTree tree, AccessMapScope scope, int top, Func<string, RoleMatchKind> match, int? atLeast)
    {
        var levels = new Dictionary<int, RoleLevels>();
        RoleLevels Of(int acl)
        {
            if (!levels.TryGetValue(acl, out var found))
            {
                found = AccessTree.LevelsOf(tree.Entries(acl), match);
                levels[acl] = found;
            }
            return found;
        }
        var rows = tree.Map(top, scope.Anchors, (id, parent) => Of(tree.Source(id).Acl).Key != Of(tree.Source(parent).Acl).Key, scope.LeaveOut);
        return rows
            .Select(r =>
            {
                var source = tree.Source(r.Item.Id);
                var role = Of(source.Acl);
                return (Levels: role, Row: new RoleAccessBoundary(
                    Ref(r.Item.Id), r.Item.Name, scope.TypeName(r.Item.TypeId), scope.Kind(r.Item.TypeId), tree.PathOf(r.Item.Id),
                    AccessLevels.Describe(role.Mask), role.Via, r.Items, Ref(source.From))
                {
                    CreatorLevels = role.CreatorMask != 0 ? AccessLevels.Describe(role.CreatorMask) : null,
                    Root = r.Anchor ? true : null,
                });
            })
            .Where(r => atLeast is not { } wanted || (r.Levels.Mask & wanted) == wanted)
            .Select(r => r.Row)
            .ToList();
    }

    /// <summary>Every name the rows' entries use, with how many rows and items, the most items first.</summary>
    public static IReadOnlyList<AccessRoleUse> RoleUses(IReadOnlyList<AccessBoundary> rows) =>
        rows
            .SelectMany(r => r.Entries.Select(e => (e.Name, e.Kind)).Distinct().Select(e => (Entry: e, Row: r)))
            .GroupBy(x => (Name: x.Entry.Name.ToUpperInvariant(), x.Entry.Kind))
            .Select(g => new AccessRoleUse(g.First().Entry.Name, g.Key.Kind, g.Count(), g.Sum(x => 1 + x.Row.Items)))
            .OrderByDescending(u => u.Items)
            .ThenBy(u => u.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(u => u.Kind, StringComparer.Ordinal)
            .ToList();

    private static string Ref(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static string? Ref(int? id) => id?.ToString(CultureInfo.InvariantCulture);
}
