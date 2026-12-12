namespace InWiki.Application.Users;

/// <summary>
/// The result of anything that signs someone in. The API puts the security stamp into the sign-in
/// token; it is kept out of <see cref="UserResponse"/> so it is never sent as JSON.
/// </summary>
public sealed record SignedInUser(UserResponse User, string SecurityStamp);
