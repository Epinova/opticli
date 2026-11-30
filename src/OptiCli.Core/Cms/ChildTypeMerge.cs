using OptiCli.Core.SourceScan;
using OptiCli.Protocol;

namespace OptiCli.Core.Cms;

/// <summary>A content type as the child-type merge sees it.</summary>
/// <param name="HasClass">The site loads a class for it: only those have a model setting.</param>
/// <param name="Ancestry">
/// The class's name and every class and interface it derives from (simple names), what <c>typeof(...)</c> in another
/// class's attribute is matched with: the CMS expands a base class or interface to every content type assignable to it.
/// </param>
/// <param name="Declared">The <c>[AvailableContentTypes]</c> that applies to the class (its own or a base class's).</param>
public sealed record ChildMergeType(int Id, string Name, bool HasClass, IReadOnlyCollection<string> Ancestry, ChildTypesDeclaration? Declared);

/// <summary>A row of <c>tblContentTypeToContentType</c>, what admin mode's "Available page types" saves.</summary>
/// <param name="Availability"><c>Availability</c>: 0 undefined (a child row), 1 none, 2 all, 3 specific.</param>
/// <param name="Allow">For a child: allowed (true), or a type the code includes that admin mode took away (false).</param>
public sealed record StoredChildRow(int ParentId, int ChildId, int Availability, bool? Allow);

/// <summary>One type's merged child setting.</summary>
/// <param name="Setting">As the site's <c>ContentTypeAvailabilityService.GetSetting</c> gives it: the availability, lowercase, and every allowed name.</param>
/// <param name="Stored">The database has a setting for the type (admin mode saved one).</param>
/// <param name="RulesInCode">Null when the type has no model setting (no class); else whether the code sets rules for it.</param>
public sealed record MergedChildSetting(ChildTypeRules Setting, bool Stored, bool? RulesInCode);

/// <summary>
/// Which content types may be created below each content type, merged from admin mode's stored settings
/// (<c>tblContentTypeToContentType</c>) and the code's <c>[AvailableContentTypes]</c>, as the CMS merges them
/// (decompiled EPiServer 12.22.10 and 13.5.1: <c>AvailableModelSettingsRepository</c>, <c>ContentTypeMappingDB.List</c>,
/// <c>ContentTypeMappingAnalyzer.Merge</c>, <c>DefaultContentTypeAvailabilityService.ListAndMerge</c>):
/// <list type="bullet">
/// <item>Every class registers a model setting: its own <c>Availability</c>, <c>Include</c> and <c>Exclude</c>; its
/// <c>IncludeOn</c> adds it to the named types' IncludeOn, its <c>ExcludeOn</c> to their Exclude. A named base class or
/// interface stands for every content type assignable to it.</item>
/// <item>A stored setting of none or all is final. A stored specific one gets the code's Include and IncludeOn (less its
/// Exclude), except the types admin mode took away.</item>
/// <item>Otherwise (no stored setting) the code decides: none or all as it says; with Include, or IncludeOn and Exclude,
/// the included types (none left: none); with Exclude only, every type but those; else all.</item>
/// <item>CMS 12 uses a stored setting of a type without a class as it is; CMS 13 ignores it (default: all).</item>
/// </list>
/// </summary>
public static class ChildTypeMerge
{
    private const int Undefined = 0;
    private const int None = 1;
    private const int All = 2;
    private const int Specific = 3;

    private sealed class ModelSetting
    {
        public int Availability { get; set; }

        public List<string> Include { get; } = [];

        public List<string> IncludeOn { get; } = [];

        public List<string> Exclude { get; } = [];

        public bool SetsRules => Availability != Undefined || Include.Count > 0 || Exclude.Count > 0 || IncludeOn.Count > 0;
    }

    private sealed class Setting
    {
        public int Availability { get; set; }

        public List<string> Allowed { get; } = [];

        public List<string> ExcludedInDatabase { get; } = [];
    }

    public static IReadOnlyDictionary<string, MergedChildSetting> Merge(IReadOnlyList<ChildMergeType> types, IReadOnlyList<StoredChildRow> rows, bool cms13)
    {
        var models = Models(types);
        var stored = Stored(types, rows);
        var storedNames = stored.Keys.ToHashSet(StringComparer.Ordinal);
        var byName = types.ToDictionary(t => t.Name, StringComparer.Ordinal);
        var merged = new Dictionary<string, Setting>(stored, StringComparer.Ordinal);
        if (cms13)
        {
            foreach (var type in types)
            {
                if (models.TryGetValue(type.Name, out var model))
                {
                    if (!merged.TryGetValue(type.Name, out var setting))
                    {
                        merged[type.Name] = setting = new Setting();
                    }
                    Merge(setting, model, types);
                }
                else
                {
                    // CMS 13 gives a type without a model setting the default, a stored one or not.
                    merged[type.Name] = new Setting();
                }
            }
        }
        else
        {
            foreach (var (name, setting) in merged)
            {
                if (byName.TryGetValue(name, out var type) && type.HasClass && models.TryGetValue(name, out var model))
                {
                    Merge(setting, model, types);
                }
            }
        }
        foreach (var (name, model) in models)
        {
            if (!merged.ContainsKey(name))
            {
                var setting = new Setting();
                Merge(setting, model, types);
                merged[name] = setting;
            }
        }
        return types.ToDictionary(t => t.Name, t =>
        {
            var setting = merged.GetValueOrDefault(t.Name) ?? new Setting();
            return new MergedChildSetting(
                new ChildTypeRules(Name(setting.Availability), setting.Allowed.Distinct(StringComparer.Ordinal).ToList()),
                storedNames.Contains(t.Name),
                models.TryGetValue(t.Name, out var model) ? model.SetsRules : null);
        }, StringComparer.Ordinal);
    }

    /// <summary>
    /// What a setting means for the edit UI's "new page" list, with the names kept to <paramref name="pageTypes"/>: none
    /// when none; all when it names no type (the CMS then allows every type, whatever the availability says); else
    /// specific with the page types it names (possibly none: it names only other kinds, such as a folder).
    /// </summary>
    public static ChildTypeRules Effective(ChildTypeRules setting, IReadOnlySet<string> pageTypes) =>
        setting.Availability == "none" ? new ChildTypeRules("none", [])
        : setting.Allowed.Count == 0 ? new ChildTypeRules("all", [])
        : new ChildTypeRules("specific", setting.Allowed.Where(pageTypes.Contains).Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase).ToList());

    /// <summary>The model settings the site registers at start (<c>AvailableModelSettingsRepository.RegisterSetting</c>), by type name.</summary>
    private static Dictionary<string, ModelSetting> Models(IReadOnlyList<ChildMergeType> types)
    {
        var models = new Dictionary<string, ModelSetting>(StringComparer.Ordinal);
        ModelSetting Of(string name) => models.TryGetValue(name, out var model) ? model : models[name] = new ModelSetting();
        foreach (var type in types.Where(t => t.HasClass))
        {
            var declared = type.Declared;
            foreach (var target in declared?.ExcludeOn.SelectMany(n => Expand(types, n)) ?? [])
            {
                Of(target).Exclude.Add(type.Name);
            }
            foreach (var target in declared?.IncludeOn.SelectMany(n => Expand(types, n)) ?? [])
            {
                Of(target).IncludeOn.Add(type.Name);
            }
            var own = Of(type.Name);
            own.Availability = Parse(declared?.Availability);
            own.Include.AddRange(declared?.Include.SelectMany(n => Expand(types, n)) ?? []);
            own.Exclude.AddRange(declared?.Exclude.SelectMany(n => Expand(types, n)) ?? []);
        }
        return models;
    }

    /// <summary>The content types (with a class) a <c>typeof(...)</c> name stands for: its own class, or every class derived from it.</summary>
    private static IEnumerable<string> Expand(IReadOnlyList<ChildMergeType> types, string className) =>
        types.Where(t => t.HasClass && t.Ancestry.Contains(className)).Select(t => t.Name);

    /// <summary>The stored settings, read as <c>ContentTypeMappingDB.List</c> reads the rows (by parent, then child).</summary>
    private static Dictionary<string, Setting> Stored(IReadOnlyList<ChildMergeType> types, IReadOnlyList<StoredChildRow> rows)
    {
        var byId = types.ToDictionary(t => t.Id);
        var settings = new Dictionary<string, Setting>(StringComparer.Ordinal);
        foreach (var row in rows.OrderBy(r => r.ParentId).ThenBy(r => r.ChildId))
        {
            if (!byId.TryGetValue(row.ParentId, out var parent) || !byId.TryGetValue(row.ChildId, out var child))
            {
                continue;
            }
            if (!settings.TryGetValue(parent.Name, out var setting))
            {
                settings[parent.Name] = setting = new Setting();
            }
            if (row.Availability != Undefined)
            {
                setting.Availability = row.Availability;
                if (row.Availability != Specific)
                {
                    setting.Allowed.Clear();
                    continue;
                }
            }
            if (row.Allow is { } allow)
            {
                (allow ? setting.Allowed : setting.ExcludedInDatabase).Add(child.Name);
            }
        }
        return settings;
    }

    /// <summary><c>ContentTypeMappingAnalyzer.Merge</c>.</summary>
    private static void Merge(Setting setting, ModelSetting model, IReadOnlyList<ChildMergeType> types)
    {
        if (setting.Availability is None or All)
        {
            return;
        }
        if (setting.Availability == Specific)
        {
            MergeIncluded(setting, model);
            return;
        }
        if (model.Availability is None or All)
        {
            setting.Availability = model.Availability;
        }
        else if (model.Include.Count > 0 || (model.IncludeOn.Count > 0 && model.Exclude.Count > 0))
        {
            MergeIncluded(setting, model);
            setting.Availability = setting.Allowed.Count > 0 ? Specific : None;
        }
        else if (model.Exclude.Count > 0)
        {
            var excluded = model.Exclude.ToHashSet(StringComparer.Ordinal);
            setting.Allowed.AddRange(types.Where(t => !excluded.Contains(t.Name)).Select(t => t.Name));
            setting.Availability = Specific;
        }
        else
        {
            setting.Availability = All;
        }
    }

    private static void MergeIncluded(Setting setting, ModelSetting model)
    {
        foreach (var name in model.Include.Concat(model.IncludeOn).Where(n => !model.Exclude.Contains(n)))
        {
            if (!setting.Allowed.Contains(name) && !setting.ExcludedInDatabase.Contains(name))
            {
                setting.Allowed.Add(name);
            }
        }
    }

    private static int Parse(string? availability) => availability switch
    {
        "None" => None,
        "All" => All,
        "Specific" => Specific,
        _ => Undefined,
    };

    private static string Name(int availability) => availability switch
    {
        None => "none",
        All => "all",
        Specific => "specific",
        _ => "undefined",
    };
}
