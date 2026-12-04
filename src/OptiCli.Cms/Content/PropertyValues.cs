using System.Collections;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using EPiServer;
using EPiServer.Core;
using EPiServer.DataAbstraction;
using EPiServer.ServiceLocation;
using EPiServer.SpecializedProperties;
using OptiCli.Cms.Compat;
using OptiCli.Protocol;

namespace OptiCli.Cms.Content;

/// <summary>
/// Renders property values as JSON in the same shapes the draft endpoint accepts, so a diff's
/// <c>after</c> can be sent back as-is.
/// </summary>
internal static partial class PropertyValues
{
    public const string DisplayOptionKey = "data-epi-content-display-option";

    /// <summary>CMS 13: the pseudo-property a Visual Builder composition is shown as in snapshots and diffs.</summary>
    public const string CompositionKey = "composition";

    /// <summary>Content name plus every editable property, keyed by name (case-insensitive).</summary>
    public static Dictionary<string, JsonElement?> Snapshot(IContentData content)
    {
        // Loaded read-only, a fetch-data page shows the other page's values where its own are empty; a writable clone
        // has only its own, which is what a save writes, so a diff against the loaded page would always see changes.
        if (content is PageData { LinkType: PageShortcutType.FetchData, IsReadOnly: true } fetchData)
        {
            content = fetchData.CreateWritableClone();
        }
        var values = new Dictionary<string, JsonElement?>(StringComparer.OrdinalIgnoreCase);
        if (content is IContent named)
        {
            values[PropertyWriter.NameKey] = ToJson(Format(named.Name));
        }
        if (content is IVersionable versionable)
        {
            values[PropertyWriter.StartPublishKey] = ToJson(versionable.StartPublish);
            values[PropertyWriter.StopPublishKey] = ToJson(versionable.StopPublish);
        }
        if (content is PageData page)
        {
            values[PropertyWriter.ChildSortOrderKey] = ToJson(page.ChildSortOrder.ToString());
            values[PropertyWriter.SortIndexKey] = ToJson(page.SortIndex);
            values[PropertyWriter.ShortcutKey] = ToJson(Shortcut(page));
            // As get shows it: /campaign (the CMS stores ~/campaign; ExternalURL gives campaign).
            values[PropertyWriter.SimpleAddressKey] = ToJson(page.ExternalURL?.Trim().TrimStart('~').Trim('/') is { Length: > 0 } address ? "/" + address : null);
        }
        if (content is ICategorizable { Category: var category })
        {
            values[PropertyWriter.CategoryKey] = ToJson(Categories(category));
        }
        foreach (var property in content.Property)
        {
            // CMS 13: an experience's or section's composition is shown as such, not as the properties it is stored in.
            if ((!property.IsMetaData || PropertyWriter.WritableMetadata.Contains(property.Name)) && !CmsCompositions.IsStorage(content, property))
            {
                values[property.Name] = ToJson(property is PropertyCategory categories ? Categories(categories.Category) : Format(property.Value));
            }
        }
        if (CmsCompositionWrites.Snapshot(content, Snapshot) is { } composition)
        {
            values[CompositionKey] = ToJson(composition);
        }
        return values;
    }

    /// <summary>Properties whose JSON differs, in the order of <paramref name="after"/>.</summary>
    public static List<PropertyChange> Diff(IReadOnlyDictionary<string, JsonElement?> before, IReadOnlyDictionary<string, JsonElement?> after)
    {
        var changes = new List<PropertyChange>();
        foreach (var (name, value) in after)
        {
            var previous = before.GetValueOrDefault(name);
            if (!Same(previous, value))
            {
                changes.Add(new PropertyChange(name, ExplicitPersonalization(previous), value));
            }
        }
        return changes;
    }

    /// <summary>
    /// Whether two values of a snapshot are the same, but for the names of visitor groups in rich text. Personalized
    /// content in rich text carries a header for the edit UI with the name of each of its visitor groups (or "Deleted
    /// Audience", <c>epi_vg_deleted</c>, for one the CMS can't find), next to their ids in <c>data-groups</c>. The CMS
    /// writes the header again from the groups as they are now whenever it writes the markup out again, as for a writable
    /// clone, while a version it loads keeps the header as it was saved. So after a visitor group is renamed (or in data
    /// imported before its groups were), the same rich text reads two ways, and every comparison of a loaded version with
    /// its clone would see a change that isn't one. The header never decides who sees what; the ids do, and those are
    /// compared.
    /// </summary>
    public static bool Same(JsonElement? value, JsonElement? other)
    {
        var text = value?.GetRawText();
        var otherText = other?.GetRawText();
        if (text == otherText)
        {
            return true;
        }
        if (text is null || otherText is null || !(text.Contains(GroupLabelClass, StringComparison.Ordinal) || otherText.Contains(GroupLabelClass, StringComparison.Ordinal)))
        {
            return false;
        }
        return WithoutGroupNames(JsonNode.Parse(text))?.ToJsonString() == WithoutGroupNames(JsonNode.Parse(otherText))?.ToJsonString();
    }

    /// <summary>The class of a visitor group's name in a personalized content header (<c>epi_vg</c>, <c>epi_vg_deleted</c>).</summary>
    private const string GroupLabelClass = "epi_vg";

    /// <summary>A copy of <paramref name="node"/> with every run of visitor group names in its text emptied (<see cref="Same"/>).</summary>
    private static JsonNode? WithoutGroupNames(JsonNode? node) => node switch
    {
        JsonObject properties => new JsonObject(properties.Select(p => KeyValuePair.Create(p.Key, WithoutGroupNames(p.Value)))),
        JsonArray items => new JsonArray(items.Select(WithoutGroupNames).ToArray()),
        JsonValue text when text.GetValueKind() == JsonValueKind.String => JsonValue.Create(GroupNames().Replace(text.GetValue<string>(), "<div class=\"epi_vg\"></div>")),
        _ => node?.DeepClone(),
    };

    /// <summary>
    /// The names the CMS writes into a personalized content header, one <c>&lt;div class="epi_vg"&gt;</c> per group (its
    /// name HTML-encoded), <c>epi_vg_deleted</c> for one it can't find, and <c>...</c> once the names run past 40
    /// characters, so a rename can change how many there are (<c>VisitorGroupMarkupGenerator</c>, CMS 12 and 13).
    /// </summary>
    [GeneratedRegex("""(?:<div class="epi_vg(?:_deleted)?">[^<]*</div>)+""", RegexOptions.CultureInvariant)]
    private static partial Regex GroupNames();

    /// <summary>
    /// ContentArea items in a <c>before</c> say <c>"group": ""</c> and <c>"visitorGroups": []</c> when they had none:
    /// written back as is, an item without them would keep personalization someone added since.
    /// </summary>
    internal static JsonElement? ExplicitPersonalization(JsonElement? value)
    {
        // Not a list a converter shows (an item's media: {ref, groupName, sortOrder}), which has no personalization.
        if (value is not { ValueKind: JsonValueKind.Array } array
            || array.EnumerateArray().Any(item => item.ValueKind == JsonValueKind.Object && item.TryGetProperty("groupName", out _))
            || !array.EnumerateArray().Any(item => item.ValueKind == JsonValueKind.Object && (item.TryGetProperty("ref", out _) || item.TryGetProperty("guid", out _) || item.TryGetProperty("inline", out _)) && !item.TryGetProperty("href", out _)))
        {
            return value;
        }
        var items = System.Text.Json.Nodes.JsonNode.Parse(array.GetRawText())!.AsArray();
        foreach (var item in items.OfType<System.Text.Json.Nodes.JsonObject>().Where(i => !i.ContainsKey("href")))
        {
            item.TryAdd("group", "");
            item.TryAdd("visitorGroups", new System.Text.Json.Nodes.JsonArray());
        }
        return JsonSerializer.SerializeToElement(items);
    }

    /// <summary>Category names, as the writer takes them; null when there are none.</summary>
    internal static string[]? Categories(CategoryList? categories)
    {
        if (categories is not { Count: > 0 })
        {
            return null;
        }
        // Not PropertyCategory.CategoryNames: it caches the names it first read and needs a parent.
        var repository = ServiceLocator.Current.GetInstance<CategoryRepository>();
        return categories.Select(id => repository.Get(id)?.Name ?? id.ToString(CultureInfo.InvariantCulture)).ToArray();
    }

    /// <summary>The shortcut as the writer takes it; null for a normal page.</summary>
    private static Dictionary<string, string?>? Shortcut(PageData page)
    {
        if (page.LinkType == PageShortcutType.Normal)
        {
            return null;
        }
        var target = page.Property["PageShortcutLink"]?.Value as ContentReference;
        var shortcut = new Dictionary<string, string?> { ["type"] = ShortcutValue.CamelCase(page.LinkType.ToString()) };
        if (page.LinkType is PageShortcutType.Shortcut or PageShortcutType.FetchData && !ContentReference.IsNullOrEmpty(target))
        {
            shortcut["to"] = target.ToReferenceWithoutVersion().ToString();
        }
        if (page.LinkType == PageShortcutType.External)
        {
            // As saved to the database (a permanent link stays one); LinkURL gives the friendly URL.
            shortcut["url"] = (page.Property["PageLinkURL"] is { } linkUrl ? CmsApi.SaveData(linkUrl, page.Property)?.ToString() : null) ?? page.LinkURL;
        }
        if (page.Property["PageTargetFrame"] is PropertyFrame { IsNull: false } frame)
        {
            shortcut["target"] = PropertyWriter.FrameTarget(frame.FrameName);
        }
        return shortcut;
    }

    public static object? Format(object? value) => value switch
    {
        null => null,
        _ when PropertyValueConverters.Show(value) is { } shown => shown,
        string text => text.Length == 0 ? null : text,
        ContentArea area => area.Items.Select(AreaItem).ToList(),
        ContentReference reference => ContentReference.IsNullOrEmpty(reference) ? null : reference.ToString(),
        LinkItemCollection links => links.Select(link => new LinkItemValue
        {
            Href = link.Href,
            Text = link.Text,
            Title = link.Title,
            Target = link.Target,
        }).ToList(),
        LinkItem link => new LinkItemValue
        {
            Href = link.Href,
            Text = link.Text,
            Title = link.Title,
            Target = link.Target,
        },
        XhtmlString html => html.IsEmpty ? null : html.ToInternalString(),
        IContentData block => Snapshot(block),
        Url url => url.IsEmpty() ? null : url.OriginalString,
        DateTime or bool or int or long or double or decimal or float => value,
        IEnumerable items => items.Cast<object?>().Select(Format).ToList(),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        // Custom values (PropertyList<T> items) are compared by their JSON; ToString() would only give the type name.
        _ => value,
    };

    /// <summary>
    /// A ContentArea item as the writer takes it: a shared block by its ref (or GUID), an inline block (CMS 12.20+) by its
    /// type, name and values, so a diff shows a change of an inline block's values, and its <c>after</c> can be sent back.
    /// </summary>
    private static AreaItemValue AreaItem(ContentAreaItem item)
    {
        var inline = InlineBlocks.Of(item);
        var hasLink = inline is null && !ContentReference.IsNullOrEmpty(item.ContentLink);
        return new AreaItemValue
        {
            Ref = hasLink ? item.ContentLink.ToString() : null,
            Guid = !hasLink && inline is null && item.ContentGuid != Guid.Empty ? item.ContentGuid : null,
            Inline = inline is null ? null : true,
            Type = inline is null ? null : InlineTypeName(inline),
            Name = inline is null ? null : InlineBlocks.Name(item),
            Properties = inline is null ? null : Snapshot(inline).Where(p => p.Value is not null).ToDictionary(p => p.Key, p => p.Value!.Value, StringComparer.OrdinalIgnoreCase),
            DisplayOption = DisplayOption(item),
            // So a change of personalization shows in the diff.
            Group = string.IsNullOrWhiteSpace(item.ContentGroup) ? null : item.ContentGroup,
            VisitorGroups = item.AllowedRoles is { } roles && roles.Any() ? roles.ToList() : null,
        };
    }

    /// <summary>An inline block's content type name.</summary>
    internal static string InlineTypeName(BlockData block)
    {
        ContentType? type = null;
        try
        {
            if (ServiceLocator.Current.TryGetExistingInstance(out IContentTypeRepository? types) && types is not null)
            {
                type = InlineBlocks.TypeId(block) is var id and > 0 ? types.Load(id) : types.Load(block.GetOriginalType());
            }
        }
        catch (InvalidOperationException)
        {
            // No service locator (a unit test): the model's class name, which is the type's unless it says otherwise.
        }
        return type?.Name ?? block.GetOriginalType().Name;
    }

    public static string? DisplayOption(ContentAreaItem item) =>
        item.RenderSettings is { } settings && settings.TryGetValue(DisplayOptionKey, out var option) ? option?.ToString() : null;

    private static JsonElement? ToJson(object? value)
    {
        if (value is null)
        {
            return null;
        }
        try
        {
            return JsonSerializer.SerializeToElement(value, value.GetType(), AgentJson.Options);
        }
        catch (Exception ex) when (ex is NotSupportedException or JsonException or InvalidOperationException)
        {
            return JsonSerializer.SerializeToElement(value.ToString(), AgentJson.Options);
        }
    }
}
