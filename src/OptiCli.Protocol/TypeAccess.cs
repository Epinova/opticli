namespace OptiCli.Protocol;

/// <summary>
/// Response of <see cref="AgentRoutes.TypesAccess"/>: who may create each content type, and which page types may be made
/// below each page type, as the running site has them (its content type repository and availability service, which
/// merge the database with the code, packages' classes included). For <c>opticli types --access</c>, <c>types --role</c>
/// and <c>type</c>.
/// </summary>
public sealed record TypesAccessResult(IReadOnlyList<TypeAccessFacts> Types);

/// <summary>One content type's facts as the site has them.</summary>
/// <param name="Create">
/// The entries of <c>ContentType.ACL</c> that give Create, sorted by name then kind; null when the type has no ACL (a
/// type without a class or a stored one), which the edit UI treats as open to everyone.
/// </param>
/// <param name="CodeCreate">
/// The entries the class's <c>[Access]</c> attribute gives (on the class itself: the CMS doesn't inherit it), sorted; null
/// when it has none (or the type has no class).
/// </param>
/// <param name="HasClass">The site loads a class for the type (<c>ContentType.ModelType</c>).</param>
public sealed record TypeAccessFacts(string Name, Guid Guid, IReadOnlyList<TypeAccessEntry>? Create, IReadOnlyList<TypeAccessEntry>? CodeCreate, bool HasClass, bool AvailableInEditMode)
{
    /// <summary>
    /// Page types: the site's merged setting (<c>ContentTypeAvailabilityService.GetSetting</c>), its availability
    /// (<c>undefined</c>, <c>none</c>, <c>all</c>, <c>specific</c>) and every name it allows, as the CMS has them.
    /// </summary>
    public ChildTypeRules? Children { get; init; }

    /// <summary>
    /// Whether the code sets child rules for the type: its class's <c>[AvailableContentTypes]</c>, or another class's
    /// <c>IncludeOn</c>/<c>ExcludeOn</c> naming it (the site's runtime model setting has an availability or types). Null
    /// when the site has no model setting for it (no class).
    /// </summary>
    public bool? ChildRulesInCode { get; init; }

    /// <summary>With <c>?role=</c>: the entries that give the role Create, by name; empty when none does.</summary>
    public IReadOnlyList<string>? Via { get; init; }
}

/// <param name="Kind">One of <see cref="AccessKinds"/>.</param>
public sealed record TypeAccessEntry(string Name, [property: OutputValues(typeof(AccessKinds), Open = true)] string Kind)
{
    /// <summary>A stable order (by name, then kind), so the database's answer and the site's compare equal.</summary>
    public static IReadOnlyList<TypeAccessEntry> Sorted(IEnumerable<TypeAccessEntry> entries) =>
        entries.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.Kind, StringComparer.Ordinal).ToList();
}
