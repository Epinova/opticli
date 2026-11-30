using OptiCli.Core.Cms;
using OptiCli.Core.SourceScan;
using OptiCli.Protocol;

namespace OptiCli.Integration;

/// <summary>
/// <c>types --access</c>, <c>types --role</c> and <c>type</c>'s access and children: the database-and-sources answer
/// (<see cref="TypeAccessRules"/>) must equal the running site's (<see cref="AgentRoutes.TypesAccess"/>) for every type, as
/// the content tests compare the database with the CMS. On the edge-case site, TypeAccessFixture.cs adds what Alloy lacks:
/// <c>[Access(Roles = "WebAdmins")]</c> in code, an admin-mode override of access, availability and child types, a stored
/// <c>Everyone</c> under a code <c>[Access]</c> (CMS 12 keeps it, CMS 13 gives way to the code), and child rules from an
/// interface, IncludeOn and ExcludeOn.
/// </summary>
public sealed class TypeAccessTests
{
    private sealed record Answer(
        IReadOnlyList<ContentTypeInfo> Types,
        TypeAccessStore Store,
        IReadOnlyDictionary<int, TypeClassScan> Classes,
        IReadOnlySet<string> PageTypes,
        bool Cms13)
    {
        public (string Create, string From, string? Source, bool Available) Shown(TypeAccessFacts facts)
        {
            var type = Types.Single(t => t.Name == facts.Name);
            var view = TypeAccessRules.View(facts, Store.For(type.Id), Cms13,
                Classes[type.Id].Access is { } access ? $"{access.File}:{access.Line}" : null);
            return (string.Join(", ", view.Create.Select(e => $"{e.Name} ({e.Kind})")), view.CreateFrom, view.CreateSource, view.AvailableInEditMode);
        }

        public string? Children(TypeAccessFacts facts)
        {
            var type = Types.Single(t => t.Name == facts.Name);
            return TypeAccessRules.Children(facts, Store.HasChildRows(type.Id), Cms13, PageTypes) is { } children
                ? $"{children.Availability} [{string.Join(", ", children.Allowed)}] from {children.From}"
                : null;
        }
    }

    private static async Task<Answer> ReadAsync(SiteUnderTest site, CancellationToken cancellationToken)
    {
        var types = await ContentTypeReader.ListAsync(site.Session.Db, cancellationToken);
        var (classes, _) = TypeAccessRules.ScanClasses(types, CSharpSourceIndex.Build(site.ProjectDirectory), ScheduledJobSources.Assemblies(site.ProjectDirectory), null);
        return new Answer(types, await TypeAccessStore.ReadAsync(site.Session.Db, cancellationToken), classes,
            types.Where(t => t.Kind.IsPage() && !OrphanRemoval.SystemTypes.Contains(t.Name)).Select(t => t.Name).ToHashSet(),
            site.Session.Model.Schema.Major >= 13);
    }

    private static async Task<(IReadOnlyDictionary<string, TypeAccessFacts> Site, IReadOnlyDictionary<string, TypeAccessFacts> Database)> BothAsync(
        SiteUnderTest site, Answer answer, string? role, CancellationToken cancellationToken)
    {
        var fromSite = await site.Agent.SendAsync<TypesAccessResult>(HttpMethod.Get, role is null ? AgentRoutes.TypesAccess : AgentRoutes.TypesAccessFor(role), null, cancellationToken);
        var fromDatabase = TypeAccessRules.FromDatabase(answer.Types, answer.Store, answer.Classes, answer.Cms13, role);
        return (fromSite.Types.ToDictionary(t => t.Name), fromDatabase.Types.ToDictionary(t => t.Name));
    }

    [SiteFact]
    public async Task The_database_and_the_sources_answer_as_the_site_does_for_every_type()
    {
        var cancellationToken = CancellationToken.None;
        await using var site = await SiteUnderTest.ConnectAsync(cancellationToken);
        var answer = await ReadAsync(site, cancellationToken);
        var (fromSite, fromDatabase) = await BothAsync(site, answer, null, cancellationToken);

        Assert.Equal(fromSite.Keys.Order(), fromDatabase.Keys.Order());
        var mismatches = new List<string>();
        foreach (var name in fromSite.Keys.Order(StringComparer.Ordinal))
        {
            var (site12, database) = (fromSite[name], fromDatabase[name]);
            if (answer.Shown(site12) != answer.Shown(database))
            {
                mismatches.Add($"{name}: site {answer.Shown(site12)}, database {answer.Shown(database)}");
            }
            if (answer.Children(site12) != answer.Children(database))
            {
                mismatches.Add($"{name} children: site {answer.Children(site12)}, database {answer.Children(database)}");
            }
        }
        Assert.True(mismatches.Count == 0, string.Join(Environment.NewLine, mismatches));
    }

    [SiteFact]
    public async Task Code_admin_mode_and_the_cms_13_difference_are_read_as_the_cms_merges_them()
    {
        var cancellationToken = CancellationToken.None;
        await using var site = await SiteUnderTest.ConnectAsync(cancellationToken);
        var answer = await ReadAsync(site, cancellationToken);
        if (answer.Types.All(t => t.Name != "EdgeOverriddenPage"))
        {
            // Not the edge-case site (or one set up before TypeAccessFixture.cs).
            return;
        }
        var (fromSite, _) = await BothAsync(site, answer, null, cancellationToken);
        const string source = "EdgeCases/TypeAccessFixture.cs";

        var adminsOnly = answer.Shown(fromSite["EdgeAdminsOnlyPage"]);
        Assert.Equal(("WebAdmins (role)", TypeAccessOrigins.Code, true), (adminsOnly.Create, adminsOnly.From, adminsOnly.Available));
        Assert.Matches($@"{source}:\d+$", adminsOnly.Source);
        Assert.Equal(("CmsEditors (role), edge-fixture-user (user)", TypeAccessOrigins.Stored, (string?)null, false), answer.Shown(fromSite["EdgeOverriddenPage"]));
        // A stored Everyone under a code [Access]: CMS 12 keeps it, CMS 13 gives way to the code.
        var block = answer.Shown(fromSite["EdgeAdminsOnlyBlock"]);
        Assert.Equal(answer.Cms13 ? ("WebAdmins (role)", TypeAccessOrigins.Code) : ("Everyone (role)", TypeAccessOrigins.Stored), (block.Create, block.From));
        Assert.False(answer.Shown(fromSite["EdgeListItemBlock"]).Available);
        Assert.Equal(("Everyone (role)", TypeAccessOrigins.Default), (answer.Shown(fromSite["EdgePage"]).Create, answer.Shown(fromSite["EdgePage"]).From));

        // Code: an interface stands for the types that implement it.
        Assert.Equal("specific [EdgeAdminsOnlyPage, EdgePage] from code", answer.Children(fromSite["EdgeAdminsOnlyPage"]));
        // Admin mode took StandardPage away from the code's list (StandardPage and the classes derived from it) and added LandingPage.
        Assert.Equal("specific [ArticlePage, EdgePage, LandingPage, NewsPage, ProductPage] from stored", answer.Children(fromSite["EdgeOverriddenPage"]));
        // Another class's ExcludeOn: every page type but EdgeAdminsOnlyPage.
        var childRules = answer.Children(fromSite["EdgeChildRulesPage"])!;
        Assert.StartsWith("specific [", childRules);
        Assert.DoesNotContain("EdgeAdminsOnlyPage", childRules);
        Assert.Contains("EdgeChildRulesPage", childRules);
        Assert.EndsWith("from code", childRules);
        // EdgePage's IncludeOn adds it to StandardPage's stored list (the Alloy database's).
        Assert.Contains("EdgePage", fromSite["StandardPage"].Children!.Allowed);
        Assert.Equal("all [] from code", answer.Children(fromSite["EdgePage"]));
    }

    [SiteFact]
    public async Task A_role_matches_by_name_without_the_site_and_through_mapped_roles_with_it()
    {
        var cancellationToken = CancellationToken.None;
        await using var site = await SiteUnderTest.ConnectAsync(cancellationToken);
        var answer = await ReadAsync(site, cancellationToken);
        foreach (var role in new[] { "WebEditors", "WebAdmins" })
        {
            var (fromSite, fromDatabase) = await BothAsync(site, answer, role, cancellationToken);
            foreach (var name in fromSite.Keys)
            {
                var (siteVia, databaseVia) = (fromSite[name].Via!, fromDatabase[name].Via!);
                // Without the site, mapped virtual roles aren't resolved: everything else is the same.
                Assert.Equal(siteVia.Where(v => v is not ("CmsEditors" or "CmsAdmins" or "Administrators")), databaseVia);
            }
            if (fromSite.ContainsKey("EdgeOverriddenPage"))
            {
                Assert.Equal(["CmsEditors"], fromSite["EdgeOverriddenPage"].Via);
                Assert.Empty(fromDatabase["EdgeOverriddenPage"].Via!);
                Assert.Equal(role == "WebAdmins" ? ["WebAdmins"] : [], fromSite["EdgeAdminsOnlyPage"].Via);
                Assert.Equal(["Everyone"], fromSite["EdgePage"].Via);
            }
        }
    }
}
