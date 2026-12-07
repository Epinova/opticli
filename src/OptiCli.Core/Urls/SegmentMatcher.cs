namespace OptiCli.Core.Urls;

/// <summary>A child's URL segment in one language branch.</summary>
/// <param name="Published">Whether that branch is published; the CMS routes a never-published branch by the master branch's segment.</param>
public sealed record ChildSegment(int ContentId, int LanguageId, string Segment, bool Published = true);

/// <summary>The child a URL segment selects, and the other children it could have meant (siblings with the same segment).</summary>
public sealed record SegmentMatch(ChildSegment Chosen, IReadOnlyList<int> Others);

public static class SegmentMatcher
{
    /// <summary>
    /// The child a URL segment selects: one whose segment in <paramref name="languageId"/> matches, else
    /// (as the CMS falls back for missing and never-published branches) one without a published branch in
    /// that language that matches in another language. Case-insensitive. A null language (assets) matches any branch.
    /// </summary>
    public static ChildSegment? Match(IEnumerable<ChildSegment> children, string segment, int? languageId) =>
        MatchAll(children, segment, languageId)?.Chosen;

    /// <summary>
    /// <see cref="Match"/>, with the other children that match the same way. The CMS's choice among them
    /// (<c>DefaultContentLoader.GetBySegment</c>): <c>netContentMatchSegment</c> returns the matches by content id, and
    /// <c>SortMatches</c> moves those in the requested language to the front by inserting each one first, which reverses
    /// them. So of the children matching in the requested language the one with the highest id wins; matches in other
    /// languages (and assets, which have none) keep their order, so there the lowest id wins.
    /// </summary>
    public static SegmentMatch? MatchAll(IEnumerable<ChildSegment> children, string segment, int? languageId)
    {
        var list = children.ToList();
        var matching = list.Where(c => string.Equals(c.Segment, segment, StringComparison.OrdinalIgnoreCase)).ToList();
        if (languageId is not { } language)
        {
            return Pick(matching.OrderBy(c => c.ContentId));
        }

        var inLanguage = matching.Where(c => c.LanguageId == language).OrderByDescending(c => c.ContentId).ToList();
        if (inLanguage.Count > 0)
        {
            return Pick(inLanguage);
        }

        var withBranch = list.Where(c => c.LanguageId == language && c.Published).Select(c => c.ContentId).ToHashSet();
        return Pick(matching.Where(c => !withBranch.Contains(c.ContentId)).OrderBy(c => c.ContentId));
    }

    private static SegmentMatch? Pick(IEnumerable<ChildSegment> ordered)
    {
        var candidates = ordered.ToList();
        if (candidates.Count == 0)
        {
            return null;
        }
        var chosen = candidates[0];
        var others = candidates.Select(c => c.ContentId).Where(id => id != chosen.ContentId).Distinct().Order().ToList();
        return new SegmentMatch(chosen, others);
    }
}
