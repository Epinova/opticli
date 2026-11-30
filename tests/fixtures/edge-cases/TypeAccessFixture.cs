// Copied into the edge-case site by setup.sh, for opticli's `types --access`, `types --role` and `type` tests: who may
// create a content type, and which page types may be made below a page type, set in code and in admin mode.
// - EdgeAdminsOnlyPage: [Access(Roles = "WebAdmins")] in code, and [AvailableContentTypes] that includes an interface
//   (IEdgeListing: itself and EdgePage) and excludes it on EdgeChildRulesPage (ExcludeOn).
// - EdgeChildRulesPage: no rules of its own; EdgeAdminsOnlyPage's ExcludeOn gives it "every type but EdgeAdminsOnlyPage".
// - EdgeOverriddenPage: code includes EdgePage and StandardPage (which stands for StandardPage and the classes derived from
//   it: ArticlePage, NewsPage, ProductPage); admin mode then took StandardPage away and added LandingPage, gave Create to
//   the mapped virtual role CmsEditors (WebEditors and WebAdmins in Alloy) and the user edge-fixture-user only, and made it
//   unavailable in edit mode. Written through the CMS's
//   repositories, as admin mode writes them.
// - EdgeAdminsOnlyBlock: [Access(Roles = "WebAdmins")] in code and a stored Everyone: Create, as an older save leaves it:
//   CMS 12 keeps the stored one, CMS 13 gives way to the code. Written once with SQL (as the CMS serializes an ACL): a save
//   through the repository would store what the running site merged.
// Made at every start when missing (a type's rules are only read at the next start, which setup.sh's restart is).
using System.Data;
using EPiServer.DataAbstraction;
using EPiServer.DataAnnotations;
using EPiServer.Framework;
using EPiServer.Framework.Initialization;
using EPiServer.Security;
using EPiServer.ServiceLocation;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace OptiCliEdgeCases;

/// <summary>Implemented by EdgePage and EdgeAdminsOnlyPage: a type another class's [AvailableContentTypes] names stands for both.</summary>
public interface IEdgeListing
{
}

[ContentType(GUID = "3B0C4A5E-0D1F-4E5A-9C7B-6A1D2E3F4A20", DisplayName = "Edge admins-only page", Description = "opticli edge-case fixture: only WebAdmins may create it")]
[Access(Roles = "WebAdmins")]
[AvailableContentTypes(Availability.Specific, Include = [typeof(IEdgeListing)], ExcludeOn = [typeof(EdgeChildRulesPage)])]
public class EdgeAdminsOnlyPage : PageData, IEdgeListing
{
}

[ContentType(GUID = "3B0C4A5E-0D1F-4E5A-9C7B-6A1D2E3F4A21", DisplayName = "Edge child rules page", Description = "opticli edge-case fixture: child rules from another class's ExcludeOn")]
public class EdgeChildRulesPage : PageData
{
}

[ContentType(GUID = "3B0C4A5E-0D1F-4E5A-9C7B-6A1D2E3F4A22", DisplayName = "Edge overridden page", Description = "opticli edge-case fixture: access and child types changed in admin mode")]
[AvailableContentTypes(Availability.Specific, Include = [typeof(EdgePage), typeof(Alloy.Models.Pages.StandardPage)])]
public class EdgeOverriddenPage : PageData
{
}

[ContentType(GUID = "3B0C4A5E-0D1F-4E5A-9C7B-6A1D2E3F4A23", DisplayName = "Edge admins-only block", Description = "opticli edge-case fixture: [Access] in code, Everyone stored")]
[Access(Roles = "WebAdmins")]
public class EdgeAdminsOnlyBlock : BlockData
{
}

[InitializableModule]
[ModuleDependency(typeof(EPiServer.Web.InitializationModule))]
public class OptiCliTypeAccessFixture : IInitializableModule
{
    public const string FixtureUser = "edge-fixture-user";

    /// <summary>A stored <c>Everyone: Create</c> as the CMS's <c>ContentTypeDB</c> serializes it.</summary>
    private const string EveryoneAcl = """<?xml version="1.0" encoding="utf-16"?><AccessControlList><entries changedBy="0"><entry access="Create" entityType="Role" name="Everyone" /></entries></AccessControlList>""";

    public void Initialize(InitializationEngine context)
    {
        var locate = context.Locate.Advanced;
        try
        {
            var types = locate.GetInstance<IContentTypeRepository>();
            EnsureOverride(types, locate.GetInstance<IAvailableSettingsRepository>());
            EnsureStoredEveryone(locate.GetInstance<IConfiguration>(), types.Load<EdgeAdminsOnlyBlock>().ID);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[edge-cases] setup failed: {ex}");
        }
    }

    public void Uninitialize(InitializationEngine context)
    {
    }

    /// <summary>
    /// EdgeOverriddenPage as admin mode leaves it: Create for the mapped role CmsEditors and one user, not available in edit mode, and below it
    /// what the code includes but StandardPage, plus LandingPage. Admin mode saves the whole list it shows; the CMS stores only
    /// how it differs from the code (StandardPage taken away, LandingPage added), so that is what is read back.
    /// </summary>
    private static void EnsureOverride(IContentTypeRepository types, IAvailableSettingsRepository settings)
    {
        var type = types.Load<EdgeOverriddenPage>();
        var wanted = new[] { ("CmsEditors", SecurityEntityType.Role), (FixtureUser, SecurityEntityType.User) };
        if (type.ACL is null || type.ACL.Count != wanted.Length || wanted.Any(w => !type.ACL.Contains(w.Item1, AccessLevel.Create, w.Item2)) || type.IsAvailable)
        {
            var writable = (ContentType)type.CreateWritableClone();
            var acl = new AccessControlList();
            foreach (var (name, entityType) in wanted)
            {
                acl.Add(new AccessControlEntry(name, AccessLevel.Create, entityType));
            }
            writable.ACL = acl;
            writable.IsAvailable = false;
            types.Save(writable);
            Console.Error.WriteLine("[edge-cases] changed EdgeOverriddenPage's access in admin mode's way");
        }
        var setting = settings.GetSetting(type);
        if (setting.Availability != Availability.Specific || !setting.AllowedContentTypeNames.SequenceEqual(["LandingPage"]))
        {
            var changed = new AvailableSetting { Availability = Availability.Specific };
            foreach (var name in new[] { "EdgePage", "ArticlePage", "NewsPage", "ProductPage", "LandingPage" })
            {
                changed.AllowedContentTypeNames.Add(name);
            }
            settings.RegisterSetting(type, changed);
            Console.Error.WriteLine("[edge-cases] changed EdgeOverriddenPage's child types in admin mode's way");
        }
    }

    /// <summary>A stored Everyone: Create on EdgeAdminsOnlyBlock, once (only while nothing is stored).</summary>
    private static void EnsureStoredEveryone(IConfiguration configuration, int typeId)
    {
        using var connection = new SqlConnection(configuration.GetConnectionString("EPiServerDB"));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE tblContentType SET ACL = @acl WHERE pkID = @id AND ACL IS NULL";
        command.Parameters.Add(new SqlParameter("@acl", SqlDbType.NVarChar) { Value = EveryoneAcl });
        command.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = typeId });
        if (command.ExecuteNonQuery() > 0)
        {
            Console.Error.WriteLine("[edge-cases] stored Everyone: Create on EdgeAdminsOnlyBlock (read at the next start)");
        }
    }
}
