namespace LeagueCompanion.Lcu.Dtos;

/// <summary>
/// The Riot Client's sign-in state, from <c>/rso-auth/v1/session</c>. Type values listed by the client's
/// API help: authenticated, needs_credentials, needs_multifactor_verification, needs_password, error,
/// unknown_authentication_response.
/// </summary>
public sealed record RsoSession(string? Type, bool PersistLogin, string? Error);
