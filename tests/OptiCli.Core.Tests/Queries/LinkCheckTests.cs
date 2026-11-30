using OptiCli.Core.Content;
using OptiCli.Core.Queries;

namespace OptiCli.Core.Tests.Queries;

public class LinkCheckTests
{
    private const int En = 1;
    private const int Sv = 2;
    private const int Invariant = 3;

    private static readonly DateTime Now = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);

    private static readonly Guid Target = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e99");
    private static readonly Guid Source = Guid.Parse("6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e98");

    private static readonly LanguageBranch[] Languages = [new(En, "en", "English", null, true), new(Sv, "sv", "Svenska", null, true), new(Invariant, "", null, null, true)];

    private static LinkedBranch Published(int language, DateTime? start = null, DateTime? stop = null, Guid? fetchData = null) =>
        new(language, VersionStatus.Published, start, stop, fetchData);

    private static LinkedBranch Draft(int language) => new(language, VersionStatus.CheckedOut, null, null, null);

    private static LinkedContent Page(params LinkedBranch[] branches) =>
        new(10, Target, "Target", Routable: true, Versionable: true, Deleted: false, DeletedDate: null, MasterLanguageId: En, AncestorIds: [1, 5], branches.ToDictionary(b => b.LanguageId));

    private static (string Reason, DateTime? Since)? Check(LinkedContent? target, LanguageSettings? settings = null, params LinkedContent[] others) =>
        LinkCheck.Check(Target, guid => guid == Target ? target : others.FirstOrDefault(o => o.Guid == guid), En, settings ?? LanguageSettings.None,
            code => Languages.FirstOrDefault(l => l.Code == code), Now);

    [Theory]
    [InlineData("~/link/6e0a3c1d4f3b4c558d0e2b7f5a9c1e99.aspx")]
    [InlineData("~/link/6e0a3c1d4f3b4c558d0e2b7f5a9c1e99.png")]
    [InlineData("~/link/6e0a3c1d4f3b4c558d0e2b7f5a9c1e99")]
    [InlineData("/link/6e0a3c1d4f3b4c558d0e2b7f5a9c1e99.aspx?epslanguage=sv")]
    [InlineData("https://alloy.example.com/link/6e0a3c1d4f3b4c558d0e2b7f5a9c1e99.aspx")]
    public void A_permanent_link_is_parsed_as_the_cms_parses_it(string url) =>
        Assert.Equal(Target, LinkCheck.PermanentLinkGuid(url));

    [Theory]
    [InlineData("/episerver/~/link/6e0a3c1d4f3b4c558d0e2b7f5a9c1e99.aspx")]
    [InlineData("~/link/6e0a3c1d4f3b4c558d0e2b7f5a9c1e99/more")]
    [InlineData("~/link/6e0a3c1d-4f3b-4c55-8d0e-2b7f5a9c1e99.aspx")]
    [InlineData("https://alloy.example.com/en/about-us/")]
    [InlineData("mailto:someone@alloy.example.com")]
    [InlineData("")]
    public void Anything_else_is_not_a_permanent_link(string url) => Assert.Null(LinkCheck.PermanentLinkGuid(url));

    [Fact]
    public void Missing_content_is_broken_whatever_its_kind() => Assert.Equal((LinkReasons.Missing, (DateTime?)null), Check(null));

    [Fact]
    public void A_published_page_is_fine() => Assert.Null(Check(Page(Published(En))));

    [Fact]
    public void A_page_in_the_recycle_bin_is_broken_since_it_was_deleted()
    {
        var deleted = Now.AddDays(-3);
        Assert.Equal((LinkReasons.Deleted, (DateTime?)deleted), Check(Page(Published(En)) with { Deleted = true, DeletedDate = deleted }));
    }

    [Fact]
    public void A_block_is_never_broken_but_missing()
    {
        var block = Page(Draft(En)) with { Routable = false, Versionable = false, Deleted = true };
        Assert.Null(Check(block));
    }

    [Fact]
    public void A_folder_is_broken_only_when_deleted()
    {
        var folder = Page() with { Versionable = false };
        Assert.Null(Check(folder));
        Assert.Equal(LinkReasons.Deleted, Check(folder with { Deleted = true })?.Reason);
    }

    [Fact]
    public void A_page_never_published_is_unpublished() => Assert.Equal((LinkReasons.Unpublished, (DateTime?)null), Check(Page(Draft(En))));

    [Fact]
    public void A_start_publish_ahead_is_unpublished() => Assert.Equal(LinkReasons.Unpublished, Check(Page(Published(En, start: Now.AddDays(1))))?.Reason);

    [Fact]
    public void A_stop_publish_passed_is_expired_since_then()
    {
        var stop = Now.AddHours(-1);
        Assert.Equal((LinkReasons.Expired, (DateTime?)stop), Check(Page(Published(En, stop: stop))));
        Assert.Null(Check(Page(Published(En, stop: Now.AddHours(1)))));
    }

    [Fact]
    public void Without_a_published_branch_in_the_jobs_language_the_master_branch_is_checked()
    {
        // The job loads in the first enabled language (en); Swedish content's master is sv.
        var swedish = Page(Published(Sv)) with { MasterLanguageId = Sv };
        Assert.Null(Check(swedish));
        // An unpublished English branch falls back to the published master branch too.
        Assert.Null(Check(Page(Draft(En), Published(Sv)) with { MasterLanguageId = Sv }));
        // A published branch that isn't the job's language or the master doesn't count.
        Assert.Equal(LinkReasons.Unpublished, Check(Page(Draft(En), Published(Sv)))?.Reason);
    }

    [Fact]
    public void The_language_settings_fallback_and_replacement_are_followed()
    {
        var page = Page(Draft(En), Published(Sv));
        var fallback = new LanguageSettings([new LanguageSetting(5, En, null, ["sv"], true)]);
        Assert.Null(Check(page, fallback));

        // English replaced by Swedish below 5: the Swedish branch is what the job sees, expired here.
        var expired = Page(Published(En), Published(Sv, stop: Now.AddDays(-1)));
        var replacement = new LanguageSettings([new LanguageSetting(5, En, Sv, [], true)]);
        Assert.Equal(LinkReasons.Expired, Check(expired, replacement)?.Reason);
    }

    [Fact]
    public void Media_in_the_invariant_branch_is_checked_as_its_master()
    {
        var media = Page(Published(Invariant)) with { MasterLanguageId = Invariant };
        Assert.Null(Check(media));
        Assert.Equal(LinkReasons.Deleted, Check(media with { Deleted = true })?.Reason);
    }

    [Fact]
    public void A_fetch_data_page_is_as_published_as_its_source()
    {
        var page = Page(Published(En, fetchData: Source));
        var expiredSource = Page(Published(En, stop: Now.AddDays(-1))) with { Id = 11, Guid = Source };
        Assert.Equal(LinkReasons.Expired, Check(page, null, expiredSource)?.Reason);
        Assert.Null(Check(page, null, expiredSource with { Branches = new Dictionary<int, LinkedBranch> { [En] = Published(En) } }));
        // A source that is gone isn't followed.
        Assert.Null(Check(page));
    }

    [Theory]
    [InlineData(false, null, null, false, LinkJobStates.Unchecked)]
    [InlineData(true, null, null, false, LinkJobStates.Skipped)]
    [InlineData(true, null, 0, false, LinkJobStates.Ok)]
    [InlineData(true, 404, 7, false, LinkJobStates.Broken)]
    [InlineData(true, null, 16, false, LinkJobStates.Broken)]
    [InlineData(true, 200, null, true, LinkJobStates.Ok)]
    [InlineData(true, 404, null, true, LinkJobStates.Broken)]
    [InlineData(true, 503, null, true, LinkJobStates.Broken)]
    [InlineData(true, null, null, true, LinkJobStates.Skipped)]
    public void The_jobs_state_is_read_as_each_cms_reads_it(bool checkedOnce, int? http, int? linkStatus, bool cms13, string expected) =>
        Assert.Equal(expected, LinkCheck.JobState(checkedOnce ? Now : null, http, linkStatus, cms13));

    [Theory]
    [InlineData(7, "ProtocolError")]
    [InlineData(16, "UnknownError")]
    [InlineData(1, "NameResolutionFailure")]
    [InlineData(99, "99")]
    public void Link_status_is_named(int value, string name) => Assert.Equal(name, LinkCheck.LinkStatusName(value));

    [Theory]
    [InlineData(1, LinkKinds.Content)]
    [InlineData(2, LinkKinds.External)]
    [InlineData(5, LinkKinds.Image)]
    [InlineData(0, LinkKinds.Other)]
    public void Link_kinds_are_named(int linkType, string kind) => Assert.Equal(kind, LinkKinds.From(linkType));
}
