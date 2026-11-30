using OptiCli.Core.Cms;
using OptiCli.Protocol;

namespace OptiCli.Core.Tests.Cms;

public class ContentTypeAclTests
{
    private const string Everyone = """<?xml version="1.0" encoding="utf-16"?><AccessControlList><entries changedBy="0"><entry access="Create" entityType="Role" name="Everyone" /></entries></AccessControlList>""";

    [Fact]
    public void One_entry_as_the_cms_stores_it()
    {
        var entries = ContentTypeAcl.Parse(Everyone)!;

        Assert.Equal([new StoredAclEntry("Everyone", AccessKinds.Role, AccessLevels.Create)], entries);
        Assert.True(ContentTypeAcl.IsEveryoneOnly(entries));
    }

    [Fact]
    public void Several_entries_kinds_and_levels()
    {
        var entries = ContentTypeAcl.Parse("""
            <AccessControlList><entries changedBy="1">
              <entry access="Create" entityType="Role" name="WebEditors" />
              <entry access="Read, Create" entityType="User" name="alice@alloy.example.com" />
              <entry access="Create" entityType="VisitorGroup" name="Partners" />
              <entry access="2" entityType="3" name="Importer" />
              <entry access="Read" entityType="Role" name="Readers" />
              <entry access="FullAccess" entityType="7" name="Future" />
            </entries></AccessControlList>
            """)!;

        Assert.Equal(
        [
            new StoredAclEntry("WebEditors", AccessKinds.Role, AccessLevels.Create),
            new StoredAclEntry("alice@alloy.example.com", AccessKinds.User, AccessLevels.Read | AccessLevels.Create),
            new StoredAclEntry("Partners", AccessKinds.VisitorGroup, AccessLevels.Create),
            new StoredAclEntry("Importer", AccessKinds.Application, AccessLevels.Create),
            new StoredAclEntry("Readers", AccessKinds.Role, AccessLevels.Read),
            new StoredAclEntry("Future", "type7", AccessLevels.FullAccess),
        ], entries);
        Assert.False(ContentTypeAcl.IsEveryoneOnly(entries));
        // Only the entries that give Create, sorted as the site's answer is.
        Assert.Equal(["alice@alloy.example.com", "Future", "Importer", "Partners", "WebEditors"], ContentTypeAcl.Create(entries).Select(e => e.Name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Null_or_empty_is_no_stored_acl(string? xml) => Assert.Null(ContentTypeAcl.Parse(xml));

    [Fact]
    public void An_acl_with_no_entries_is_stored_and_gives_nobody_create()
    {
        var entries = ContentTypeAcl.Parse("""<AccessControlList><entries changedBy="1" /></AccessControlList>""")!;

        Assert.Empty(entries);
        Assert.Empty(ContentTypeAcl.Create(entries));
    }

    [Fact]
    public void Not_the_cms_xml_is_a_format_error() =>
        Assert.Throws<FormatException>(() => ContentTypeAcl.Parse("<AccessControlList><entries>"));

    [Fact]
    public void Everyone_with_more_than_create_isnt_the_default()
    {
        var entries = ContentTypeAcl.Parse("""<AccessControlList><entries changedBy="0"><entry access="Read, Create" entityType="Role" name="Everyone" /></entries></AccessControlList>""")!;

        Assert.False(ContentTypeAcl.IsEveryoneOnly(entries));
    }
}
