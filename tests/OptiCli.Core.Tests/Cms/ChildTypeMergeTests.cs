using OptiCli.Core.Cms;
using OptiCli.Core.SourceScan;
using OptiCli.Protocol;

namespace OptiCli.Core.Tests.Cms;

/// <summary>
/// The child-type merge as the CMS does it (decompiled EPiServer 12.22.10 and 13.5.1), on a small Alloy-like model:
/// StandardPage and the classes derived from it (NewsPage), a ContainerPage, a SearchPage behind an interface, a folder,
/// and a page made in admin mode.
/// </summary>
public class ChildTypeMergeTests
{
    private const int Undefined = 0;
    private const int None = 1;
    private const int All = 2;
    private const int Specific = 3;

    private static ChildTypesDeclaration Declared(string availability, string[]? include = null, string[]? exclude = null, string[]? includeOn = null, string[]? excludeOn = null) =>
        new(availability, include ?? [], exclude ?? [], includeOn ?? [], excludeOn ?? [], "Models/X.cs", 1);

    private static List<ChildMergeType> Model(params (string Name, ChildTypesDeclaration? Declared)[] declared)
    {
        var rules = declared.ToDictionary(d => d.Name, d => d.Declared);
        ChildMergeType Type(int id, string name, bool hasClass, params string[] bases) =>
            new(id, name, hasClass, hasClass ? [name, .. bases, "PageData", "IContentData"] : [], rules.GetValueOrDefault(name));
        return
        [
            Type(1, "StartPage", true),
            Type(2, "StandardPage", true),
            Type(3, "NewsPage", true, "StandardPage"),
            Type(4, "ContainerPage", true),
            Type(5, "SearchPage", true, "ISearchPage"),
            new ChildMergeType(6, "SysContentFolder", true, ["ContentFolder", "IContentData"], null),
            Type(7, "AdminMadePage", false),
        ];
    }

    private static readonly IReadOnlySet<string> Pages = new HashSet<string> { "StartPage", "StandardPage", "NewsPage", "ContainerPage", "SearchPage", "AdminMadePage" };

    private static ChildTypeRules Effective(IReadOnlyDictionary<string, MergedChildSetting> merged, string name) =>
        ChildTypeMerge.Effective(merged[name].Setting, Pages);

    private static void Rules(ChildTypeRules rules, string availability, params string[] allowed)
    {
        Assert.Equal(availability, rules.Availability);
        Assert.Equal(allowed, rules.Allowed);
    }

    [Fact]
    public void Without_rules_every_type_is_allowed()
    {
        var merged = ChildTypeMerge.Merge(Model(), [], cms13: false);

        Rules(Effective(merged, "StandardPage"), "all");
        Assert.Equal(new MergedChildSetting(merged["StandardPage"].Setting, false, false), merged["StandardPage"]);
        // No class, no model setting.
        Assert.Null(merged["AdminMadePage"].RulesInCode);
    }

    [Fact]
    public void Include_names_base_classes_and_interfaces_for_every_type_derived_from_them()
    {
        var merged = ChildTypeMerge.Merge(Model(("StartPage", Declared("Specific", include: ["StandardPage", "ISearchPage", "ContentFolder"]))), [], cms13: false);

        Rules(Effective(merged, "StartPage"), "specific", "NewsPage", "SearchPage", "StandardPage");
        // The folder is allowed too, though not a page type.
        Assert.Contains("SysContentFolder", merged["StartPage"].Setting.Allowed);
        Assert.True(merged["StartPage"].RulesInCode);
    }

    [Fact]
    public void Include_on_adds_a_type_to_another_types_list_and_exclude_on_takes_it_away()
    {
        var merged = ChildTypeMerge.Merge(Model(
            ("ContainerPage", Declared("Undefined", includeOn: ["StartPage"])),
            ("StartPage", Declared("Specific", include: ["StandardPage"], excludeOn: ["StandardPage", "ContainerPage"]))), [], cms13: false);

        Rules(Effective(merged, "StartPage"), "specific", "ContainerPage", "NewsPage", "StandardPage");
        // Exclude only (from StartPage's ExcludeOn): every type but StartPage.
        Rules(Effective(merged, "ContainerPage"), "specific", "AdminMadePage", "ContainerPage", "NewsPage", "SearchPage", "StandardPage");
        Rules(Effective(merged, "NewsPage"), "specific", "AdminMadePage", "ContainerPage", "NewsPage", "SearchPage", "StandardPage");
        Assert.True(merged["NewsPage"].RulesInCode);
    }

    [Fact]
    public void Include_on_with_an_exclude_leaves_only_the_included_types()
    {
        // StandardPage has no attribute: ContainerPage's IncludeOn and StartPage's ExcludeOn make it "ContainerPage only".
        var merged = ChildTypeMerge.Merge(Model(
            ("ContainerPage", Declared("Undefined", includeOn: ["StandardPage"])),
            ("StartPage", Declared("Specific", include: ["StandardPage"], excludeOn: ["StandardPage"]))), [], cms13: false);

        Rules(Effective(merged, "StandardPage"), "specific", "ContainerPage");
        // IncludeOn alone isn't a list: all.
        var onlyIncludeOn = ChildTypeMerge.Merge(Model(("ContainerPage", Declared("Undefined", includeOn: ["StandardPage"]))), [], cms13: false);
        Rules(Effective(onlyIncludeOn, "StandardPage"), "all");
    }

    [Theory]
    [InlineData("None", "none")]
    [InlineData("All", "all")]
    [InlineData("Specific", "all")]
    public void Availability_without_types_is_what_it_says_and_specific_without_types_is_all(string availability, string expected)
    {
        var merged = ChildTypeMerge.Merge(Model(("ContainerPage", Declared(availability))), [], cms13: false);

        Assert.Equal(expected, Effective(merged, "ContainerPage").Availability);
    }

    [Fact]
    public void An_include_that_names_no_content_type_adds_nothing()
    {
        // An abstract base class or interface no content type derives from: the CMS's list stays empty, which is all.
        var merged = ChildTypeMerge.Merge(Model(("ContainerPage", Declared("Specific", include: ["IArchived"]))), [], cms13: false);

        Rules(Effective(merged, "ContainerPage"), "all");
    }

    [Theory]
    [InlineData(None, "none")]
    [InlineData(All, "all")]
    public void A_stored_none_or_all_is_final(int stored, string expected)
    {
        var merged = ChildTypeMerge.Merge(Model(("ContainerPage", Declared("Specific", include: ["StandardPage"]))), [new StoredChildRow(4, 4, stored, null)], cms13: false);

        Assert.Equal(expected, Effective(merged, "ContainerPage").Availability);
        Assert.True(merged["ContainerPage"].Stored);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_stored_specific_list_gets_the_codes_types_but_those_admin_mode_took_away(bool cms13)
    {
        // Code: StandardPage (and so NewsPage) and SearchPage. Admin mode: took NewsPage away, added ContainerPage.
        var merged = ChildTypeMerge.Merge(Model(("ContainerPage", Declared("Specific", include: ["StandardPage", "ISearchPage"]))),
        [
            new StoredChildRow(4, 4, Specific, null),
            new StoredChildRow(4, 3, Undefined, false),
            new StoredChildRow(4, 1, Undefined, true),
        ], cms13);

        Rules(Effective(merged, "ContainerPage"), "specific", "SearchPage", "StandardPage", "StartPage");
    }

    [Fact]
    public void Cms_12_keeps_a_stored_setting_of_a_type_without_a_class_and_cms_13_ignores_it()
    {
        IReadOnlyList<StoredChildRow> rows = [new StoredChildRow(7, 7, Specific, null), new StoredChildRow(7, 2, Undefined, true)];

        var cms12 = ChildTypeMerge.Merge(Model(), rows, cms13: false);
        var cms13 = ChildTypeMerge.Merge(Model(), rows, cms13: true);

        Rules(Effective(cms12, "AdminMadePage"), "specific", "StandardPage");
        Rules(Effective(cms13, "AdminMadePage"), "all");
        Assert.True(cms13["AdminMadePage"].Stored);
        Assert.Null(cms13["AdminMadePage"].RulesInCode);
    }

    [Fact]
    public void Shown_rules_say_where_they_are_set()
    {
        var model = Model(("ContainerPage", Declared("None")));
        var merged = ChildTypeMerge.Merge(model, [new StoredChildRow(7, 7, Specific, null), new StoredChildRow(7, 2, Undefined, true), new StoredChildRow(2, 2, All, null)], cms13: true);
        TypeAccessFacts Facts(string name) => new(name, Guid.Empty, null, null, model.Single(t => t.Name == name).HasClass, true)
        {
            Children = merged[name].Setting,
            ChildRulesInCode = merged[name].RulesInCode,
        };

        Assert.Equal(new ChildTypesView("none", [], TypeAccessOrigins.Code), TypeAccessRules.Children(Facts("ContainerPage"), false, true, Pages));
        Assert.Equal(TypeAccessOrigins.Stored, TypeAccessRules.Children(Facts("StandardPage"), true, true, Pages)!.From);
        // CMS 13 ignores the stored setting of a type without a class.
        Assert.Equal(new ChildTypesView("all", [], TypeAccessOrigins.Default), TypeAccessRules.Children(Facts("AdminMadePage"), true, true, Pages));
        Assert.Equal(TypeAccessOrigins.Default, TypeAccessRules.Children(Facts("StartPage"), false, true, Pages)!.From);
    }
}
