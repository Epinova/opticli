using OptiCli.Core.Data;
using OptiCli.Core.SourceScan;
using OptiCli.Protocol;

namespace OptiCli.Core.Cms;

/// <summary>What <c>tblContentType</c> stores of a type's access: the ACL's XML and "Available in edit mode", both null unless admin mode (or a type without a class) set them.</summary>
public sealed record StoredTypeAccess(string? Acl, bool? Available);

/// <summary>What the database stores of who may create each type and where: per type id, and the child rows.</summary>
public sealed record TypeAccessStore(IReadOnlyDictionary<int, StoredTypeAccess> Types, IReadOnlyList<StoredChildRow> ChildRows)
{
    public static async Task<TypeAccessStore> ReadAsync(CmsDatabase db, CancellationToken cancellationToken)
    {
        var types = await db.QueryAsync("SELECT pkID, ACL, Available FROM tblContentType",
            r => (Id: r.GetInt32("pkID"), Stored: new StoredTypeAccess(r.GetStringOrNull("ACL"), r.GetBooleanOrNull("Available"))), cancellationToken);
        var rows = await db.QueryAsync("""
            SELECT fkContentTypeParentID AS ParentId, fkContentTypeChildID AS ChildId, Availability, Allow
            FROM tblContentTypeToContentType
            ORDER BY fkContentTypeParentID, fkContentTypeChildID
            """, r => new StoredChildRow(r.GetInt32("ParentId"), r.GetInt32("ChildId"), r.GetInt32OrNull("Availability") ?? 0, r.GetBooleanOrNull("Allow")), cancellationToken);
        return new TypeAccessStore(types.ToDictionary(t => t.Id, t => t.Stored), rows);
    }

    public StoredTypeAccess For(int typeId) => Types.GetValueOrDefault(typeId) ?? new StoredTypeAccess(null, null);

    /// <summary>Admin mode saved a child setting for the type.</summary>
    public bool HasChildRows(int typeId) => ChildRows.Any(r => r.ParentId == typeId);
}

/// <summary>A content type's class as the source scan sees it.</summary>
/// <param name="Class">The class found in the sources; null when the scan doesn't have it.</param>
/// <param name="HasClass">The site would load a class for the type: found in the sources, or (not scanned) a package's.</param>
/// <param name="Ancestry">The class's name and what it derives from, for <c>typeof(...)</c> matching.</param>
public sealed record TypeClassScan(
    ClassDeclaration? Class,
    bool HasClass,
    AccessDeclaration? Access,
    bool? AvailableInEditMode,
    ChildTypesDeclaration? ChildTypes,
    IReadOnlyList<string> Ancestry);

/// <summary>Who may create a type, as <c>types --access</c> and <c>type</c> show it.</summary>
/// <param name="Create">The entries that give Create (by name, then kind); <c>Everyone</c> when nothing restricts it.</param>
/// <param name="CreateFrom">
/// Where that is set: <c>stored</c> (admin mode: the database holds other entries than the code or the default gives),
/// <c>code</c> (<c>[Access]</c> on the class), <c>default</c> (neither: everyone).
/// </param>
/// <param name="CreateSource">For <c>code</c>: the <c>[Access]</c> attribute's file and line, relative to the site's sources, when the scan finds it.</param>
/// <param name="AvailableInEditMode">False: the edit UI offers the type to nobody, whatever the entries say.</param>
public sealed record TypeAccessView(
    IReadOnlyList<TypeAccessEntry> Create,
    [property: OutputValues(typeof(TypeAccessOrigins))] string CreateFrom,
    string? CreateSource,
    bool AvailableInEditMode);

/// <summary>Which page types may be created below a page type.</summary>
/// <param name="Availability"><c>all</c>, <c>none</c>, or <c>specific</c> (then <paramref name="Allowed"/>).</param>
/// <param name="Allowed">For specific: the page types allowed, by name (none: only other kinds, such as folders).</param>
/// <param name="From">
/// Where that is set: <c>stored</c> (admin mode's list of page types allowed below it, merged with the code's), <c>code</c>
/// (<c>[AvailableContentTypes]</c> on the class or a base class, or another class's IncludeOn/ExcludeOn naming it),
/// <c>default</c> (neither: all).
/// </param>
public sealed record ChildTypesView(
    [property: OutputValues(typeof(ChildAvailabilities))] string Availability,
    IReadOnlyList<string> Allowed,
    [property: OutputValues(typeof(TypeAccessOrigins))] string From);

[ValueSetName("TypeAccessOrigin")]
public static class TypeAccessOrigins
{
    public const string Stored = "stored";
    public const string Code = "code";
    public const string Default = "default";
}

[ValueSetName("ChildAvailability")]
public static class ChildAvailabilities
{
    public const string All = "all";
    public const string None = "none";
    public const string Specific = "specific";
}

/// <summary>
/// Who may create each content type and where, without the site: the database's stored settings plus a scan of the
/// site's sources for <c>[Access]</c>, <c>AvailableInEditMode</c> and <c>[AvailableContentTypes]</c>, combined as the CMS
/// combines them (decompiled EPiServer 12.22.10 and 13.5.1, <c>ModelMerger</c> and the classes <see cref="ChildTypeMerge"/>
/// names). The running site's answer (<see cref="AgentRoutes.TypesAccess"/>) has the same shape, so both are shown alike.
/// </summary>
public static class TypeAccessRules
{
    /// <summary>The CMS's own assembly: its types (folders) set nothing these rules read.</summary>
    private const string CmsAssembly = "EPiServer";

    /// <summary>
    /// Finds each type's class in the sources (by GUID, then name, as <c>type</c> does) and reads its attributes. A type
    /// whose class isn't in the sources still has one when its class on record is another assembly's (a package's, the
    /// CMS's), or on CMS 13 when a class in the build output has its GUID (<paramref name="buildGuids"/>); those are listed
    /// in <c>NotScanned</c> (the CMS's own excepted), since their attributes can't be read.
    /// </summary>
    public static (IReadOnlyDictionary<int, TypeClassScan> Classes, IReadOnlyList<string> NotScanned) ScanClasses(
        IReadOnlyList<ContentTypeInfo> types, CSharpSourceIndex index, IReadOnlySet<string> ownAssemblies, IReadOnlySet<Guid>? buildGuids)
    {
        var classes = new Dictionary<int, TypeClassScan>();
        var notScanned = new List<string>();
        foreach (var type in types)
        {
            var assembly = OrphanedTypes.Assembly(type.ModelType);
            var found = ContentTypeSources.FindClasses(index, type.Guid, type.ClassName ?? type.Name, type.Namespace)
                .FirstOrDefault(c => !c.Class.IsInterface || type.Kind == ContentKind.Contract)?.Class;
            if (found is not null && (assembly is null || ownAssemblies.Contains(assembly) || ownAssemblies.Count == 0))
            {
                classes[type.Id] = new TypeClassScan(found, true, TypeAccessSources.Access(index, found), TypeAccessSources.AvailableInEditMode(index, found),
                    TypeAccessSources.ChildTypes(index, found), [.. TypeAccessSources.Ancestry(index, found), .. KindBases(type)]);
                continue;
            }
            var elsewhere = (assembly is not null && !ownAssemblies.Contains(assembly)) || (assembly is null && buildGuids?.Contains(type.Guid) == true);
            if (elsewhere && assembly != CmsAssembly)
            {
                notScanned.Add(type.Name);
            }
            classes[type.Id] = new TypeClassScan(null, elsewhere, null, null, null,
                elsewhere ? [.. type.ClassName is { } name ? [name] : Array.Empty<string>(), .. KindBases(type)] : []);
        }
        return (classes, notScanned);
    }

    /// <summary>
    /// The facts the site would give (<see cref="TypeAccessFacts"/>), from the database and the scan. Create:
    /// the stored ACL when there is one (on CMS 13 a stored <c>Everyone: Create</c> gives way to the class's
    /// <c>[Access]</c>), else the class's <c>[Access]</c>, else <c>Everyone</c>; a type without a class has the stored one
    /// or none (open to everyone). Available in edit mode: the stored value, else the class's <c>AvailableInEditMode</c>,
    /// else true. Children: <see cref="ChildTypeMerge"/>. With <paramref name="role"/>, <c>Via</c> matches the role's own
    /// entry, <c>Everyone</c> and <c>Authenticated</c> by name; mapped virtual roles need the site.
    /// </summary>
    public static TypesAccessResult FromDatabase(IReadOnlyList<ContentTypeInfo> types, TypeAccessStore store, IReadOnlyDictionary<int, TypeClassScan> classes, bool cms13, string? role)
    {
        var merged = ChildTypeMerge.Merge(
            types.Select(t => new ChildMergeType(t.Id, t.Name, classes[t.Id].HasClass, classes[t.Id].Ancestry, classes[t.Id].ChildTypes)).ToList(),
            store.ChildRows, cms13);
        return new TypesAccessResult(types.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).Select(t =>
        {
            var scan = classes[t.Id];
            var stored = store.For(t.Id);
            var storedAcl = ParseOrNull(stored.Acl);
            var code = scan.Access?.Entries;
            IReadOnlyList<TypeAccessEntry>? create = !scan.HasClass ? (storedAcl is null ? null : ContentTypeAcl.Create(storedAcl))
                : storedAcl is not null && !(cms13 && code is not null && ContentTypeAcl.IsEveryoneOnly(storedAcl)) ? ContentTypeAcl.Create(storedAcl)
                : code ?? ContentTypeAcl.Everyone;
            var setting = merged[t.Name];
            return new TypeAccessFacts(t.Name, t.Guid, create, scan.HasClass ? code : null, scan.HasClass,
                stored.Available ?? (scan.HasClass ? scan.AvailableInEditMode : null) ?? true)
            {
                Children = t.Kind.IsPage() ? setting.Setting : null,
                ChildRulesInCode = setting.RulesInCode,
                Via = role is null ? null : Via(create, role),
            };
        }).ToList());
    }

    /// <summary>
    /// How <c>types --access</c> and <c>type</c> show a type's facts, from the site or the database. <c>createFrom</c> says
    /// where to change who may create it: <c>stored</c> when the database holds entries other than the code's (or
    /// Everyone's, for a type without <c>[Access]</c>): admin mode's change; <c>code</c> when the class's <c>[Access]</c>
    /// decides (nothing stored, the same entries stored, which CMS 13's model sync stores for a new type, or on CMS 13 a
    /// stored Everyone, which gives way to it); else <c>default</c>.
    /// </summary>
    /// <param name="createSource">The <c>[Access]</c> attribute's place, shown when the entries come from the code.</param>
    public static TypeAccessView View(TypeAccessFacts facts, StoredTypeAccess stored, bool cms13, string? createSource)
    {
        var storedAcl = ParseOrNull(stored.Acl);
        var code = facts.HasClass ? facts.CodeCreate : null;
        var model = code ?? ContentTypeAcl.Everyone;
        var fromModel = storedAcl is null
            || (cms13 && code is not null && ContentTypeAcl.IsEveryoneOnly(storedAcl))
            || (storedAcl.All(e => e.Mask == AccessLevels.Create) && ContentTypeAcl.Create(storedAcl).SequenceEqual(model));
        var from = !fromModel ? TypeAccessOrigins.Stored : code is not null ? TypeAccessOrigins.Code : TypeAccessOrigins.Default;
        return new TypeAccessView(facts.Create ?? ContentTypeAcl.Everyone, from, from == TypeAccessOrigins.Code ? createSource : null, facts.AvailableInEditMode);
    }

    /// <summary>A page type's children as shown; null for other kinds.</summary>
    /// <param name="pageTypes">The names of the page types (experiences included), to keep the allowed names to.</param>
    public static ChildTypesView? Children(TypeAccessFacts facts, bool hasStoredRows, bool cms13, IReadOnlySet<string> pageTypes)
    {
        if (facts.Children is not { } setting)
        {
            return null;
        }
        var effective = ChildTypeMerge.Effective(setting, pageTypes);
        // CMS 13 ignores a stored setting of a type without a model setting.
        var from = hasStoredRows && (!cms13 || facts.ChildRulesInCode is not null) ? TypeAccessOrigins.Stored
            : facts.ChildRulesInCode == true ? TypeAccessOrigins.Code
            : TypeAccessOrigins.Default;
        return new ChildTypesView(effective.Availability, effective.Allowed, from);
    }

    /// <summary>Without the site: the role's own entry, <c>Everyone</c> and <c>Authenticated</c>, matched by name.</summary>
    public static IReadOnlyList<string> Via(IReadOnlyList<TypeAccessEntry>? create, string role) =>
        (create ?? ContentTypeAcl.Everyone)
            .Where(e => e.Kind == AccessKinds.Role && (e.Name.Equals(role, StringComparison.OrdinalIgnoreCase) || e.Name is "Everyone" or "Authenticated"))
            .Select(e => e.Name)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static IReadOnlyList<StoredAclEntry>? ParseOrNull(string? xml)
    {
        try
        {
            return ContentTypeAcl.Parse(xml);
        }
        catch (FormatException)
        {
            // The CMS would fail to load such a type; nothing to show of it.
            return null;
        }
    }

    /// <summary>The CMS's classes every content type class of a kind derives from, which the source doesn't show.</summary>
    private static IEnumerable<string> KindBases(ContentTypeInfo type)
    {
        IEnumerable<string> common = ["IContentData", "ContentData"];
        return type.Kind switch
        {
            _ when type.Kind.IsPage() => [.. common, "IContent", "PageData"],
            _ when type.Kind.IsBlock() => [.. common, "BlockData"],
            ContentKind.Media => [.. common, "IContent", "MediaData", .. type.Base?.ToLowerInvariant() switch
            {
                "image" => ["ImageData"],
                "video" => ["VideoData"],
                _ => Array.Empty<string>(),
            }],
            ContentKind.Folder => [.. common, "IContent", "ContentFolder"],
            _ => common,
        };
    }
}
