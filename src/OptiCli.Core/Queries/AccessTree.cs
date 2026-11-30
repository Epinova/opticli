using System.Globalization;
using OptiCli.Core.Cms;
using OptiCli.Core.Content;
using OptiCli.Core.Data;
using OptiCli.Protocol;

namespace OptiCli.Core.Queries;

/// <summary>One content item as <see cref="AccessTree"/> reads it.</summary>
/// <param name="Name">The master language branch's name.</param>
/// <param name="AssetFolder">A "For this page" folder (a <c>ContentOwnerID</c> is set).</param>
/// <param name="OwnerId">For a "For this page" folder: the content that owns it; null when that content is gone.</param>
public sealed record AccessTreeItem(int Id, int? ParentId, int TypeId, string? Name, bool AssetFolder = false, int? OwnerId = null);

/// <summary>Where an item's effective access rights come from.</summary>
/// <param name="From">The item whose stored entries apply (the item itself or the one it inherits from); null when none has any.</param>
/// <param name="AssetsOf">The content whose "For this page" folder holds the item (or is it), as <see cref="AccessList.AssetsOf"/>.</param>
/// <param name="Acl">The entries, interned: two items have equal entries exactly when their numbers are equal.</param>
public readonly record struct AccessSource(int? From, int? AssetsOf, int Acl);

/// <summary>A role's levels from one access control list.</summary>
/// <param name="Mask">The levels the role has from entries it is in.</param>
/// <param name="CreatorMask">The levels the Creator role adds, on content the user created only.</param>
/// <param name="Via">The entries that give them, the Creator's included.</param>
public sealed record RoleLevels(int Mask, int CreatorMask, IReadOnlyList<AccessEntry> Via)
{
    /// <summary>Equal levels (what a boundary compares), whatever the entries that give them.</summary>
    public (int, int) Key => (Mask, CreatorMask);
}

/// <summary>How an entry's role name relates to the role asked about.</summary>
public enum RoleMatchKind
{
    None,
    Matches,

    /// <summary>The Creator virtual role: the levels apply on content the user created.</summary>
    Creator,
}

/// <summary>
/// The effective access rights of every content item, read in one pass: the tree (<c>tblContent</c>, with the master
/// branch's name and "For this page" folders' owners) and every stored entry (<c>tblContentAccess</c>), then computed in
/// memory with the rules <see cref="AccessReader"/> follows for one item: an item without entries inherits from its
/// parent, and a "For this page" folder, and what is in it, gets the owner's (the folder's own entries never apply).
/// </summary>
public sealed class AccessTree
{
    private readonly Dictionary<int, AccessTreeItem> _items;
    private readonly ILookup<int, AccessEntry> _stored;
    private readonly Dictionary<int, AccessSource> _sources = [];
    private readonly HashSet<int> _resolving = [];
    private readonly Dictionary<string, int> _aclIds = new(StringComparer.Ordinal);
    private readonly List<IReadOnlyList<AccessEntry>> _acls = [[]];
    private readonly Dictionary<int, List<AccessTreeItem>> _children;
    private readonly Dictionary<int, string> _paths = [];

    public AccessTree(IEnumerable<AccessTreeItem> items, ILookup<int, AccessEntry> stored)
    {
        _items = items.ToDictionary(i => i.Id);
        _stored = stored;
        _aclIds[""] = 0;
        _children = _items.Values
            .Where(i => i.ParentId is { } parent && _items.ContainsKey(parent))
            .GroupBy(i => i.ParentId!.Value)
            .ToDictionary(g => g.Key, g => g.OrderBy(i => i.Name ?? "", StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Id).ToList());
    }

    public int Count => _items.Count;

    public IEnumerable<AccessTreeItem> Items => _items.Values;

    public AccessTreeItem? Item(int id) => _items.GetValueOrDefault(id);

    /// <summary>The children, by name (then id), as the map lists them.</summary>
    public IReadOnlyList<AccessTreeItem> Children(int id) => _children.TryGetValue(id, out var children) ? children : [];

    /// <summary>The item has entries of its own (what admin mode shows as not inherited).</summary>
    public bool HasOwnEntries(int id) => _stored.Contains(id);

    /// <summary>The entries of an interned access control list (<see cref="AccessSource.Acl"/>), sorted.</summary>
    public IReadOnlyList<AccessEntry> Entries(int acl) => _acls[acl];

    /// <summary>The number of distinct access control lists, the empty one included (its number is 0).</summary>
    public int AclCount => _acls.Count;

    /// <summary>Where <paramref name="id"/>'s effective access rights come from.</summary>
    public AccessSource Source(int id)
    {
        if (_sources.TryGetValue(id, out var known))
        {
            return known;
        }
        // A reference cycle through "For this page" folders' owners: AccessReader skips a folder whose owner it has seen.
        if (!_resolving.Add(id))
        {
            return new AccessSource(null, null, 0);
        }
        var source = Resolve(id);
        _resolving.Remove(id);
        _sources[id] = source;
        return source;
    }

    private AccessSource Resolve(int id)
    {
        if (!_items.TryGetValue(id, out var item))
        {
            return new AccessSource(null, null, 0);
        }
        if (item.AssetFolder)
        {
            if (item.OwnerId is { } owner && owner != id && _items.ContainsKey(owner) && !_resolving.Contains(owner))
            {
                // The nearest folder's owner is the one shown.
                return Source(owner) with { AssetsOf = owner };
            }
            // No owner: the CMS falls back to the folder's parent, and the folder's own entries still don't apply.
            return Parent(item);
        }
        if (_stored.Contains(id))
        {
            var parent = item.ParentId is { } p ? Source(p) : default;
            return new AccessSource(id, parent.AssetsOf, Intern(_stored[id]));
        }
        return Parent(item);
    }

    private AccessSource Parent(AccessTreeItem item) =>
        item.ParentId is { } parent && _items.ContainsKey(parent) ? Source(parent) : new AccessSource(null, null, 0);

    private int Intern(IEnumerable<AccessEntry> entries)
    {
        var sorted = AccessEntry.Sorted(entries);
        var key = string.Join('\n', sorted.Select(e => $"{e.Name.ToUpperInvariant()}\t{e.Kind}\t{e.Mask.ToString(CultureInfo.InvariantCulture)}"));
        if (!_aclIds.TryGetValue(key, out var acl))
        {
            acl = _acls.Count;
            _acls.Add(sorted);
            _aclIds[key] = acl;
        }
        return acl;
    }

    /// <summary>The access list as <c>access &lt;ref&gt;</c> shows it, for comparisons.</summary>
    public AccessList AccessList(int id)
    {
        var source = Source(id);
        return new AccessList(source.From != id, source.From?.ToString(CultureInfo.InvariantCulture), Entries(source.Acl),
            source.AssetsOf?.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>A role's levels from an access control list.</summary>
    /// <param name="match">How each role entry's name relates to the role (user and visitor group entries never match).</param>
    public static RoleLevels LevelsOf(IReadOnlyList<AccessEntry> entries, Func<string, RoleMatchKind> match)
    {
        int mask = 0, creator = 0;
        var via = new List<AccessEntry>();
        foreach (var entry in entries.Where(e => e.Kind == AccessKinds.Role))
        {
            switch (match(entry.Name))
            {
                case RoleMatchKind.Matches:
                    mask |= entry.Mask;
                    via.Add(entry);
                    break;
                case RoleMatchKind.Creator:
                    creator |= entry.Mask;
                    via.Add(entry);
                    break;
            }
        }
        return new RoleLevels(mask, creator & ~mask, via);
    }

    /// <summary>
    /// Without the site: the role itself, <c>Everyone</c> and <c>Authenticated</c> match by name, and <c>Creator</c> is the
    /// Creator role; mapped virtual roles aren't resolved.
    /// </summary>
    public static Func<string, RoleMatchKind> ByName(string role) => name =>
        name.Equals(role, StringComparison.OrdinalIgnoreCase) || name.Equals("Everyone", StringComparison.OrdinalIgnoreCase) || name.Equals("Authenticated", StringComparison.OrdinalIgnoreCase)
            ? RoleMatchKind.Matches
            : name.Equals("Creator", StringComparison.OrdinalIgnoreCase) ? RoleMatchKind.Creator : RoleMatchKind.None;

    /// <summary>Every role name a stored entry uses (the role matching asks the site about these).</summary>
    public IReadOnlyList<string> RoleNames() =>
        _stored.SelectMany(g => g).Where(e => e.Kind == AccessKinds.Role).Select(e => e.Name).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>One row of <see cref="Map"/>.</summary>
    /// <param name="Depth">Below the map's top (0).</param>
    /// <param name="Items">Items below it that follow it, until the next row.</param>
    /// <param name="Anchor">Listed for being the map's top, a start page or an asset root, not for a change.</param>
    public sealed record MapRow(AccessTreeItem Item, int Depth, int Items, bool Anchor);

    /// <summary>
    /// The rows of a map of <paramref name="top"/>'s subtree, depth first by name: the items where <paramref name="row"/>
    /// says the access changes from the parent's, plus the top and <paramref name="anchors"/> (start pages, asset roots), each
    /// with how many items below follow it. <paramref name="leaveOut"/> (the recycle bin) is skipped with what is below it.
    /// </summary>
    /// <param name="row">Whether the item is a row, given its parent's id.</param>
    public IReadOnlyList<MapRow> Map(int top, IReadOnlySet<int> anchors, Func<int, int, bool> row, IReadOnlySet<int> leaveOut)
    {
        var rows = new List<MapRow>();
        var counts = new List<int>();
        if (!_items.TryGetValue(top, out var root))
        {
            return rows;
        }
        // Depth first without recursion: a deep tree is no problem.
        var stack = new Stack<(AccessTreeItem Item, int Depth, int Owner)>();
        stack.Push((root, 0, -1));
        while (stack.Count > 0)
        {
            var (item, depth, owner) = stack.Pop();
            var changed = item.ParentId is { } parent && _items.ContainsKey(parent) && row(item.Id, parent);
            if (owner < 0 || changed || anchors.Contains(item.Id))
            {
                rows.Add(new MapRow(item, depth, 0, !changed));
                counts.Add(0);
                owner = rows.Count - 1;
            }
            else
            {
                counts[owner]++;
            }
            var children = Children(item.Id);
            for (var i = children.Count - 1; i >= 0; i--)
            {
                if (!leaveOut.Contains(children[i].Id))
                {
                    stack.Push((children[i], depth + 1, owner));
                }
            }
        }
        return rows.Select((r, i) => r with { Items = counts[i] }).ToList();
    }

    /// <summary>The names from below the root down to the item, joined with <c> / </c> (as <c>trash</c> shows paths).</summary>
    /// <remarks>Each item's path is kept once made, so the paths of many rows cost one walk of the tree.</remarks>
    public string PathOf(int id)
    {
        // Up to the nearest item whose path is known (or the root), then down, keeping each.
        var pending = new List<AccessTreeItem>();
        var seen = new HashSet<int>();
        string? known = null;
        for (var item = Item(id); item is not null && seen.Add(item.Id); item = item.ParentId is { } parent ? Item(parent) : null)
        {
            if (_paths.TryGetValue(item.Id, out known))
            {
                break;
            }
            if (item.ParentId is null)
            {
                _paths[item.Id] = known = "";
                break;
            }
            pending.Add(item);
        }
        var path = known ?? "";
        for (var i = pending.Count - 1; i >= 0; i--)
        {
            var name = pending[i].Name ?? $"#{pending[i].Id.ToString(CultureInfo.InvariantCulture)}";
            path = path.Length == 0 ? name : $"{path} / {name}";
            _paths[pending[i].Id] = path;
        }
        return path;
    }

    /// <summary>The item and its ancestors from the parent up.</summary>
    public IEnumerable<int> SelfAndAncestors(int id)
    {
        var seen = new HashSet<int>();
        for (var item = Item(id); item is not null && seen.Add(item.Id); item = item.ParentId is { } parent ? Item(parent) : null)
        {
            yield return item.Id;
        }
    }

    private const string ItemsSql = """
        SELECT c.pkID, c.fkParentID, c.fkContentTypeID, cl.Name,
               CASE WHEN c.ContentOwnerID IS NOT NULL AND c.ContentOwnerID <> '00000000-0000-0000-0000-000000000000' THEN 1 ELSE 0 END AS AssetFolder,
               o.pkID AS OwnerId
        FROM tblContent c
        LEFT JOIN tblContentLanguage cl ON cl.fkContentID = c.pkID AND cl.fkLanguageBranchID = c.fkMasterLanguageBranchID
        LEFT JOIN tblContent o ON o.ContentGUID = c.ContentOwnerID AND c.ContentOwnerID <> '00000000-0000-0000-0000-000000000000'
        """;

    private const string EntriesSql = "SELECT fkContentID, Name, IsRole, AccessMask FROM tblContentAccess";

    /// <summary>The whole tree and every stored entry, in two queries.</summary>
    public static async Task<AccessTree> ReadAsync(CmsDatabase db, CancellationToken cancellationToken)
    {
        var items = await db.QueryAsync(ItemsSql, r => new AccessTreeItem(
            r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), r.GetInt32(2), r.IsDBNull(3) ? null : r.GetString(3),
            r.GetInt32(4) == 1, r.IsDBNull(5) ? null : r.GetInt32(5)), cancellationToken);
        var entries = await db.QueryAsync(EntriesSql, r => (
            Id: r.GetInt32(0),
            Entry: new AccessEntry(r.GetString(1), AccessKinds.From(r.GetInt32(2)), AccessLevels.Describe(r.GetInt32(3)), r.GetInt32(3))), cancellationToken);
        return new AccessTree(items, entries.ToLookup(e => e.Id, e => e.Entry));
    }
}
