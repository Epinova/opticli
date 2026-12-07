using OptiCli.Core.Urls;

namespace OptiCli.Core.Tests.Urls;

public class SegmentMatcherTests
{
    private const int En = 1;
    private const int Sv = 2;

    private static readonly ChildSegment[] Children =
    [
        new(10, En, "about"),
        new(10, Sv, "om-oss"),
        new(11, En, "news"),
        new(12, En, "contact"),
        new(13, Sv, "kontakt"),
    ];

    [Theory]
    [InlineData("om-oss", Sv, 10)]
    [InlineData("OM-OSS", Sv, 10)]
    [InlineData("about", En, 10)]
    [InlineData("contact", Sv, 12)]
    [InlineData("kontakt", En, 13)]
    public void Matches_in_the_language_or_falls_back_for_children_without_that_branch(string segment, int language, int expected)
    {
        Assert.Equal(expected, SegmentMatcher.Match(Children, segment, language)?.ContentId);
    }

    [Fact]
    public void A_child_that_has_the_language_does_not_match_by_another_languages_segment()
    {
        Assert.Null(SegmentMatcher.Match(Children, "about", Sv));
        Assert.Null(SegmentMatcher.Match(Children, "missing", En));
    }

    [Fact]
    public void Without_a_language_any_branch_matches()
    {
        Assert.Equal(10, SegmentMatcher.Match(Children, "om-oss", null)?.ContentId);
    }

    [Fact]
    public void A_never_published_branch_is_routed_by_the_master_segment_but_still_matches_its_own()
    {
        ChildSegment[] children = [new(20, En, "privacy"), new(20, Sv, "integritet", Published: false)];

        Assert.Equal(20, SegmentMatcher.Match(children, "privacy", Sv)?.ContentId);
        Assert.Equal(20, SegmentMatcher.Match(children, "integritet", Sv)?.ContentId);
    }

    // As the CMS (DefaultContentLoader.GetBySegment): netContentMatchSegment lists matches by content id, and SortMatches
    // puts those in the requested language first by inserting each at the front, which reverses them.
    [Fact]
    public void Of_siblings_sharing_a_segment_in_the_language_the_highest_id_wins_and_the_others_are_named()
    {
        ChildSegment[] children = [new(30, En, "flat-8"), new(32, En, "flat-8"), new(31, En, "flat-8"), new(33, Sv, "flat-8")];

        var found = SegmentMatcher.MatchAll(children, "flat-8", En);

        Assert.Equal(32, found!.Chosen.ContentId);
        Assert.Equal([30, 31], found.Others);
    }

    [Fact]
    public void Of_siblings_sharing_a_segment_without_a_language_or_by_fallback_the_lowest_id_wins()
    {
        ChildSegment[] assets = [new(41, En, "logo.png"), new(40, En, "logo.png")];
        ChildSegment[] fallback = [new(51, En, "team"), new(50, En, "team")];

        Assert.Equal(40, SegmentMatcher.MatchAll(assets, "logo.png", null)!.Chosen.ContentId);
        Assert.Equal([41], SegmentMatcher.MatchAll(assets, "logo.png", null)!.Others);
        Assert.Equal(50, SegmentMatcher.MatchAll(fallback, "team", Sv)!.Chosen.ContentId);
        Assert.Equal([51], SegmentMatcher.MatchAll(fallback, "team", Sv)!.Others);
    }

    [Fact]
    public void One_child_with_a_segment_has_no_others_even_with_several_branches()
    {
        Assert.Empty(SegmentMatcher.MatchAll(Children, "om-oss", null)!.Others);
        ChildSegment[] children = [new(60, En, "same"), new(60, Sv, "same")];
        Assert.Empty(SegmentMatcher.MatchAll(children, "same", null)!.Others);
    }

    [Fact]
    public void A_shared_segment_warning_names_the_shown_item_and_the_others()
    {
        var warning = new SharedSegment("flat-8", 13, 32, [30, 31]).Warning("/en/flats/flat-8/");

        Assert.Contains("'/en/flats/flat-8/' is ambiguous", warning);
        Assert.Contains("30, 31 also have the URL segment 'flat-8'", warning);
        Assert.Contains("The site shows 32", warning);
    }
}
