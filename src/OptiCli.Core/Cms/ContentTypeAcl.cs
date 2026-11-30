using System.Xml;
using OptiCli.Protocol;

namespace OptiCli.Core.Cms;

/// <summary>An entry of a content type's stored ACL.</summary>
/// <param name="Kind">One of <see cref="AccessKinds"/>.</param>
/// <param name="Mask">The <c>AccessLevel</c> bits; a content type's ACL normally gives Create only.</param>
public sealed record StoredAclEntry(string Name, string Kind, int Mask)
{
    public bool GivesCreate => (Mask & AccessLevels.Create) == AccessLevels.Create;
}

/// <summary>
/// <c>tblContentType.ACL</c>: the <c>AccessControlList</c> the CMS's <c>ContentTypeDB</c> serializes with
/// <c>XmlSerializer</c> (the list's own <c>ReadXml</c>/<c>WriteXml</c>), the same on CMS 12 and 13:
/// <c>&lt;AccessControlList&gt;&lt;entries changedBy="0"&gt;&lt;entry access="Create" entityType="Role" name="Everyone" /&gt;&lt;/entries&gt;&lt;/AccessControlList&gt;</c>.
/// <c>access</c> is an <c>AccessLevel</c> as <c>Enum.ToString</c> writes it (<c>Read, Create</c>), <c>entityType</c> a
/// <c>SecurityEntityType</c> (<c>User</c>, <c>Role</c>, <c>VisitorGroup</c>, <c>Application</c>); both may be numbers.
/// NULL or empty is no stored ACL: the code's <c>[Access]</c>, else <c>Everyone: Create</c>.
/// </summary>
public static class ContentTypeAcl
{
    /// <summary>The ACL the CMS gives a type whose class has no <c>[Access]</c>, and the edit UI a type without any.</summary>
    public static readonly IReadOnlyList<TypeAccessEntry> Everyone = [new("Everyone", AccessKinds.Role)];

    /// <returns>The entries in the stored order; null for NULL or empty (no stored ACL).</returns>
    /// <exception cref="FormatException">Not the CMS's XML.</exception>
    public static IReadOnlyList<StoredAclEntry>? Parse(string? xml)
    {
        if (string.IsNullOrWhiteSpace(xml))
        {
            return null;
        }
        var document = new XmlDocument { XmlResolver = null };
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            document.Load(reader);
        }
        catch (XmlException ex)
        {
            throw new FormatException($"Not a content type ACL: {ex.Message}", ex);
        }
        var entries = new List<StoredAclEntry>();
        foreach (var entry in document.GetElementsByTagName("entry").OfType<XmlElement>())
        {
            var name = entry.GetAttribute("name");
            if (name.Length == 0)
            {
                continue;
            }
            entries.Add(new StoredAclEntry(name, Kind(entry.GetAttribute("entityType")), Mask(entry.GetAttribute("access"))));
        }
        return entries;
    }

    /// <summary>The entries that give Create, sorted as the site's answer is.</summary>
    public static IReadOnlyList<TypeAccessEntry> Create(IEnumerable<StoredAclEntry> entries) =>
        TypeAccessEntry.Sorted(entries.Where(e => e.GivesCreate).Select(e => new TypeAccessEntry(e.Name, e.Kind)));

    /// <summary>Exactly <c>Everyone: Create</c> (role), what the CMS compares a stored ACL with (<c>EntriesEquals</c>).</summary>
    public static bool IsEveryoneOnly(IReadOnlyList<StoredAclEntry> entries) =>
        entries is [{ Name: "Everyone", Kind: AccessKinds.Role, Mask: AccessLevels.Create }];

    private static string Kind(string entityType) => int.TryParse(entityType, out var number)
        ? AccessKinds.From(number)
        : entityType.Trim().ToLowerInvariant() switch
        {
            "user" => AccessKinds.User,
            "role" => AccessKinds.Role,
            "visitorgroup" => AccessKinds.VisitorGroup,
            "application" => AccessKinds.Application,
            _ => entityType.Trim(),
        };

    /// <summary><c>Read, Create</c>, <c>Create</c>, <c>FullAccess</c> or the number.</summary>
    private static int Mask(string access)
    {
        if (int.TryParse(access, out var number))
        {
            return number;
        }
        var mask = 0;
        foreach (var name in access.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (name.Equals(AccessLevels.FullAccessName, StringComparison.OrdinalIgnoreCase))
            {
                mask |= AccessLevels.FullAccess;
            }
            else if (AccessLevels.Names.FirstOrDefault(n => n.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { Name: not null } level)
            {
                mask |= level.Bit;
            }
        }
        return mask;
    }
}
