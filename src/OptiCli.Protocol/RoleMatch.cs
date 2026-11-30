namespace OptiCli.Protocol;

/// <summary>Response of <see cref="AgentRoutes.RoleMatch"/>: one row per name asked about, in the order asked.</summary>
public sealed record RoleMatchResult(IReadOnlyList<RoleMatch> Names);

/// <param name="Name">A role name an access control list names.</param>
/// <param name="Matches">A signed-in user in the role asked about (and no other) is in this role on the running site.</param>
/// <param name="Creator">
/// The site's Creator virtual role (<c>CreatorRole</c>): a user is in it only on content they created, so it gives the role
/// its levels there and nowhere else.
/// </param>
public sealed record RoleMatch(string Name, bool Matches, bool Creator);
