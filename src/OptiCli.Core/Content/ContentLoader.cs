using System.Text.Json.Nodes;
using OptiCli.Core.Cms;
using OptiCli.Core.Data;
using OptiCli.Core.Errors;
using OptiCli.Core.Properties;
using OptiCli.Core.Text;

namespace OptiCli.Core.Content;

/// <summary>
/// Reads one content item with decoded properties: picks the branch and version, loads the rows,
/// nests them, and decodes in two passes so every reference is resolved with one batch of queries.
/// </summary>
public sealed class ContentLoader(CmsDatabase db, IdentityResolver identities)
{
    private CmsModel Model => identities.Model;

    /// <param name="language">Requested branch; null for the item's master language.</param>
    /// <exception cref="NotFoundException">The item or version does not exist.</exception>
    /// <exception cref="UsageException">Unknown <c>--fields</c> names.</exception>
    public async Task<ContentDocument> GetAsync(
        int contentId, VersionSelector version, LanguageBranch? language, DecodeOptions options, CancellationToken cancellationToken)
    {
        await identities.LoadAsync([contentId], [], cancellationToken);
        var header = identities.Header(contentId) ?? throw new NotFoundException($"No content with id {contentId}.");
        var notes = new List<string>();

        VersionInfo? shownVersion = null;
        int branch;
        string? languageRule = null;
        if (version.Kind == VersionKind.Specific)
        {
            shownVersion = await VersionReader.ByIdAsync(db, Model, version.Id!.Value, cancellationToken);
            if (shownVersion is null || shownVersion.ContentId != contentId)
            {
                throw new NotFoundException(
                    $"Content {contentId} has no version {version.Id}.",
                    $"Run `opticli versions {contentId}` to list its versions.");
            }
            branch = shownVersion.LanguageId;
            if (language is not null && language.Id != branch)
            {
                notes.Add($"Version {version.Id} is in '{Model.Language(branch)?.Code}'; --lang {language.Code} was ignored.");
            }
        }
        else
        {
            (branch, languageRule) = ChooseBranch(header, language, notes);
            if (version.Variation is { } key)
            {
                shownVersion = await VersionReader.VariationAsync(db, Model, contentId, branch, key, version.Kind == VersionKind.Latest, cancellationToken)
                    ?? throw await NoVariationAsync(contentId, branch, key, version.Kind == VersionKind.Latest, cancellationToken);
            }
            else if (version.Kind == VersionKind.Latest)
            {
                shownVersion = await VersionReader.LatestAsync(db, Model, contentId, branch, cancellationToken);
            }
        }

        var branchLanguage = Model.Language(branch);
        var row = header.Languages.GetValueOrDefault(branch);
        var rows = await RowsAsync(header, branch, shownVersion, cancellationToken);
        if (shownVersion?.Variation is { } variation)
        {
            notes.Add(row is { Status: VersionStatus.Published, VersionId: { } published }
                ? $"Version {shownVersion.Id} belongs to the content variation '{variation}': it stores only the properties it changes; the others are those of the published version {ContentIdentity.RefFor(contentId, published)}, as the CMS loads it."
                : $"Version {shownVersion.Id} belongs to the content variation '{variation}': it stores only the properties it changes; the others are the branch's primary values, as it isn't published.");
        }
        var fields = ValidateFields(header, options.Fields);
        var (properties, tree) = await DecodeAsync(header, branch, rows, options with { Fields = fields }, branchLanguage, cancellationToken);
        var kind = Model.Kind(header.TypeId);
        var composition = Composition(header.TypeId, kind, options, tree, properties);

        notes.AddRange(await BindingNotesAsync(contentId, shownVersion?.Id ?? row?.VersionId, cancellationToken));
        if (shownVersion is null && row is not null && row.Status != VersionStatus.Published)
        {
            notes.Add($"Not published in '{branchLanguage?.Code}'; showing its primary draft (status {VersionStatuses.Name(row.Status)}).");
        }

        var latestDraft = shownVersion is null && row is not null
            ? await ContentHeaderReader.NewerDraftAsync(db, contentId, branch, row.VersionId, cancellationToken)
            : null;
        // Page settings come from the version shown, or the branch's primary version. Sorting isn't culture-specific:
        // a version of another branch may hold a stale copy.
        var isPage = kind.IsPage();
        var facts = shownVersion ?? (isPage && row?.VersionId is { } primary ? await VersionReader.ByIdAsync(db, Model, primary, cancellationToken) : null);
        var sortingVersion = facts?.LanguageId == header.MasterLanguageId ? facts : null;
        var shortcut = isPage ? await ShortcutAsync(facts, branchLanguage, cancellationToken) : null;
        if (shortcut is { Type: "fetchData" })
        {
            notes.Add($"This page fetches data from {shortcut.To?.Ref ?? "another page"}: the site shows that page's values for the properties left empty here. These are the page's own values, which set changes.");
        }
        var category = kind.IsPage() || kind.IsBlock() || kind == Cms.ContentKind.Media
            ? await PropertyRowReader.BuiltInCategoriesAsync(db, contentId, branch, shownVersion?.Id, cancellationToken)
            : [];
        if (category.Count == 0 && shownVersion?.Variation is not null && row is { Status: VersionStatus.Published, VersionId: { } publishedVersion })
        {
            // A variation that doesn't change the category has the published version's.
            category = await PropertyRowReader.BuiltInCategoriesAsync(db, contentId, branch, publishedVersion, cancellationToken);
        }
        var identity = identities.Describe(
            header,
            branchLanguage,
            status: shownVersion?.StatusValue ?? row?.Status,
            name: shownVersion?.Name);
        var stopPublish = shownVersion is not null ? shownVersion.StopPublish : row?.StopPublish;
        // A version scheduled for publishing keeps the time in DelayPublishUntil; the CMS gives it as its StartPublish.
        var scheduled = shownVersion ?? facts
            ?? (row is { Status: VersionStatus.DelayedPublish, VersionId: { } delayed } ? await VersionReader.ByIdAsync(db, Model, delayed, cancellationToken) : null);
        var scheduledAt = scheduled is { StatusValue: VersionStatus.DelayedPublish } ? scheduled.DelayPublishUntil : null;
        if ((shownVersion?.StatusValue ?? row?.Status) == VersionStatus.Published && stopPublish <= DateTime.UtcNow)
        {
            notes.Add($"Offline: its stop-publish date ({stopPublish.Value.ToString("u", System.Globalization.CultureInfo.InvariantCulture)}) has passed, so visitors don't see it. Publishing a version without a past stop date puts it back.");
        }

        return new ContentDocument(
            identity.Ref!,
            header.Guid,
            identity.Type!,
            identity.Name,
            identity.Language,
            identity.Status!.Value,
            identity.Url,
            identity.Url is null ? null : identities.SiteOf(header, branchLanguage),
            kind,
            ContentIdentity.RefFor(contentId, shownVersion?.Id ?? row?.VersionId),
            shownVersion?.Variation,
            Model.Language(header.MasterLanguageId)?.DisplayCode,
            header.Languages.Keys.Select(id => Model.Language(id)?.DisplayCode).OfType<string>().Order().ToList(),
            header.ParentId is { } parent ? ContentIdentity.RefFor(parent) : null,
            shownVersion?.Saved ?? row?.Saved,
            shownVersion?.ChangedBy ?? row?.ChangedBy,
            scheduledAt ?? shownVersion?.StartPublish ?? row?.StartPublish,
            // Not ?? as for StartPublish: a draft without a stop date isn't stopped by the published version's.
            stopPublish,
            isPage ? Queries.ChildOrder.Name(sortingVersion?.ChildOrderRule ?? header.ChildOrderRule) : null,
            isPage ? sortingVersion?.PeerOrder ?? header.PeerOrder : null,
            isPage ? facts?.UrlSegment ?? row?.UrlSegment : null,
            isPage ? facts?.VisibleInMenu : null,
            isPage ? ShortcutInfo.SimpleAddressPath(facts?.ExternalUrl ?? row?.ExternalUrl) : null,
            shortcut,
            category.Count == 0 ? null : category.Select(Model.CategoryName).ToList(),
            latestDraft is { } draft ? ContentIdentity.RefFor(contentId, draft) : null,
            header.Deleted ? true : null,
            language is not null && language.Id != branch && version.Kind != VersionKind.Specific ? language.Code : null,
            languageRule,
            await Queries.ApprovalReader.ResolveAsync(db, Model, header, cancellationToken),
            await Queries.ProjectReader.ForContentAsync(db, contentId, cancellationToken) is { Count: > 0 } projects ? projects : null,
            notes.Count == 0 ? null : notes,
            properties)
        {
            Blueprint = header.Blueprint ? true : null,
            Composition = composition,
        };
    }

    /// <summary>
    /// Several versions as <see cref="GetAsync"/> shows each one (<see cref="VersionKind.Specific"/>), read together in
    /// batches: headers, versions, values, categories and the content they refer to each take a few queries per batch rather
    /// than per version, which is what makes an export or a sync of a whole site practical. Left out, since nothing that reads
    /// this many needs them: notes, the approval sequence and projects. A content variation's version is read on its own,
    /// as <see cref="GetAsync"/> reads it.
    /// </summary>
    /// <returns>Each version's document, by version id; versions that don't belong to the content given are left out.</returns>
    public async Task<IReadOnlyDictionary<int, ContentDocument>> GetVersionsAsync(
        IReadOnlyCollection<(int ContentId, int VersionId)> wanted, DecodeOptions options, CancellationToken cancellationToken)
    {
        await identities.LoadAsync(wanted.Select(w => w.ContentId), [], cancellationToken);
        var versions = await VersionReader.ByIdsAsync(db, Model, wanted.Select(w => w.VersionId), cancellationToken);
        var shown = wanted
            .Where(w => versions.TryGetValue(w.VersionId, out var v) && v.ContentId == w.ContentId && identities.Header(w.ContentId) is not null)
            .Select(w => (Header: identities.Header(w.ContentId)!, Version: versions[w.VersionId]))
            .ToList();
        var documents = new Dictionary<int, ContentDocument>();
        foreach (var (header, version) in shown.Where(s => s.Version.Variation is not null))
        {
            documents[version.Id] = await GetAsync(header.Id, new VersionSelector(VersionKind.Specific, version.Id), null, options, cancellationToken);
        }
        shown = shown.Where(s => s.Version.Variation is null).ToList();

        // A branch other than the master branch shares the master branch's values that aren't culture-specific.
        var (versionRows, categories) = await PropertyRowReader.VersionsAsync(db, shown.Select(s => (s.Header.Id, s.Version.Id, s.Version.LanguageId)).ToList(), cancellationToken);
        var shared = (await PropertyRowReader.PrimaryAsync(db,
                shown.Where(s => s.Version.LanguageId != s.Header.MasterLanguageId).Select(s => s.Header.Id),
                shown.Where(s => s.Version.LanguageId != s.Header.MasterLanguageId).Select(s => s.Header.MasterLanguageId), cancellationToken))
            .ToLookup(r => (r.ContentId, r.LanguageId));
        var trees = shown.Select(s =>
        {
            var rows = versionRows[s.Version.Id].AsEnumerable();
            if (s.Version.LanguageId != s.Header.MasterLanguageId)
            {
                rows = rows.Concat(shared[(s.Header.Id, s.Header.MasterLanguageId)]);
            }
            return (s.Header, s.Version, Tree: PropertyTree.Build(Effective(rows, s.Version.LanguageId, s.Header.MasterLanguageId)));
        }).ToList();

        // Everything the values refer to, and every page's shortcut target, in one load.
        var collector = new ReferenceCollector();
        foreach (var (header, _, tree) in trees)
        {
            Decoder(collector, options, header).Decode(header.TypeId, tree);
        }
        var shortcuts = shown.Where(s => Model.Kind(s.Header.TypeId).IsPage()).Select(s => s.Version)
            .SelectMany(v => new[] { v.ShortcutGuid, LinkTarget.From(automaticLink: false, fetchData: false, contentLinkGuid: null, v.LinkUrl)?.Guid })
            .OfType<Guid>();
        await identities.LoadAsync(collector.Ids, collector.Guids.Concat(shortcuts), cancellationToken);

        foreach (var (header, version, tree) in trees)
        {
            var branchLanguage = Model.Language(version.LanguageId);
            var properties = Decoder(new ResolvedReferences(identities, branchLanguage), options, header).Decode(header.TypeId, tree);
            var kind = Model.Kind(header.TypeId);
            var composition = Composition(header.TypeId, kind, options, tree, properties);
            var row = header.Languages.GetValueOrDefault(version.LanguageId);
            var isPage = kind.IsPage();
            // As GetAsync: sorting isn't culture-specific, so only the master branch's version has it.
            var sortingVersion = version.LanguageId == header.MasterLanguageId ? version : null;
            var category = kind.IsPage() || kind.IsBlock() || kind == Cms.ContentKind.Media ? categories[version.Id].ToList() : [];
            var identity = identities.Describe(header, branchLanguage, status: version.StatusValue, name: version.Name);
            documents[version.Id] = new ContentDocument(
                identity.Ref!,
                header.Guid,
                identity.Type!,
                identity.Name,
                identity.Language,
                identity.Status!.Value,
                identity.Url,
                identity.Url is null ? null : identities.SiteOf(header, branchLanguage),
                kind,
                ContentIdentity.RefFor(header.Id, version.Id),
                null,
                Model.Language(header.MasterLanguageId)?.DisplayCode,
                header.Languages.Keys.Select(id => Model.Language(id)?.DisplayCode).OfType<string>().Order().ToList(),
                header.ParentId is { } parent ? ContentIdentity.RefFor(parent) : null,
                version.Saved,
                version.ChangedBy,
                (version.StatusValue == VersionStatus.DelayedPublish ? version.DelayPublishUntil : null) ?? version.StartPublish,
                version.StopPublish,
                isPage ? Queries.ChildOrder.Name(sortingVersion?.ChildOrderRule ?? header.ChildOrderRule) : null,
                isPage ? sortingVersion?.PeerOrder ?? header.PeerOrder : null,
                isPage ? version.UrlSegment ?? row?.UrlSegment : null,
                isPage ? version.VisibleInMenu : null,
                isPage ? ShortcutInfo.SimpleAddressPath(version.ExternalUrl ?? row?.ExternalUrl) : null,
                isPage ? await ShortcutAsync(version, branchLanguage, cancellationToken) : null,
                category.Count == 0 ? null : category.Select(Model.CategoryName).ToList(),
                LatestDraft: null,
                header.Deleted ? true : null,
                RequestedLanguage: null,
                LanguageRule: null,
                Approval: null,
                Projects: null,
                Notes: null,
                properties)
            {
                Blueprint = header.Blueprint ? true : null,
                Composition = composition,
            };
        }
        return documents;
    }

    /// <summary>
    /// CMS 13: the composition of a Visual Builder experience or section, which replaces the properties it is stored in
    /// (<c>Layout</c>, <c>UnstructuredData</c>). Those are shown as stored only when <c>--fields</c> names them; the
    /// composition when <c>--fields</c> is not given or names <c>composition</c>. Null for other content.
    /// </summary>
    internal JsonObject? Composition(int typeId, Cms.ContentKind kind, DecodeOptions options, IReadOnlyDictionary<int, PropertyNode> tree, JsonObject properties)
    {
        if (!options.Composition || Compositions.LayoutProperty(Model, typeId) is null)
        {
            return null;
        }
        var storage = Compositions.StorageProperties(Model, typeId);
        var named = options.Fields is { } requested ? new HashSet<string>(storage.Where(requested.Contains), StringComparer.OrdinalIgnoreCase) : [];
        if (options.Fields is null || options.Fields.Contains(Compositions.Field))
        {
            return Compositions.Extract(Model, typeId, kind, tree, properties, named);
        }
        foreach (var name in storage.Where(n => !named.Contains(n)))
        {
            properties.Remove(name);
        }
        return null;
    }

    /// <summary>
    /// CMS 13: the version's content bindings (<c>tblContentBinding</c>): the CMS fills the bound properties from other
    /// (often external) content when it loads it, so what is stored here isn't what it shows. Said in a note rather than
    /// guessed at; none on CMS 12.
    /// </summary>
    private async Task<IReadOnlyList<string>> BindingNotesAsync(int contentId, int? versionId, CancellationToken cancellationToken)
    {
        if (!Model.Schema.Compositions || versionId is null)
        {
            return [];
        }
        var bindings = await db.QueryAsync("""
            IF OBJECT_ID(N'dbo.tblContentBinding', N'U') IS NULL
                SELECT CAST(NULL AS nvarchar(450)) AS ScopeName, CAST(NULL AS nvarchar(450)) AS BindingKey, CAST(NULL AS uniqueidentifier) AS ReferencedContentId,
                       CAST(NULL AS nvarchar(450)) AS ExternalIdentifier WHERE 1 = 0
            ELSE
                EXEC sp_executesql N'SELECT b.ScopeName, d.[Key] AS BindingKey, b.ReferencedContentId, b.ExternalIdentifier
                    FROM dbo.tblContentBinding b LEFT JOIN dbo.tblContentBindingDefinition d ON d.pkID = b.fkBindingId
                    WHERE b.fkContentId = @id AND b.fkWorkId = @version', N'@id int, @version int', @id, @version
            """, r => (Scope: r.GetStringOrNull("ScopeName"), Key: r.GetStringOrNull("BindingKey"), Referenced: r.GetGuidOrNull("ReferencedContentId"), External: r.GetStringOrNull("ExternalIdentifier")),
            cancellationToken, new Microsoft.Data.SqlClient.SqlParameter("@id", contentId), new Microsoft.Data.SqlClient.SqlParameter("@version", versionId.Value));
        if (bindings.Count == 0)
        {
            return [];
        }
        await identities.LoadAsync([], bindings.Select(b => b.Referenced).OfType<Guid>(), cancellationToken);
        return bindings.Select(b =>
        {
            var source = b.Referenced is { } guid && identities.ByGuid(guid, null) is { Missing: not true, Ref: { } reference }
                ? $"content {reference}"
                : $"external content {b.External ?? b.Referenced?.ToString() ?? "(unknown)"}";
            return $"Content binding{(b.Key is { } key ? $" '{key}'" : "")}: {(string.IsNullOrEmpty(b.Scope) ? "this content" : $"the block at {b.Scope}")} is bound to {source}. The CMS fills its bound properties from there when it loads it; the values shown here are the ones stored on it.";
        }).ToList();
    }

    /// <summary>Why <c>--variation</c> found no version: no such variation, or none of it in the branch (published).</summary>
    private async Task<NotFoundException> NoVariationAsync(int contentId, int branch, string key, bool latest, CancellationToken cancellationToken)
    {
        var keys = await VersionReader.VariationKeysAsync(db, Model, contentId, cancellationToken);
        if (!keys.Contains(key, StringComparer.OrdinalIgnoreCase))
        {
            return new NotFoundException(
                $"Content {contentId} has no content variation '{key}'.",
                keys.Count == 0 ? "It has no variations; `opticli versions <ref>` lists its versions." : $"Its variations: {string.Join(", ", keys)}.");
        }
        var code = Model.Language(branch)?.Code;
        return latest
            ? new NotFoundException($"The variation '{key}' of content {contentId} has no version in '{code}'.", $"`opticli versions {contentId}` lists the versions and their languages; --lang picks another.")
            : new NotFoundException($"The variation '{key}' of content {contentId} has no published version in '{code}'.", "--version latest shows its newest version; `opticli versions <ref>` lists them.");
    }

    /// <summary>Decoded primary properties of several items (for <c>--expand</c>), keyed by GUID; references stay identity-only.</summary>
    public async Task<IReadOnlyDictionary<Guid, JsonObject>> ExpandAsync(IReadOnlyCollection<int> contentIds, LanguageBranch? language, CancellationToken cancellationToken) =>
        (await ExpandWithCompositionsAsync(contentIds, language, cancellationToken)).Properties;

    /// <summary>
    /// <see cref="ExpandAsync"/>, and on CMS 13 the compositions of the experiences and sections among them (which then
    /// leave out the properties those are stored in, as <c>get</c> does).
    /// </summary>
    private async Task<(IReadOnlyDictionary<Guid, JsonObject> Properties, IReadOnlyDictionary<Guid, JsonObject> Compositions)> ExpandWithCompositionsAsync(
        IReadOnlyCollection<int> contentIds, LanguageBranch? language, CancellationToken cancellationToken)
    {
        await identities.LoadAsync(contentIds, [], cancellationToken);
        var headers = contentIds.Select(identities.Header).OfType<ContentHeader>().ToList();
        if (headers.Count == 0)
        {
            return (new Dictionary<Guid, JsonObject>(), new Dictionary<Guid, JsonObject>());
        }

        var languageIds = headers.Select(h => h.MasterLanguageId).Append(language?.Id ?? 0).Where(id => id > 0);
        var allRows = (await PropertyRowReader.PrimaryAsync(db, headers.Select(h => h.Id), languageIds, cancellationToken)).ToLookup(r => r.ContentId);

        var trees = headers.Select(h =>
        {
            var branch = language is not null && h.Languages.ContainsKey(language.Id) ? language.Id : h.MasterLanguageId;
            return (Header: h, Branch: branch, Tree: PropertyTree.Build(Effective(allRows[h.Id], branch, h.MasterLanguageId)));
        }).ToList();

        var plain = new DecodeOptions();
        var collector = new ReferenceCollector();
        foreach (var (header, _, tree) in trees)
        {
            Decoder(collector, plain, header).Decode(header.TypeId, tree);
        }
        await identities.LoadAsync(collector.Ids, collector.Guids, cancellationToken);

        var lookup = new ResolvedReferences(identities, language);
        var properties = new Dictionary<Guid, JsonObject>();
        var compositions = new Dictionary<Guid, JsonObject>();
        foreach (var (header, _, tree) in trees)
        {
            var decoded = Decoder(lookup, plain, header).Decode(header.TypeId, tree);
            if (Compositions.IsLayouted(Model, header.TypeId) && Compositions.Extract(Model, header.TypeId, Model.Kind(header.TypeId), tree, decoded) is { } composition)
            {
                compositions[header.Guid] = composition;
            }
            properties[header.Guid] = decoded;
        }
        return (properties, compositions);
    }

    /// <summary>The page's shortcut, with the page it points at described; null for a normal page.</summary>
    private async Task<ShortcutInfo?> ShortcutAsync(VersionInfo? version, LanguageBranch? language, CancellationToken cancellationToken)
    {
        if (ShortcutInfo.TypeName(version?.LinkType) is not { } type)
        {
            return null;
        }
        var external = type == "external";
        var permanent = external ? LinkTarget.From(automaticLink: false, fetchData: false, contentLinkGuid: null, version!.LinkUrl) : null;
        var target = external ? permanent?.Guid : version!.ShortcutGuid is { } guid && guid != Guid.Empty ? guid : null;
        ContentIdentity? to = null;
        if (target is { } targetGuid)
        {
            await identities.LoadAsync([], [targetGuid], cancellationToken);
            to = identities.ByGuid(targetGuid, language);
        }
        return new ShortcutInfo(
            type,
            to,
            external ? version!.LinkUrl : null,
            permanent?.Anchor,
            ShortcutInfo.FrameTarget(version!.FrameName));
    }

    /// <returns>The branch, and the language settings' rule when they chose it (<see cref="LanguageChoice.Rule"/>).</returns>
    private (int Branch, string? Rule) ChooseBranch(ContentHeader header, LanguageBranch? language, List<string> notes)
    {
        if (language is not null && Model.LanguageSettings.Choose(header.Id, header.AncestorIds, header.Languages.Keys.ToList(), language.Id, Model.LanguageByCode) is { } choice)
        {
            var source = choice.DefinedOn == header.Id ? "its language settings" : $"the language settings of {choice.DefinedOn}";
            if (choice.Branch is { } chosen)
            {
                var shown = Model.Language(chosen)?.Code;
                notes.Add(choice.Rule == "replacement"
                    ? $"'{language.Code}' is replaced by '{shown}' here ({source}), so visitors in '{language.Code}' see the '{shown}' branch."
                    : $"No '{language.Code}' branch; showing '{shown}', its fallback language ({source}), as the site does.");
                return (chosen, choice.Rule);
            }
            var master = Master(header);
            notes.Add($"No '{language.Code}' branch, and {source} give no fallback that has one, so the site doesn't show it in '{language.Code}'; showing '{Model.Language(master)?.Code ?? "invariant"}' here.");
            return (master, choice.Rule);
        }
        if (language is not null && header.Languages.ContainsKey(language.Id))
        {
            return (language.Id, null);
        }
        var fallback = Master(header);
        if (language is not null)
        {
            notes.Add($"No '{language.Code}' branch; showing '{Model.Language(fallback)?.Code ?? "invariant"}'.");
        }
        return (fallback, null);
    }

    private static int Master(ContentHeader header) => header.Languages.ContainsKey(header.MasterLanguageId)
        ? header.MasterLanguageId
        : header.Languages.Keys.DefaultIfEmpty(header.MasterLanguageId).Min();

    /// <summary>
    /// Primary values from <c>tblContentProperty</c>; for a specific version its own rows, plus shared
    /// values from the master branch when the version is in another language (the CMS stores them once).
    /// </summary>
    private async Task<IEnumerable<PropertyRow>> RowsAsync(ContentHeader header, int branch, VersionInfo? version, CancellationToken cancellationToken)
    {
        IEnumerable<PropertyRow> rows;
        if (version is null)
        {
            rows = await PropertyRowReader.PrimaryAsync(db, [header.Id], [branch, header.MasterLanguageId], cancellationToken);
        }
        else
        {
            rows = await PropertyRowReader.VersionAsync(db, header.Id, version.Id, branch, cancellationToken);
            if (version.Variation is not null)
            {
                // CMS 13: what the variation doesn't change comes from the published version (the primary values otherwise).
                var own = header.Languages.GetValueOrDefault(branch);
                var basis = own is { Status: VersionStatus.Published, VersionId: { } published }
                    ? await PropertyRowReader.VersionAsync(db, header.Id, published, branch, cancellationToken)
                    : (await PropertyRowReader.PrimaryAsync(db, [header.Id], [branch], cancellationToken)).Where(r => r.LanguageId == branch).ToList();
                rows = PropertyRows.Variation(rows.ToList(), basis);
            }
            if (branch != header.MasterLanguageId)
            {
                rows = rows.Concat(await PropertyRowReader.PrimaryAsync(db, [header.Id], [header.MasterLanguageId], cancellationToken));
            }
        }
        return Effective(rows, branch, header.MasterLanguageId);
    }

    private async Task<(JsonObject Properties, Dictionary<int, PropertyNode> Tree)> DecodeAsync(
        ContentHeader header, int branch, IEnumerable<PropertyRow> rows, DecodeOptions options, LanguageBranch? language, CancellationToken cancellationToken)
    {
        var tree = PropertyTree.Build(rows);

        var collector = new ReferenceCollector();
        Decoder(collector, options, header).Decode(header.TypeId, tree);
        await identities.LoadAsync(collector.Ids, collector.Guids, cancellationToken);

        IReadOnlyDictionary<Guid, JsonObject>? expanded = null;
        IReadOnlyDictionary<Guid, JsonObject>? compositions = null;
        if (options.Expand)
        {
            var targets = collector.Ids
                .Concat(collector.Guids.Select(identities.Header).OfType<ContentHeader>().Select(h => h.Id))
                .Where(id => id != header.Id && identities.Header(id) is not null)
                .Distinct()
                .ToList();
            (expanded, compositions) = await ExpandWithCompositionsAsync(targets, language, cancellationToken);
        }

        return (Decoder(new ResolvedReferences(identities, language, expanded, compositions), options, header).Decode(header.TypeId, tree), tree);
    }

    private PropertyDecoder Decoder(IReferenceLookup lookup, DecodeOptions options, ContentHeader header) =>
        new(Model, lookup, options, header.MasterLanguageId, id => Model.Language(id)?.DisplayCode);

    private IEnumerable<PropertyRow> Effective(IEnumerable<PropertyRow> rows, int branch, int master) =>
        PropertyRows.Effective(rows, branch, master, id => Model.Properties.GetValueOrDefault(id)?.CultureSpecific ?? false);

    private IReadOnlySet<string>? ValidateFields(ContentHeader header, IReadOnlySet<string>? fields)
    {
        if (fields is null)
        {
            return null;
        }
        var names = Model.PropertiesOf(header.TypeId).Select(p => p.Name).ToList();
        // CMS 13: "composition" stands for the properties a Visual Builder composition is stored in.
        var storage = Compositions.StorageProperties(Model, header.TypeId);
        if (storage.Count > 0 && (fields.Contains(Compositions.Field) || storage.Any(fields.Contains)))
        {
            // The composition is built from both; a stored one named alone is shown as it is (Composition).
            fields = new HashSet<string>(fields.Concat(storage), StringComparer.OrdinalIgnoreCase);
        }
        foreach (var field in fields)
        {
            if (!names.Contains(field, StringComparer.OrdinalIgnoreCase) && !IdentityFields.Contains(field) && !(storage.Count > 0 && field.Equals(Compositions.Field, StringComparison.OrdinalIgnoreCase)))
            {
                throw new UsageException(
                    $"{Model.TypeName(header.TypeId)} has no property '{field}'.",
                    Suggestions.DidYouMean(field, names) ?? $"Run `opticli type {Model.TypeName(header.TypeId)}` to list its properties.");
            }
        }
        // Identity fields are always in the output, so naming them only asks for no other properties.
        return new HashSet<string>(fields.Where(f => names.Contains(f, StringComparer.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Top-level fields of every <c>get</c> result; <c>--fields</c> accepts them without selecting a property.</summary>
    private static readonly HashSet<string> IdentityFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "ref", "guid", "type", "name", "language", "status", "url", "kind", "version", "masterLanguage", "languages",
        "parent", "saved", "changedBy", "startPublish", "stopPublish", "deleted", "variation", "blueprint",
    };
}
