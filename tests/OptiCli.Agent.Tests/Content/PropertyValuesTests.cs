using System.Text.Json;
using OptiCli.Cms.Content;

namespace OptiCli.Agent.Tests.Content;

public class PropertyValuesTests
{
    [Fact]
    public void A_contentarea_before_says_explicitly_that_items_had_no_personalization()
    {
        var before = JsonSerializer.SerializeToElement(JsonDocument.Parse("""[{"ref":"12"},{"ref":"13","group":"g","visitorGroups":["a"]}]""").RootElement);

        var shown = PropertyValues.ExplicitPersonalization(before)!.Value.GetRawText();

        Assert.Equal("""[{"ref":"12","group":"","visitorGroups":[]},{"ref":"13","group":"g","visitorGroups":["a"]}]""", shown);
    }

    [Theory]
    [InlineData("""[{"href":"/x","text":"X"}]""")]
    [InlineData("""["12","13"]""")]
    [InlineData("""[{"ref":"12","groupName":"default","sortOrder":0}]""")]
    [InlineData("\"text\"")]
    public void Other_values_are_left_as_they_are(string json)
    {
        var value = JsonSerializer.SerializeToElement(JsonDocument.Parse(json).RootElement);

        Assert.Equal(json, PropertyValues.ExplicitPersonalization(value)!.Value.GetRawText());
    }
    /// <summary>Alloy Track's personalized section as stored, its header made for the group <paramref name="names"/>.</summary>
    private static string Personalized(string names, string groups = "94732819-266b-4635-a27b-79194f18e91e", string text = "Get a free license!") =>
        $"""<p>Intro</p><div contenteditable="false" class="epi_pc" data-groups="{groups}"><div class="epi_pc_h">{names}</div><section contenteditable="true" class="epi_pc_content"><h2>{text}</h2></section></div>""";

    private static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);

    [Fact]
    public void Rich_text_whose_visitor_group_was_renamed_is_the_same()
    {
        var stored = Json(Personalized("""<div class="epi_vg_deleted">Deleted Audience</div>"""));
        var written = Json(Personalized("""<div class="epi_vg">Alloy Track for free</div>"""));

        Assert.True(PropertyValues.Same(stored, written));
        Assert.Empty(PropertyValues.Diff(
            new Dictionary<string, JsonElement?> { ["MainBody"] = stored, ["TeaserText"] = Json("Involve") },
            new Dictionary<string, JsonElement?> { ["MainBody"] = written, ["TeaserText"] = Json("Involve") }));
    }

    [Fact]
    public void Names_cut_short_after_40_characters_are_the_same_as_all_of_them()
    {
        var cut = Json(Personalized("""<div class="epi_vg">Visitors from a campaign in the north</div><div class="epi_vg">...</div>"""));
        var all = Json(Personalized("""<div class="epi_vg">North</div><div class="epi_vg">South &amp; west</div>"""));

        Assert.True(PropertyValues.Same(cut, all));
    }

    [Fact]
    public void Group_names_inside_an_inline_block_are_compared_the_same_way()
    {
        var stored = Json(new[] { new { inline = "EditorialBlock", properties = new { MainBody = Personalized("""<div class="epi_vg_deleted">Deleted Audience</div>""") } } });
        var written = Json(new[] { new { inline = "EditorialBlock", properties = new { MainBody = Personalized("""<div class="epi_vg">Alloy Track for free</div>""") } } });

        Assert.True(PropertyValues.Same(stored, written));
    }

    [Theory]
    [InlineData("11111111-2222-3333-4444-555555555555", "Get a free license!")]
    [InlineData("94732819-266b-4635-a27b-79194f18e91e", "Get a paid license!")]
    public void Other_groups_or_other_text_are_a_change(string groups, string text)
    {
        var stored = Json(Personalized("""<div class="epi_vg">Alloy Track for free</div>"""));
        var changed = Json(Personalized("""<div class="epi_vg">Alloy Track for free</div>""", groups, text));

        Assert.False(PropertyValues.Same(stored, changed));
        var change = Assert.Single(PropertyValues.Diff(
            new Dictionary<string, JsonElement?> { ["MainBody"] = stored },
            new Dictionary<string, JsonElement?> { ["MainBody"] = changed }));
        Assert.Equal(changed.GetRawText(), change.After!.Value.GetRawText());
    }

    [Fact]
    public void Values_without_group_names_compare_as_written()
    {
        Assert.True(PropertyValues.Same(null, null));
        Assert.False(PropertyValues.Same(Json("a"), null));
        Assert.False(PropertyValues.Same(Json("<p>a</p>"), Json("<p>b</p>")));
        Assert.False(PropertyValues.Same(Json(Personalized("""<div class="epi_vg">A</div>""")), null));
    }
}
